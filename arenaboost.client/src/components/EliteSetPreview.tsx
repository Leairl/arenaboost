import { useEffect, useState } from "react";
import { Button, Dialog, Flex, Text } from "@radix-ui/themes";
import type { EliteSet } from "../benefits";

// an Elite set in 3D on a human female, drawn by Wowhead's model viewer in public/elite-set.html. The frame is
// sandboxed without its own origin, so that script can't reach the visitor's session or anything else on the site.
export default function EliteSetPreview({ set, onClose }: { set: EliteSet | null; onClose: () => void }) {
  return (
    <Dialog.Root open={set !== null} onOpenChange={(open) => { if (!open) onClose(); }}>
      <Dialog.Content maxWidth="560px">
        {set && <Preview key={set.name} set={set} />}
      </Dialog.Content>
    </Dialog.Root>
  );
}

function Preview({ set }: { set: EliteSet }) {
  const [state, setState] = useState<"loading" | "ready" | "failed">("loading");

  useEffect(() => {
    const onMessage = (e: MessageEvent) => {
      if (e.data === "elite-set:ready") setState("ready");
      if (e.data === "elite-set:failed") setState((s) => (s === "ready" ? s : "failed"));
    };
    window.addEventListener("message", onMessage);
    return () => window.removeEventListener("message", onMessage);
  }, []);

  return (
    <>
      <Dialog.Title mb="1">{set.name} Elite set</Dialog.Title>
      <Dialog.Description size="2" color="gray">Drag to turn, scroll to zoom.</Dialog.Description>
      <div className="relative mt-4 overflow-hidden rounded-lg bg-[#181818]" style={{ height: "min(62vh, 560px)" }}>
        {state !== "failed" && (
          <iframe title={`${set.name} Elite set in 3D`} src={`/elite-set.html?pieces=${set.pieces}`}
            sandbox="allow-scripts" className="h-full w-full border-0" />
        )}
        {state !== "ready" && (
          <div className="pointer-events-none absolute inset-0 grid place-items-center">
            <Text size="2" color="gray">{state === "loading" ? "Loading the 3D model…" : "The 3D model couldn't load. You can see it on Wowhead."}</Text>
          </div>
        )}
      </div>
      <Flex justify="between" align="center" mt="4">
        <a href={set.href} target="_blank" rel="noopener noreferrer" className="reward-link text-sm">See it on Wowhead</a>
        <Dialog.Close><Button variant="soft" color="gray">Close</Button></Dialog.Close>
      </Flex>
    </>
  );
}

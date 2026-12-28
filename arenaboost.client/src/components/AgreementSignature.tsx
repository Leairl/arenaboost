import { useId } from "react";
import { Button, Dialog, Flex, Text, TextField } from "@radix-ui/themes";
import type { AgreementDto } from "../clients/ArenaBoost";

// the payer signs the coaching agreement as they go to pay: the text opens in a window, and typing their name signs it.
// The server refuses to start checkout without it, or when the text changed since it was shown.
export default function AgreementSignature({ agreement, error, name, onName, line }: {
  // null while it loads
  agreement: AgreementDto | null;
  error?: string | null;
  name: string;
  onName: (v: string) => void;
  // a line to sign on, as on paper, instead of a box
  line?: boolean;
}) {
  const nameId = useId();
  return (
    <div className="flex flex-col gap-1.5">
      <Text as="div" size={line ? "3" : "2"}>
        Sign the{" "}
        <Dialog.Root>
          <Dialog.Trigger>
            <button type="button" disabled={!agreement} className="underline cursor-pointer disabled:cursor-default" style={{ color: "var(--accent-11)" }}>
              coaching agreement
            </button>
          </Dialog.Trigger>
          <Dialog.Content maxWidth="640px">
            <Dialog.Title size="4">Coaching agreement</Dialog.Title>
            <Dialog.Description size="2" color="gray" mb="3">Typing your full name on the payment page signs it.</Dialog.Description>
            <div className="whitespace-pre-wrap text-[13px] leading-relaxed text-white/80">{agreement?.text}</div>
            <Flex justify="end" mt="4"><Dialog.Close><Button variant="soft" color="gray">Close</Button></Dialog.Close></Flex>
          </Dialog.Content>
        </Dialog.Root>
      </Text>
      {line ? (
        <>
          <label htmlFor={nameId} className="mt-1 text-[15px] text-white/75">Your full name</label>
          <input id={nameId} value={name} onChange={(e) => onName(e.target.value)} required maxLength={200} autoComplete="cc-name" spellCheck={false}
            className="mb-1 h-12 w-full border-b-[1.5px] border-white/50 bg-transparent px-0.5 text-[23px] font-medium text-white transition-colors outline-none hover:border-(--accent-9) focus:border-(--accent-9)" />
        </>
      ) : (
        <TextField.Root size="3" variant="soft" color="gray" value={name} onChange={(e) => onName(e.target.value)} required maxLength={200}
          autoComplete="cc-name" aria-label="Full name, to sign the coaching agreement" placeholder="Your full name" />
      )}
      {error
        ? <Text as="p" size="1" color="red">{error}</Text>
        : (
          <p className={`${line ? "text-sm" : "text-xs"} leading-5 text-white/60 text-pretty`}>
            Typing your name is your electronic signature. Use the name on the card or bank account you'll pay with.
          </p>
        )}
    </div>
  );
}

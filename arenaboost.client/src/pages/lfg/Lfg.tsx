import { useCallback, useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { Button, Callout, Flex, Tabs, Text } from "@radix-ui/themes";
import type { LfgMeDto } from "../../clients/ArenaBoost";
import { errorMessage, lfgClient } from "../../api";
import { useAuth } from "../../auth/context";
import { P } from "../../permissions";
import { useLfgCatalog } from "../../lfg";
import PageHeader from "../../components/PageHeader";
import LfgBoard from "./LfgBoard";
import MyLfg from "./MyLfg";
import LfgQueuePanel, { QueueButton } from "./LfgQueuePanel";
import LfgMembership from "./LfgMembership";

export default function Lfg() {
  const { user, can } = useAuth();
  const catalog = useLfgCatalog();
  const [search, setSearch] = useSearchParams();
  const canUse = !!user?.signedIn && can(P.lfgUse);
  // back from Stripe after starting a membership
  const subscribed = search.get("subscribed") === "1";
  const [tab, setTab] = useState(subscribed ? "mine" : "board");
  const [me, setMe] = useState<LfgMeDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    if (!canUse) return;
    // returning from Stripe: confirm the payment first, so the membership shows straight away
    (subscribed ? lfgClient.confirmSubscription() : lfgClient.me())
      .then((m) => { setMe(m); setError(null); }).catch((e) => setError(errorMessage(e)));
  }, [canUse, subscribed]);
  useEffect(load, [load]);

  // while searching, check every 15 seconds so a found group shows up without a refresh
  const searching = !!me?.queue?.some((e) => e.status === "Queued" || e.groupStatus === "Proposed");
  useEffect(() => {
    if (!searching) return;
    const timer = setInterval(() => { if (!document.hidden) load(); }, 15000);
    return () => clearInterval(timer);
  }, [searching, load]);
  const [queueError, setQueueError] = useState<string | null>(null);

  const dismiss = () => setSearch({}, { replace: true });

  return (
    <Flex direction="column" gap="4">
      <PageHeader eyebrow="LFG" title="Find arena partners"
        subtitle="Post your character with its rating and the compositions you play, then queue to be grouped with players who want the same." />

      {subscribed && me?.subscription?.active && (
        <Callout.Root color="green">
          <Callout.Text>Welcome aboard: your LFG membership is active. Queue a posting to start. <button className="underline" onClick={dismiss}>Dismiss</button></Callout.Text>
        </Callout.Root>
      )}
      {subscribed && me && !me.subscription?.active && (
        <Callout.Root color="amber"><Callout.Text>We're confirming your payment with Stripe. This can take a minute; refresh the page if it doesn't update.</Callout.Text></Callout.Root>
      )}

      <Tabs.Root value={tab} onValueChange={setTab}>
        <Tabs.List>
          <Tabs.Trigger value="board">Board</Tabs.Trigger>
          <Tabs.Trigger value="mine">My LFG</Tabs.Trigger>
        </Tabs.List>
        <Tabs.Content value="board" className="pt-4"><LfgBoard catalog={catalog} /></Tabs.Content>
        <Tabs.Content value="mine" className="pt-4">
          {!user?.signedIn ? (
            <Flex direction="column" gap="3" align="start">
              <Text color="gray">Sign in to add and post your characters.</Text>
              <Button asChild><Link to="/signin">Sign in</Link></Button>
            </Flex>
          ) : !canUse ? (
            <Text color="gray">Your account can't use LFG.</Text>
          ) : error ? (
            <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>
          ) : !me ? (
            <Text color="gray">Loading…</Text>
          ) : (
            <Flex direction="column" gap="5">
              <MyLfg me={me} catalog={catalog} onChange={setMe}
                postingActions={(id) => <QueueButton postingId={id} me={me} onChange={setMe} onError={setQueueError} />}>
                <LfgMembership me={me} onChange={setMe} />
                {queueError && <Callout.Root color="red"><Callout.Text>{queueError}</Callout.Text></Callout.Root>}
                <LfgQueuePanel me={me} onChange={setMe} catalog={catalog} />
              </MyLfg>
            </Flex>
          )}
        </Tabs.Content>
      </Tabs.Root>
    </Flex>
  );
}

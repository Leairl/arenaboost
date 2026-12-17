import { useCallback, useEffect, useState, type ReactNode } from "react";
import { Badge, Button, Callout, Card, Flex, SegmentedControl, Select, Text, TextArea, TextField } from "@radix-ui/themes";
import type { ApplicationAdminDto, RoleApplicationStatus } from "../../clients/ArenaBoost";
import { adminClient, errorMessage } from "../../api";
import { timeAgo } from "../../timeAgo";

const formatDate = (d?: string) => (d ? new Date(d).toLocaleDateString(undefined, { dateStyle: "medium" }) : "");
const statusColor: Record<RoleApplicationStatus, "amber" | "blue" | "gray" | "green"> = {
  Submitted: "amber", Accepted: "blue", Declined: "gray", Onboarded: "green",
};
const statusLabel: Record<RoleApplicationStatus, string> = {
  Submitted: "To review", Accepted: "Onboarding", Declined: "Declined", Onboarded: "Onboarded",
};
// coaches untested for this long are flagged
const TEST_EVERY_DAYS = 90;

// coach and advertiser applications: review, onboarding, and coaches' skill tests
export default function AdminApplications() {
  const [list, setList] = useState<ApplicationAdminDto[] | null>(null);
  const [filter, setFilter] = useState<"open" | "all">("open");
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    adminClient.getApplications().then(setList).catch((e) => setError(errorMessage(e)));
  }, []);
  useEffect(load, [load]);

  const open = (a: ApplicationAdminDto) => a.application?.status === "Submitted" || a.application?.status === "Accepted";
  const shown = list?.filter((a) => filter === "all" || open(a));

  return (
    <Flex direction="column" gap="3">
      <Flex justify="between" align="center" gap="3" wrap="wrap">
        <Text size="2" color="gray" className="max-w-2xl">
          People apply to coach or advertise from the site. Accept or decline within 1 to 3 business days; they get an email either way.
          Once accepted, their role is switched on when Discord onboarding, the contract and the ID check are all done.
        </Text>
        <SegmentedControl.Root value={filter} onValueChange={(v) => setFilter(v as "open" | "all")} size="1">
          <SegmentedControl.Item value="open">Needs action{list ? ` (${list.filter(open).length})` : ""}</SegmentedControl.Item>
          <SegmentedControl.Item value="all">All</SegmentedControl.Item>
        </SegmentedControl.Root>
      </Flex>
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!list && !error && <Text color="gray">Loading applications…</Text>}
      {shown?.length === 0 && <Text color="gray">{filter === "open" ? "Nothing waiting. New applications show up here." : "No applications yet."}</Text>}
      {shown?.map((a) => <ApplicationCard key={a.application?.id} item={a} onChange={load} />)}
    </Flex>
  );
}

function ApplicationCard({ item, onChange }: { item: ApplicationAdminDto; onChange: () => void }) {
  const a = item.application!;
  const status = a.status ?? "Submitted";
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function run(action: () => Promise<unknown>) {
    setError(null);
    setBusy(true);
    try {
      await action();
      onChange();
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Card size="2">
      <Flex direction="column" gap="3">
        <Flex justify="between" align="start" gap="3" wrap="wrap">
          <div>
            <Flex gap="2" align="center" wrap="wrap">
              <Text weight="bold" size="3">{item.displayName}</Text>
              <Badge color={a.role === "Coach" ? "violet" : "cyan"}>{a.role}</Badge>
              <Badge color={statusColor[status]}>{statusLabel[status]}</Badge>
            </Flex>
            <Text as="div" size="1" color="gray">
              {item.email} · Discord {item.discordId ?? "—"} · now {item.currentRole || "—"}
            </Text>
          </div>
          <Text size="1" color="gray">Applied {timeAgo(a.submittedAt)}</Text>
        </Flex>

        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1.5 text-sm">
          <dt className="text-white/60">Rank 1 titles</dt><dd>{a.rank1Titles ?? 0}</dd>
          {a.peakRating ? <><dt className="text-white/60">Peak rating</dt><dd>{a.peakRating}</dd></> : null}
          <dt className="text-white/60">Characters</dt><dd className="whitespace-pre-wrap break-words">{a.characters || <Text color="gray">—</Text>}</dd>
          <dt className="text-white/60">{a.role === "Coach" ? "Experience" : "About them"}</dt>
          <dd className="whitespace-pre-wrap break-words">{a.experience || <Text color="gray">—</Text>}</dd>
        </dl>

        {status === "Submitted" && <Decide busy={busy} onDecide={(accept, note) => run(() => adminClient.decideApplication({ id: a.id, accept, note: note || undefined }))} />}
        {status !== "Submitted" && a.decidedAt && (
          <Text size="2" color="gray">
            {status === "Declined" ? "Declined" : "Accepted"} {formatDate(a.decidedAt)}{item.decidedBy ? ` by ${item.decidedBy}` : ""}
            {a.decisionNote ? `: "${a.decisionNote}"` : ""}
          </Text>
        )}
        {(status === "Accepted" || status === "Onboarded") && (
          <OnboardingSteps item={item} busy={busy}
            onStep={(step, note) => run(() => adminClient.completeOnboardingStep({ id: a.id, step, note }))} />
        )}
        {status === "Onboarded" && a.role === "Coach" && item.currentRole === "Coach" && (
          <SkillTests item={item} busy={busy}
            onRecord={(passed, note) => run(() => adminClient.recordSkillTest({ userId: item.userId, passed, note }))} />
        )}
        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      </Flex>
    </Card>
  );
}

function Decide({ busy, onDecide }: { busy: boolean; onDecide: (accept: boolean, note: string) => void }) {
  const [note, setNote] = useState("");
  return (
    <Flex direction="column" gap="2" className="border-t border-white/10 pt-3">
      <TextArea rows={2} maxLength={500} placeholder="Note to the applicant (optional, goes in the email)" value={note}
        onChange={(e) => setNote(e.target.value)} />
      <Flex gap="2">
        <Button disabled={busy} onClick={() => onDecide(true, note)}>Accept</Button>
        <Button disabled={busy} variant="soft" color="gray" onClick={() => onDecide(false, note)}>Decline</Button>
      </Flex>
    </Flex>
  );
}

function OnboardingSteps({ item, busy, onStep }: {
  item: ApplicationAdminDto; busy: boolean; onStep: (step: "Discord" | "Identity", note?: string) => void;
}) {
  const a = item.application!;
  const [idNote, setIdNote] = useState("");
  return (
    <Flex direction="column" gap="2" className="border-t border-white/10 pt-3">
      <Text size="2" weight="bold">Onboarding</Text>
      <Row done={!!a.discordOnboardedAt} label="Discord onboarding and study guide"
        detail={a.discordOnboardedAt ? formatDate(a.discordOnboardedAt) : undefined}>
        <Button size="1" disabled={busy} onClick={() => onStep("Discord")}>Mark done</Button>
      </Row>
      <Row done={!!a.contractSignedAt} label="Freelance Services contract"
        detail={a.contractSignedAt ? `signed by ${a.contractSignedName}, ${formatDate(a.contractSignedAt)}` : "waiting for them to sign on the site"} />
      <Row done={!!a.identityVerifiedAt} label="ID check (government ID + selfie)"
        detail={a.identityVerifiedAt ? `${formatDate(a.identityVerifiedAt)} · ${item.identityNote}` : undefined}>
        <Flex gap="2" align="center" className="w-full sm:w-auto">
          <TextField.Root size="1" className="flex-1 sm:w-64" maxLength={200} placeholder="How: service and reference"
            value={idNote} onChange={(e) => setIdNote(e.target.value)} />
          <Button size="1" disabled={busy || idNote.trim().length < 3} onClick={() => onStep("Identity", idNote)}>Mark verified</Button>
        </Flex>
      </Row>
    </Flex>
  );
}

function Row({ done, label, detail, children }: { done: boolean; label: string; detail?: string; children?: ReactNode }) {
  return (
    <Flex gap="3" align="center" wrap="wrap" className="text-sm">
      <span aria-hidden="true" className={`grid h-5 w-5 shrink-0 place-items-center rounded-full text-[11px] font-bold ${
        done ? "bg-[var(--green-9)] text-[#06170d]" : "border border-white/20"}`}>{done ? "✓" : ""}</span>
      <span>
        {label}<span className="sr-only">{done ? ": done" : ": to do"}</span>
        {detail && <Text color="gray"> · {detail}</Text>}
      </span>
      {!done && children && <div className="ml-auto">{children}</div>}
    </Flex>
  );
}

function SkillTests({ item, busy, onRecord }: { item: ApplicationAdminDto; busy: boolean; onRecord: (passed: boolean, note: string) => void }) {
  const tests = item.tests ?? [];
  const last = tests[0];
  const [now] = useState(() => Date.now());
  const overdue = !last || now - new Date(last.testedAt!).getTime() > TEST_EVERY_DAYS * 86_400_000;
  const [result, setResult] = useState("passed");
  const [note, setNote] = useState("");
  return (
    <Flex direction="column" gap="2" className="border-t border-white/10 pt-3">
      <Flex gap="2" align="center">
        <Text size="2" weight="bold">Skill tests</Text>
        {overdue && <Badge color="amber">{last ? `Due: last tested ${timeAgo(last.testedAt)}` : "Not tested yet"}</Badge>}
      </Flex>
      {tests.length > 0 && (
        <ul className="flex flex-col gap-1 text-sm">
          {tests.map((t) => (
            <li key={t.id}>
              <Badge color={t.passed ? "green" : "red"} size="1">{t.passed ? "Passed" : "Failed"}</Badge>{" "}
              {formatDate(t.testedAt)}{t.testedBy ? ` by ${t.testedBy}` : ""}: <Text color="gray">{t.note}</Text>
            </li>
          ))}
        </ul>
      )}
      <Flex gap="2" align="center" wrap="wrap">
        <Select.Root size="1" value={result} onValueChange={setResult}>
          <Select.Trigger variant="soft" aria-label="Result" />
          <Select.Content>
            <Select.Item value="passed">Passed</Select.Item>
            <Select.Item value="failed">Failed</Select.Item>
          </Select.Content>
        </Select.Root>
        <TextField.Root size="1" className="flex-1 min-w-48" maxLength={500} placeholder="What was tested and how it went"
          value={note} onChange={(e) => setNote(e.target.value)} />
        <Button size="1" disabled={busy || note.trim().length < 3}
          onClick={() => { onRecord(result === "passed", note); setNote(""); }}>Record test</Button>
      </Flex>
    </Flex>
  );
}

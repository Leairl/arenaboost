import { useEffect, useState } from "react";
import { Badge, Button, Callout, Flex, Select, Table, Text, TextField } from "@radix-ui/themes";
import type { StatementDto, StatementLineDto, StatementLineKind } from "../../clients/ArenaBoost";
import { errorMessage, formatPrice, statementClient } from "../../api";
import { Money, Section } from "../../components/TicketParts";
import { formatDate, formatDay } from "../../tickets";

const PERIODS = {
  last14: "Last 14 days",
  previous14: "The 14 days before that",
  thisMonth: "This month",
  lastMonth: "Last month",
  own: "Choose dates",
};
type Period = keyof typeof PERIODS;

const kindLabel: Record<StatementLineKind, string> = { Payment: "Payment", Refund: "Refund", PaidOut: "Paid out" };
const kindColor: Record<StatementLineKind, "green" | "amber" | "gray"> = { Payment: "green", Refund: "amber", PaidOut: "gray" };

const UNKNOWN = "Not known yet";
const orUnknown = (n: number | null | undefined) => (n == null ? UNKNOWN : formatPrice(n));

// everything the business was paid over a period, by service and by person, to set beside its bank statement.
// It can be downloaded as a spreadsheet or printed
export default function AdminStatement() {
  const [period, setPeriod] = useState<Period>("last14");
  const [ownFrom, setOwnFrom] = useState(() => dateInput(daysFromToday(-13)));
  const [ownTo, setOwnTo] = useState(() => dateInput(daysFromToday(0)));
  const [attempt, setAttempt] = useState(0);
  // the answer together with what was asked, so an older one never shows under a newer period
  const [answer, setAnswer] = useState<{ key: string; data?: StatementDto; error?: string } | null>(null);

  const range = rangeOf(period, ownFrom, ownTo);
  const from = range?.from.toISOString();
  const to = range?.to.toISOString();
  const key = `${from} ${to} ${attempt}`;

  useEffect(() => {
    if (!from || !to) return;
    let cancelled = false;
    statementClient.get(from, to)
      .then((data) => { if (!cancelled) setAnswer({ key, data }); })
      .catch((e) => { if (!cancelled) setAnswer({ key, error: errorMessage(e) }); });
    return () => { cancelled = true; };
  }, [from, to, key]);

  const current = answer?.key === key ? answer : null;
  const data = range ? current?.data : undefined;
  const lines = data?.lines ?? [];

  return (
    <Flex direction="column" gap="4" className="statement-page">
      {/* the title of the printed page; the site's own header isn't printed */}
      {range && (
        <div className="hidden print:block">
          <h1 className="text-xl font-bold">ConquestCoaching: business statement</h1>
          <p className="text-sm">{describeRange(range)}</p>
        </div>
      )}

      <Flex justify="between" align="end" gap="3" wrap="wrap" className="print:hidden!">
        <Flex gap="3" align="end" wrap="wrap">
          <label>
            <Text as="div" size="1" color="gray" mb="1">Period</Text>
            <Select.Root value={period} onValueChange={(v) => setPeriod(v as Period)}>
              <Select.Trigger className="w-52" />
              <Select.Content>
                {Object.entries(PERIODS).map(([value, label]) => <Select.Item key={value} value={value}>{label}</Select.Item>)}
              </Select.Content>
            </Select.Root>
          </label>
          {period === "own" && (
            <>
              <label>
                <Text as="div" size="1" color="gray" mb="1">From</Text>
                <TextField.Root type="date" value={ownFrom} max={ownTo} onChange={(e) => setOwnFrom(e.target.value)} />
              </label>
              <label>
                <Text as="div" size="1" color="gray" mb="1">To, that day included</Text>
                <TextField.Root type="date" value={ownTo} min={ownFrom} onChange={(e) => setOwnTo(e.target.value)} />
              </label>
            </>
          )}
        </Flex>
        <Flex gap="2" wrap="wrap">
          <Button variant="soft" disabled={!lines.length} onClick={() => range && download(range, lines)}>Download CSV</Button>
          <Button variant="soft" disabled={!data} onClick={() => window.print()}>Print or save as PDF</Button>
        </Flex>
      </Flex>

      {!range && <Text size="2" color="amber">Choose a first day and a last day that isn't before it.</Text>}
      {range && <Text size="2" color="gray" className="print:hidden!">{describeRange(range)}</Text>}
      {range && !current && <Text size="2" color="gray" role="status">Loading…</Text>}
      {range && current?.error && (
        <Callout.Root color="red" role="alert">
          <Callout.Text>{current.error}</Callout.Text>
          <Button size="1" variant="soft" color="red" className="!justify-self-start" onClick={() => setAttempt((n) => n + 1)}>Try again</Button>
        </Callout.Root>
      )}

      {data && (
        <>
          <Text as="p" size="2" color="gray" className="max-w-3xl text-pretty">
            Stripe and PayPal each send money to your business bank account as combined transfers, so a line on your bank
            statement matches a transfer, and this page shows the services and people behind it.
          </Text>

          {!!data.totals?.length && (
            <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3 print:grid-cols-3">
              {data.totals.map((t) => (
                <Section key={t.account} title={t.account ?? ""}>
                  <div className="grid gap-1.5 text-sm tabular-nums">
                    <Money label="Money in" value={t.payments} />
                    <Money label="Fees" value={0 - (t.fees ?? 0)} muted />
                    <Money label="Refunds" value={0 - (t.refunds ?? 0)} muted />
                    <Money label="Paid out to coaches and advertisers" value={0 - (t.paidOut ?? 0)} muted />
                    <div className="mt-1 border-t border-white/10 pt-2"><Money label="Net" value={t.net} strong /></div>
                  </div>
                  {lines.some((l) => l.account === t.account && l.fee == null) && (
                    <Text as="p" size="1" color="amber" mt="2">Some fees aren't known yet, so the net can still go down.</Text>
                  )}
                </Section>
              ))}
            </div>
          )}

          {lines.length === 0
            ? <div className="panel p-4"><Text size="2" color="gray">No payments, refunds or payouts in this period.</Text></div>
            : (
              <>
                <div className="hidden lg:block print:block"><Lines lines={lines} /></div>
                <div className="flex flex-col gap-3 lg:hidden print:hidden!">
                  {lines.map((l, i) => <LineCard key={i} line={l} />)}
                </div>
              </>
            )}

          {!!data.notes?.length && (
            <div>
              <Text as="div" size="2" weight="bold" mb="1">Not in these figures</Text>
              <ul className="list-disc pl-5 text-sm leading-6 text-white/65">
                {data.notes.map((n) => <li key={n}>{n}</li>)}
              </ul>
            </div>
          )}
        </>
      )}
    </Flex>
  );
}

function Lines({ lines }: { lines: StatementLineDto[] }) {
  return (
    <Table.Root variant="surface" size="1">
      <Table.Header>
        <Table.Row>
          <Table.ColumnHeaderCell>Date</Table.ColumnHeaderCell>
          <Table.ColumnHeaderCell>Service</Table.ColumnHeaderCell>
          <Table.ColumnHeaderCell>Who</Table.ColumnHeaderCell>
          <Table.ColumnHeaderCell>How</Table.ColumnHeaderCell>
          <Table.ColumnHeaderCell align="right">Amount</Table.ColumnHeaderCell>
          <Table.ColumnHeaderCell align="right">Fee</Table.ColumnHeaderCell>
          <Table.ColumnHeaderCell align="right">Net</Table.ColumnHeaderCell>
        </Table.Row>
      </Table.Header>
      <Table.Body className="tabular-nums">
        {lines.map((l, i) => (
          <Table.Row key={i}>
            <Table.Cell className="whitespace-nowrap">{formatDate(l.at)}</Table.Cell>
            <Table.Cell><Sold line={l} /></Table.Cell>
            <Table.Cell className="wrap-anywhere"><Kind line={l} /><div className="mt-1">{l.person}</div></Table.Cell>
            <Table.Cell className="max-w-56"><How line={l} /></Table.Cell>
            <Table.Cell align="right" className="whitespace-nowrap">{formatPrice(l.amount)}</Table.Cell>
            <Table.Cell align="right" className="whitespace-nowrap">{orUnknown(l.fee)}</Table.Cell>
            <Table.Cell align="right" className="whitespace-nowrap font-semibold">{orUnknown(l.net)}</Table.Cell>
          </Table.Row>
        ))}
      </Table.Body>
    </Table.Root>
  );
}

// the same line on a phone
function LineCard({ line: l }: { line: StatementLineDto }) {
  return (
    <div className="panel p-4 text-sm">
      <Flex justify="between" align="center" gap="3" mb="2">
        <Text size="1" color="gray">{formatDate(l.at)}</Text>
        <Kind line={l} />
      </Flex>
      <Sold line={l} />
      <div className="mt-3 wrap-anywhere">{l.person}</div>
      <How line={l} />
      <div className="mt-3 grid gap-1 border-t border-white/10 pt-3 tabular-nums">
        <Row label="Amount" value={formatPrice(l.amount)} />
        <Row label="Fee" value={orUnknown(l.fee)} />
        <Row label="Net" value={orUnknown(l.net)} />
      </div>
    </div>
  );
}

const Row = ({ label, value }: { label: string; value: string }) => (
  <div className="flex justify-between gap-4"><span className="text-white/60">{label}</span><span>{value}</span></div>
);

const Kind = ({ line: l }: { line: StatementLineDto }) =>
  l.kind ? <Badge color={kindColor[l.kind]}>{kindLabel[l.kind]}</Badge> : null;

const Sold = ({ line: l }: { line: StatementLineDto }) => (
  <div className="min-w-0 wrap-anywhere">
    <div className="font-semibold">{l.service}</div>
    {l.details && <div className="text-white/70">{l.details}</div>}
    {l.reference && <div className="text-xs text-white/60">Ticket <span className="font-mono">{l.reference}</span></div>}
  </div>
);

const How = ({ line: l }: { line: StatementLineDto }) => (
  <div className="min-w-0 wrap-anywhere">
    <div>{l.method}{l.account && l.account !== l.method && <span className="text-white/60"> · {l.account}</span>}</div>
    {l.providerId && <div className="font-mono text-xs text-white/60">{l.providerId}</div>}
  </div>
);

// whole days in the browser's time zone; `to` is the start of the day after the last one
interface Range { from: Date; to: Date }

const addDays = (d: Date, days: number) => new Date(d.getFullYear(), d.getMonth(), d.getDate() + days);
const daysFromToday = (days: number) => addDays(new Date(), days);

function rangeOf(period: Period, ownFrom: string, ownTo: string): Range | null {
  const now = new Date();
  const month = (offset: number) => new Date(now.getFullYear(), now.getMonth() + offset, 1);
  switch (period) {
    case "last14": return { from: daysFromToday(-13), to: daysFromToday(1) };
    case "previous14": return { from: daysFromToday(-27), to: daysFromToday(-13) };
    case "thisMonth": return { from: month(0), to: month(1) };
    case "lastMonth": return { from: month(-1), to: month(0) };
    case "own": {
      const from = parseDay(ownFrom);
      const last = parseDay(ownTo);
      return from && last && from <= last ? { from, to: addDays(last, 1) } : null;
    }
  }
}

// "2026-12-28" as that day here; new Date() would read it as UTC. A year still being typed ("0002") isn't a date yet
function parseDay(value: string) {
  const [y, m, d] = value.split("-").map(Number);
  return y >= 2000 && m && d ? new Date(y, m - 1, d) : null;
}

const two = (n: number) => String(n).padStart(2, "0");
const dateInput = (d: Date) => `${d.getFullYear()}-${two(d.getMonth() + 1)}-${two(d.getDate())}`;
const describeRange = (r: Range) => `${formatDay(r.from.toISOString())} to ${formatDay(addDays(r.to, -1).toISOString())}`;

function toCsv(lines: StatementLineDto[]) {
  // a spreadsheet runs a cell that starts with one of these as a formula, and customers choose their own names
  const text = (v: string | null | undefined) => `"${(v ?? "").replace(/^(?=[=+\-@\t\r])/, "'").replaceAll('"', '""')}"`;
  const money = (n: number | null | undefined) => (n == null ? text(UNKNOWN) : n.toFixed(2));
  const when = (at: string | undefined) => {
    const d = new Date(at ?? "");
    return text(`${dateInput(d)} ${two(d.getHours())}:${two(d.getMinutes())}`);
  };
  const head = ["Date", "Type", "Service", "Details", "Ticket", "Who", "How", "Account", "Amount (USD)", "Fee (USD)", "Net (USD)", "Payment number"];
  return [head.map(text).join(","), ...lines.map((l) => [
    when(l.at), text(l.kind && kindLabel[l.kind]), text(l.service), text(l.details), text(l.reference), text(l.person),
    text(l.method), text(l.account), money(l.amount), money(l.fee), money(l.net), text(l.providerId),
  ].join(","))].join("\r\n");
}

function download(range: Range, lines: StatementLineDto[]) {
  // the mark at the start tells Excel it's UTF-8
  const url = URL.createObjectURL(new Blob(["\uFEFF" + toCsv(lines)], { type: "text/csv;charset=utf-8" }));
  const a = document.createElement("a");
  a.href = url;
  a.download = `conquestcoaching-statement-${dateInput(range.from)}-to-${dateInput(addDays(range.to, -1))}.csv`;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

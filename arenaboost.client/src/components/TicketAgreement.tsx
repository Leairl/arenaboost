import { useEffect, useState, type FormEvent } from "react";
import { Badge, Button, Callout, Checkbox, Flex, Text, TextField } from "@radix-ui/themes";
import type { AgreementDto } from "../clients/ArenaBoost";
import { errorMessage, orderClient } from "../api";
import { formatDate } from "../tickets";
import { Section } from "./TicketParts";

// the coaching agreement on the customer's ticket page: signed before the first session by typing the name on the
// card or bank account that paid. Until it's signed, no coach can be approved for the ticket.
export default function TicketAgreement({ trackingCode, paid }: { trackingCode: string; paid: boolean }) {
  const [agreement, setAgreement] = useState<AgreementDto | null>(null);
  const [name, setName] = useState("");
  const [agree, setAgree] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [showText, setShowText] = useState(false);

  useEffect(() => {
    if (!paid) return;
    orderClient.agreement(trackingCode).then(setAgreement).catch(() => setAgreement(null));
  }, [trackingCode, paid]);

  if (!agreement) return null;

  async function sign(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setBusy(true);
    try {
      setAgreement(await orderClient.signAgreement({ trackingCode, fullName: name, agree }));
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  const text = <pre className="whitespace-pre-wrap font-sans text-[13px] leading-relaxed text-white/80">{agreement.text}</pre>;

  if (agreement.signedAt) {
    return (
      <Section title="Coaching agreement" action={<Badge color="green">Signed</Badge>}>
        <Text as="p" size="2">
          Signed by <strong>{agreement.signedName}</strong> on {formatDate(agreement.signedAt)}.
        </Text>
        <Button size="1" variant="ghost" mt="2" onClick={() => setShowText((v) => !v)}>
          {showText ? "Hide the agreement" : "Read the agreement"}
        </Button>
        {showText && <div className="mt-3 rounded-lg bg-black/30 p-3 max-h-80 overflow-auto">{text}</div>}
      </Section>
    );
  }

  if (!agreement.canSign) return null;

  return (
    <Section title="Sign your coaching agreement" action={<Badge color="amber">Needed before your first session</Badge>}
      className="!border-amber-400/40">
      <Text as="p" size="2" color="gray" mb="3">
        One short step before a coach is assigned: read the agreement and sign it with the name on the card or bank
        account you paid with.
      </Text>
      <div className="rounded-lg bg-black/30 p-3 max-h-64 overflow-auto mb-3">{text}</div>
      <form onSubmit={sign}>
        <Flex direction="column" gap="3">
          <label>
            <Text as="div" size="2" weight="medium" mb="1">Full name of the cardholder</Text>
            <TextField.Root value={name} onChange={(e) => setName(e.target.value)} required minLength={2} maxLength={200}
              autoComplete="cc-name" placeholder={agreement.billingNameHint ?? "First and last name"} />
            {agreement.billingNameHint && (
              <Text as="div" size="1" color="gray" mt="1">
                It has to match the name on the payment ({agreement.billingNameHint}). If someone else paid, ask them to sign.
              </Text>
            )}
          </label>
          <Text as="label" size="2">
            <Flex gap="2" align="start">
              <Checkbox checked={agree} onCheckedChange={(v) => setAgree(v === true)} className="mt-0.5" />
              I have read the coaching agreement and agree to it. Typing my name is my electronic signature.
            </Flex>
          </Text>
          {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
          <Button type="submit" className="self-start" disabled={busy || !agree || name.trim().length < 2}>
            {busy ? "Signing…" : "Sign the agreement"}
          </Button>
        </Flex>
      </form>
    </Section>
  );
}

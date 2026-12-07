import { useState, type FormEvent } from "react";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router";
import { Button, Callout, Flex, RadioCards, Text, TextField } from "@radix-ui/themes";
import { accountClient, errorMessage } from "../api";
import { useAuth } from "../auth/context";
import AuthShell from "../components/AuthShell";
import { safeNext } from "../auth/next";

type Purpose = "Buyer" | "Booster" | "Advertiser";

const purposes: { value: Purpose; title: string; detail: string }[] = [
  { value: "Buyer", title: "Buy boosts", detail: "Open tickets and pay for boosts" },
  { value: "Booster", title: "Boost", detail: "Take paid tickets; an admin approves you" },
  { value: "Advertiser", title: "Advertise", detail: "Bring customers and earn a cut; an admin approves you" },
];

export default function SignUp() {
  const { user, setUser } = useAuth();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const next = safeNext(params.get("next"));
  const [displayName, setDisplayName] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const [purpose, setPurpose] = useState<Purpose>("Buyer");
  const [discordId, setDiscordId] = useState("");
  // an advertiser's link: /signup?ref=CODE
  const referralCode = params.get("ref") ?? undefined;
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  if (user?.signedIn && !submitting) return <Navigate to={next} replace />;

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (password !== confirm) {
      setError("The passwords don't match.");
      return;
    }
    setError(null);
    setSubmitting(true);
    try {
      setUser(await accountClient.register({
        email,
        password,
        displayName,
        discordId: discordId || undefined,
        requestedRole: purpose === "Buyer" ? undefined : purpose,
        referralCode,
      }));
      navigate(purpose === "Buyer" ? next : "/profile", { replace: true });
    } catch (err) {
      setError(errorMessage(err));
      setSubmitting(false);
    }
  }

  return (
    <AuthShell title="Create your account" subtitle="It takes a minute. Boosters and advertisers are approved by an admin.">
      <form onSubmit={submit}>
        <Flex direction="column" gap="4">
          {referralCode && <Text size="2" color="gray">You were invited by one of our advertisers.</Text>}

          <div className="flex flex-col gap-1">
            <Text size="2" weight="medium">I'm here to</Text>
            <RadioCards.Root value={purpose} onValueChange={(v) => setPurpose(v as Purpose)} columns="1" size="1">
              {purposes.map((p) => (
                <RadioCards.Item key={p.value} value={p.value}>
                  <Flex direction="column" width="100%">
                    <Text weight="bold">{p.title}</Text>
                    <Text size="1" color="gray">{p.detail}</Text>
                  </Flex>
                </RadioCards.Item>
              ))}
            </RadioCards.Root>
          </div>

          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Display name</Text>
            <TextField.Root maxLength={80} autoComplete="nickname" value={displayName}
              onChange={(e) => setDisplayName(e.target.value)} required />
          </label>

          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Email</Text>
            <TextField.Root type="email" autoComplete="email" value={email}
              onChange={(e) => setEmail(e.target.value)} required />
          </label>

          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Discord ID{purpose === "Booster" ? "" : " (optional)"}</Text>
            <TextField.Root maxLength={64} placeholder="name or name#1234" value={discordId}
              onChange={(e) => setDiscordId(e.target.value)} required={purpose === "Booster"} />
          </label>

          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Password</Text>
            <TextField.Root type="password" autoComplete="new-password" minLength={8} value={password}
              onChange={(e) => setPassword(e.target.value)} required />
            <Text size="1" color="gray">At least 8 characters.</Text>
          </label>

          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Confirm password</Text>
            <TextField.Root type="password" autoComplete="new-password" minLength={8} value={confirm}
              onChange={(e) => setConfirm(e.target.value)} required />
          </label>

          {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}

          <Button type="submit" size="3" disabled={submitting}>{submitting ? "Creating account…" : "Create account"}</Button>
          <Text size="2" color="gray">
            Already have an account? <Link className="underline" to={`/signin?${params.toString()}`}>Sign in</Link>
          </Text>
        </Flex>
      </form>
    </AuthShell>
  );
}

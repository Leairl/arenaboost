import { useState, type FormEvent } from "react";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router";
import { Button, Callout, Flex, Text, TextField } from "@radix-ui/themes";
import { accountClient, errorMessage } from "../api";
import { useAuth } from "../auth/context";
import AuthShell from "../components/AuthShell";
import { safeNext } from "../auth/next";

export default function SignUp() {
  const { user, setUser } = useAuth();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const next = safeNext(params.get("next"));
  const [displayName, setDisplayName] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const [discordId, setDiscordId] = useState("");
  // an advertiser's link (/signup?ref=CODE) fills this in; buyers can also type a code they were given
  const [referralCode, setReferralCode] = useState(params.get("ref") ?? "");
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
        referralCode: referralCode.trim() || undefined,
      }));
      navigate(next, { replace: true });
    } catch (err) {
      setError(errorMessage(err));
      setSubmitting(false);
    }
  }

  return (
    <AuthShell title="Create your account" subtitle="It takes a minute.">
      <form onSubmit={submit}>
        <Flex direction="column" gap="4">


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
            <Text size="2" weight="medium">Discord ID (optional)</Text>
            <TextField.Root maxLength={64} placeholder="name or name#1234" value={discordId}
              onChange={(e) => setDiscordId(e.target.value)} />
          </label>

          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Referral code (optional)</Text>
            <TextField.Root maxLength={16} placeholder="From the advertiser who sent you" value={referralCode}
              onChange={(e) => setReferralCode(e.target.value)} />
            {params.get("ref") && <Text size="1" color="gray">Filled in from your invite link.</Text>}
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

          <Text size="1" color="gray">
            By creating an account you agree to our <Link className="underline" to="/terms">terms of use</Link> and{" "}
            <Link className="underline" to="/privacy">privacy policy</Link>.
          </Text>
          <Button type="submit" size="3" disabled={submitting}>{submitting ? "Creating account…" : "Create account"}</Button>
          <Text size="2" color="gray">
            Already have an account? <Link className="underline" to={`/signin?${params.toString()}`}>Sign in</Link>
          </Text>
        </Flex>
      </form>
    </AuthShell>
  );
}

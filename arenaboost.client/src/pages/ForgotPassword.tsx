import { useState, type FormEvent } from "react";
import { Link } from "react-router";
import { Button, Callout, Flex, Text, TextField } from "@radix-ui/themes";
import { accountClient, errorMessage } from "../api";
import AuthShell from "../components/AuthShell";

export default function ForgotPassword() {
  const [email, setEmail] = useState("");
  const [sending, setSending] = useState(false);
  const [sent, setSent] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSending(true);
    try {
      await accountClient.forgotPassword({ email });
      setSent(true);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSending(false);
    }
  }

  return (
    <AuthShell title="Forgot your password?" subtitle="We'll email you a link to choose a new one.">
      {sent ? (
        <Flex direction="column" gap="4">
          <Callout.Root color="green">
            <Callout.Text>
              If there's an account for {email}, a reset link is on its way. Check your inbox and spam folder; the link
              works for a day.
            </Callout.Text>
          </Callout.Root>
          <Text size="2" color="gray"><Link className="underline" to="/signin">Back to sign in</Link></Text>
        </Flex>
      ) : (
        <form onSubmit={submit}>
          <Flex direction="column" gap="4">
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Email</Text>
              <TextField.Root type="email" autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} required />
            </label>
            {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
            <Button type="submit" size="3" disabled={sending}>{sending ? "Sending…" : "Send reset link"}</Button>
            <Text size="2" color="gray">Remembered it? <Link className="underline" to="/signin">Sign in</Link></Text>
          </Flex>
        </form>
      )}
    </AuthShell>
  );
}

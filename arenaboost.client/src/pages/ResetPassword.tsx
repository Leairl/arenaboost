import { useState, type FormEvent } from "react";
import { Link, useSearchParams } from "react-router";
import { Button, Callout, Flex, Text, TextField } from "@radix-ui/themes";
import { accountClient, errorMessage } from "../api";
import AuthShell from "../components/AuthShell";

// the link in the reset email: /reset-password?email=...&token=...
export default function ResetPassword() {
  const [params] = useSearchParams();
  const email = params.get("email") ?? "";
  const token = params.get("token") ?? "";
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const [saving, setSaving] = useState(false);
  const [done, setDone] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (password !== confirm) {
      setError("The passwords don't match.");
      return;
    }
    setError(null);
    setSaving(true);
    try {
      await accountClient.resetPassword({ email, token, newPassword: password });
      setDone(true);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  return (
    <AuthShell title="Choose a new password" subtitle={email ? `For ${email}.` : "From the link in your email."}>
      {done ? (
        <Flex direction="column" gap="4">
          <Callout.Root color="green"><Callout.Text>Your password is changed. Sign in with the new one.</Callout.Text></Callout.Root>
          <Button asChild className="self-start"><Link to="/signin">Sign in</Link></Button>
        </Flex>
      ) : !email || !token ? (
        <Callout.Root color="red">
          <Callout.Text>This link is missing a part. Open it straight from the email, or <Link className="underline" to="/forgot-password">ask for a new one</Link>.</Callout.Text>
        </Callout.Root>
      ) : (
        <form onSubmit={submit}>
          <Flex direction="column" gap="4">
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">New password</Text>
              <TextField.Root type="password" autoComplete="new-password" minLength={8} value={password}
                onChange={(e) => setPassword(e.target.value)} required />
              <Text size="1" color="gray">At least 8 characters.</Text>
            </label>
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Confirm new password</Text>
              <TextField.Root type="password" autoComplete="new-password" minLength={8} value={confirm}
                onChange={(e) => setConfirm(e.target.value)} required />
            </label>
            {error && (
              <Callout.Root color="red">
                <Callout.Text>{error} {error.includes("link") && <Link className="underline" to="/forgot-password">Ask for a new link</Link>}</Callout.Text>
              </Callout.Root>
            )}
            <Button type="submit" size="3" disabled={saving}>{saving ? "Saving…" : "Change password"}</Button>
          </Flex>
        </form>
      )}
    </AuthShell>
  );
}

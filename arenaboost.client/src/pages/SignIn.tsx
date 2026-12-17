import { useState, type FormEvent } from "react";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router";
import { Button, Callout, Checkbox, Flex, Text, TextField } from "@radix-ui/themes";
import { accountClient, errorMessage } from "../api";
import { useAuth } from "../auth/context";
import AuthShell from "../components/AuthShell";
import { safeNext } from "../auth/next";

export default function SignIn() {
  const { user, setUser } = useAuth();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const next = safeNext(params.get("next"));
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [rememberMe, setRememberMe] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  if (user?.signedIn && !submitting) return <Navigate to={next} replace />;

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSubmitting(true);
    try {
      setUser(await accountClient.login({ email, password, rememberMe }));
      navigate(next, { replace: true });
    } catch (err) {
      setError(errorMessage(err));
      setSubmitting(false);
    }
  }

  return (
    <AuthShell title="Welcome back" subtitle="Sign in to see your tickets.">
      <form onSubmit={submit}>
        <Flex direction="column" gap="4">

          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Email</Text>
            <TextField.Root type="email" autoComplete="email" value={email}
              onChange={(e) => setEmail(e.target.value)} required />
          </label>

          <label className="flex flex-col gap-1">
            <Flex justify="between" align="baseline">
              <Text size="2" weight="medium">Password</Text>
              <Link to="/forgot-password" className="text-xs text-white/60 hover:text-white underline">Forgot password?</Link>
            </Flex>
            <TextField.Root type="password" autoComplete="current-password" value={password}
              onChange={(e) => setPassword(e.target.value)} required />
          </label>

          <Text as="label" size="2">
            <Flex gap="2" align="center">
              <Checkbox checked={rememberMe} onCheckedChange={(v) => setRememberMe(v === true)} />
              Keep me signed in
            </Flex>
          </Text>

          {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}

          <Button type="submit" size="3" disabled={submitting}>{submitting ? "Signing in…" : "Sign in"}</Button>
          <Text size="2" color="gray">
            New here? <Link className="underline" to={`/signup?${params.toString()}`}>Create an account</Link>
          </Text>
        </Flex>
      </form>
    </AuthShell>
  );
}

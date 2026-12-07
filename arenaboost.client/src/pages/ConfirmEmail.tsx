import { useEffect, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { Button, Callout, Flex, Text } from "@radix-ui/themes";
import { accountClient, errorMessage } from "../api";
import { useAuth } from "../auth/context";
import AuthShell from "../components/AuthShell";

// the link in the sign-up email: /confirm-email?user=ID&token=...
export default function ConfirmEmail() {
  const [params] = useSearchParams();
  const { user, setUser } = useAuth();
  const id = Number(params.get("user"));
  const token = params.get("token") ?? "";
  const complete = !!id && !!token;
  const [state, setState] = useState<"working" | "done" | "failed">(complete ? "working" : "failed");
  const [error, setError] = useState<string | null>(complete ? null : "This link is missing a part. Open it straight from the email.");
  const sent = useRef(false);

  useEffect(() => {
    // strict mode runs effects twice; confirm once
    if (!complete || sent.current) return;
    sent.current = true;
    accountClient.confirmEmail({ userId: id, token })
      .then(async () => {
        setState("done");
        // refresh the signed-in user so the profile stops asking for confirmation
        if (user?.signedIn) setUser(await accountClient.me());
      })
      .catch((e) => { setState("failed"); setError(errorMessage(e)); });
  }, [complete, id, token, user?.signedIn, setUser]);

  return (
    <AuthShell title="Confirm your email" subtitle="One click and you're set.">
      <Flex direction="column" gap="4">
        {state === "working" && <Text color="gray">Confirming…</Text>}
        {state === "done" && (
          <>
            <Callout.Root color="green"><Callout.Text>Thanks, your email is confirmed.</Callout.Text></Callout.Root>
            <Button asChild className="self-start"><Link to={user?.signedIn ? "/" : "/signin"}>{user?.signedIn ? "Back to the site" : "Sign in"}</Link></Button>
          </>
        )}
        {state === "failed" && (
          <>
            <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>
            <Button asChild variant="soft" className="self-start"><Link to="/profile">Send a new link from your profile</Link></Button>
          </>
        )}
      </Flex>
    </AuthShell>
  );
}

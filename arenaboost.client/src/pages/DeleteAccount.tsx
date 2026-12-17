import { useState } from "react";
import { Link, useSearchParams } from "react-router";
import { Button, Callout, Flex, Text } from "@radix-ui/themes";
import { accountClient, errorMessage } from "../api";
import { useAuth } from "../auth/context";
import AuthShell from "../components/AuthShell";

// the link in the account-deletion email: /delete-account?user=...&token=...
// Nothing happens on opening it (mail scanners open links); the person has to press the button.
export default function DeleteAccount() {
  const [params] = useSearchParams();
  const userId = Number(params.get("user"));
  const token = params.get("token") ?? "";
  const { setUser } = useAuth();
  const [deleting, setDeleting] = useState(false);
  const [done, setDone] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function confirm() {
    setError(null);
    setDeleting(true);
    try {
      await accountClient.deleteAccount({ userId, token });
      setDone(true);
      // the server signed this browser out if it was the deleted account; pick that up
      setUser(await accountClient.me());
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setDeleting(false);
    }
  }

  return (
    <AuthShell title="Delete your account" subtitle="This can't be undone.">
      {done ? (
        <Flex direction="column" gap="4">
          <Callout.Root color="green">
            <Callout.Text>Your account is deleted, and you've been signed out. Thanks for coaching with us.</Callout.Text>
          </Callout.Root>
          <Button asChild variant="soft" className="self-start"><Link to="/">Back to the home page</Link></Button>
        </Flex>
      ) : !userId || !token ? (
        <Callout.Root color="red">
          <Callout.Text>This link is missing a part. Open it straight from the email, or ask for a new one from your <Link className="underline" to="/profile">profile</Link>.</Callout.Text>
        </Callout.Root>
      ) : (
        <Flex direction="column" gap="4">
          <Text as="p" size="2" color="gray">
            Deleting your account removes your email, name and Discord ID, and signs you out on every device. Your
            messages and reviews stay, shown without your name. Records of your past tickets and payments are kept, as
            we need them for accounting.
          </Text>
          {error && (
            <Callout.Root color="red">
              <Callout.Text>{error}</Callout.Text>
            </Callout.Root>
          )}
          <Button size="3" color="red" disabled={deleting} onClick={confirm}>
            {deleting ? "Deleting…" : "Delete my account permanently"}
          </Button>
          <Button asChild variant="ghost" color="gray" className="self-center"><Link to="/">Keep my account</Link></Button>
        </Flex>
      )}
    </AuthShell>
  );
}

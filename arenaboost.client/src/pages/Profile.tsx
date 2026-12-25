import { useEffect, useState, type FormEvent } from "react";
import { Link } from "react-router";
import type { ApplicationDto } from "../clients/ArenaBoost";
import { AlertDialog, Badge, Button, Callout, Card, Flex, Text, TextField } from "@radix-ui/themes";
import { accountClient, applicationClient, errorMessage } from "../api";
import { useAuth } from "../auth/context";
import PageHeader from "../components/PageHeader";
import { P } from "../permissions";

export default function Profile() {
  const { user, setUser, can } = useAuth();
  const [displayName, setDisplayName] = useState(user?.displayName ?? "");
  const [discordId, setDiscordId] = useState(user?.discordId ?? "");
  const [saving, setSaving] = useState(false);
  const [saved, setSaved] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaved(false);
    setSaving(true);
    try {
      setUser(await accountClient.updateProfile({ displayName, discordId: discordId || undefined }));
      setSaved(true);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  return (
    <>
      <PageHeader eyebrow="Account" title="Profile" />
      <Card size="3" className="max-w-md">
        <form onSubmit={submit}>
          <Flex direction="column" gap="4">
            <Flex gap="2" align="center">
              <Text size="2" color="gray">{user?.email}</Text>
              <Badge color="gray">{user?.role}</Badge>
            </Flex>
            {user?.signedIn && !user.emailConfirmed && <ConfirmEmailNotice />}
            {user?.signedIn && user.role !== "Admin" && <ApplicationNotice />}
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Display name</Text>
              <TextField.Root maxLength={80} value={displayName} onChange={(e) => setDisplayName(e.target.value)} required />
            </label>
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Discord ID</Text>
              <TextField.Root maxLength={64} placeholder="name or name#1234" value={discordId}
                onChange={(e) => setDiscordId(e.target.value)} />
              <Text size="1" color="gray">Coaches need it so admins can add them to customers' Discord groups.</Text>
            </label>
            {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
            {saved && <Callout.Root color="green"><Callout.Text>Saved.</Callout.Text></Callout.Root>}
            <Button type="submit" disabled={saving} className="self-start">{saving ? "Saving…" : "Save"}</Button>
          </Flex>
        </form>
      </Card>
      {can(P.ticketsCreate) && user?.role === "Buyer" && <Referral />}
      {user?.signedIn && <DeleteAccount email={user.email ?? ""} />}
    </>
  );
}

// where a coach or advertiser application is, while it's open
function ApplicationNotice() {
  const [application, setApplication] = useState<ApplicationDto | null>(null);
  useEffect(() => {
    applicationClient.mine().then((a) => setApplication(a ?? null)).catch(() => setApplication(null));
  }, []);
  if (!application || (application.status !== "Submitted" && application.status !== "Accepted")) return null;
  const word = application.role === "Coach" ? "coach" : "advertiser";
  return (
    <Callout.Root color={application.status === "Accepted" ? "green" : "amber"}>
      <Callout.Text>
        {application.status === "Submitted"
          ? `Your ${word} application is being reviewed. We'll email you, usually within 1 to 3 business days. `
          : `Your ${word} application is accepted. Finish onboarding to switch your role on. `}
        <Link className="underline" to={`/apply/${word}`}>See where it's at</Link>
      </Callout.Text>
    </Callout.Root>
  );
}

// shows who referred the buyer, or lets them enter an advertiser's code if they signed up without the link
function Referral() {
  const { user, setUser } = useAuth();
  const [code, setCode] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaving(true);
    try {
      setUser(await accountClient.addReferral({ code }));
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  return (
    <Card size="3" className="max-w-md" mt="5">
      <Text as="div" size="3" weight="bold" mb="2">Referral</Text>
      {user?.referredBy ? (
        <Text size="2" color="gray">You were referred by <strong>{user.referredBy}</strong>.</Text>
      ) : (
        <form onSubmit={submit}>
          <Flex direction="column" gap="3">
            <Text size="2" color="gray">
              Did an advertiser send you here? Enter their code. Your unpaid tickets and every ticket after this are
              credited to them. You can only add one, and it can't be changed.
            </Text>
            <Flex gap="2">
              <TextField.Root className="flex-1" maxLength={16} placeholder="Referral code" value={code}
                onChange={(e) => setCode(e.target.value)} required />
              <Button type="submit" disabled={saving}>{saving ? "Adding…" : "Add"}</Button>
            </Flex>
            {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
          </Flex>
        </form>
      )}
    </Card>
  );
}

// shown until the email is confirmed; the link in the sign-up email confirms it
function ConfirmEmailNotice() {
  const [state, setState] = useState<"idle" | "sending" | "sent">("idle");
  const [error, setError] = useState<string | null>(null);

  async function resend() {
    setError(null);
    setState("sending");
    try {
      await accountClient.resendConfirmation();
      setState("sent");
    } catch (e) {
      setError(errorMessage(e));
      setState("idle");
    }
  }

  return (
    <Callout.Root color="amber">
      <Callout.Text>
        Please confirm your email with the link we sent you, so we can reach you about your tickets.{" "}
        {state === "sent" ? <strong>New link sent.</strong> : (
          <Button size="1" variant="soft" color="amber" disabled={state === "sending"} onClick={resend}>Send a new link</Button>
        )}
        {error && <Text as="div" size="1" mt="1">{error}</Text>}
      </Callout.Text>
    </Callout.Root>
  );
}

// asks for the account to be deleted; it only happens once the person clicks the link we email them
function DeleteAccount({ email }: { email: string }) {
  const [state, setState] = useState<"idle" | "sending" | "sent">("idle");
  const [error, setError] = useState<string | null>(null);

  async function request() {
    setError(null);
    setState("sending");
    try {
      await accountClient.requestAccountDeletion();
      setState("sent");
    } catch (e) {
      setError(errorMessage(e));
      setState("idle");
    }
  }

  return (
    <Card size="3" className="max-w-md" mt="5">
      <Text as="div" size="3" weight="bold" mb="2">Delete account</Text>
      <Flex direction="column" gap="3">
        <Text size="2" color="gray">
          Permanently delete your account. Your email, name and Discord ID are removed and you're signed out everywhere.
          Records of past tickets and payments are kept without your details, as we need them for accounting.
        </Text>
        {state === "sent" ? (
          <Callout.Root color="green">
            <Callout.Text>
              We've emailed a confirmation link to <strong>{email}</strong>. Your account is deleted once you open it.
              The link works for a day.
            </Callout.Text>
          </Callout.Root>
        ) : (
          <AlertDialog.Root>
            <AlertDialog.Trigger>
              <Button color="red" variant="soft" className="self-start" disabled={state === "sending"}>
                {state === "sending" ? "Sending…" : "Delete my account"}
              </Button>
            </AlertDialog.Trigger>
            <AlertDialog.Content maxWidth="440px">
              <AlertDialog.Title>Delete your account?</AlertDialog.Title>
              <AlertDialog.Description size="2">
                We'll email a link to <strong>{email}</strong> to confirm it's you. Your account is deleted when you
                open that link, and it can't be undone.
              </AlertDialog.Description>
              <Flex gap="3" mt="4" justify="end">
                <AlertDialog.Cancel><Button variant="soft" color="gray">Keep my account</Button></AlertDialog.Cancel>
                <AlertDialog.Action><Button color="red" onClick={request}>Email me the link</Button></AlertDialog.Action>
              </Flex>
            </AlertDialog.Content>
          </AlertDialog.Root>
        )}
        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      </Flex>
    </Card>
  );
}

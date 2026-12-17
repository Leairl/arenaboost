import { useRef, useState, type ChangeEvent, type FormEvent } from "react";
import { AlertDialog, Badge, Button, Callout, Card, Flex, Text, TextField } from "@radix-ui/themes";
import { accountClient, errorMessage } from "../api";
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
              <Badge>{user?.role}</Badge>
            </Flex>
            {user?.signedIn && !user.emailConfirmed && <ConfirmEmailNotice />}
            {user?.requestedRole && (
              <Callout.Root color="amber">
                <Callout.Text>You asked to be a {user.requestedRole}. An admin will review it.</Callout.Text>
              </Callout.Root>
            )}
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
      {user?.signedIn && <ProfilePicture />}
      {can(P.ticketsCreate) && user?.role === "Buyer" && <Referral />}
      {user?.signedIn && <DeleteAccount email={user.email ?? ""} />}
    </>
  );
}

const MAX_PICTURE = 2 * 1024 * 1024;

// the profile picture: shown beside the user's postings on the LFG board
function ProfilePicture() {
  const { user, setUser } = useAuth();
  const input = useRef<HTMLInputElement>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function run(action: () => Promise<Awaited<ReturnType<typeof accountClient.me>>>) {
    setError(null);
    setBusy(true);
    try {
      setUser(await action());
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  function picked(e: ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    e.target.value = "";
    if (!file) return;
    if (file.size > MAX_PICTURE) return setError("Pictures can be up to 2 MB.");
    if (!["image/png", "image/jpeg", "image/webp"].includes(file.type)) return setError("Choose a PNG, JPEG or WebP picture.");
    run(() => accountClient.uploadPicture({ data: file, fileName: file.name }));
  }

  return (
    <Card size="3" className="max-w-md" mt="5">
      <Text as="div" size="3" weight="bold" mb="3">Profile picture</Text>
      <Flex gap="4" align="center">
        {user?.pictureUrl
          ? <img src={user.pictureUrl} alt="Your profile picture" className="w-20 h-20 rounded-xl object-cover border border-white/15" />
          : (
            <div className="w-20 h-20 rounded-xl border border-dashed border-white/20 grid place-items-center text-2xl font-semibold text-white/40" aria-hidden="true">
              {(user?.displayName ?? "?").slice(0, 1).toUpperCase()}
            </div>
          )}
        <Flex direction="column" gap="2" className="min-w-0">
          <Text size="2" color="gray">
            Shown beside your postings on the LFG board. PNG, JPEG or WebP up to 2 MB; square works best. Hidden photo
            details such as location are removed.
          </Text>
          <input ref={input} type="file" accept="image/png,image/jpeg,image/webp" hidden onChange={picked} />
          <Flex gap="2">
            <Button size="2" variant="soft" disabled={busy} onClick={() => input.current?.click()}>
              {busy ? "Saving…" : user?.pictureUrl ? "Change picture" : "Upload picture"}
            </Button>
            {user?.pictureUrl && (
              <Button size="2" variant="ghost" color="gray" disabled={busy} onClick={() => run(() => accountClient.removePicture())}>Remove</Button>
            )}
          </Flex>
        </Flex>
      </Flex>
      {error && <Callout.Root color="red" mt="3"><Callout.Text>{error}</Callout.Text></Callout.Root>}
    </Card>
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

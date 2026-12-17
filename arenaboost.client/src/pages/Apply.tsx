import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import { Link, Navigate, useParams } from "react-router";
import { Button, Callout, Card, Checkbox, Flex, Text, TextArea, TextField } from "@radix-ui/themes";
import type { ApplicationDto, ApplicationTermsDto } from "../clients/ArenaBoost";
import { applicationClient, errorMessage } from "../api";
import { useAuth } from "../auth/context";
import PageHeader from "../components/PageHeader";

type Role = "Coach" | "Advertiser";
const roleFor: Record<string, Role> = { coach: "Coach", advertiser: "Advertiser" };
const formatDate = (d?: string) => (d ? new Date(d).toLocaleDateString(undefined, { dateStyle: "medium" }) : "");

// the five stages from applying to working, shown beside every state of the page
function steps(role: Role) {
  return [
    { title: "Apply", text: role === "Coach" ? "Your Rank 1 titles, characters and experience, and the compliance rules." : "Any character experience you'd like to share, and the compliance rules." },
    { title: "Review", text: "We review your experience and answer by email, usually within 1 to 3 business days." },
    { title: "Discord onboarding", text: "Staff reach out on Discord with the study guide: internal systems, communication standards and order-handling rules." },
    { title: "Contract & ID", text: "Sign the Freelance Services contract here, and verify your identity with a government-issued ID and a selfie." },
    { title: "Ongoing", text: role === "Coach" ? "Skill tests from time to time. No cheating or hacking, and no private payments from customers." : "No cheating or hacking, and no private payments from customers." },
  ];
}

// which stage (0-based) the applicant is on; 5 means all done
function stageOf(a: ApplicationDto | null): number {
  if (!a || a.status === "Declined") return 0;
  if (a.status === "Submitted") return 1;
  if (a.status === "Onboarded") return 5;
  if (!a.discordOnboardedAt) return 2;
  return 3;
}

export default function Apply() {
  const { role: slug = "" } = useParams();
  const role = roleFor[slug];
  const { user } = useAuth();
  // undefined while loading, null if it failed
  const [terms, setTerms] = useState<ApplicationTermsDto | null | undefined>(undefined);
  const [mine, setMine] = useState<ApplicationDto | null | undefined>(undefined);

  useEffect(() => {
    applicationClient.terms().then(setTerms).catch(() => setTerms(null));
  }, []);
  useEffect(() => {
    if (!user?.signedIn) return;
    applicationClient.mine().then((a) => setMine(a ?? null)).catch(() => setMine(null));
  }, [user?.signedIn]);

  if (!role) return <Navigate to="/apply/coach" replace />;
  const word = role === "Coach" ? "coach" : "advertiser";
  const current = mine && mine.role === role ? mine : null;
  // an open application for the other role
  const other = mine && mine.role !== role && (mine.status === "Submitted" || mine.status === "Accepted") ? mine : null;

  let body: ReactNode;
  if (terms === null) body = (
    <Callout.Root color="red">
      <Callout.Text>Applications couldn't be loaded. Refresh the page in a moment; if it keeps happening, contact us.</Callout.Text>
    </Callout.Root>
  );
  else if (!user || (user.signedIn && mine === undefined) || !terms) body = <Text color="gray">Loading…</Text>;
  else if (!user.signedIn) body = <SignedOut role={role} terms={terms} />;
  else if (user.role === "Admin") body = <Notice>Admins already have every permission.</Notice>;
  else if (user.role === role) body = <Notice>You're already {role === "Coach" ? "a coach" : "an advertiser"}. <Link className="underline" to={`/${word}`}>Go to your {word} page</Link>.</Notice>;
  else if (other) body = <Notice>You have {other.role === "Coach" ? "a coach" : "an advertiser"} application in progress. <Link className="underline" to={`/apply/${(other.role ?? "").toLowerCase()}`}>See where it's at</Link>.</Notice>;
  else if (current?.status === "Submitted") body = <Received application={current} />;
  else if (current?.status === "Accepted") body = <Onboarding application={current} terms={terms} onChange={setMine} />;
  else body = (
    <>
      {current?.status === "Declined" && (
        <Callout.Root color="amber" mb="4">
          <Callout.Text>
            We didn't accept your last application ({formatDate(current.decidedAt)}).{current.decisionNote ? ` "${current.decisionNote}"` : ""} You're welcome to apply again.
          </Callout.Text>
        </Callout.Root>
      )}
      <ApplyForm role={role} terms={terms} discordId={user.discordId ?? ""} onDone={setMine} />
    </>
  );

  return (
    <>
      <PageHeader eyebrow="Work with us" title={`Become ${role === "Coach" ? "a coach" : "an advertiser"}`}
        subtitle={role === "Coach"
          ? `Coach arena players on paid tickets. You'll need at least ${terms?.minimumRank1Titles ?? 2} Rank 1 titles.`
          : "Bring customers to ConquestCoaching with your own link and earn a cut of every ticket."} />
      <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_20rem] items-start">
        <div className="min-w-0">{body}</div>
        <Process role={role} stage={stageOf(current ?? null)} />
      </div>
    </>
  );
}

function Notice({ children }: { children: ReactNode }) {
  return <Card size="3"><Text>{children}</Text></Card>;
}

function Process({ role, stage }: { role: Role; stage: number }) {
  return (
    <aside className="panel p-5">
      <Text as="div" size="2" weight="bold" mb="3">How it works</Text>
      <ol className="flex flex-col gap-4">
        {steps(role).map((s, i) => {
          const done = i < stage;
          const now = i === stage;
          return (
            <li key={s.title} className="flex gap-3">
              <span aria-hidden="true" className={`grid h-6 w-6 shrink-0 place-items-center rounded-full text-xs font-bold ${
                done ? "bg-[#ffd36b] text-[#1a1306]" : now ? "border border-[#ffd36b] text-[#ffd36b]" : "border border-white/15 text-white/50"}`}>
                {done ? "✓" : i + 1}
              </span>
              <div>
                <Text as="div" size="2" weight="medium" className={now ? "text-white" : done ? "text-white/80" : "text-white/60"}>
                  {s.title}{now && <span className="sr-only"> (current step)</span>}
                </Text>
                <Text as="div" size="1" color="gray">{s.text}</Text>
              </div>
            </li>
          );
        })}
      </ol>
    </aside>
  );
}

function Rules({ role, terms }: { role: Role; terms: ApplicationTermsDto }) {
  return (
    <ul className="flex flex-col gap-2 rounded-lg bg-black/30 p-4 text-sm text-white/85">
      {(terms.rules ?? []).filter((r) => !r.coachesOnly || role === "Coach").map((r) => (
        <li key={r.text} className="flex gap-2"><span aria-hidden="true" className="text-[#ffd36b]">•</span>{r.text}</li>
      ))}
    </ul>
  );
}

function SignedOut({ role, terms }: { role: Role; terms: ApplicationTermsDto }) {
  const slug = role.toLowerCase();
  const next = encodeURIComponent(`/apply/${slug}`);
  return (
    <Card size="3">
      <Flex direction="column" gap="4">
        <Text>Create an account or sign in to apply. You'll be asked about your experience and to accept these rules:</Text>
        <Rules role={role} terms={terms} />
        <Flex gap="3" wrap="wrap">
          <Button asChild size="3"><Link to={`/signup?next=${next}`}>Create an account</Link></Button>
          <Button asChild size="3" variant="soft" color="gray"><Link to={`/signin?next=${next}`}>Sign in</Link></Button>
        </Flex>
      </Flex>
    </Card>
  );
}

function Field({ label, hint, children }: { label: string; hint?: string; children: ReactNode }) {
  return (
    <label className="flex flex-col gap-1">
      <Text size="2" weight="medium">{label}</Text>
      {children}
      {hint && <Text size="1" color="gray">{hint}</Text>}
    </label>
  );
}

function ApplyForm({ role, terms, discordId: initialDiscord, onDone }: {
  role: Role; terms: ApplicationTermsDto; discordId: string; onDone: (a: ApplicationDto) => void;
}) {
  const coach = role === "Coach";
  const minimum = terms.minimumRank1Titles ?? 2;
  const [titles, setTitles] = useState(coach ? "" : "0");
  const [peak, setPeak] = useState("");
  const [characters, setCharacters] = useState("");
  const [experience, setExperience] = useState("");
  const [discordId, setDiscordId] = useState(initialDiscord);
  const [accept, setAccept] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setBusy(true);
    try {
      onDone(await applicationClient.submit({
        role,
        rank1Titles: Number(titles) || 0,
        peakRating: peak ? Number(peak) : undefined,
        characters: characters.trim() || undefined,
        experience: experience.trim() || undefined,
        discordId: discordId.trim(),
        acceptRules: accept,
        rulesVersion: terms.rulesVersion ?? "",
      }));
    } catch (err) {
      setError(errorMessage(err));
      setBusy(false);
    }
  }

  return (
    <Card size="3">
      <form onSubmit={submit}>
        <Flex direction="column" gap="4">
          <Text size="4" weight="bold">{coach ? "Your experience" : "About you"}</Text>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label={coach ? "Rank 1 titles" : "Rank 1 titles (optional)"} hint={coach ? `At least ${minimum}.` : undefined}>
              <TextField.Root type="number" inputMode="numeric" min={coach ? minimum : 0} max={100} value={titles}
                onChange={(e) => setTitles(e.target.value)} required={coach} />
            </Field>
            <Field label="Peak rating (optional)">
              <TextField.Root type="number" inputMode="numeric" min={0} max={5000} placeholder="e.g. 3100" value={peak}
                onChange={(e) => setPeak(e.target.value)} />
            </Field>
          </div>
          <Field label={coach ? "Characters" : "Characters (optional)"}
            hint={coach ? "The characters you earned your titles on: name and realm, or armory links. One per line." : "Any characters you'd like us to know about: name and realm, or armory links. One per line."}>
            <TextArea rows={3} maxLength={1000} value={characters} onChange={(e) => setCharacters(e.target.value)} required={coach} />
          </Field>
          <Field label={coach ? "Experience" : "Anything else (optional)"}
            hint={coach ? "Seasons, brackets and classes you've played at the top, and any coaching you've done." : "Where you'll share your link, your audience, or your own arena experience."}>
            <TextArea rows={4} maxLength={2000} value={experience} onChange={(e) => setExperience(e.target.value)}
              required={coach} minLength={coach ? 20 : undefined} />
          </Field>
          <Field label="Discord ID" hint="Staff onboard you on Discord.">
            <TextField.Root maxLength={64} placeholder="name or name#1234" value={discordId}
              onChange={(e) => setDiscordId(e.target.value)} required minLength={2} />
          </Field>

          <div className="flex flex-col gap-2">
            <Text size="4" weight="bold">Compliance rules</Text>
            <Rules role={role} terms={terms} />
            <Text as="label" size="2">
              <Flex gap="2" align="start">
                <Checkbox checked={accept} onCheckedChange={(v) => setAccept(v === true)} className="mt-0.5" />
                I've read these rules and accept them.
              </Flex>
            </Text>
          </div>

          {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
          <Button type="submit" size="3" className="self-start" disabled={busy || !accept}>
            {busy ? "Sending…" : "Send application"}
          </Button>
        </Flex>
      </form>
    </Card>
  );
}

function Received({ application: a }: { application: ApplicationDto }) {
  return (
    <Card size="3">
      <Flex direction="column" gap="3">
        <Text size="4" weight="bold">Application received</Text>
        <Text color="gray">
          Sent {formatDate(a.submittedAt)}. We review your experience and email you, usually within 1 to 3 business days.
        </Text>
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
          {a.role === "Coach" || (a.rank1Titles ?? 0) > 0 ? <><dt className="text-white/60">Rank 1 titles</dt><dd>{a.rank1Titles}</dd></> : null}
          {a.peakRating ? <><dt className="text-white/60">Peak rating</dt><dd>{a.peakRating}</dd></> : null}
          {a.characters && <><dt className="text-white/60">Characters</dt><dd className="whitespace-pre-wrap break-words">{a.characters}</dd></>}
          {a.experience && <><dt className="text-white/60">{a.role === "Coach" ? "Experience" : "About you"}</dt><dd className="whitespace-pre-wrap break-words">{a.experience}</dd></>}
        </dl>
      </Flex>
    </Card>
  );
}

function Onboarding({ application: a, terms, onChange }: {
  application: ApplicationDto; terms: ApplicationTermsDto; onChange: (a: ApplicationDto) => void;
}) {
  return (
    <Flex direction="column" gap="4">
      <Callout.Root color="green">
        <Callout.Text>
          You're accepted. Finish the three steps below and your role is switched on.
          {a.decisionNote ? ` A note from staff: "${a.decisionNote}"` : ""}
        </Callout.Text>
      </Callout.Root>
      <Card size="3">
        <Flex direction="column" gap="4">
          <Step done={!!a.discordOnboardedAt} title="Discord onboarding"
            text={a.discordOnboardedAt ? `Done ${formatDate(a.discordOnboardedAt)}.` : "Staff will message you on Discord with the study guide. Keep your DMs open."} />
          <Step done={!!a.contractSignedAt} title="Freelance Services contract"
            text={a.contractSignedAt ? `Signed by ${a.contractSignedName} on ${formatDate(a.contractSignedAt)}.` : "Read and sign it below."} />
          <Step done={!!a.identityVerifiedAt} title="Identity check"
            text={a.identityVerifiedAt ? `Verified ${formatDate(a.identityVerifiedAt)}.` : "Staff will send you a secure link to verify with a government-issued ID and a selfie. We never store the images."} />
        </Flex>
      </Card>
      {!a.contractSignedAt && <Contract terms={terms} onSigned={onChange} />}
    </Flex>
  );
}

function Step({ done, title, text }: { done: boolean; title: string; text: string }) {
  return (
    <div className="flex gap-3">
      <span aria-hidden="true" className={`grid h-6 w-6 shrink-0 place-items-center rounded-full text-xs font-bold ${
        done ? "bg-[var(--green-9)] text-[#06170d]" : "border border-white/20 text-white/50"}`}>{done ? "✓" : ""}</span>
      <div>
        <Text as="div" weight="medium">{title}<span className="sr-only">{done ? ": done" : ": to do"}</span></Text>
        <Text as="div" size="2" color="gray">{text}</Text>
      </div>
    </div>
  );
}

function Contract({ terms, onSigned }: { terms: ApplicationTermsDto; onSigned: (a: ApplicationDto) => void }) {
  const [name, setName] = useState("");
  const [agree, setAgree] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function sign(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setBusy(true);
    try {
      onSigned(await applicationClient.signContract({ fullName: name, agree, contractVersion: terms.contractVersion ?? "" }));
    } catch (err) {
      setError(errorMessage(err));
      setBusy(false);
    }
  }

  return (
    <Card size="3">
      <Text as="div" size="4" weight="bold" mb="3">Freelance Services contract</Text>
      <div className="mb-4 flex max-h-72 flex-col gap-3 overflow-auto rounded-lg bg-black/30 p-4 text-sm text-white/85">
        {(terms.contract ?? []).map((p) => <p key={p}>{p}</p>)}
      </div>
      <form onSubmit={sign}>
        <Flex direction="column" gap="3">
          <Field label="Your full legal name" hint="The name on the ID you'll verify with.">
            <TextField.Root value={name} onChange={(e) => setName(e.target.value)} required minLength={3} maxLength={120} autoComplete="name" />
          </Field>
          <Text as="label" size="2">
            <Flex gap="2" align="start">
              <Checkbox checked={agree} onCheckedChange={(v) => setAgree(v === true)} className="mt-0.5" />
              I have read the Freelance Services contract and agree to it. Typing my name is my electronic signature.
            </Flex>
          </Text>
          {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
          <Button type="submit" className="self-start" disabled={busy || !agree || name.trim().length < 3}>
            {busy ? "Signing…" : "Sign the contract"}
          </Button>
        </Flex>
      </form>
    </Card>
  );
}

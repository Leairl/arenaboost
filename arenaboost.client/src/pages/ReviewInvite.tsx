import { useEffect, useState, type FormEvent } from "react";
import { Link, useParams } from "react-router";
import { Button, Callout, Card, Flex, Text, TextArea, TextField } from "@radix-ui/themes";
import type { ReviewInviteInfoDto } from "../clients/ArenaBoost";
import { errorMessage, reviewClient } from "../api";
import PageHeader from "../components/PageHeader";
import Stars from "../components/Stars";

// the page behind an invite link: a customer we served off the site reviews us, once
export default function ReviewInvite() {
  const { token = "" } = useParams();
  const [info, setInfo] = useState<ReviewInviteInfoDto | null | undefined>(undefined);
  const [rating, setRating] = useState(0);
  const [name, setName] = useState("");
  const [body, setBody] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    reviewClient.invite(token)
      .then((i) => { setInfo(i); setName(i.customerName ?? ""); })
      .catch(() => setInfo(null));
  }, [token]);

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (rating === 0) {
      setError("Choose a star rating.");
      return;
    }
    setError(null);
    setSaving(true);
    try {
      const review = await reviewClient.createFromInvite({ token, rating, body, authorName: name });
      setInfo((i) => i && ({ ...i, status: "Reviewed", review }) as ReviewInviteInfoDto);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  if (info === undefined) return <Text color="gray">Loading…</Text>;

  return (
    <>
      <PageHeader eyebrow="Review" title="How did we do?"
        subtitle="Thanks for training with us. A few words help other players decide." />
      <Card size="3" className="max-w-xl">
        {info === null ? (
          <Flex direction="column" gap="3">
            <Text size="3" weight="bold">This link doesn't work</Text>
            <Text size="2" color="gray">It may have been mistyped or taken back. Ask us for a new one on Discord.</Text>
            <Button asChild variant="soft" className="self-start"><Link to="/">Go to ConquestCoaching</Link></Button>
          </Flex>
        ) : info.review ? (
          <Flex direction="column" gap="2">
            <Text size="3" weight="bold">Thanks, {info.review.authorName}!</Text>
            <Stars value={info.review.rating ?? 0} />
            <Text as="p" size="2" color="gray" className="whitespace-pre-wrap">{info.review.body}</Text>
            <Text size="1" color="gray">Your review is on our site now.</Text>
            <Button asChild variant="soft" className="self-start" mt="2"><Link to="/#reviews">See it on the site</Link></Button>
          </Flex>
        ) : info.status === "Expired" ? (
          <Flex direction="column" gap="2">
            <Text size="3" weight="bold">This link has expired</Text>
            <Text size="2" color="gray">Ask us for a new one on Discord and we'll send it over.</Text>
          </Flex>
        ) : (
          <form onSubmit={submit}>
            <Flex direction="column" gap="4">
              <div>
                <Text as="div" size="3" weight="bold">Hi {info.customerName}</Text>
                <Text as="div" size="2" color="gray">
                  Your review of <strong className="text-white/90">{info.serviceName}</strong>
                  {info.coachName && <> with <strong className="text-white/90">{info.coachName}</strong></>}
                </Text>
              </div>
              <Stars value={rating} onChange={setRating} size="text-3xl" />
              <label className="flex flex-col gap-1">
                <Text size="2" weight="medium">Your review</Text>
                <TextArea maxLength={1000} minLength={10} required rows={5} value={body}
                  onChange={(e) => setBody(e.target.value)} placeholder="What was your coach like? Did you reach your goal?" />
              </label>
              <label className="flex flex-col gap-1">
                <Text size="2" weight="medium">Name shown on the review</Text>
                <TextField.Root maxLength={80} value={name} onChange={(e) => setName(e.target.value)} placeholder={info.customerName} />
                <Text size="1" color="gray">Your review is shown on our site with this name, the service and your coach.</Text>
              </label>
              {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
              <Button type="submit" size="3" disabled={saving} className="self-start">{saving ? "Posting…" : "Post review"}</Button>
            </Flex>
          </form>
        )}
      </Card>
    </>
  );
}

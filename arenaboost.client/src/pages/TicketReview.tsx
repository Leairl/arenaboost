import { useEffect, useState, type FormEvent } from "react";
import { Button, Callout, Flex, Text, TextArea } from "@radix-ui/themes";
import { Section } from "../components/TicketParts";
import { SOFT } from "../components/bookingPanel";
import type { ReviewDto } from "../clients/ArenaBoost";
import { errorMessage, reviewClient } from "../api";
import Stars from "../components/Stars";

// on a completed ticket: the customer's review, or a form to write one
export default function TicketReview({ trackingCode }: { trackingCode: string }) {
  const [review, setReview] = useState<ReviewDto | null | undefined>(undefined);
  const [rating, setRating] = useState(0);
  const [body, setBody] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    reviewClient.forTicket(trackingCode).then((r) => setReview(r ?? null)).catch(() => setReview(null));
  }, [trackingCode]);

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (rating === 0) {
      setError("Choose a star rating.");
      return;
    }
    setError(null);
    setSaving(true);
    try {
      setReview(await reviewClient.create({ trackingCode, rating, body }));
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  if (review === undefined) return null;

  return (
    <Section title={review ? "Your review" : "How did it go?"}>
      {review ? (
        <Flex direction="column" gap="2">
          <Stars value={review.rating ?? 0} />
          <Text as="p" size="2" color="gray" className="whitespace-pre-wrap">{review.body}</Text>
          <Text size="1" color="gray">Thanks! Reviews help other players choose.</Text>
        </Flex>
      ) : (
        <form onSubmit={submit}>
          <Flex direction="column" gap="3">
            <Text size="2" color="gray">
              Leave a review. It's shown on our site with your name, the service and your coach.
            </Text>
            <Stars value={rating} onChange={setRating} size="text-3xl" />
            <TextArea {...SOFT} aria-label="Your review" maxLength={1000} minLength={10} required rows={4} value={body}
              onChange={(e) => setBody(e.target.value)} placeholder="What was your coach like? What did you learn?" />
            {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
            <Button type="submit" disabled={saving} className="!self-start">{saving ? "Posting…" : "Post review"}</Button>
          </Flex>
        </form>
      )}
    </Section>
  );
}

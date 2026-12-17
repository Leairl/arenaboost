import { useEffect, useState } from "react";
import { Link } from "react-router";
import { Badge, Button, Callout, Flex, Table, Text } from "@radix-ui/themes";
import type { AdminReviewDto } from "../../clients/ArenaBoost";
import { adminClient, errorMessage } from "../../api";
import { formatDate } from "../../tickets";
import Stars from "../../components/Stars";
import AdminReviewInvites from "./AdminReviewInvites";

// every review, newest first; hiding one takes it off the site without deleting it
export default function AdminReviews() {
  const [reviews, setReviews] = useState<AdminReviewDto[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    adminClient.getReviews().then(setReviews).catch((e) => setError(errorMessage(e)));
  }, []);

  async function toggle(r: AdminReviewDto) {
    setError(null);
    try {
      await adminClient.setReviewHidden({ id: r.id, hidden: !r.isHidden });
      setReviews((list) => list?.map((x) => (x.id === r.id ? { ...x, isHidden: !r.isHidden } as AdminReviewDto : x)) ?? null);
    } catch (e) {
      setError(errorMessage(e));
    }
  }

  return (
    <Flex direction="column" gap="5">
      <AdminReviewInvites />
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!reviews && !error && <Text color="gray">Loading…</Text>}
      {reviews?.length === 0 && <Text color="gray">No reviews yet. Customers can review a ticket once it's completed, or through an invite link.</Text>}
      {!!reviews?.length && <ReviewTable reviews={reviews} onToggle={toggle} />}
    </Flex>
  );
}

function ReviewTable({ reviews, onToggle: toggle }: { reviews: AdminReviewDto[]; onToggle: (r: AdminReviewDto) => void }) {
  return (
    <Table.Root variant="surface">
      <Table.Header>
        <Table.Row>
          <Table.ColumnHeaderCell>Review</Table.ColumnHeaderCell>
          <Table.ColumnHeaderCell>From</Table.ColumnHeaderCell>
          <Table.ColumnHeaderCell>On the site</Table.ColumnHeaderCell>
        </Table.Row>
      </Table.Header>
      <Table.Body>
        {reviews.map((r) => (
          <Table.Row key={r.id}>
            <Table.Cell className="max-w-md">
              <Flex gap="2" align="center"><Stars value={r.rating ?? 0} size="text-sm" /><Text size="2" weight="bold">{r.authorName}</Text></Flex>
              <Text as="p" size="2" color="gray" mt="1" className="whitespace-pre-wrap">{r.body}</Text>
              <Text as="div" size="1" color="gray" mt="1">{formatDate(r.createdAt)}</Text>
            </Table.Cell>
            <Table.Cell>
              {r.invited ? <Badge color="blue">Invite link</Badge> : <Link className="underline" to={`/track/${r.trackingCode}`}>{r.reference}</Link>}
              <Text as="div" size="1" color="gray">{r.serviceName}{r.coachName && `, coach ${r.coachName}`}</Text>
            </Table.Cell>
            <Table.Cell>
              <Flex direction="column" gap="2" align="start">
                {r.isHidden ? <Badge color="gray">Hidden</Badge> : <Badge color="green">Shown</Badge>}
                <Button size="1" variant="soft" color={r.isHidden ? undefined : "red"} onClick={() => toggle(r)}>
                  {r.isHidden ? "Show" : "Hide"}
                </Button>
              </Flex>
            </Table.Cell>
          </Table.Row>
        ))}
      </Table.Body>
    </Table.Root>
  );
}

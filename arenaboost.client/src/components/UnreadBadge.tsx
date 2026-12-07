import { Badge } from "@radix-ui/themes";

// "3 new" on a ticket: messages the viewer hasn't read yet from the people they're waiting on
export default function UnreadBadge({ count }: { count?: number }) {
  if (!count) return null;
  return (
    <Badge color="red" variant="solid" radius="full" size="1" className="tabular-nums"
      aria-label={`${count} new message${count === 1 ? "" : "s"}`} title="New messages">
      {count > 99 ? "99+" : count} new
    </Badge>
  );
}

import { Button, Flex, Text } from "@radix-ui/themes";

// "1–50 of 230" with previous/next and page numbers; hidden when everything fits on one page
export default function Paginator({ page, pageSize, total, onChange }: {
  page: number;
  pageSize: number;
  total: number;
  onChange: (page: number) => void;
}) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  if (total <= pageSize) return null;
  const from = (page - 1) * pageSize + 1;
  const to = Math.min(page * pageSize, total);
  // first, last, and two either side of the current page
  const shown = [...new Set([1, page - 2, page - 1, page, page + 1, page + 2, pages])]
    .filter((p) => p >= 1 && p <= pages)
    .sort((a, b) => a - b);

  return (
    <Flex align="center" justify="between" gap="3" wrap="wrap">
      <Text size="1" color="gray">{from}–{to} of {total}</Text>
      <Flex gap="1" align="center">
        <Button size="1" variant="soft" color="gray" disabled={page <= 1} onClick={() => onChange(page - 1)}>Previous</Button>
        {shown.map((p, i) => (
          <Flex key={p} align="center" gap="1">
            {i > 0 && p - shown[i - 1] > 1 && <Text size="1" color="gray">…</Text>}
            <Button size="1" variant={p === page ? "solid" : "ghost"} color={p === page ? undefined : "gray"}
              aria-current={p === page ? "page" : undefined} onClick={() => onChange(p)}>{p}</Button>
          </Flex>
        ))}
        <Button size="1" variant="soft" color="gray" disabled={page >= pages} onClick={() => onChange(page + 1)}>Next</Button>
      </Flex>
    </Flex>
  );
}

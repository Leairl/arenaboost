import { useState } from "react";

// pages through a list that's already loaded, 50 at a time by default
export function usePage<T>(items: T[] | null | undefined, pageSize = 50) {
  const [page, setPage] = useState(1);
  const total = items?.length ?? 0;
  // the list can shrink (a refresh, an action) below the page we're on
  const current = Math.min(page, Math.max(1, Math.ceil(total / pageSize)));
  const slice = (items ?? []).slice((current - 1) * pageSize, current * pageSize);
  return { page: current, setPage, slice, total, pageSize };
}

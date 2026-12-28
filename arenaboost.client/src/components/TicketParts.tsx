import type { ReactNode } from "react";
import { Flex, Text } from "@radix-ui/themes";
import { formatPrice } from "../api";
import { useFlatSections } from "./flatSections";

// the building blocks of a ticket view, shared by the customer's ticket page and the admin ticket dialog

// a titled block, with an optional control on the right of the title
export function Section({ title, action, children, className }: {
  title: string;
  action?: ReactNode;
  children: ReactNode;
  className?: string;
}) {
  const flat = useFlatSections();
  if (flat === "sheet") {
    return (
      <section className={`mt-9 ${className ?? ""}`}>
        <div className="mb-4 flex items-baseline justify-between gap-3 border-b border-white/35 pb-2">
          <h2 className="text-[17px] font-semibold text-white">{title}</h2>
          {action}
        </div>
        {children}
      </section>
    );
  }
  if (flat) {
    return (
      <section className={`border-t border-white/10 p-5 first:border-t-0 sm:px-8 sm:py-7 ${className ?? ""}`}>
        <Flex justify="between" align="center" gap="3" mb="4">
          <h2 className="text-base font-semibold text-white">{title}</h2>
          {action}
        </Flex>
        {children}
      </section>
    );
  }
  return (
    <section className={`panel p-4 ${className ?? ""}`}>
      <Flex justify="between" align="center" gap="3" mb="3">
        <Text as="div" size="1" weight="bold" className="uppercase tracking-wider text-white/50">{title}</Text>
        {action}
      </Flex>
      {children}
    </section>
  );
}

// a label and value on one row; the value wraps under itself, never under the label
export function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="grid grid-cols-[7.5rem_1fr] gap-3 items-baseline text-sm py-0.5">
      <Text size="2" color="gray">{label}</Text>
      <div className="min-w-0">{children}</div>
    </div>
  );
}

// one line of a money breakdown, amount right-aligned so the figures line up
export function Money({ label, value, strong, muted, color }: {
  label: string;
  value?: number;
  strong?: boolean;
  muted?: boolean;
  color?: "green" | "amber";
}) {
  return (
    <div className="flex justify-between gap-4">
      <Text size="2" color={muted ? "gray" : undefined} weight={strong ? "bold" : undefined}>{label}</Text>
      <Text size="2" color={color ?? (muted ? "gray" : undefined)} weight={strong ? "bold" : undefined} className="whitespace-nowrap">
        {(value ?? 0) < 0 ? `−${formatPrice(-(value ?? 0))}` : formatPrice(value ?? 0)}
      </Text>
    </div>
  );
}

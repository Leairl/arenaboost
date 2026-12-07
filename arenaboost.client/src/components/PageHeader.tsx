import type { ReactNode } from "react";
import { Flex, Text } from "@radix-ui/themes";

// the title block at the top of an inner page
export default function PageHeader({ eyebrow, title, subtitle, actions }: {
  eyebrow?: string;
  title: string;
  subtitle?: ReactNode;
  actions?: ReactNode;
}) {
  return (
    <Flex justify="between" align="end" gap="4" wrap="wrap" mb="5">
      <div>
        {eyebrow && <div className="eyebrow mb-1">{eyebrow}</div>}
        <h1 className="display text-4xl md:text-5xl text-white">{title}</h1>
        {subtitle && <Text as="p" color="gray" size="3" mt="2" className="max-w-2xl">{subtitle}</Text>}
      </div>
      {actions && <Flex gap="3">{actions}</Flex>}
    </Flex>
  );
}

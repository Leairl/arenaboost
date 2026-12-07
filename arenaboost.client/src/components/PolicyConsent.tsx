import { Checkbox, Flex, Text } from "@radix-ui/themes";

// the payer accepts the service policy before checkout; the server refuses to start checkout without it
export default function PolicyConsent({ checked, onChange }: { checked: boolean; onChange: (v: boolean) => void }) {
  return (
    <Text as="label" size="2">
      <Flex gap="2" align="start">
        <Checkbox mt="1" checked={checked} onCheckedChange={(v) => onChange(v === true)} />
        <span>
          I've read and accept the{" "}
          <a href="/policy" target="_blank" rel="noopener" className="underline" style={{ color: "var(--accent-11)" }}>
            service policy
          </a>
          , including the risks it describes. Paying makes this ticket a binding agreement.
        </span>
      </Flex>
    </Text>
  );
}

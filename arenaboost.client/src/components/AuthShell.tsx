import type { ReactNode } from "react";
import { Text } from "@radix-ui/themes";
import { LogoMark } from "./Logo";

// sign-in and sign-up: a brand panel beside the form
export default function AuthShell({ title, subtitle, children }: { title: string; subtitle: string; children: ReactNode }) {
  return (
    <div className="mx-auto grid max-w-5xl overflow-hidden rounded-2xl border border-white/10 md:grid-cols-2">
      <div className="hero-bg hidden md:flex flex-col justify-between p-10">
        <div className="relative"><LogoMark size={44} /></div>
        <div className="relative">
          <div className="display text-5xl text-white">Your rating,<br /><span style={{ color: "var(--accent-11)" }}>raised.</span></div>
          <Text as="p" color="gray" mt="4">
            Approved coaches, secure Stripe checkout, and a private Discord group for every session.
          </Text>
        </div>
      </div>
      <div className="bg-[#0e1016] p-8 md:p-10">
        <h1 className="display text-4xl text-white">{title}</h1>
        <Text as="p" color="gray" size="2" mt="1" mb="6">{subtitle}</Text>
        {children}
      </div>
    </div>
  );
}

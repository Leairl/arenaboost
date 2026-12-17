import { useEffect, type ReactNode } from "react";
import { useLocation } from "react-router";
import { Callout } from "@radix-ui/themes";
import PageHeader from "./PageHeader";
import { business } from "../legal/business";

// shared layout for the terms and privacy pages
export function LegalPage({ eyebrow, title, intro, children }: { eyebrow: string; title: string; intro: ReactNode; children: ReactNode }) {
  const { hash } = useLocation();
  useEffect(() => {
    if (hash) document.getElementById(hash.slice(1))?.scrollIntoView();
  }, [hash]);
  const placeholders = Object.values(business).some((v) => v.startsWith("["));
  return (
    <div className="max-w-3xl">
      <PageHeader eyebrow={eyebrow} title={title} subtitle={<>{intro}<span className="block mt-2 text-sm">Last updated {business.updated}.</span></>} />
      {placeholders && import.meta.env.DEV && (
        <Callout.Root color="amber" mb="5">
          <Callout.Text>Fill in your business details in <code>src/legal/business.ts</code> before going live.</Callout.Text>
        </Callout.Root>
      )}
      <div className="flex flex-col gap-8">{children}</div>
    </div>
  );
}

export function LegalSection({ id, title, children }: { id?: string; title: string; children: ReactNode }) {
  return (
    <section id={id} className="scroll-mt-24">
      <h2 className="display text-2xl text-white mb-3">{title}</h2>
      <div className="policy-text">{children}</div>
    </section>
  );
}

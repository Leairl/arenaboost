import type { ReactNode } from "react";
import { Theme } from "@radix-ui/themes";
import type { OrderStatusDto } from "../clients/ArenaBoost";
import { formatPrice } from "../api";
import { describeTicket, formatDay, timeGuarantee } from "../tickets";
import { serviceLook } from "../serviceLook";
import { business } from "../legal/business";
import { FlatSections } from "../components/flatSections";
import TicketSessions from "../components/TicketSessions";
import TicketMessages from "./TicketMessages";
import TicketReview from "./TicketReview";
import TicketRefundRequest from "./TicketRefundRequest";

// a ticket as its customer sees it: one sheet, like an invoice, with the service, the total and how to pay.
// Its links and buttons are in the service's colour, as on its card and booking page.
// Custom tickets have no messages: whoever opened one already talks with the customer.
export default function TicketSheet({ order, notice, payment, onChange }: {
  order: OrderStatusDto;
  // where the ticket stands; nothing while it only waits for its payment
  notice?: string;
  // the terms, the signature and the pay buttons, while there's something to pay
  payment?: ReactNode;
  onChange: (o: OrderStatusDto) => void;
}) {
  const price = formatPrice(order.quotedPrice);
  const discount = (order.listPrice ?? 0) - (order.quotedPrice ?? 0);
  const guarantee = timeGuarantee(order.guaranteedHours);
  const { accent } = serviceLook(order.serviceKind);
  const underWay = order.status === "Open" || order.status === "InProgress" || order.status === "Completed";

  return (
    <Theme accentColor={accent} hasBackground={false}>
      <div className="plan-accent" data-accent={accent}>
        <article className="mx-auto max-w-[680px] rounded border border-white/10 bg-(--color-panel-solid) p-5 tabular-nums sm:px-12 sm:py-10">
          {notice && <p role="status" className="mb-7 text-[17px] leading-7 font-medium text-white text-pretty">{notice}</p>}

          <section aria-label="Service and price">
            <div aria-hidden="true" className="flex justify-between border-b border-white/35 pb-2 text-sm text-white/60">
              <span>Service</span><span>Amount</span>
            </div>
            <div className="grid grid-cols-[minmax(0,1fr)_auto] gap-x-5 gap-y-2.5 pt-5 pb-6 sm:gap-x-8">
              <h1 className="display normal-case! text-lg leading-snug! text-white wrap-anywhere sm:text-[21px]">{order.serviceName}</h1>
              <p className="text-[17px] leading-7 font-medium text-white">{order.discountPercent ? formatPrice(order.listPrice) : price}</p>
              {details(order) && (
                <p className="col-span-2 whitespace-pre-wrap text-base leading-relaxed text-white/75 wrap-anywhere sm:col-span-1">{details(order)}</p>
              )}
              {guarantee && <p className="col-span-2 text-white/75 sm:col-span-1">{guarantee}</p>}
              {order.characterUrl && (
                <p className="col-span-2 text-white/75 wrap-anywhere">
                  Character:{" "}
                  <a href={order.characterUrl} target="_blank" rel="noopener noreferrer" className="text-(--accent-11) underline underline-offset-3">{characterName(order.characterUrl)}</a>
                </p>
              )}
              {!!order.discountPercent && (
                <p className="col-span-2 flex justify-between gap-5 text-white/75">
                  <span>Returning customer, {order.discountPercent}% off</span><span>−{formatPrice(discount)}</span>
                </p>
              )}
            </div>
            <p className="flex items-baseline justify-between gap-5 border-t border-b-4 border-double border-white/35 py-3.5 text-white [border-top-style:solid]">
              <span className="font-semibold">{order.paidAt ? "Total paid (USD)" : "Total (USD)"}</span>
              <strong className="text-3xl leading-tight font-semibold sm:text-[34px]">{price}</strong>
            </p>
            {!!order.refundedAmount && (
              <div className="mt-4 text-white/75">
                <p className="flex justify-between gap-5"><span>Refunded {formatDay(order.refundedAt)}</span><span>−{formatPrice(order.refundedAmount)}</span></p>
                <p className="mt-1 text-sm text-white/60">Refunds usually show within 5–10 business days.</p>
              </div>
            )}
          </section>

          {payment && <div className="mt-7 flex flex-col gap-7">{payment}</div>}

          <FlatSections value={true}>
            {order.status === "Completed" && <TicketReview trackingCode={order.trackingCode!} />}
            {underWay && <TicketSessions mode="customer" trackingCode={order.trackingCode!} />}
            {!order.isCustom && <TicketMessages trackingCode={order.trackingCode!} closed={order.status === "Cancelled"} />}
            <TicketRefundRequest order={order} onChange={onChange} />
          </FlatSections>

          <p className="mt-7 border-t border-white/10 pt-5 text-[15px] text-white/75">
            Questions? Email{" "}
            <a href={`mailto:${business.contactEmail}`} className="inline-block max-w-full break-words text-(--accent-11) underline underline-offset-3">{business.contactEmail}</a>
          </p>
        </article>
      </div>
    </Theme>
  );
}

// what the price covers, in a sentence
function details(order: OrderStatusDto) {
  if (order.isCustom) return order.customDescription;
  const hours = `${order.hours} hour${order.hours === 1 ? "" : "s"}`;
  if (order.serviceKind === "VodReview") return `${hours} of one-on-one review of your recorded games, live with a coach on Discord.`;
  if (order.serviceKind === "Hourly" && order.hours)
    return `${hours} of live coaching${order.currentRating ? ` at ${order.currentRating} rating` : ""}, with a coach on Discord.`;
  // older tickets, of services no longer sold
  return describeTicket(order);
}

// the last part of an armory link ("awaken"), or the link's site when there isn't one
function characterName(url: string) {
  try {
    const u = new URL(url);
    return decodeURIComponent(u.pathname.split("/").filter(Boolean).pop() ?? u.hostname);
  } catch {
    return url;
  }
}

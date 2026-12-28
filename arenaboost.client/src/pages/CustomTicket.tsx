import type { ReactNode } from "react";
import type { OrderStatusDto } from "../clients/ArenaBoost";
import { formatPrice } from "../api";
import { formatDay } from "../tickets";
import { business } from "../legal/business";
import { FlatSections } from "../components/flatSections";
import TicketSessions from "../components/TicketSessions";
import TicketReview from "./TicketReview";
import TicketRefundRequest from "./TicketRefundRequest";

// a custom ticket as its customer sees it: one sheet, like an invoice, with the service, the total and how to pay.
// No messages here: whoever opened the ticket already talks with the customer.
export default function CustomTicket({ order, notice, payment, onChange }: {
  order: OrderStatusDto;
  // where the ticket stands; nothing while it only waits for its payment
  notice?: string;
  // the terms, the signature and the pay buttons, while there's something to pay
  payment?: ReactNode;
  onChange: (o: OrderStatusDto) => void;
}) {
  const price = formatPrice(order.quotedPrice);
  const underWay = order.status === "Open" || order.status === "InProgress" || order.status === "Completed";

  return (
    <article className="mx-auto max-w-[680px] rounded border border-white/10 bg-(--color-panel-solid) p-5 tabular-nums sm:px-12 sm:py-10">
      {notice && <p role="status" className="mb-7 text-[17px] leading-7 font-medium text-white text-pretty">{notice}</p>}

      <section aria-label="Service and price">
        <div aria-hidden="true" className="flex justify-between border-b border-white/35 pb-2 text-sm text-white/60">
          <span>Service</span><span>Amount</span>
        </div>
        <div className="grid grid-cols-[minmax(0,1fr)_auto] gap-x-5 gap-y-2.5 pt-5 pb-6 sm:gap-x-8">
          <h1 className="display normal-case! text-lg leading-snug! text-white wrap-anywhere sm:text-[21px]">{order.serviceName}</h1>
          <p className="text-[17px] leading-7 font-medium text-white">{price}</p>
          {order.customDescription && (
            <p className="col-span-2 whitespace-pre-wrap text-base leading-relaxed text-white/75 wrap-anywhere sm:col-span-1">{order.customDescription}</p>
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

      <FlatSections value="sheet">
        {order.status === "Completed" && <TicketReview trackingCode={order.trackingCode!} />}
        {underWay && <TicketSessions mode="customer" trackingCode={order.trackingCode!} />}
        <TicketRefundRequest order={order} onChange={onChange} />
      </FlatSections>

      <p className="mt-7 border-t border-white/10 pt-5 text-[15px] text-white/75">
        Questions? Email{" "}
        <a href={`mailto:${business.contactEmail}`} className="inline-block max-w-full break-words text-(--accent-11) underline underline-offset-3">{business.contactEmail}</a>
      </p>
    </article>
  );
}

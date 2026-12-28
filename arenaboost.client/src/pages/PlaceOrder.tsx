import { useEffect, useRef, useState, type FormEvent, type ReactNode } from "react";
import { Link, useNavigate, useSearchParams } from "react-router";
import {
  Button, Callout, Flex, SegmentedControl, Text, TextArea, TextField,
} from "@radix-ui/themes";
import type { AdvertisedTicketDto, BoostService, OrderStatusDto } from "../clients/ArenaBoost";
import { catalogClient, errorMessage, formatPrice, orderClient, paymentClient } from "../api";
import { useAuth } from "../auth/context";
import { P } from "../permissions";
import { describeTicket } from "../tickets";
import { ASIDE, COLUMNS, PANEL, SOFT } from "../components/bookingPanel";
import { Choice, Row, SecurePayment, SummaryLine, SummaryService, Total } from "../components/bookingForm";
import BookingPage from "../components/BookingPage";
import PayPalButtons from "../components/PayPalButtons";
import PaymentLink from "../components/PaymentLink";
import PolicyConsent from "../components/PolicyConsent";
import { isFullName, NO_CONSENT } from "../consent";
import AgreementSignature from "../components/AgreementSignature";
import { useAgreementPreview } from "../hooks/useAgreementPreview";
import { usePayPal } from "../hooks/usePayPal";
import ServiceIncludes from "../components/ServiceIncludes";
import { serviceBenefits, serviceDetails, serviceIntro } from "../benefits";
import { CUSTOM_LOOK, serviceLook, variantLabel, type ServiceLook } from "../serviceLook";

type Mode = "self" | "customer";

// the service picked for a custom ticket, which has its own title, description and price instead of a catalog service
const CUSTOM = "custom";

export default function PlaceOrder() {
  const { user, can } = useAuth();
  // anyone can look at what a service includes and costs; ordering takes an account
  const guest = !user?.signedIn;
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const payPal = usePayPal();
  const form = useRef<HTMLFormElement>(null);
  // the ticket opened for a PayPal payment that isn't finished
  const payPalTicket = useRef<OrderStatusDto | null>(null);
  const canSelf = can(P.ticketsCreate);
  const canCatalogCustomer = can(P.ticketsCreateForCustomer);
  const canCustom = can(P.adminCustomTickets);
  const canCustomer = canCatalogCustomer || canCustom;
  const [mode, setMode] = useState<Mode>(
    canCustomer && (!canSelf || params.get("for") === "customer") ? "customer" : "self");

  const [services, setServices] = useState<BoostService[]>([]);
  const [serviceId, setServiceId] = useState(
    canCustom && (params.get("custom") === "1" || (!canSelf && !canCatalogCustomer)) ? CUSTOM : params.get("service") ?? "");
  const [hours, setHours] = useState("2");
  const [currentRating, setCurrentRating] = useState("");
  // custom tickets only
  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");
  const [customPrice, setCustomPrice] = useState("");
  const [discordId, setDiscordId] = useState(mode === "self" ? user?.discordId ?? "" : "");
  const [characterUrl, setCharacterUrl] = useState("");
  const [customerName, setCustomerName] = useState("");
  const [notes, setNotes] = useState("");
  const [consent, setConsent] = useState(NO_CONSENT);
  const [signedName, setSignedName] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [placed, setPlaced] = useState<OrderStatusDto | null>(null);
  const [placedForCustomer, setPlacedForCustomer] = useState<AdvertisedTicketDto | null>(null);
  const [payError, setPayError] = useState<string | null>(null);

  // the returning-customer discount; tickets for customers off the site don't get it
  const [discountPercent, setDiscountPercent] = useState(0);

  useEffect(() => {
    catalogClient.getServices().then(setServices).catch((e) => setError(errorMessage(e)));
  }, []);

  useEffect(() => {
    if (!canSelf) return;
    orderClient.myDiscount().then((d) => setDiscountPercent(d.percent ?? 0)).catch(() => setDiscountPercent(0));
  }, [canSelf]);

  const custom = mode === "customer" && canCustom && serviceId === CUSTOM;
  // people who only open custom tickets don't get the catalog
  const listed = mode === "customer" && !canCatalogCustomer ? [] : services;
  const service = listed.find((s) => String(s.id) === serviceId);
  const vod = service?.kind === "VodReview";
  const groups = groupServices(listed);
  const group = groups.find((g) => service && g.services.includes(service));
  // hourly coaching costs more from a higher rating, so the price needs the customer's rating
  const byRating = service?.highRating != null && service.highRatingPricePerHour != null;
  const needsRating = byRating && currentRating === "";
  // the rating group picked on the service card gives a price to show until the exact rating is entered
  const pickedGroup = params.get("rating");
  const noPrice = needsRating && pickedGroup !== "high" && pickedGroup !== "low";
  const highPrice = byRating && (needsRating ? pickedGroup === "high" : Number(currentRating) >= service.highRating!);
  const hourPrice = highPrice ? service.highRatingPricePerHour : service?.pricePerHour;
  const estimate = custom ? Number(customPrice) || 0 : service && !noPrice ? Number(hours) * (hourPrice ?? 0) : null;
  // the server works out the real price; this mirrors it for the summary
  const discountPct = mode === "self" ? discountPercent : 0;
  const discount = estimate !== null ? Math.round(estimate * discountPct) / 100 : 0;
  const total = estimate !== null ? estimate - discount : null;

  // whoever pays here signs the coaching agreement here too
  const paysHere = mode === "self" && !guest && !!service;
  const { agreement, error: agreementError } = useAgreementPreview(
    paysHere && !needsRating ? service.id ?? null : null, Number(hours), currentRating === "" ? null : Number(currentRating), characterUrl);
  const readyToPay = consent.policy && consent.refunds && isFullName(signedName) && !!agreement && !needsRating;

  // signing in comes back to the same service
  const signInLink = `/signin?next=${encodeURIComponent(`/order?service=${serviceId}${pickedGroup ? `&rating=${pickedGroup === "high" ? "high" : "low"}` : ""}`)}`;

  function switchMode(m: Mode) {
    setMode(m);
    if (m === "self" && serviceId === CUSTOM) setServiceId("");
    setDiscordId(m === "self" ? user?.discordId ?? "" : "");
  }

  const ticketRequest = () => ({
    serviceId: Number(serviceId),
    hours: Number(hours),
    currentRating: currentRating === "" ? undefined : Number(currentRating),
    discordId,
    characterUrl,
    customerName: mode === "customer" ? customerName : undefined,
    notes: notes || undefined,
  });

  // a PayPal button opens the ticket, then the order at PayPal
  async function startPayPal() {
    setError(null);
    setSubmitting(true);
    const order = await orderClient.place(ticketRequest());
    payPalTicket.current = order;
    const { orderId } = await paymentClient.startPayPal({
      trackingCode: order.trackingCode, acceptPolicy: consent.policy, acceptRefunds: consent.refunds,
      signedName, agreementSha256: agreement?.textSha256,
    });
    return { trackingCode: order.trackingCode!, orderId: orderId! };
  }

  // the ticket exists by now, unless placing it was what failed
  function payPalStopped(message?: string) {
    setSubmitting(false);
    if (payPalTicket.current) {
      setPlaced(payPalTicket.current);
      setPayError(message ?? null);
    } else if (message) setError(message);
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    // guests have no submit button, but Enter in a lone field would still submit
    if (guest) return;
    setError(null);
    setSubmitting(true);

    if (custom) {
      try {
        setPlacedForCustomer(await orderClient.placeCustom({
          customerName,
          discordId,
          characterUrl: characterUrl || undefined,
          title,
          description,
          price: Number(customPrice),
          notes: notes || undefined,
        }));
      } catch (err) {
        setError(errorMessage(err));
      } finally {
        setSubmitting(false);
      }
      return;
    }

    const request = ticketRequest();

    if (mode === "customer") {
      try {
        setPlacedForCustomer(await orderClient.placeForCustomer(request));
      } catch (err) {
        setError(errorMessage(err));
      } finally {
        setSubmitting(false);
      }
      return;
    }

    let order: OrderStatusDto;
    try {
      order = await orderClient.place(request);
    } catch (err) {
      setError(errorMessage(err));
      setSubmitting(false);
      return;
    }
    // the ticket exists now; send the buyer to Stripe to pay for it
    try {
      const checkout = await paymentClient.startCheckout({
        trackingCode: order.trackingCode, acceptPolicy: consent.policy, acceptRefunds: consent.refunds,
        signedName, agreementSha256: agreement?.textSha256,
      });
      window.location.assign(checkout.url!);
    } catch (err) {
      setPlaced(order);
      setPayError(`We couldn't open the payment page: ${errorMessage(err)} You can pay later from the ticket page.`);
      setSubmitting(false);
    }
  }

  if (placedForCustomer) {
    const back = !placedForCustomer.isCustom ? { to: "/advertiser", label: "Back to my tickets" }
      : can(P.adminTickets) ? { to: "/admin", label: "Back to tickets" }
      : { to: "/coach", label: "Back to my jobs" };
    return (
      <Opened reference={placedForCustomer.reference} service={placedForCustomer.serviceName ?? ""}
        look={placedForCustomer.isCustom ? CUSTOM_LOOK : serviceLook(placedForCustomer.serviceKind)}
        subtitle="Send your customer the link below to review and pay."
        lines={[
          ["Customer", placedForCustomer.customerName ?? ""],
          ...(placedForCustomer.isCustom ? [] : [["Session", describeTicket(placedForCustomer)] as [string, string]]),
          ...(placedForCustomer.earning != null ? [["You earn", formatPrice(placedForCustomer.earning)] as [string, string]] : []),
        ]}
        total={placedForCustomer.quotedPrice}>
        <PaymentLink trackingCode={placedForCustomer.trackingCode!} />
        <p className="text-sm leading-6 text-white/70 text-pretty">
          It shows them the price and what they get. They can
          {placedForCustomer.isCustom ? " pay there without an account." : " pay and message you there without an account."}
        </p>
        <Flex>
          <Button size="3" asChild variant="soft" color="gray"><Link to={back.to}>{back.label}</Link></Button>
        </Flex>
      </Opened>
    );
  }

  if (placed) {
    return (
      <Opened reference={placed.reference} service={placed.serviceName ?? ""} look={serviceLook(placed.serviceKind)}
        subtitle="Your ticket is saved. You can pay for it from the ticket page."
        lines={[["Session", describeTicket(placed)]]} total={placed.quotedPrice}>
        {payError && (
          <Callout.Root color="amber">
            <Callout.Text>{payError}</Callout.Text>
          </Callout.Root>
        )}
        <Flex>
          <Button size="3" asChild><Link to={`/track/${placed.trackingCode}`}>Go to the ticket</Link></Button>
        </Flex>
      </Opened>
    );
  }

  const forCustomer = mode === "customer";
  const takesPayPal = !!payPal && paysHere && (payPal.priceLimit == null || (total ?? 0) < payPal.priceLimit);
  const picked = custom || !!service;
  const look = service ? serviceLook(service.kind) : CUSTOM_LOOK;
  const naOnly = service?.kind === "Hourly";

  return (
    <BookingPage look={look} title={custom ? "Custom service" : service ? serviceTitle(service) : "Book your coaching"}
      subtitle={forCustomer
        ? "Fill in the details, then send your customer the link to review and pay."
        : "Choose your session, add your details, and pay online."}>
      <form ref={form} onSubmit={submit} className={`${PANEL} ${COLUMNS}`}>
        <div className="min-w-0 p-5 sm:p-8 lg:p-7">
          <div className="flex min-h-8 flex-wrap items-center justify-between gap-x-4 gap-y-3 pb-4">
            <h2 className="text-base font-semibold text-white">Session</h2>
            {canSelf && canCustomer && (
              <SegmentedControl.Root value={mode} onValueChange={(v) => switchMode(v as Mode)} aria-label="Who the ticket is for">
                <SegmentedControl.Item value="self">For me</SegmentedControl.Item>
                <SegmentedControl.Item value="customer">For a customer</SegmentedControl.Item>
              </SegmentedControl.Root>
            )}
          </div>

          <Row label="Service" group>
            <Choice label="Service" value={custom ? CUSTOM : group?.key} onChange={(key) =>
              setServiceId(key === CUSTOM ? CUSTOM : String(groups.find((g) => g.key === key)?.services[0].id))}
              options={[
                ...groups.map((g) => ({ value: g.key, label: g.title })),
                ...(forCustomer && canCustom ? [{ value: CUSTOM, label: "Custom service" }] : []),
              ]} />
          </Row>

          {custom ? (
            <>
              <Row label="Title">
                <TextField.Root {...SOFT} minLength={3} maxLength={100} value={title} onChange={(e) => setTitle(e.target.value)}
                  placeholder="e.g. Five 2v2 coaching sessions" required />
              </Row>
              <Row label="Price (USD)">
                <TextField.Root {...SOFT} type="number" min={1} max={10000} step="0.01" value={customPrice} className="sm:max-w-40"
                  onChange={(e) => setCustomPrice(e.target.value)} placeholder="0.00" required>
                  <TextField.Slot>$</TextField.Slot>
                </TextField.Root>
              </Row>
              <Row label="Description" hint={<>
                The customer and Stripe both see this on the checkout and receipt, so describe exactly what you'll
                deliver. Don't promise a rating or title, and never offer to log in to the customer's account.
                If you'll play with the customer, their account must be North American (NA).
              </>}>
                <TextArea {...SOFT} minLength={20} maxLength={500} rows={3} value={description}
                  onChange={(e) => setDescription(e.target.value)} required
                  placeholder="Number of sessions, session length, and areas of focus" />
              </Row>
            </>
          ) : service && (
            <>
              {group && group.services.length > 1 && (
                <Row label={naOnly ? "Bracket" : "Type"} group>
                  <Choice label={naOnly ? "Bracket" : "Type"} value={serviceId} onChange={setServiceId}
                    options={variantOptions(group.services)} />
                </Row>
              )}
              {byRating && (
                <Row label="Current rating"
                  hint={`${forCustomer ? "Their" : "Your"} ${variantLabel(service) ?? "arena"} rating this season. Enter 0 if there isn't one yet.`}>
                  <TextField.Root {...SOFT} type="number" min={0} max={10000} step={1} value={currentRating} className="sm:max-w-40"
                    placeholder="e.g. 1800" onChange={(e) => setCurrentRating(e.target.value)} required />
                </Row>
              )}
              <Row label="Hours" group>
                <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
                  <Hours value={hours} onChange={setHours} />
                  <span className="text-[13px] leading-5 text-white/60">
                    {noPrice
                      ? `${formatPrice(service.pricePerHour)} per hour below ${service.highRating}, ${formatPrice(service.highRatingPricePerHour)} from ${service.highRating}.`
                      : `${formatPrice(hourPrice)} per hour.`} No rating is promised.
                  </span>
                </div>
              </Row>
            </>
          )}

          {guest && picked && (
            <p className="border-t border-white/10 pt-5 text-sm leading-6 text-white/65 text-pretty">
              After you sign in, add your Discord ID and a link to your character, then pay.
              {naOnly && " Live coaching is for North American (NA) accounts only."}
            </p>
          )}

          {!guest && picked && (
            <>
              <h2 className="pt-7 pb-4 text-base font-semibold text-white">{forCustomer ? "Customer details" : "Your details"}</h2>
              {forCustomer && (
                <Row label="Name">
                  <TextField.Root {...SOFT} maxLength={80} placeholder="Full name or alias" value={customerName}
                    onChange={(e) => setCustomerName(e.target.value)} required />
                </Row>
              )}
              <Row label="Discord ID">
                <TextField.Root {...SOFT} maxLength={120} placeholder="Discord username" value={discordId}
                  onChange={(e) => setDiscordId(e.target.value)} required />
              </Row>
              <Row label="Character link"
                hint={naOnly ? "Must be on a North American (NA) account." : undefined}>
                <TextField.Root {...SOFT} type="url" maxLength={300} placeholder={custom ? "Armory profile URL (optional)" : "Armory profile URL"}
                  value={characterUrl} onChange={(e) => setCharacterUrl(e.target.value)} required={!custom} />
              </Row>
              {service && !byRating && (
                <Row label="Current rating">
                  <TextField.Root {...SOFT} type="number" min={0} max={10000} value={currentRating}
                    placeholder={vod ? "Optional" : `Recommended ${service.minRating}–${service.maxRating} (optional)`}
                    onChange={(e) => setCurrentRating(e.target.value)} />
                </Row>
              )}
              <Row label="Notes">
                <TextArea {...SOFT} rows={3} maxLength={1000} value={notes} onChange={(e) => setNotes(e.target.value)}
                  placeholder={vod ? "Recording links, class and specialization, focus areas, and availability (optional)"
                    : "Class and specialization, goals, and availability (optional)"} />
              </Row>
            </>
          )}
        </div>

        <div className={`${ASIDE} flex flex-col gap-5`}>
          <h2 className="text-base font-semibold text-white">Order summary</h2>
          {picked ? (
            <>
              <SummaryService look={look} name={custom ? title || "Custom service" : serviceTitle(service!)} />
              {noPrice ? (
                <p className="border-t border-white/10 pt-5 text-sm leading-6 text-white/65">Enter {forCustomer ? "the customer's" : "your"} current rating to see the total.</p>
              ) : <>
              <dl className="flex flex-col gap-2.5 text-sm tabular-nums">
                <SummaryLine label={custom ? "Price" : `${formatPrice(hourPrice)} × ${Number(hours) || 0} h`}
                  value={formatPrice(estimate || 0)} />
                {discountPct > 0 && !!estimate && (
                  <SummaryLine label={`Returning customer, ${discountPct}% off`} value={`−${formatPrice(discount)}`} green />
                )}
              </dl>
              <Total label="Total (USD)" amount={total} />
              {needsRating && (
                <p className="-mt-2 text-[13px] leading-5 text-white/60">
                  For {highPrice ? `${service!.highRating}+` : `below ${service!.highRating}`}. Enter {forCustomer ? "the customer's" : "your"} current rating to continue.
                </p>
              )}
              </>}
            </>
          ) : <Text size="2" color="gray">Choose a service to see the price.</Text>}
          {custom && <Text as="div" size="2" color="green" className="-mt-2">You earn the full price.</Text>}
          {/* advertisers' customers accept the policy themselves when they pay from the ticket link */}
          {!forCustomer && !guest && service && (
            <>
              <PolicyConsent naOnly={naOnly} value={consent} onChange={setConsent} />
              <AgreementSignature agreement={agreement} error={agreementError} name={signedName} onName={setSignedName} />
            </>
          )}
          {error && <Callout.Root color="red" role="alert"><Callout.Text>{error}</Callout.Text></Callout.Root>}
          <div className="flex flex-col gap-3">
            {guest ? (
              <>
                <Button asChild size="3"><Link to={signInLink}>Sign in to order</Link></Button>
                <Text size="1" color="gray" className="text-pretty">New here? You can create an account on the next page and come straight back.</Text>
              </>
            ) : (
              <Button type="submit" size="3" disabled={submitting || !picked || (!forCustomer && !readyToPay)}>
                {submitting ? "Opening ticket…" : forCustomer ? "Open ticket for customer" : takesPayPal ? "Pay by card" : "Continue to payment"}
              </Button>
            )}
            {takesPayPal && (
              <PayPalButtons config={payPal} disabled={!readyToPay || submitting}
                check={() => form.current?.reportValidity() ?? false}
                start={startPayPal} onPaid={(code) => navigate(`/track/${code}`)} onStopped={payPalStopped} />
            )}
            <SecurePayment payPal={takesPayPal} />
          </div>
        </div>
      </form>
      {service?.kind && (
        <ServiceIncludes name={service.name ?? ""} intro={serviceIntro(service)} benefits={serviceBenefits(service)} details={serviceDetails(service)} />
      )}
    </BookingPage>
  );
}

// "2v2 Hourly" is the catalog's name; spelled out for customers
const serviceTitle = (s: BoostService) => (s.kind === "Hourly" ? `${s.name} coaching` : s.name ?? "");

interface ServiceGroup { key: string; title: string; services: BoostService[] }

// one choice per kind, with its variants (2v2/3v3) picked after it; any other kind stands on its own
function groupServices(services: BoostService[]): ServiceGroup[] {
  const byKind = (kind: BoostService["kind"]) => services.filter((s) => s.kind === kind)
    .sort((a, b) => (a.name ?? "").localeCompare(b.name ?? ""));
  return [
    { key: "Hourly", title: "Hourly coaching", services: byKind("Hourly") },
    { key: "VodReview", title: "VOD review", services: byKind("VodReview") },
    ...services.filter((s) => s.kind !== "Hourly" && s.kind !== "VodReview")
      .map((s) => ({ key: String(s.id), title: s.name ?? "", services: [s] })),
  ].filter((g) => g.services.length > 0);
}

// "2v2" and "3v3"; the full names when the short ones would look the same
function variantOptions(services: BoostService[]) {
  const short = services.map((s) => variantLabel(s) ?? "");
  const unique = new Set(short).size === short.length;
  return services.map((s, i) => ({ value: String(s.id), label: unique ? short[i] : s.name ?? "" }));
}

const MAX_HOURS = 50;

// hours with - and + on either side; the number can be typed too
function Hours({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  const n = Math.round(Number(value)) || 0;
  const step = (to: number) => onChange(String(Math.min(MAX_HOURS, Math.max(1, to))));
  const button = "grid w-10 flex-none cursor-pointer place-items-center text-white/80 transition-colors hover:bg-white/[0.06] hover:text-white disabled:cursor-default disabled:bg-transparent disabled:text-white/25 focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-(--accent-8)";
  return (
    <div className="flex h-10 overflow-hidden rounded-lg bg-white/[0.05]">
      <button type="button" className={button} aria-label="One hour less" disabled={n <= 1} onClick={() => step(n - 1)}>
        <svg className="h-4 w-4" viewBox="0 0 16 16" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" aria-hidden="true"><path d="M4 8h8" /></svg>
      </button>
      <input type="number" min={1} max={MAX_HOURS} required aria-label="Hours" value={value} onChange={(e) => onChange(e.target.value)}
        className="w-12 [appearance:textfield] bg-transparent text-center text-base font-medium sm:text-sm tabular-nums text-white outline-none focus-visible:bg-white/[0.06] [&::-webkit-inner-spin-button]:appearance-none [&::-webkit-outer-spin-button]:appearance-none" />
      <button type="button" className={button} aria-label="One hour more" disabled={n >= MAX_HOURS} onClick={() => step(n + 1)}>
        <svg className="h-4 w-4" viewBox="0 0 16 16" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" aria-hidden="true"><path d="M4 8h8M8 4v8" /></svg>
      </button>
    </div>
  );
}

// after the ticket is opened: what to do next, beside what was ordered
function Opened({ reference, subtitle, look, service, lines, total, children }: {
  reference?: string;
  subtitle: string;
  look: ServiceLook;
  service: string;
  lines: [string, string][];
  total?: number;
  children: ReactNode;
}) {
  return (
    <BookingPage look={look} title={`Ticket ${reference}`} subtitle={<>Ticket opened. {subtitle}</>}>
      <div className={`${PANEL} ${COLUMNS}`}>
        <div className="flex min-w-0 flex-col gap-5 p-5 sm:p-8 lg:p-7">{children}</div>
        <div className={`${ASIDE} flex flex-col gap-5`}>
          <h2 className="text-base font-semibold text-white">Order summary</h2>
          <SummaryService look={look} name={service} />
          <dl className="flex flex-col gap-2.5 text-sm tabular-nums">
            {lines.map(([label, value]) => <SummaryLine key={label} label={label} value={value} />)}
          </dl>
          <Total label="Total (USD)" amount={total} />
        </div>
      </div>
    </BookingPage>
  );
}

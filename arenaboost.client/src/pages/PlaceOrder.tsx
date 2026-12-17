import { useEffect, useState, type FormEvent } from "react";
import { Link, useSearchParams } from "react-router";
import {
  Button, Callout, Card, Checkbox, Code, Flex, Grid, Heading, SegmentedControl, Select, Text, TextArea, TextField,
} from "@radix-ui/themes";
import type { AdvertisedTicketDto, BoostService, OrderStatusDto } from "../clients/ArenaBoost";
import { catalogClient, errorMessage, formatPrice, orderClient, paymentClient } from "../api";
import { useAuth } from "../auth/context";
import { P } from "../permissions";
import { describeTicket, kindLabel } from "../tickets";
import PageHeader from "../components/PageHeader";
import PolicyConsent from "../components/PolicyConsent";
import RatingSlider from "../components/RatingSlider";
import { RATING_MILESTONES, ratingPrice, snapClimb } from "../pricing";

type Mode = "self" | "customer";

export default function PlaceOrder() {
  const { user, can } = useAuth();
  const [params] = useSearchParams();
  const canSelf = can(P.ticketsCreate);
  const canCustomer = can(P.ticketsCreateForCustomer);
  const [mode, setMode] = useState<Mode>(
    canCustomer && (!canSelf || params.get("for") === "customer") ? "customer" : "self");

  const [services, setServices] = useState<BoostService[]>([]);
  const [serviceId, setServiceId] = useState(params.get("service") ?? "");
  const [hours, setHours] = useState("2");
  // a guaranteed-rating climb picked on the home page arrives as ?from=&to=
  const [currentRating, setCurrentRating] = useState(params.get("from") ?? "");
  const [targetRating, setTargetRating] = useState(params.get("to") ?? "");
  const [discordId, setDiscordId] = useState(mode === "self" ? user?.discordId ?? "" : "");
  const [characterUrl, setCharacterUrl] = useState("");
  const [customerName, setCustomerName] = useState("");
  const [notes, setNotes] = useState("");
  const [acceptPolicy, setAcceptPolicy] = useState(false);
  // pilots are played on the customer's account; whoever orders one confirms they understand that
  const [acceptSharing, setAcceptSharing] = useState(false);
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

  const service = services.find((s) => String(s.id) === serviceId);
  const hourly = service?.kind === "Hourly";
  const pilot = service?.kind === "Pilot";
  const guaranteed = !!service && !hourly && !pilot;
  // guaranteed rating starts on the climb from the bottom to the first milestone until one is picked
  const minRating = service?.minRating ?? 0;
  const firstMilestone = RATING_MILESTONES.find((m) => m.rating > minRating && m.rating <= (service?.maxRating ?? 0))?.rating
    ?? service?.maxRating ?? 0;
  const typedCurrent = currentRating === "" ? (guaranteed ? minRating : 0) : Number(currentRating);
  const typedTarget = targetRating === "" ? (guaranteed ? firstMilestone : 0) : Number(targetRating);
  // guaranteed rating only starts and ends on the price brackets' edges
  const [current, target] = guaranteed ? snapClimb(service.ratingBrackets, typedCurrent, typedTarget) : [typedCurrent, typedTarget];
  const estimate = !service ? null
    : pilot ? service.fixedPrice ?? 0
    : hourly ? Number(hours) * (service.pricePerHour ?? 0)
    : target > current ? ratingPrice(service.ratingBrackets, current, target)
    : null;
  // the server works out the real price; this mirrors it for the summary
  const discountPct = mode === "self" ? discountPercent : 0;
  const discount = estimate !== null ? Math.round(estimate * discountPct) / 100 : 0;
  const total = estimate !== null ? estimate - discount : null;

  function switchMode(m: Mode) {
    setMode(m);
    setDiscordId(m === "self" ? user?.discordId ?? "" : "");
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSubmitting(true);
    const request = {
      serviceId: Number(serviceId),
      hours: hourly ? Number(hours) : undefined,
      currentRating: current,
      targetRating: guaranteed ? target : undefined,
      acceptAccountSharing: pilot && acceptSharing,
      discordId,
      characterUrl,
      customerName: mode === "customer" ? customerName : undefined,
      notes: notes || undefined,
    };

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
      const checkout = await paymentClient.startCheckout(order.trackingCode, acceptPolicy);
      window.location.assign(checkout.url!);
    } catch (err) {
      setPlaced(order);
      setPayError(errorMessage(err));
      setSubmitting(false);
    }
  }

  if (placedForCustomer) {
    const link = `${window.location.origin}/track/${placedForCustomer.trackingCode}`;
    return (
      <Card size="3" className="max-w-xl">
        <Flex direction="column" gap="3">
          <Heading size="5">Ticket {placedForCustomer.reference} opened</Heading>
          <Text>
            {placedForCustomer.serviceName}, {describeTicket(placedForCustomer)}, for{" "}
            <strong>{placedForCustomer.customerName}</strong> at <strong>{formatPrice(placedForCustomer.quotedPrice)}</strong>.
            {placedForCustomer.earning != null && <> You earn <strong>{formatPrice(placedForCustomer.earning)}</strong>.</>}
          </Text>
          <Text>
            Send the customer this link. They can pay and message you there without an account. Anyone with the link can
            see the ticket, so send it only to them.
          </Text>
          <Code size="3" className="break-all">{link}</Code>
          <Flex gap="3">
            <Button onClick={() => navigator.clipboard.writeText(link)}>Copy link</Button>
            <Button asChild variant="soft"><Link to="/advertiser">Back to my tickets</Link></Button>
          </Flex>
        </Flex>
      </Card>
    );
  }

  if (placed) {
    return (
      <Card size="3" className="max-w-xl">
        <Flex direction="column" gap="3">
          <Heading size="5">Ticket {placed.reference} opened</Heading>
          {payError && (
            <Callout.Root color="amber">
              <Callout.Text>We couldn't open the payment page: {payError} You can pay later from the ticket page.</Callout.Text>
            </Callout.Root>
          )}
          <Text>
            {placed.serviceName}, {describeTicket(placed)}, quoted at <strong>{formatPrice(placed.quotedPrice)}</strong>.
          </Text>
          <Button asChild className="self-start">
            <Link to={`/track/${placed.trackingCode}`}>Go to the ticket</Link>
          </Button>
        </Flex>
      </Card>
    );
  }

  return (
    <>
      <PageHeader eyebrow="New ticket" title="Open a ticket"
        subtitle="Tell us what you want and where to find you. You pay on the next step, through Stripe." />
      <form onSubmit={submit}>
        <Grid columns={{ initial: "1", md: "3" }} gap="5" align="start">
          <Card size="3" className="md:col-span-2">
            <Flex direction="column" gap="4">

              {canSelf && canCustomer && (
                <SegmentedControl.Root value={mode} onValueChange={(v) => switchMode(v as Mode)}>
                  <SegmentedControl.Item value="self">For me</SegmentedControl.Item>
                  <SegmentedControl.Item value="customer">For a customer</SegmentedControl.Item>
                </SegmentedControl.Root>
              )}
              {mode === "customer" && (
                <Text size="2" color="gray">
                  For a customer who doesn't want to file on the site. You'll get a link to send them so they can pay.
                </Text>
              )}

              <label className="flex flex-col gap-1">
                <Text size="2" weight="medium">Service</Text>
                <Select.Root value={serviceId} onValueChange={setServiceId} required>
                  <Select.Trigger placeholder="Choose a service" />
                  <Select.Content>
                    {services.map((s) => (
                      <Select.Item key={s.id} value={String(s.id)}>
                        {s.name} ({s.kind ? kindLabel[s.kind] : ""})
                      </Select.Item>
                    ))}
                  </Select.Content>
                </Select.Root>
              </label>

              {pilot ? (
                <Flex direction="column" gap="3">
                  <label className="flex flex-col gap-1">
                    <Text size="2" weight="medium">Current rating (optional)</Text>
                    <TextField.Root type="number" min={0} max={10000} value={currentRating}
                      onChange={(e) => setCurrentRating(e.target.value)} />
                    <Text size="1" color="gray">Tell us the bracket and spec in the notes below.</Text>
                  </label>
                  <Callout.Root color="amber" variant="surface">
                    <Callout.Text>
                      <strong>A pilot means account sharing.</strong> A coach logs in and plays on {mode === "customer" ? "the customer's" : "your"} account
                      until the title is earned. Our coaches connect through VPN services to keep the account as safe as
                      possible, but sharing an account is a risk and can lead to action by Blizzard, including a ban.{" "}
                      <a href="/policy#risks" className="underline">Read about the risks</a>.
                    </Callout.Text>
                  </Callout.Root>
                  <Text as="label" size="2">
                    <Flex gap="2" align="start">
                      <Checkbox mt="1" checked={acceptSharing} onCheckedChange={(v) => setAcceptSharing(v === true)} required />
                      <span>
                        {mode === "customer" ? "The customer understands" : "I understand"} that a coach will play on the
                        account, and accept the risks of account sharing.
                      </span>
                    </Flex>
                  </Text>
                </Flex>
              ) : hourly ? (
                <Flex gap="3">
                  <label className="flex flex-col gap-1 flex-1">
                    <Text size="2" weight="medium">Hours</Text>
                    <TextField.Root type="number" min={1} max={50} value={hours}
                      onChange={(e) => setHours(e.target.value)} required />
                  </label>
                  <label className="flex flex-col gap-1 flex-1">
                    <Text size="2" weight="medium">Current rating (optional)</Text>
                    <TextField.Root type="number" min={0} max={10000} value={currentRating}
                      onChange={(e) => setCurrentRating(e.target.value)} />
                  </label>
                </Flex>
              ) : service ? (
                <RatingSlider service={service} from={current} to={target} label="Your climb: drag both ends or pick a milestone"
                  onChange={(f, t) => { setCurrentRating(String(f)); setTargetRating(String(t)); }} />
              ) : null}
              {service && !pilot && (
                <Text size="1" color="gray">
                  {hourly
                    ? `Recommended for ratings ${service.minRating}–${service.maxRating}. Hourly play doesn't guarantee a rating.`
                    : `Guaranteed from ${service.minRating} up to ${service.maxRating}. Pick your current rating's bracket and your target; prices vary based on rating gained.`}
                </Text>
              )}

              {mode === "customer" && (
                <label className="flex flex-col gap-1">
                  <Text size="2" weight="medium">Customer's name</Text>
                  <TextField.Root maxLength={80} value={customerName}
                    onChange={(e) => setCustomerName(e.target.value)} required />
                </label>
              )}

              <label className="flex flex-col gap-1">
                <Text size="2" weight="medium">{mode === "customer" ? "Customer's Discord ID" : "Your Discord ID"}</Text>
                <TextField.Root maxLength={120} placeholder="name or name#1234" value={discordId}
                  onChange={(e) => setDiscordId(e.target.value)} required />
                <Text size="1" color="gray">Admins add this account to a Discord group with the coach.</Text>
              </label>

              <label className="flex flex-col gap-1">
                <Text size="2" weight="medium">Link to the character to coach</Text>
                <TextField.Root type="url" maxLength={300} placeholder="https://worldofwarcraft.blizzard.com/…/character/…"
                  value={characterUrl} onChange={(e) => setCharacterUrl(e.target.value)} required />
              </label>

              <label className="flex flex-col gap-1">
                <Text size="2" weight="medium">Notes (optional)</Text>
                <TextArea maxLength={1000} value={notes} onChange={(e) => setNotes(e.target.value)}
                  placeholder="Class, spec, preferred times…" />
              </label>

            </Flex>
          </Card>

          <div className="panel p-6 flex flex-col gap-4 md:sticky md:top-24">
            <Text size="2" weight="bold" className="uppercase tracking-wider text-white/70">Summary</Text>
            {service ? (
              <div>
                <Text as="div" size="4" weight="bold">{service.name}</Text>
                <Text as="div" size="2" color="gray">
                  {service.kind && kindLabel[service.kind]}
                  {pilot ? " · account sharing"
                    : hourly ? ` · ${hours || 0} hour${Number(hours) === 1 ? "" : "s"}`
                    : target > current ? ` · ${current} → ${target}` : ""}
                </Text>
              </div>
            ) : <Text size="2" color="gray">Choose a service to see the price.</Text>}
            <div className="border-t border-white/10 pt-4">
              {discountPct > 0 && estimate !== null && estimate > 0 && (
                <Flex direction="column" gap="1" mb="3">
                  <Flex justify="between"><Text size="2" color="gray">Price</Text><Text size="2">{formatPrice(estimate)}</Text></Flex>
                  <Flex justify="between">
                    <Text size="2" color="green">Returning customer {discountPct}% off</Text>
                    <Text size="2" color="green">−{formatPrice(discount)}</Text>
                  </Flex>
                </Flex>
              )}
              <Text as="div" size="1" color="gray">Total</Text>
              <Text as="div" className="display text-4xl text-white">
                {total !== null && total > 0 ? formatPrice(total) : "—"}
              </Text>
            </div>
            {/* advertisers' customers accept the policy themselves when they pay from the ticket link */}
            {mode === "self" && <PolicyConsent checked={acceptPolicy} onChange={setAcceptPolicy} />}
            {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
            <Button type="submit" size="3" disabled={submitting || !serviceId || (mode === "self" && !acceptPolicy) || (pilot && !acceptSharing)}>
              {submitting ? "Opening ticket…" : mode === "customer" ? "Open ticket for customer" : "Continue to payment"}
            </Button>
            <ul className="flex flex-col gap-1.5 text-xs text-white/60">
              <li>✓ Secure card payment through Stripe</li>
              <li>✓ Account sharing only if you choose it</li>
              <li>✓ Private Discord group with your coach</li>
            </ul>
          </div>
        </Grid>
      </form>
    </>
  );
}

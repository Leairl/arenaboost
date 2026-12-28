using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Stripe;
using Stripe.Checkout;

namespace ArenaBoost.Server.Services;

public class StripeOptions
{
    // sk_test_... or sk_live_...; payments are off when it is empty
    public string SecretKey { get; set; } = "";
    // whsec_... from the Stripe dashboard or `stripe listen`
    public string WebhookSecret { get; set; } = "";
    public string Currency { get; set; } = "usd";
    // 3D Secure on card payments (tickets and Matchmaking subscriptions): "automatic" (what Stripe recommends) runs it when the
    // bank, the law or a Radar rule asks for it; "any" asks for it on every card that supports it, and overrides Radar's 3DS rules
    public string RequestThreeDSecure { get; set; } = "automatic";
    // whsec_... of the second webhook endpoint, the one for connected accounts (/api/Payment/ConnectWebhook)
    public string ConnectWebhookSecret { get; set; } = "";
    // coaches must finish Stripe setup before they can ask for tickets; they can never be paid without it
    public bool RequireSetupToClaim { get; set; } = true;
    // tickets costing this much or more (in Currency) are paid by bank instead of card; 0 offers card for everything
    public decimal LargeOrderAmount { get; set; } = 500m;
    // the payment methods for those, comma-separated Stripe types; each must be turned on in the Stripe dashboard
    public string LargeOrderPaymentMethods { get; set; } = "us_bank_account";
}

// takes payment for orders through Stripe Checkout; order rows are changed only through OrderService
public class PaymentService(
    IConfiguration config,
    Microsoft.Extensions.Options.IOptions<StripeOptions> options,
    OrderService orders,
    CatalogService catalog,
    MembershipService membership,
    TicketEvidenceService evidence,
    NotificationService notify,
    TicketRequestService requests,
    TicketAgreementService agreements,
    ILogger<PaymentService> logger)
{
    private readonly StripeOptions opt = options.Value;

    public bool Enabled => !string.IsNullOrWhiteSpace(opt.SecretKey);

    private StripeClient Client => new(opt.SecretKey);

    // returns the URL of a Stripe Checkout page for an order that still needs paying
    public async Task<string> StartCheckout(StartCheckoutRequest request, string requestOrigin)
    {
        if (!Enabled) throw new PaymentUnavailableException();
        var order = await CheckBeforePaying(request);
        var service = await catalog.Get(order.ServiceId);
        var sessions = new SessionService(Client);

        // reuse a session that is still open, so the customer can't end up paying twice
        if (order.StripeCheckoutSessionId is { } existingId)
        {
            var existing = await sessions.GetAsync(existingId);
            if (existing.Status == "open" && existing.Url is not null) return existing.Url;
            if (existing.Status == "complete" && existing.PaymentStatus == "paid")
            {
                await orders.MarkPaid(order.TrackingCode, existing.Id, existing.PaymentIntentId);
                throw new OrderValidationException("This order is already paid.");
            }
            // a bank payment is clearing (or waiting for the customer to verify their account): paying again would pay twice
            if (existing.Status == "complete" && existing.PaymentIntentId is { } pending
                && (await new PaymentIntentService(Client).GetAsync(pending)).Status is "processing" or "requires_action")
                throw new OrderValidationException("Your bank payment is still clearing. That takes up to 4 business days; this page updates when it's done.");
        }

        var amount = (long)Math.Round(order.QuotedPrice * 100m);
        if (amount < 50) throw new OrderValidationException("Orders under $0.50 can't be paid by card.");

        var origin = (config["App:PublicUrl"] ?? requestOrigin).TrimEnd('/');
        var code = order.TrackingCode.ToString();
        var byBank = orders.PayByBank(order);
        var bankMethods = opt.LargeOrderPaymentMethods.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        var options = new SessionCreateOptions
        {
            Mode = "payment",
            ClientReferenceId = code,
            Metadata = new Dictionary<string, string> { ["tracking_code"] = code },
            // on the payment itself too, so a chargeback (which names only the payment) leads back to the ticket
            PaymentIntentData = new SessionPaymentIntentDataOptions
            {
                // ties the payment to the transfers made from it
                TransferGroup = $"ticket_{order.Reference}",
                Description = $"ConquestCoaching ticket {order.Reference}{(order.CustomTitle is { } title ? $": {title}" : "")}",
                Metadata = new Dictionary<string, string> { ["tracking_code"] = code, ["ticket"] = order.Reference },
            },
            // big tickets: bank only (bank debits can't be charged back like cards); otherwise every method the
            // dashboard allows, with 3D Secure on cards
            AllowedPaymentMethodTypes = byBank && bankMethods.Count > 0 ? bankMethods : null,
            PaymentMethodOptions = byBank ? null : new SessionPaymentMethodOptionsOptions
            {
                Card = new SessionPaymentMethodOptionsCardOptions { RequestThreeDSecure = opt.RequestThreeDSecure },
            },
            LineItems =
            [
                new SessionLineItemOptions
                {
                    Quantity = 1,
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = opt.Currency,
                        UnitAmount = amount,
                        ProductData = new SessionLineItemPriceDataProductDataOptions
                        {
                            Name = order.CustomTitle ?? (service is null ? "Coaching" : $"{service.Game}: {service.Name}"),
                            Description = order.IsCustom ? $"{order.CustomDescription} (ticket {order.Reference})"
                                : order.DiscountPercent > 0
                                ? $"{OrderService.Describe(order, service?.Kind)}, {order.DiscountPercent:0.##}% returning-customer discount (ticket {order.Reference})"
                                : $"{OrderService.Describe(order, service?.Kind)} (ticket {order.Reference})",
                        },
                    },
                },
            ],
            SuccessUrl = $"{origin}/track/{code}?paid=1",
            CancelUrl = $"{origin}/track/{code}",
        };
        Session session;
        try
        {
            session = await sessions.CreateAsync(options);
        }
        catch (StripeException ex) when (byBank)
        {
            // usually: ACH Direct Debit isn't turned on in the Stripe dashboard yet
            logger.LogError(ex, "Stripe refused a bank checkout ({Methods}) for ticket {Reference}", opt.LargeOrderPaymentMethods, order.Reference);
            throw new OrderValidationException("Bank payment isn't available right now. "
                + (order.IsCustom ? "Email support@conquestcoaching.io" : "Message us on the ticket") + " and we'll send you payment details.");
        }
        await orders.SetCheckoutSession(order.Id, session.Id);
        await evidence.Record(order.Id, TicketEventKinds.CheckoutStarted,
            $"Ticked two boxes, accepting the service policy and the cancellation and refund policy (version {ServicePolicy.Version}), and opened Stripe Checkout {session.Id} for {order.QuotedPrice:0.00} {opt.Currency.ToUpperInvariant()}, " +
            (byBank ? $"bank payment only ({string.Join(", ", bankMethods)})" : $"card with 3D Secure ({opt.RequestThreeDSecure})"),
            TicketEvidenceService.CustomerRole);
        return session.Url;
    }

    // what has to be true before a ticket can be paid, whichever way: it's unpaid, still sold, both boxes are ticked and the
    // agreement is signed
    public async Task<Order> CheckBeforePaying(StartCheckoutRequest request)
    {
        var order = await orders.Find(request.TrackingCode)
            ?? throw new OrderNotFoundException();
        if (order.Status != OrderStatus.AwaitingPayment)
            throw new OrderValidationException("This order doesn't need paying.");
        if (order.PaymentProcessingAt is not null)
            throw new OrderValidationException(order.PayPalClaimedAt is null
                ? "Your bank payment is still clearing. That takes up to 4 business days; this page updates when it's done."
                : "Your PayPal payment is still going through. This page updates when it's done.");
        var service = await catalog.Get(order.ServiceId);
        // unpaid tickets from before these were taken off sale
        if (order.IsRetiredSale || (service is not null && ServiceKinds.IsRetired(service.Kind)))
            throw new OrderValidationException("We no longer offer this service, so this ticket can't be paid. Message us on the ticket, or open a new one for hourly coaching.");
        // paying makes the ticket a binding agreement, so the payer has to accept the policy first
        if (!request.AcceptPolicy)
            throw new OrderValidationException("Please read and accept the service policy before paying.");
        if (!request.AcceptRefunds)
            throw new OrderValidationException("Please read and accept the cancellation and refund policy before paying.");
        await agreements.SignBeforePaying(order, request.SignedName, request.AgreementSha256);
        await orders.RecordPolicyAcceptance(order.Id);
        return order;
    }

    // called when the customer returns from Stripe: asks Stripe whether the order's session is paid,
    // so orders open even when the webhook is slow or not set up (local development)
    public async Task Confirm(Guid trackingCode)
    {
        if (!Enabled) return;
        var order = await orders.Find(trackingCode);
        if (order is not { Status: OrderStatus.AwaitingPayment, StripeCheckoutSessionId: { } sessionId }) return;

        var session = await new SessionService(Client).GetAsync(sessionId);
        await ApplySession(session);
    }

    // handles a Stripe webhook; throws StripeException when the signature doesn't verify
    public async Task HandleWebhook(string json, string signature)
    {
        if (string.IsNullOrWhiteSpace(opt.WebhookSecret))
            throw new PaymentUnavailableException();

        // the SDK pins an API version; accept events from an endpoint on another version too
        var evt = EventUtility.ConstructEvent(json, signature, opt.WebhookSecret, throwOnApiVersionMismatch: false);
        switch (evt.Type)
        {
            case EventTypes.CheckoutSessionCompleted:
            case EventTypes.CheckoutSessionAsyncPaymentSucceeded:
                // subscription sessions are Matchmaking subscriptions; payment sessions are tickets
                if (evt.Data.Object is Session { Mode: "subscription" } subscriptionSession) await membership.ApplySession(subscriptionSession);
                else if (evt.Data.Object is Session session) await ApplySession(session);
                break;
            case EventTypes.CheckoutSessionAsyncPaymentFailed:
                if (evt.Data.Object is Session { Mode: "payment" } failed) await BankPaymentFailed(failed);
                break;
            case EventTypes.ChargeDisputeCreated:
            case EventTypes.ChargeDisputeUpdated:
            case EventTypes.ChargeDisputeClosed:
                if (evt.Data.Object is Dispute dispute) await ApplyDispute(dispute, evt.Type == EventTypes.ChargeDisputeCreated);
                break;
            case EventTypes.CustomerSubscriptionCreated:
            case EventTypes.CustomerSubscriptionUpdated:
            case EventTypes.CustomerSubscriptionDeleted:
                if (evt.Data.Object is Subscription subscription) await membership.ApplySubscription(subscription);
                break;
            default:
                logger.LogDebug("Ignoring Stripe event {Type}", evt.Type);
                break;
        }
    }

    // gives money back for a ticket paid through Stripe: all of it, or part (unused hours, unreached rating points)
    public async Task Refund(Guid trackingCode, decimal amount, bool cancel, long? adminId)
    {
        if (!Enabled) throw new PaymentUnavailableException();
        var order = await orders.Find(trackingCode) ?? throw new OrderNotFoundException();
        if (order.PaidAt is null || order.StripePaymentIntentId is null)
            throw new OrderValidationException("This ticket wasn't paid through Stripe, so it can't be refunded here.");
        amount = Math.Round(amount, 2);
        CheckRefund(order, amount);

        var cents = (long)Math.Round(amount * 100m);
        var already = (long)Math.Round(order.RefundedAmount * 100m);
        Refund refund;
        try
        {
            refund = await new RefundService(Client).CreateAsync(new RefundCreateOptions
            {
                PaymentIntent = order.StripePaymentIntentId,
                Amount = cents,
                Reason = "requested_by_customer",
                Metadata = new Dictionary<string, string> { ["ticket"] = order.Reference },
            // the same refund asked twice (double click, retry) is made only once
            }, new RequestOptions { IdempotencyKey = $"refund-{order.Id}-{already}-{cents}" });
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Stripe refused a refund of {Cents} for ticket {Reference}", cents, order.Reference);
            throw new OrderValidationException($"Stripe couldn't refund it: {ex.StripeError?.Message ?? ex.Message}");
        }

        await orders.RecordRefund(order.Id, amount, refund.Id, cancel);
        await evidence.Record(order.Id, TicketEventKinds.Refunded,
            $"Refunded {amount:0.00} through Stripe (refund {refund.Id}){(cancel ? " and cancelled the ticket" : "")}", TicketEvidenceService.AdminRole, adminId);
        logger.LogInformation("User {AdminId} refunded {Amount} on ticket {Reference} (refund {RefundId}, cancelled {Cancel})",
            adminId, amount, order.Reference, refund.Id, cancel);
    }

    public static void CheckRefund(Order order, decimal amount)
    {
        var left = order.QuotedPrice - order.RefundedAmount;
        if (left <= 0) throw new OrderValidationException("This ticket is already fully refunded.");
        if (amount <= 0) throw new OrderValidationException("Enter an amount to refund.");
        if (amount > left)
            throw new OrderValidationException($"You can refund at most {left:0.00} on this ticket.");
    }

    // a ticket was just paid, through Stripe or PayPal: keep the details, start the agreement and tell people
    public async Task AfterPaid(Order order, PaymentDetails details, string paid, string role)
    {
        await orders.RecordPaymentDetails(order.Id, details);
        await evidence.Record(order.Id, TicketEventKinds.Paid, paid, role);
        await agreements.ConfirmAfterPayment(order.Id);
        await notify.PaymentReceived(order);
        if (order.IsCustom)
        {
            await notify.CustomTicketPaid(order);
            await requests.OpenChannelForCustomTicket(order);
        }
    }

    // the ticket is about to be paid through PayPal: closes its open Stripe page. False when Stripe already has a payment
    public async Task<bool> CloseCheckout(Order order)
    {
        if (!Enabled || order.StripeCheckoutSessionId is not { } id) return true;
        var sessions = new SessionService(Client);
        var session = await sessions.GetAsync(id);
        if (session.Status == "open")
        {
            // refused when the customer paid there this very moment
            try { await sessions.ExpireAsync(id); return true; }
            catch (StripeException ex) { logger.LogWarning(ex, "Couldn't close checkout {SessionId}", id); return false; }
        }
        if (session.Status != "complete") return true;
        return session.PaymentStatus != "paid" && !(session.PaymentIntentId is { } pi
            && (await new PaymentIntentService(Client).GetAsync(pi)).Status is "processing" or "requires_action");
    }

    private async Task ApplySession(Session session)
    {
        if (session.PaymentStatus != "paid")
        {
            // a bank payment was made and is clearing; Stripe sends async_payment_succeeded or _failed later
            if (session.Status == "complete" && Guid.TryParse(session.ClientReferenceId, out var clearing)
                && await orders.Find(clearing) is { Status: OrderStatus.AwaitingPayment, PaymentProcessingAt: null } waiting)
            {
                await orders.SetPaymentProcessing(waiting.Id, true);
                await evidence.Record(waiting.Id, TicketEventKinds.PaymentProcessing,
                    $"Bank payment submitted through Stripe Checkout {session.Id}; clearing", TicketEvidenceService.StripeRole);
            }
            return;
        }
        if (!Guid.TryParse(session.ClientReferenceId, out var trackingCode))
        {
            logger.LogWarning("Paid Stripe session {SessionId} has no tracking code", session.Id);
            return;
        }

        var order = await orders.Find(trackingCode);
        if (order is null)
        {
            logger.LogWarning("Paid Stripe session {SessionId} is for unknown order {TrackingCode}", session.Id, trackingCode);
            return;
        }

        var expected = (long)Math.Round(order.QuotedPrice * 100m);
        if (session.AmountTotal != expected)
        {
            logger.LogWarning("Stripe session {SessionId} paid {Paid} but order {TrackingCode} costs {Expected}; not opening it",
                session.Id, session.AmountTotal, trackingCode, expected);
            return;
        }

        if (await orders.MarkPaid(trackingCode, session.Id, session.PaymentIntentId))
        {
            logger.LogInformation("Order {TrackingCode} paid through Stripe session {SessionId}", trackingCode, session.Id);
            var details = await ReadPaymentDetails(session);
            await AfterPaid(order, details, DescribePayment(session, details), TicketEvidenceService.StripeRole);
        }
        else if (order.Status != OrderStatus.AwaitingPayment && order.StripeCheckoutSessionId != session.Id)
            // a second session was paid for an order that was already paid; needs a refund in Stripe
            logger.LogWarning("Order {TrackingCode} was paid again by Stripe session {SessionId}; refund it in the Stripe dashboard",
                trackingCode, session.Id);
    }

    // cardholder, method, card and 3D Secure result of a paid session, from its payment's charge
    private async Task<PaymentDetails> ReadPaymentDetails(Session session)
    {
        string? name = session.CustomerDetails?.Name, email = session.CustomerDetails?.Email;
        if (session.PaymentIntentId is null) return new PaymentDetails(name, email, null, null, null, null, null);
        try
        {
            var intent = await new PaymentIntentService(Client).GetAsync(session.PaymentIntentId,
                new PaymentIntentGetOptions { Expand = ["latest_charge"] });
            var charge = intent.LatestCharge;
            var method = charge?.PaymentMethodDetails;
            var card = method?.Card;
            return new PaymentDetails(
                charge?.BillingDetails?.Name ?? name,
                charge?.BillingDetails?.Email ?? email,
                method?.Type,
                card?.Brand,
                card?.Last4 ?? method?.UsBankAccount?.Last4,
                card?.Country,
                card?.ThreeDSecure?.Result);
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Couldn't read the payment details of {PaymentIntentId}", session.PaymentIntentId);
            return new PaymentDetails(name, email, null, null, null, null, null);
        }
    }

    private string DescribePayment(Session session, PaymentDetails d)
    {
        var how = d.MethodType == "card"
            ? $"{d.CardBrand} card ending {d.Last4} issued in {d.Country}, 3D Secure: {d.ThreeDSecureResult ?? "not used"}"
            : d.MethodType == "us_bank_account" ? $"US bank account ending {d.Last4} (ACH)" : d.MethodType ?? "unknown method";
        return $"Paid {(session.AmountTotal ?? 0) / 100m:0.00} {opt.Currency.ToUpperInvariant()} through Stripe (payment {session.PaymentIntentId}): " +
            $"{how}; cardholder {d.BillingName ?? "not given"}, email {d.BillingEmail ?? "not given"}";
    }

    // the bank debit didn't go through: the ticket stays unpaid and the customer can pay again
    private async Task BankPaymentFailed(Session session)
    {
        if (!Guid.TryParse(session.ClientReferenceId, out var code) || await orders.Find(code) is not { } order) return;
        await orders.SetPaymentProcessing(order.Id, false);
        await evidence.Record(order.Id, TicketEventKinds.PaymentFailed,
            $"The bank payment from Stripe Checkout {session.Id} failed", TicketEvidenceService.StripeRole);
        logger.LogWarning("Bank payment failed for ticket {Reference} (session {SessionId})", order.Reference, session.Id);
    }

    // a chargeback: recorded on the ticket, and admins are told when it opens
    private async Task ApplyDispute(Dispute dispute, bool opened)
    {
        var order = dispute.PaymentIntentId is { } pi ? await orders.FindByPaymentIntent(pi) : null;
        if (order is null)
        {
            logger.LogWarning("Stripe dispute {DisputeId} is for a payment that isn't a ticket ({PaymentIntentId})", dispute.Id, dispute.PaymentIntentId);
            // most likely a Matchmaking subscription: there's no ticket to show it on, so the email is all admins get
            if (opened) await notify.OtherDisputeOpened(dispute.Id, dispute.Reason, dispute.Amount / 100m,
                dispute.EvidenceDetails?.DueBy is { } by2 ? new DateTimeOffset(DateTime.SpecifyKind(by2, DateTimeKind.Utc)) : null);
            return;
        }
        var amount = dispute.Amount / 100m;
        DateTimeOffset? due = dispute.EvidenceDetails?.DueBy is { } d ? new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)) : null;
        await orders.RecordDispute(order.Id, dispute.Id, dispute.Status, dispute.Reason, amount, due);
        await evidence.Record(order.Id, TicketEventKinds.Dispute,
            $"Chargeback {dispute.Id}: {dispute.Status}, reason {dispute.Reason}, {amount:0.00} {dispute.Currency?.ToUpperInvariant()}" +
            (due is { } by ? $", evidence due {by:yyyy-MM-dd}" : ""), TicketEvidenceService.StripeRole);
        logger.LogWarning("Chargeback {DisputeId} on ticket {Reference}: {Status} ({Reason})", dispute.Id, order.Reference, dispute.Status, dispute.Reason);
        if (opened) await notify.DisputeOpened(order, dispute.Reason, amount, due);
    }

    // fills in the chargeback's evidence in Stripe from the ticket's paper trail, without submitting it,
    // so an admin can check it (and add files) in the dashboard before sending
    public async Task PrepareDisputeEvidence(TicketEvidenceDto ev, long adminId)
    {
        if (!Enabled) throw new PaymentUnavailableException();
        var order = await orders.Find(ev.Order.TrackingCode) ?? throw new OrderNotFoundException();
        if (order.DisputeId is null) throw new OrderValidationException("This ticket has no chargeback.");
        if (order.PayPalCaptureId is not null)
            throw new OrderValidationException("This ticket was paid with PayPal. Answer the dispute in PayPal's Resolution Center and attach this page as a PDF.");
        if (order.DisputeStatus is "won" or "lost" or "under_review" or "warning_under_review" or "warning_closed")
            throw new OrderValidationException("Stripe isn't taking evidence for this chargeback any more.");

        var text = DisputeEvidenceText.Build(ev);
        try
        {
            await new DisputeService(Client).UpdateAsync(order.DisputeId, new DisputeUpdateOptions
            {
                Submit = false,
                Evidence = new DisputeEvidenceOptions
                {
                    CustomerName = order.BillingName ?? ev.Agreement?.SignedName ?? order.CustomerName,
                    CustomerEmailAddress = order.BillingEmail ?? ev.BuyerEmail,
                    CustomerPurchaseIp = text.PurchaseIp,
                    ProductDescription = text.Product,
                    ServiceDate = text.ServiceDate,
                    AccessActivityLog = text.ActivityLog,
                    RefundPolicyDisclosure = text.RefundPolicy,
                    UncategorizedText = text.Summary,
                },
            });
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Stripe refused the evidence for dispute {DisputeId}", order.DisputeId);
            throw new OrderValidationException($"Stripe didn't take the evidence: {ex.StripeError?.Message ?? ex.Message}");
        }
        await evidence.Record(order.Id, TicketEventKinds.EvidencePrepared,
            $"Filled in the evidence for chargeback {order.DisputeId} in Stripe (not submitted)", TicketEvidenceService.AdminRole, adminId);
    }
}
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
}

// takes payment for orders through Stripe Checkout; order rows are changed only through OrderService
public class PaymentService(
    IConfiguration config,
    Microsoft.Extensions.Options.IOptions<StripeOptions> options,
    OrderService orders,
    CatalogService catalog,
    ILogger<PaymentService> logger)
{
    private readonly StripeOptions opt = options.Value;

    public bool Enabled => !string.IsNullOrWhiteSpace(opt.SecretKey);

    private StripeClient Client => new(opt.SecretKey);

    // returns the URL of a Stripe Checkout page for an order that still needs paying
    public async Task<string> StartCheckout(Guid trackingCode, bool acceptPolicy, string requestOrigin)
    {
        if (!Enabled) throw new PaymentUnavailableException();

        var order = await orders.Find(trackingCode)
            ?? throw new OrderNotFoundException();
        if (order.Status != OrderStatus.AwaitingPayment)
            throw new OrderValidationException("This order doesn't need paying.");
        // paying makes the ticket a binding agreement, so the payer has to accept the policy first
        if (!acceptPolicy)
            throw new OrderValidationException("Please read and accept the service policy before paying.");
        await orders.RecordPolicyAcceptance(order.Id);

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
        }

        var amount = (long)Math.Round(order.QuotedPrice * 100m);
        if (amount < 50) throw new OrderValidationException("Orders under $0.50 can't be paid by card.");

        var service = await catalog.Get(order.ServiceId);
        var origin = (config["App:PublicUrl"] ?? requestOrigin).TrimEnd('/');
        var code = order.TrackingCode.ToString();
        var session = await sessions.CreateAsync(new SessionCreateOptions
        {
            Mode = "payment",
            ClientReferenceId = code,
            Metadata = new Dictionary<string, string> { ["tracking_code"] = code },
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
                            Name = service is null ? "Coaching" : $"{service.Game}: {service.Name}",
                            Description = order.DiscountPercent > 0
                                ? $"{OrderService.Describe(order)}, {order.DiscountPercent:0.##}% returning-customer discount (ticket {order.Reference})"
                                : $"{OrderService.Describe(order)} (ticket {order.Reference})",
                        },
                    },
                },
            ],
            SuccessUrl = $"{origin}/track/{code}?paid=1",
            CancelUrl = $"{origin}/track/{code}",
        });
        await orders.SetCheckoutSession(order.Id, session.Id);
        return session.Url;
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
                if (evt.Data.Object is Session session) await ApplySession(session);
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
        var left = order.QuotedPrice - order.RefundedAmount;
        if (left <= 0) throw new OrderValidationException("This ticket is already fully refunded.");
        if (amount <= 0) throw new OrderValidationException("Enter an amount to refund.");
        if (amount > left)
            throw new OrderValidationException($"You can refund at most {left:0.00} on this ticket.");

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
        logger.LogInformation("User {AdminId} refunded {Amount} on ticket {Reference} (refund {RefundId}, cancelled {Cancel})",
            adminId, amount, order.Reference, refund.Id, cancel);
    }

    private async Task ApplySession(Session session)
    {
        if (session.PaymentStatus != "paid") return;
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
            logger.LogInformation("Order {TrackingCode} paid through Stripe session {SessionId}", trackingCode, session.Id);
        else if (order.Status != OrderStatus.AwaitingPayment && order.StripeCheckoutSessionId != session.Id)
            // a second session was paid for an order that was already paid; needs a refund in Stripe
            logger.LogWarning("Order {TrackingCode} was paid again by Stripe session {SessionId}; refund it in the Stripe dashboard",
                trackingCode, session.Id);
    }
}

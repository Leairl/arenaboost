using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.Extensions.Options;

namespace ArenaBoost.Server.Services;

// PayPal and Venmo payments for tickets. Stripe can't take either for a US business, so the money goes to the site's PayPal
// account, and PayoutService pays the coaches from there.
public class PayPalService(
    IPayPalGateway paypal,
    IOptions<PayPalOptions> options,
    IOptions<StripeOptions> stripe,
    PaymentService payments,
    OrderService orders,
    CatalogService catalog,
    TicketEvidenceService evidence,
    NotificationService notify,
    PayoutService payouts,
    ILogger<PayPalService> logger)
{
    // how long a payment may be under way before a check may conclude that it never happened
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(2);

    private const string Unsure = "We couldn't confirm your payment with PayPal yet. Don't pay again: this page updates when we know, usually within 10 minutes.";

    // what the browser needs to show the buttons; no client id means PayPal is off
    public PayPalConfigDto Config() => new()
    {
        ClientId = paypal.Enabled ? options.Value.ClientId : null,
        Sandbox = options.Value.Sandbox,
        PriceLimit = stripe.Value.LargeOrderAmount > 0 ? stripe.Value.LargeOrderAmount : null,
    };

    // the customer pressed a PayPal or Venmo button: same checks and signature as for the card, then an order at PayPal
    public async Task<string> Start(StartCheckoutRequest request)
    {
        if (!paypal.Enabled) throw new PaymentUnavailableException();
        await Sync(request.TrackingCode);
        var order = await payments.CheckBeforePaying(request);
        if (orders.PayByBank(order))
            throw new OrderValidationException("Tickets this size are paid by bank. Use the bank payment button.");
        var service = await catalog.Get(order.ServiceId);
        string id;
        try
        {
            id = await paypal.CreateOrder(order.TrackingCode, order.Reference,
                OrderService.PaymentItem(order, service), OrderService.PaymentLabel(order, service), order.QuotedPrice);
        }
        catch (PayPalException ex)
        {
            logger.LogError(ex, "PayPal didn't open an order for ticket {Reference}", order.Reference);
            throw new OrderValidationException("PayPal isn't available right now. Try again in a few minutes, or pay by card.");
        }
        await evidence.Record(order.Id, TicketEventKinds.CheckoutStarted,
            $"Ticked two boxes, accepting the service policy and the cancellation and refund policy (version {ServicePolicy.Version}), and opened PayPal order {id} for {order.QuotedPrice:0.00} USD",
            TicketEvidenceService.CustomerRole);
        return id;
    }

    // the customer approved it at PayPal: take the money. False when they should pick another way to pay at PayPal
    public async Task<bool> Capture(Guid trackingCode, string payPalOrderId)
    {
        if (!paypal.Enabled) throw new PaymentUnavailableException();
        var order = await orders.Find(trackingCode) ?? throw new OrderNotFoundException();
        PayPalOrder theirs;
        try { theirs = await paypal.GetOrder(payPalOrderId); }
        catch (PayPalException ex)
        {
            logger.LogWarning(ex, "Couldn't read PayPal order {PayPalOrderId}", payPalOrderId);
            throw new OrderValidationException("PayPal didn't answer, so you haven't been charged. Try again.");
        }
        // the order id comes from the browser: it has to be this ticket's, at today's price
        if (!Matches(order, theirs)) throw new OrderValidationException("That PayPal payment doesn't match this ticket. Refresh the page and try again.");
        if (order.PaidAt is not null && order.PayPalOrderId == payPalOrderId) return true;

        // close the card page first, so the ticket can't be paid both ways, and hold the ticket while the money moves
        if (!await orders.ClaimForPayPal(order.Id, payPalOrderId))
            throw new OrderValidationException("This ticket is already paid, or a payment is on its way. Refresh the page.");
        try
        {
            if (!await payments.CloseCheckout(order))
            {
                await orders.ReleasePayPal(order.Id, payPalOrderId);
                throw new OrderValidationException("A card or bank payment for this ticket is already on its way, so PayPal wasn't charged. Refresh the page.");
            }
        }
        catch (Exception ex) when (ex is not OrderValidationException)
        {
            await orders.ReleasePayPal(order.Id, payPalOrderId);
            throw;
        }

        PayPalCapture result;
        try { result = await paypal.Capture(payPalOrderId); }
        catch (PayPalException ex) when (ex.Status == HttpStatusCode.Unauthorized) { result = PayPalCapture.Refused; }
        catch (PayPalException ex)
        {
            // it may have gone through: the hold stays until the webhook or the next check says so
            logger.LogError(ex, "No clear answer from PayPal for ticket {Reference}, order {PayPalOrderId}", order.Reference, payPalOrderId);
            throw new OrderValidationException(Unsure);
        }
        if (result != PayPalCapture.Taken)
        {
            await orders.ReleasePayPal(order.Id, payPalOrderId);
            if (result == PayPalCapture.TryAnotherMethod) return false;
            throw new OrderValidationException("PayPal didn't accept the payment, so you haven't been charged. Try again, or pay by card.");
        }
        try { theirs = await paypal.GetOrder(payPalOrderId); }
        catch (PayPalException ex)
        {
            logger.LogError(ex, "PayPal took payment for ticket {Reference}, but order {PayPalOrderId} couldn't be read", order.Reference, payPalOrderId);
            throw new OrderValidationException(Unsure);
        }
        await Apply(order, theirs, mayRelease: true);
        if ((await orders.Find(trackingCode))!.PayPalClaimedAt is null)
            throw new OrderValidationException("PayPal declined the payment, so you haven't been charged. Try another way to pay.");
        return true;
    }

    // settles a payment that was left hanging: a lost connection, or one PayPal is still reviewing
    public async Task Sync(Guid trackingCode)
    {
        if (!paypal.Enabled || await orders.Find(trackingCode) is not { } order) return;
        if (order is not { Status: OrderStatus.AwaitingPayment, PayPalClaimedAt: { } since, PayPalOrderId: { } id }) return;
        try { await Apply(order, await paypal.GetOrder(id), mayRelease: since < DateTimeOffset.UtcNow - Patience); }
        catch (PayPalException ex) { logger.LogWarning(ex, "Couldn't check PayPal order {PayPalOrderId}", id); }
    }

    public async Task SyncAll()
    {
        if (!paypal.Enabled) return;
        foreach (var code in await orders.WaitingOnPayPal()) await Sync(code);
    }

    private static bool Matches(Order order, PayPalOrder theirs) =>
        Guid.TryParse(theirs.CustomId, out var code) && code == order.TrackingCode
        && theirs.Amount == Math.Round(order.QuotedPrice, 2) && theirs.Currency == "USD";

    private async Task Apply(Order order, PayPalOrder theirs, bool mayRelease)
    {
        if (!Matches(order, theirs))
        {
            logger.LogError("PayPal order {PayPalOrderId} doesn't match ticket {Reference}; not opening it", theirs.Id, order.Reference);
            return;
        }
        switch (theirs.CaptureStatus)
        {
            case "COMPLETED":
                if (await orders.MarkPaidByPayPal(order.TrackingCode, theirs.Id, theirs.CaptureId!))
                {
                    logger.LogInformation("Ticket {Reference} paid through PayPal ({CaptureId})", order.Reference, theirs.CaptureId);
                    var method = theirs.Method == "venmo" ? "venmo" : "paypal";
                    await payments.AfterPaid(order, new PaymentDetails(theirs.PayerName, theirs.PayerEmail, method, null, null, null, null),
                        $"Paid {theirs.Amount:0.00} USD with {(method == "venmo" ? "Venmo" : "PayPal")} (PayPal payment {theirs.CaptureId}): " +
                        $"payer {theirs.PayerName ?? "not given"}, email {theirs.PayerEmail ?? "not given"}", TicketEvidenceService.PayPalRole);
                }
                else if ((await orders.Find(order.TrackingCode))?.PayPalCaptureId != theirs.CaptureId)
                    logger.LogError("Ticket {Reference} was already paid or cancelled when PayPal payment {CaptureId} arrived; refund it at PayPal",
                        order.Reference, theirs.CaptureId);
                break;
            case "PENDING":
                // PayPal is reviewing it (an eCheck, for example): the hold stays, and its webhook or a later check settles it
                logger.LogInformation("PayPal is still reviewing the payment for ticket {Reference}", order.Reference);
                break;
            default:
                // declined, or never taken
                if (!mayRelease) break;
                await orders.ReleasePayPal(order.Id, theirs.Id);
                await evidence.Record(order.Id, TicketEventKinds.PaymentFailed, $"The payment for PayPal order {theirs.Id} didn't go through",
                    TicketEvidenceService.PayPalRole);
                break;
        }
    }

    public async Task Refund(Guid trackingCode, decimal amount, bool cancel, long? adminId)
    {
        if (!paypal.Enabled) throw new PaymentUnavailableException();
        var order = await orders.Find(trackingCode) ?? throw new OrderNotFoundException();
        if (order.PayPalCaptureId is null) throw new OrderValidationException("This ticket wasn't paid through PayPal.");
        amount = Math.Round(amount, 2);
        PaymentService.CheckRefund(order, amount);
        string id, status;
        try
        {
            // the same refund asked twice (double click, retry) is made only once
            (id, status) = await paypal.Refund(order.PayPalCaptureId, amount, $"Refund for ticket {order.Reference}",
                $"refund-{order.Id}-{order.RefundedAmount:0.00}-{amount:0.00}");
        }
        catch (PayPalException ex)
        {
            logger.LogWarning(ex, "PayPal didn't refund {Amount} for ticket {Reference}", amount, order.Reference);
            throw new OrderValidationException(ex.Status is null
                ? "PayPal didn't answer, so the refund may or may not have gone through. Check the payment at PayPal before you try again."
                : $"PayPal couldn't refund it: {ex.Message}");
        }
        if (status is "FAILED" or "CANCELLED") throw new OrderValidationException("PayPal couldn't refund it. Try it in your PayPal account.");
        await orders.RecordRefund(order.Id, amount, id, cancel);
        await evidence.Record(order.Id, TicketEventKinds.Refunded,
            $"Refunded {amount:0.00} through PayPal (refund {id}){(cancel ? " and cancelled the ticket" : "")}", TicketEvidenceService.AdminRole, adminId);
        logger.LogInformation("User {AdminId} refunded {Amount} on ticket {Reference} through PayPal ({RefundId})", adminId, amount, order.Reference, id);
    }

    // false when PayPal didn't send it
    public async Task<bool> HandleWebhook(string body, IHeaderDictionary headers)
    {
        if (!await paypal.IsFromPayPal(body, headers)) return false;
        var evt = JsonNode.Parse(body);
        var type = (string?)evt?["event_type"] ?? "";
        var resource = evt?["resource"];
        if (type.StartsWith("PAYMENT.CAPTURE.") && Guid.TryParse((string?)resource?["custom_id"], out var code)) await Sync(code);
        else if (type.StartsWith("PAYMENT.PAYOUTS-ITEM.") && (string?)resource?["payout_batch_id"] is { } batch) await payouts.CheckPayPal(batch);
        else if (type.StartsWith("CUSTOMER.DISPUTE.") && resource is not null) await ApplyDispute(resource, type == "CUSTOMER.DISPUTE.CREATED");
        return true;
    }

    // recorded with the same words as a Stripe chargeback, so payouts, refunds and the admin pages treat it alike
    private async Task ApplyDispute(JsonNode d, bool opened)
    {
        var id = (string?)d["dispute_id"] ?? "";
        var payment = (string?)d["disputed_transactions"]?[0]?["seller_transaction_id"];
        if (payment is null || await orders.FindByPayPalCapture(payment) is not { } order)
        {
            logger.LogWarning("PayPal dispute {DisputeId} is for a payment that isn't a ticket ({Payment})", id, payment);
            return;
        }
        var status = (string?)d["status"] switch
        {
            "RESOLVED" => (string?)d["dispute_outcome"]?["outcome_code"] is "RESOLVED_BUYER_FAVOUR" or "ACCEPTED" ? "lost" : "won",
            "OPEN" or "WAITING_FOR_SELLER_RESPONSE" => "needs_response",
            _ => "under_review",
        };
        var reason = ((string?)d["reason"] ?? "not given").ToLowerInvariant();
        var amount = decimal.TryParse((string?)d["dispute_amount"]?["value"], NumberStyles.Number, CultureInfo.InvariantCulture, out var a) ? a : order.QuotedPrice;
        DateTimeOffset? due = DateTimeOffset.TryParse((string?)d["seller_response_due_date"], CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var by) ? by : null;
        await orders.RecordDispute(order.Id, id, status, reason, amount, due);
        await evidence.Record(order.Id, TicketEventKinds.Dispute, $"PayPal dispute {id}: {status}, reason {reason}, {amount:0.00} USD", TicketEvidenceService.PayPalRole);
        if (opened) await notify.DisputeOpened(order, reason, amount, due);
    }
}

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.Extensions.Options;

namespace ArenaBoost.Server.Services;

public class PayPalOptions
{
    // from the app at developer.paypal.com; PayPal and Venmo are hidden while either is empty
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    // the webhook's ID from the same app; without it PayPal's webhook calls are refused
    public string WebhookId { get; set; } = "";
    // pay coaches and advertisers through PayPal Payouts. PayPal has to approve the account for that first
    public bool Payouts { get; set; }
    // true for sandbox keys (pretend money)
    public bool Sandbox { get; set; }
}

// a PayPal order as PayPal has it. Method is "paypal" or "venmo"
public record PayPalOrder(string Id, string Status, string? CustomId, decimal Amount, string? Currency,
    string? CaptureId, string? CaptureStatus, string? Method, string? PayerName, string? PayerEmail);

public enum PayPalCapture { Taken, TryAnotherMethod, Refused }

// one person's part of a ticket, sent to their PayPal or Venmo
public record PayPalPayoutRequest(string Key, long PayoutId, long AmountCents, PayPalPayoutWallet Wallet, string SendTo, string Note);

public enum PayPalPayoutProgress { OnItsWay, Unclaimed, Arrived, Failed }

// Error is PayPal's code, Message its explanation; only when it failed
public record PayPalPayoutState(PayPalPayoutProgress Progress, string? Id = null, string? Error = null, string? Message = null)
{
    public bool NotEnoughMoney => PayPalException.IsLowBalance(Error);
}

// PayPal answered with an error, or not at all (Status is null: whatever was asked may have happened)
public class PayPalException(string message, HttpStatusCode? status = null, string? name = null) : Exception(message)
{
    public static bool IsLowBalance(string? name) => name?.Contains("INSUFFICIENT_FUNDS") == true || name?.Contains("NEGATIVE_BALANCE") == true;
    // PayPal's code for it
    public string? Name { get; } = name;
    public HttpStatusCode? Status { get; } = status;
}

// the calls to PayPal's REST API, behind an interface so tests don't reach PayPal
public interface IPayPalGateway
{
    bool Enabled { get; }
    // PayPal is on and lets the site send payouts
    bool PayoutsEnabled { get; }
    Task<string> CreateOrder(Guid trackingCode, string reference, string item, string description, decimal amount);
    // what the payment came to after PayPal's fee; null while PayPal has no settled figures for it
    Task<ChargeMoney?> GetMoney(string orderId, string captureId);
    // the payout batch's id. Asking again with the same key gives the batch already made instead of paying twice
    Task<string> SendPayout(PayPalPayoutRequest request);
    Task<PayPalPayoutState> GetPayout(string batchId);
    Task<PayPalOrder> GetOrder(string orderId);
    Task<PayPalCapture> Capture(string orderId);
    // the refund's id and status
    Task<(string Id, string Status)> Refund(string captureId, decimal amount, string note, string key);
    Task<bool> IsFromPayPal(string body, IHeaderDictionary headers);
}

public class PayPalGateway(HttpClient http, IOptions<PayPalOptions> options, ILogger<PayPalGateway> logger) : IPayPalGateway
{
    private readonly PayPalOptions opt = options.Value;
    private string Host => opt.Sandbox ? "https://api-m.sandbox.paypal.com" : "https://api-m.paypal.com";

    public bool Enabled => opt.ClientId.Length > 0 && opt.ClientSecret.Length > 0;

    public bool PayoutsEnabled => Enabled && opt.Payouts;

    // the name, description and number show in the business's PayPal activity and on the customer's receipt
    public async Task<string> CreateOrder(Guid trackingCode, string reference, string item, string description, decimal amount)
    {
        var price = new { currency_code = "USD", value = Money(amount) };
        var (_, body) = await Send(HttpMethod.Post, "/v2/checkout/orders", new
        {
            intent = "CAPTURE",
            purchase_units = new[]
            {
                new
                {
                    custom_id = trackingCode.ToString(),
                    // PayPal refuses a second payment with the same invoice number
                    invoice_id = $"ConquestCoaching-{reference}",
                    description = Cut(description),
                    amount = new { price.currency_code, price.value, breakdown = new { item_total = price } },
                    items = new[] { new { name = Cut(item), quantity = "1", unit_amount = price } },
                },
            },
            application_context = new { brand_name = "ConquestCoaching", shipping_preference = "NO_SHIPPING", user_action = "PAY_NOW" },
        });
        return (string?)body?["id"] ?? throw new PayPalException("PayPal sent no order id.");
    }

    public async Task<PayPalOrder> GetOrder(string orderId)
    {
        var (_, body) = await Send(HttpMethod.Get, $"/v2/checkout/orders/{Uri.EscapeDataString(orderId)}");
        var unit = body?["purchase_units"]?[0];
        var capture = unit?["payments"]?["captures"]?[0];
        var source = body?["payment_source"] as JsonObject;
        var method = source?.Select(p => p.Key).FirstOrDefault();
        var payer = body?["payer"] ?? (method is null ? null : source![method]);
        var name = $"{(string?)payer?["name"]?["given_name"]} {(string?)payer?["name"]?["surname"]}".Trim();
        return new PayPalOrder(orderId, (string?)body?["status"] ?? "", (string?)unit?["custom_id"],
            decimal.TryParse((string?)unit?["amount"]?["value"], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : 0,
            (string?)unit?["amount"]?["currency_code"], (string?)capture?["id"], (string?)capture?["status"], method,
            name.Length == 0 ? null : name, (string?)payer?["email_address"]);
    }

    public async Task<PayPalCapture> Capture(string orderId)
    {
        var (status, body) = await Send(HttpMethod.Post, $"/v2/checkout/orders/{Uri.EscapeDataString(orderId)}/capture", new { }, allowRefusal: true);
        if (status is >= HttpStatusCode.OK and < HttpStatusCode.MultipleChoices) return PayPalCapture.Taken;
        var issue = (string?)body?["details"]?[0]?["issue"];
        logger.LogWarning("PayPal didn't take payment for order {OrderId}: {Issue} (debug id {DebugId})", orderId, issue, (string?)body?["debug_id"]);
        return issue switch
        {
            "ORDER_ALREADY_CAPTURED" => PayPalCapture.Taken,
            "INSTRUMENT_DECLINED" => PayPalCapture.TryAnotherMethod,
            _ => PayPalCapture.Refused,
        };
    }

    public async Task<(string Id, string Status)> Refund(string captureId, decimal amount, string note, string key)
    {
        var (_, body) = await Send(HttpMethod.Post, $"/v2/payments/captures/{Uri.EscapeDataString(captureId)}/refund",
            new { amount = new { currency_code = "USD", value = Money(amount) }, note_to_payer = note }, key: key);
        return ((string?)body?["id"] ?? throw new PayPalException("PayPal sent no refund id."), (string?)body["status"] ?? "");
    }

    public async Task<ChargeMoney?> GetMoney(string orderId, string captureId)
    {
        var (_, body) = await Send(HttpMethod.Get, $"/v2/payments/captures/{Uri.EscapeDataString(captureId)}");
        var parts = body?["seller_receivable_breakdown"];
        if (Cents(parts?["gross_amount"]) is not { } gross || Cents(parts?["net_amount"]) is not { } net
            || (string?)body?["status"] is not ("COMPLETED" or "PARTIALLY_REFUNDED" or "REFUNDED")) return null;
        long refunded = 0;
        // refunds made on PayPal's own site aren't on the ticket
        if ((string?)body["status"] == "REFUNDED") refunded = gross;
        else if ((string?)body["status"] == "PARTIALLY_REFUNDED")
        {
            var (_, order) = await Send(HttpMethod.Get, $"/v2/checkout/orders/{Uri.EscapeDataString(orderId)}");
            refunded = (order?["purchase_units"]?[0]?["payments"]?["refunds"] as JsonArray)?
                .Where(r => (string?)r?["status"] is not ("CANCELLED" or "FAILED")).Sum(r => Cents(r?["amount"]) ?? 0) ?? 0;
        }
        // in the account's own currency: without a conversion the net amount is what arrived
        return new ChargeMoney(captureId, gross, Cents(parts?["paypal_fee"]) ?? gross - net, net,
            (string?)parts?["net_amount"]?["currency_code"] ?? "", null, refunded);
    }

    public async Task<string> SendPayout(PayPalPayoutRequest r)
    {
        // a Venmo phone is stored as 555-123-4567 and a username with its @
        var type = r.SendTo.StartsWith('@') ? "USER_HANDLE" : r.SendTo.Contains('@') ? "EMAIL" : "PHONE";
        var (status, body) = await Send(HttpMethod.Post, "/v1/payments/payouts", new
        {
            sender_batch_header = new { sender_batch_id = r.Key, email_subject = "You've been paid by ConquestCoaching", email_message = r.Note },
            items = new[]
            {
                new
                {
                    recipient_type = type, amount = new { currency = "USD", value = Money(r.AmountCents / 100m) }, note = r.Note,
                    sender_item_id = r.PayoutId.ToString(CultureInfo.InvariantCulture), receiver = r.SendTo,
                    recipient_wallet = r.Wallet == PayPalPayoutWallet.Venmo ? "Venmo" : "PayPal",
                },
            },
        }, allowRefusal: true);
        if (status < HttpStatusCode.MultipleChoices)
            // accepted, whatever the answer looks like: never read as a no
            return (string?)body?["batch_header"]?["payout_batch_id"] ?? throw new PayPalException("PayPal sent no payout id.");
        if (IsDuplicate(body))
            return BatchIn(body) ?? throw new PayPalException("PayPal already has this payout but didn't say which.");
        throw Error(status, body);
    }

    // "Batch with given sender_batch_id already exists", with a link to that batch
    private static bool IsDuplicate(JsonNode? body) => (body?["details"] as JsonArray)?.Any(d =>
        ((string?)d?["field"] ?? "").Contains("sender_batch_id", StringComparison.OrdinalIgnoreCase)
        && ((string?)d?["issue"] ?? (string?)d?["description"] ?? "").Contains("already", StringComparison.OrdinalIgnoreCase)) == true
        || ((string?)body?["name"] ?? "").Contains("DUPLICATE", StringComparison.OrdinalIgnoreCase)
        || ((string?)body?["message"] ?? "").Contains("already exists", StringComparison.OrdinalIgnoreCase);

    private static string? BatchIn(JsonNode? body)
    {
        var links = (body?["links"] as JsonArray ?? []).Concat((body?["details"] as JsonArray ?? []).SelectMany(d => d?["link"] as JsonArray ?? d?["links"] as JsonArray ?? []));
        const string path = "/v1/payments/payouts/";
        foreach (var link in links)
            if ((string?)link?["href"] is { } href && href.IndexOf(path, StringComparison.Ordinal) is >= 0 and var at)
                return href[(at + path.Length)..].Split('?', '/')[0];
        return null;
    }

    public async Task<PayPalPayoutState> GetPayout(string batchId)
    {
        var (_, body) = await Send(HttpMethod.Get, $"/v1/payments/payouts/{Uri.EscapeDataString(batchId)}");
        var item = (body?["items"] as JsonArray)?.FirstOrDefault();
        var id = (string?)item?["transaction_id"] ?? (string?)item?["payout_item_id"];
        var errors = item?["errors"] is JsonArray list ? list.FirstOrDefault() : item?["errors"];
        errors ??= body?["batch_header"]?["errors"] is JsonArray more ? more.FirstOrDefault() : body?["batch_header"]?["errors"];
        var status = (string?)item?["transaction_status"];
        var batch = (string?)body?["batch_header"]?["batch_status"];
        return status switch
        {
            "SUCCESS" => new(PayPalPayoutProgress.Arrived, id),
            "UNCLAIMED" => new(PayPalPayoutProgress.Unclaimed, id),
            "FAILED" or "RETURNED" or "BLOCKED" or "REFUNDED" or "REVERSED" or "DENIED" => Failed(status),
            // PENDING, ONHOLD, or no item yet
            _ when batch is "DENIED" or "CANCELED" => Failed(batch),
            _ => new(PayPalPayoutProgress.OnItsWay, id),
        };
        PayPalPayoutState Failed(string what) => new(PayPalPayoutProgress.Failed, id, (string?)errors?["name"] ?? what, (string?)errors?["message"]);
    }

    // asks PayPal whether it sent this. The event goes back exactly as it came: written out again, the check fails
    public async Task<bool> IsFromPayPal(string body, IHeaderDictionary headers)
    {
        if (opt.WebhookId.Length == 0) throw new PaymentUnavailableException();
        try { JsonDocument.Parse(body).Dispose(); }
        catch (JsonException) { return false; }
        string H(string name) => JsonSerializer.Serialize(headers[name].ToString());
        var json = $$"""
            {"auth_algo":{{H("PAYPAL-AUTH-ALGO")}},"cert_url":{{H("PAYPAL-CERT-URL")}},"transmission_id":{{H("PAYPAL-TRANSMISSION-ID")}},"transmission_sig":{{H("PAYPAL-TRANSMISSION-SIG")}},"transmission_time":{{H("PAYPAL-TRANSMISSION-TIME")}},"webhook_id":{{JsonSerializer.Serialize(opt.WebhookId)}},"webhook_event":{{body}}}
            """;
        var (status, answer) = await Send(HttpMethod.Post, "/v1/notifications/verify-webhook-signature", rawJson: json, allowRefusal: true);
        return status == HttpStatusCode.OK && (string?)answer?["verification_status"] == "SUCCESS";
    }

    // at most what PayPal takes, never cutting an emoji in half
    private static string Cut(string text) => text.Length <= 127 ? text : text[..(char.IsHighSurrogate(text[126]) ? 126 : 127)];

    private static long? Cents(JsonNode? money) =>
        decimal.TryParse((string?)money?["value"], NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? PayoutSplit.Cents(value) : null;

    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    private async Task<(HttpStatusCode Status, JsonNode? Body)> Send(HttpMethod method, string path, object? content = null,
        string? rawJson = null, string? key = null, bool allowRefusal = false)
    {
        if (!Enabled) throw new PaymentUnavailableException();
        var request = new HttpRequestMessage(method, Host + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Token());
        if (key is not null) request.Headers.Add("PayPal-Request-Id", key);
        if ((rawJson ?? (content is null ? null : JsonSerializer.Serialize(content))) is { } json)
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        var (status, body) = await Read(request);
        if (status < HttpStatusCode.MultipleChoices || (allowRefusal && status < HttpStatusCode.InternalServerError)) return (status, body);
        throw Error(status, body);
    }

    private static PayPalException Error(HttpStatusCode status, JsonNode? body)
    {
        var detail = (body?["details"] as JsonArray)?.FirstOrDefault();
        return new((string?)detail?["description"] ?? (string?)body?["message"] ?? $"PayPal answered {(int)status}.", status,
            $"{(string?)body?["name"]} {(string?)detail?["issue"]}".Trim());
    }

    private async Task<string> Token()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Host + "/v1/oauth2/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{opt.ClientId}:{opt.ClientSecret}")));
        var (status, body) = await Read(request);
        if (status == HttpStatusCode.OK && (string?)body?["access_token"] is { } token) return token;
        logger.LogError("PayPal refused the site's keys ({Status}). Check PayPal__ClientId, PayPal__ClientSecret and PayPal__Sandbox", (int)status);
        // nothing was asked of PayPal yet, so this is a plain no
        throw new PayPalException("PayPal isn't available right now.", HttpStatusCode.Unauthorized);
    }

    private async Task<(HttpStatusCode, JsonNode?)> Read(HttpRequestMessage request)
    {
        try
        {
            using var response = await http.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();
            return (response.StatusCode, text.Length == 0 ? null : JsonNode.Parse(text));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new PayPalException($"No clear answer from PayPal: {ex.Message}");
        }
    }
}

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    // true for sandbox keys (pretend money)
    public bool Sandbox { get; set; }
}

// a PayPal order as PayPal has it. Method is "paypal" or "venmo"
public record PayPalOrder(string Id, string Status, string? CustomId, decimal Amount, string? Currency,
    string? CaptureId, string? CaptureStatus, string? Method, string? PayerName, string? PayerEmail);

public enum PayPalCapture { Taken, TryAnotherMethod, Refused }

// PayPal answered with an error, or not at all (Status is null: whatever was asked may have happened)
public class PayPalException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
}

// the calls to PayPal's REST API, behind an interface so tests don't reach PayPal
public interface IPayPalGateway
{
    bool Enabled { get; }
    Task<string> CreateOrder(Guid trackingCode, string reference, string description, decimal amount);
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

    public async Task<string> CreateOrder(Guid trackingCode, string reference, string description, decimal amount)
    {
        var (_, body) = await Send(HttpMethod.Post, "/v2/checkout/orders", new
        {
            intent = "CAPTURE",
            purchase_units = new[]
            {
                new
                {
                    custom_id = trackingCode.ToString(),
                    // PayPal refuses a second payment with the same invoice number
                    invoice_id = reference,
                    description = description.Length > 127 ? description[..127] : description,
                    amount = new { currency_code = "USD", value = Money(amount) },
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
        throw new PayPalException((string?)body?["details"]?[0]?["description"] ?? (string?)body?["message"] ?? $"PayPal answered {(int)status}.", status);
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

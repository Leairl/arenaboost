using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArenaBoost.Server.Tests;

// paying a ticket with PayPal or Venmo
[Collection(AppCollection.Name)]
public class PayPalTests : IDisposable
{
    private const string Character = "https://worldofwarcraft.blizzard.com/en-us/character/us/stormrage/brannoc";
    private readonly AppFactory app;

    public PayPalTests(AppFactory app)
    {
        this.app = app;
        app.PayPal.Reset();
    }

    public void Dispose() => app.PayPal.Enabled = false;

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<Order> Row(Guid code) => Db(db => db.Orders.AsNoTracking().SingleAsync(o => o.TrackingCode == code));

    private async Task<(HttpClient Http, StartCheckoutRequest Request)> Placed(int hours = 2)
    {
        var buyer = await TestPlayer.Create(app);
        var serviceId = await Db(db => db.Services.Where(s => s.Name == "2v2 Hourly").Select(s => s.Id).SingleAsync());
        var ticket = await TestPlayer.Read<OrderStatusDto>(await buyer.Http.PostAsJsonAsync("/api/Order/Place",
            new PlaceOrderRequest { ServiceId = serviceId, Hours = hours, CurrentRating = 1800, DiscordId = "buyer", CharacterUrl = Character }, TestPlayer.Json));
        var agreement = await TestPlayer.Read<AgreementDto>(await buyer.Http.GetAsync($"/api/Order/Agreement?trackingCode={ticket.TrackingCode}"));
        return (buyer.Http, new StartCheckoutRequest
        {
            TrackingCode = ticket.TrackingCode, AcceptPolicy = true, AcceptRefunds = true,
            SignedName = "Jamie Customer", AgreementSha256 = agreement.TextSha256,
        });
    }

    private static Task<HttpResponseMessage> Start(HttpClient http, StartCheckoutRequest request) =>
        http.PostAsJsonAsync("/api/Payment/StartPayPal", request, TestPlayer.Json);

    private static async Task<string> Started(HttpClient http, StartCheckoutRequest request) =>
        (await TestPlayer.Read<PayPalOrderDto>(await Start(http, request))).OrderId;

    private static Task<HttpResponseMessage> Capture(HttpClient http, Guid code, string orderId) =>
        http.PostAsJsonAsync("/api/Payment/CapturePayPal", new CapturePayPalRequest { TrackingCode = code, OrderId = orderId }, TestPlayer.Json);

    private static async Task<string> Refusal(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private async Task<HttpResponseMessage> Webhook(string type, object resource, string signature = "good")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/Payment/PayPalWebhook")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { event_type = type, resource }), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("PAYPAL-TRANSMISSION-SIG", signature);
        return await app.CreateClient().SendAsync(request);
    }

    private async Task<TestPlayer> Admin()
    {
        var admin = await TestPlayer.Create(app);
        await app.GiveRole(admin, RoleNames.Admin);
        return admin;
    }

    [Theory]
    [InlineData("paypal")]
    [InlineData("venmo")]
    public async Task Approving_it_pays_the_ticket(string method)
    {
        app.PayPal.Method = method;
        var (http, request) = await Placed();
        var id = await Started(http, request);
        Assert.False((await TestPlayer.Read<PayPalResultDto>(await Capture(http, request.TrackingCode, id))).TryAnotherMethod);

        var row = await Row(request.TrackingCode);
        Assert.Equal(OrderStatus.Open, row.Status);
        Assert.Equal(app.PayPal.Order(id).CaptureId, row.PayPalCaptureId);
        Assert.Null(row.StripePaymentIntentId);
        Assert.Null(row.PaymentProcessingAt);
        Assert.Equal(method, row.PaymentMethodType);
        Assert.Equal("Jamie Customer", row.BillingName);
        Assert.NotNull((await TestPlayer.Read<AgreementDto>(await http.GetAsync($"/api/Order/Agreement?trackingCode={request.TrackingCode}"))).SignedAt);

        // asked again (a double click): still one payment
        Assert.True((await Capture(http, request.TrackingCode, id)).IsSuccessStatusCode);
        Assert.Equal(1, app.PayPal.Captures);
        Assert.Contains("doesn't need paying", await Refusal(await Start(http, request)));
    }

    [Fact]
    public async Task It_needs_the_same_boxes_and_signature_as_a_card()
    {
        var (http, r) = await Placed();
        r.AcceptPolicy = false;
        Assert.Contains("service policy", await Refusal(await Start(http, r)));
        (r.AcceptPolicy, r.AcceptRefunds) = (true, false);
        Assert.Contains("refund policy", await Refusal(await Start(http, r)));
        (r.AcceptRefunds, r.SignedName) = (true, "Jamie");
        Assert.Contains("full name", await Refusal(await Start(http, r)));
    }

    [Fact]
    public async Task Big_tickets_are_paid_by_bank()
    {
        var (http, request) = await Placed(hours: 20);
        Assert.Contains("paid by bank", await Refusal(await Start(http, request)));
    }

    // the order id comes from the browser, so a cheaper or someone else's one mustn't open this ticket
    [Fact]
    public async Task Another_tickets_payment_or_price_is_refused()
    {
        var (http, request) = await Placed();
        var (otherHttp, other) = await Placed();
        var id = await Started(http, request);
        Assert.Contains("doesn't match", await Refusal(await Capture(http, request.TrackingCode, await Started(otherHttp, other))));
        app.PayPal.Change(id, o => o with { Amount = 1m });
        Assert.Contains("doesn't match", await Refusal(await Capture(http, request.TrackingCode, id)));
        app.PayPal.Change(id, o => o with { Amount = 50m, Currency = "MXN" });
        Assert.Contains("doesn't match", await Refusal(await Capture(http, request.TrackingCode, id)));
        Assert.Equal(0, app.PayPal.Captures);
        Assert.Equal(OrderStatus.AwaitingPayment, (await Row(request.TrackingCode)).Status);
    }

    [Fact]
    public async Task Two_windows_pay_once()
    {
        var (http, request) = await Placed();
        var ids = new[] { await Started(http, request), await Started(http, request) };
        await Task.WhenAll(ids.Select(id => Capture(http, request.TrackingCode, id)));
        Assert.Equal(1, app.PayPal.Captures);
        Assert.Equal(OrderStatus.Open, (await Row(request.TrackingCode)).Status);
    }

    [Theory]
    [InlineData(CaptureFault.InstrumentDeclined)]
    [InlineData(CaptureFault.Refused)]
    [InlineData(CaptureFault.Declined)]
    public async Task A_refused_payment_can_be_tried_again(CaptureFault fault)
    {
        var (http, request) = await Placed();
        var id = await Started(http, request);
        app.PayPal.Fault = fault;
        var response = await Capture(http, request.TrackingCode, id);
        if (fault == CaptureFault.InstrumentDeclined) Assert.True((await TestPlayer.Read<PayPalResultDto>(response)).TryAnotherMethod);
        else Assert.Contains("haven't been charged", await Refusal(response));
        var row = await Row(request.TrackingCode);
        Assert.Equal(OrderStatus.AwaitingPayment, row.Status);
        Assert.Null(row.PaymentProcessingAt);

        app.PayPal.Fault = CaptureFault.None;
        Assert.True((await Capture(http, request.TrackingCode, await Started(http, request))).IsSuccessStatusCode);
        Assert.Equal(OrderStatus.Open, (await Row(request.TrackingCode)).Status);
    }

    // the money may have moved, so the ticket stays held until PayPal says
    [Fact]
    public async Task A_lost_answer_is_settled_later()
    {
        var (http, request) = await Placed();
        var id = await Started(http, request);
        app.PayPal.Fault = CaptureFault.LostAnswer;
        Assert.Contains("Don't pay again", await Refusal(await Capture(http, request.TrackingCode, id)));
        Assert.NotNull((await Row(request.TrackingCode)).PayPalClaimedAt);

        using (var scope = app.Services.CreateScope()) await scope.ServiceProvider.GetRequiredService<PayPalService>().SyncAll();
        Assert.Equal(OrderStatus.Open, (await Row(request.TrackingCode)).Status);
    }

    [Fact]
    public async Task A_payment_that_never_happened_is_let_go_after_a_while()
    {
        var (http, request) = await Placed();
        var id = await Started(http, request);
        async Task Hold(TimeSpan ago) => await Db(db => db.Orders.Where(o => o.TrackingCode == request.TrackingCode).ExecuteUpdateAsync(u => u
            .SetProperty(o => o.PayPalOrderId, id).SetProperty(o => o.PayPalClaimedAt, DateTimeOffset.UtcNow - ago)
            .SetProperty(o => o.PaymentProcessingAt, DateTimeOffset.UtcNow - ago)));
        await Hold(TimeSpan.Zero);
        Assert.True((await TestPlayer.Read<OrderStatusDto>(await http.PostAsync($"/api/Payment/Confirm?trackingCode={request.TrackingCode}", null))).PayPalPending);
        await Hold(TimeSpan.FromMinutes(5));
        Assert.False((await TestPlayer.Read<OrderStatusDto>(await http.PostAsync($"/api/Payment/Confirm?trackingCode={request.TrackingCode}", null))).PayPalPending);
        Assert.Equal(0, app.PayPal.Captures);
    }

    [Fact]
    public async Task A_payment_under_review_opens_the_ticket_when_the_webhook_says_so()
    {
        var (http, request) = await Placed();
        var id = await Started(http, request);
        app.PayPal.Fault = CaptureFault.Pending;
        await Capture(http, request.TrackingCode, id);
        Assert.Contains("still going through", await Refusal(await Start(http, request)));

        app.PayPal.Change(id, o => o with { CaptureStatus = "COMPLETED" });
        var resource = new { custom_id = request.TrackingCode.ToString() };
        Assert.Equal(HttpStatusCode.BadRequest, (await Webhook("PAYMENT.CAPTURE.COMPLETED", resource, "forged")).StatusCode);
        Assert.Equal(OrderStatus.AwaitingPayment, (await Row(request.TrackingCode)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Webhook("PAYMENT.CAPTURE.COMPLETED", resource)).StatusCode);
        Assert.Equal(OrderStatus.Open, (await Row(request.TrackingCode)).Status);
    }

    [Fact]
    public async Task An_admin_can_refund_it()
    {
        var (http, request) = await Placed();
        await Capture(http, request.TrackingCode, await Started(http, request));
        Assert.True((await http.PostAsJsonAsync("/api/Order/RequestRefund",
            new { request.TrackingCode, Reason = "My coach couldn't make our sessions" }, TestPlayer.Json)).IsSuccessStatusCode);
        var admin = await Admin();
        Task<HttpResponseMessage> Refund(decimal amount, bool cancel) => admin.Http.PostAsJsonAsync("/api/Admin/RefundOrder",
            new { request.TrackingCode, Amount = amount, Cancel = cancel }, TestPlayer.Json);
        Assert.Contains("at most 50.00", await Refusal(await Refund(51m, false)));
        Assert.True((await Refund(20m, false)).IsSuccessStatusCode);
        Assert.True((await Refund(30m, true)).IsSuccessStatusCode);
        Assert.Equal([20m, 30m], app.PayPal.Refunds.Order());
        var row = await Row(request.TrackingCode);
        Assert.Equal((50m, OrderStatus.Cancelled), (row.RefundedAmount, row.Status));
    }

    [Fact]
    public async Task A_dispute_marks_the_ticket_and_blocks_completing_it()
    {
        var (http, request) = await Placed();
        await Capture(http, request.TrackingCode, await Started(http, request));
        var capture = (await Row(request.TrackingCode)).PayPalCaptureId;
        object Dispute(string status, string? outcome = null) => new
        {
            dispute_id = $"PP-D-{capture}", reason = "MERCHANDISE_OR_SERVICE_NOT_RECEIVED", status,
            dispute_amount = new { currency_code = "USD", value = "50.00" },
            disputed_transactions = new[] { new { seller_transaction_id = capture } },
            dispute_outcome = outcome is null ? null : new { outcome_code = outcome },
        };
        Assert.Equal(HttpStatusCode.OK, (await Webhook("CUSTOMER.DISPUTE.CREATED", Dispute("OPEN"))).StatusCode);
        Assert.Equal("needs_response", (await Row(request.TrackingCode)).DisputeStatus);
        await Db(db => db.Orders.Where(o => o.TrackingCode == request.TrackingCode).ExecuteUpdateAsync(u => u.SetProperty(o => o.Status, OrderStatus.InProgress)));
        var admin = await Admin();
        await Db(async db =>
        {
            var row = await db.Orders.SingleAsync(o => o.TrackingCode == request.TrackingCode);
            var coach = await app.UserId(admin);
            row.BoosterId = coach;
            db.TicketSessions.Add(new TicketSession { OrderId = row.Id, CoachId = coach, HeldAt = DateTimeOffset.UtcNow.AddHours(-2), Minutes = 60, Summary = "Openers", CreatedAt = DateTimeOffset.UtcNow });
            return await db.SaveChangesAsync();
        });
        Task<HttpResponseMessage> Complete() => admin.Http.PostAsJsonAsync("/api/Admin/CompleteOrder", new { request.TrackingCode }, TestPlayer.Json);
        Assert.Contains("PayPal dispute", await Refusal(await Complete()));

        await Webhook("CUSTOMER.DISPUTE.RESOLVED", Dispute("RESOLVED", "RESOLVED_SELLER_FAVOUR"));
        Assert.Equal("won", (await Row(request.TrackingCode)).DisputeStatus);
        Assert.True((await Complete()).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Without_keys_it_is_hidden_and_refused()
    {
        var (http, request) = await Placed();
        Assert.Equal("test-client", (await TestPlayer.Read<PayPalConfigDto>(await http.GetAsync("/api/Payment/PayPalConfig"))).ClientId);
        app.PayPal.Enabled = false;
        Assert.Null((await TestPlayer.Read<PayPalConfigDto>(await http.GetAsync("/api/Payment/PayPalConfig"))).ClientId);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Start(http, request)).StatusCode);
    }
}

// what actually goes to PayPal, and how its answers are read
public class PayPalGatewayTests
{
    private class Answers(Func<HttpRequestMessage, string, (HttpStatusCode, string)> answer) : HttpMessageHandler
    {
        public List<(string Url, string Body, string? Key)> Sent { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            if (request.RequestUri!.AbsolutePath == "/v1/oauth2/token")
                return new(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"T"}""") };
            Assert.Equal("Bearer T", request.Headers.Authorization!.ToString());
            Sent.Add((request.RequestUri.ToString(), body, request.Headers.TryGetValues("PayPal-Request-Id", out var k) ? k.Single() : null));
            var (status, text) = answer(request, body);
            return new(status) { Content = new StringContent(text) };
        }
    }

    private static (PayPalGateway, Answers) Make(HttpStatusCode status, string text)
    {
        var answers = new Answers((_, _) => (status, text));
        return (new PayPalGateway(new HttpClient(answers), Options.Create(new PayPalOptions
            { ClientId = "id", ClientSecret = "secret", WebhookId = "WH-1", Sandbox = true }), NullLogger<PayPalGateway>.Instance), answers);
    }

    [Fact]
    public async Task An_order_asks_for_the_exact_price_in_dollars()
    {
        var (gateway, answers) = Make(HttpStatusCode.Created, """{"id":"5O190127TN364715T"}""");
        var code = Guid.NewGuid();
        Assert.Equal("5O190127TN364715T", await gateway.CreateOrder(code, "AB12CD", "ConquestCoaching: " + new string('x', 200), "ConquestCoaching ticket AB12CD: 2v2 Hourly", 47.5m));
        var (url, body, _) = Assert.Single(answers.Sent);
        Assert.Equal("https://api-m.sandbox.paypal.com/v2/checkout/orders", url);
        var unit = JsonDocument.Parse(body).RootElement.GetProperty("purchase_units")[0];
        Assert.Equal(("47.50", "USD"), (unit.GetProperty("amount").GetProperty("value").GetString(), unit.GetProperty("amount").GetProperty("currency_code").GetString()));
        Assert.Equal("47.50", unit.GetProperty("amount").GetProperty("breakdown").GetProperty("item_total").GetProperty("value").GetString());
        var item = Assert.Single(unit.GetProperty("items").EnumerateArray());
        Assert.StartsWith("ConquestCoaching: xx", item.GetProperty("name").GetString());
        Assert.Equal((127, "1"), (item.GetProperty("name").GetString()!.Length, item.GetProperty("quantity").GetString()));
        Assert.Equal("ConquestCoaching ticket AB12CD: 2v2 Hourly", unit.GetProperty("description").GetString());
        Assert.Equal((code.ToString(), "ConquestCoaching-AB12CD"), (unit.GetProperty("custom_id").GetString(), unit.GetProperty("invoice_id").GetString()));
    }

    [Fact]
    public async Task A_paid_order_is_read()
    {
        var (gateway, _) = Make(HttpStatusCode.OK, """
            {"id":"O1","status":"COMPLETED","payment_source":{"venmo":{"email_address":"v@example.com","name":{"given_name":"Jamie","surname":"Customer"}}},
             "purchase_units":[{"custom_id":"c","amount":{"currency_code":"USD","value":"50.00"},"payments":{"captures":[{"id":"C1","status":"COMPLETED"}]}}]}
            """);
        Assert.Equal(new PayPalOrder("O1", "COMPLETED", "c", 50m, "USD", "C1", "COMPLETED", "venmo", "Jamie Customer", "v@example.com"), await gateway.GetOrder("O1"));
    }

    private static readonly PayPalPayoutRequest Payout = new("payout-AB12CD-7-v1", 7, 4650, PayPalPayoutWallet.Venmo, "@jamie-p", "ConquestCoaching ticket AB12CD, coach payout");

    [Theory]
    [InlineData("@jamie-p", PayPalPayoutWallet.Venmo, "USER_HANDLE", "@jamie-p", "Venmo")]
    [InlineData("555-123-4567", PayPalPayoutWallet.Venmo, "PHONE", "555-123-4567", "Venmo")]
    [InlineData("j@example.com", PayPalPayoutWallet.PayPal, "EMAIL", "j@example.com", "PayPal")]
    public async Task A_payout_says_who_what_and_why(string sendTo, PayPalPayoutWallet wallet, string type, string receiver, string sentWallet)
    {
        var (gateway, answers) = Make(HttpStatusCode.Created, """{"batch_header":{"payout_batch_id":"B1","batch_status":"PENDING"}}""");
        Assert.Equal("B1", await gateway.SendPayout(Payout with { SendTo = sendTo, Wallet = wallet }));
        var (url, body, _) = Assert.Single(answers.Sent);
        Assert.Equal("https://api-m.sandbox.paypal.com/v1/payments/payouts", url);
        var root = JsonDocument.Parse(body).RootElement;
        Assert.Equal("payout-AB12CD-7-v1", root.GetProperty("sender_batch_header").GetProperty("sender_batch_id").GetString());
        var item = Assert.Single(root.GetProperty("items").EnumerateArray());
        string? Text(string name) => item.GetProperty(name).GetString();
        Assert.Equal((type, receiver, sentWallet, "7", Payout.Note), (Text("recipient_type"), Text("receiver"), Text("recipient_wallet"), Text("sender_item_id"), Text("note")));
        Assert.Equal(("46.50", "USD"), (item.GetProperty("amount").GetProperty("value").GetString(), item.GetProperty("amount").GetProperty("currency").GetString()));
    }

    [Fact]
    public async Task The_same_payout_asked_twice_gives_the_first_batch()
    {
        var (gateway, _) = Make(HttpStatusCode.BadRequest, """
            {"name":"USER_BUSINESS_ERROR","message":"User business error.","details":[{"field":"SENDER_BATCH_ID","location":"body","issue":"Batch with given sender_batch_id already exists"}],
             "links":[{"href":"https://api-m.sandbox.paypal.com/v1/payments/payouts/CQMWKDQF5GFLL","rel":"self","method":"GET"}]}
            """);
        Assert.Equal("CQMWKDQF5GFLL", await gateway.SendPayout(Payout));
        // a duplicate we can't trace isn't a no
        (gateway, _) = Make(HttpStatusCode.BadRequest, """{"message":"Batch with given sender_batch_id already exists"}""");
        Assert.Null((await Assert.ThrowsAsync<PayPalException>(() => gateway.SendPayout(Payout))).Status);
        // nor is an accepted one with an answer we can't read
        (gateway, _) = Make(HttpStatusCode.Created, "{}");
        Assert.Null((await Assert.ThrowsAsync<PayPalException>(() => gateway.SendPayout(Payout))).Status);
        (gateway, _) = Make(HttpStatusCode.UnprocessableEntity, """{"name":"INSUFFICIENT_FUNDS","message":"Sender does not have sufficient funds. Please add funds and retry."}""");
        var no = await Assert.ThrowsAsync<PayPalException>(() => gateway.SendPayout(Payout));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "INSUFFICIENT_FUNDS"), (no.Status, no.Name));
    }

    [Theory]
    [InlineData("SUCCESS", "SUCCESS", PayPalPayoutProgress.Arrived)]
    [InlineData("SUCCESS", "UNCLAIMED", PayPalPayoutProgress.Unclaimed)]
    [InlineData("SUCCESS", "RETURNED", PayPalPayoutProgress.Failed)]
    [InlineData("PROCESSING", "ONHOLD", PayPalPayoutProgress.OnItsWay)]
    [InlineData("PENDING", null, PayPalPayoutProgress.OnItsWay)]
    [InlineData("DENIED", null, PayPalPayoutProgress.Failed)]
    public async Task A_payouts_progress_is_read(string batch, string? item, PayPalPayoutProgress expected)
    {
        var items = item is null ? "[]" : $$$"""[{"payout_item_id":"I1","transaction_status":"{{{item}}}","errors":{"name":"INSUFFICIENT_FUNDS","message":"m"}}]""";
        var (gateway, _) = Make(HttpStatusCode.OK, "{\"batch_header\":{\"batch_status\":\"" + batch + "\"},\"items\":" + items + "}");
        var state = await gateway.GetPayout("B1");
        Assert.Equal(expected, state.Progress);
        if (item == "RETURNED") Assert.True(state.NotEnoughMoney);
    }

    [Theory]
    [InlineData("COMPLETED", 0)]
    [InlineData("PARTIALLY_REFUNDED", 1500)]
    [InlineData("REFUNDED", 5000)]
    public async Task The_fee_and_refunds_are_read(string status, long refunded)
    {
        var answers = new Answers((r, _) => (HttpStatusCode.OK, r.RequestUri!.AbsolutePath.Contains("captures")
            ? $$$"""{"status":"{{{status}}}","seller_receivable_breakdown":{"gross_amount":{"currency_code":"USD","value":"50.00"},"paypal_fee":{"currency_code":"USD","value":"2.24"},"net_amount":{"currency_code":"USD","value":"47.76"} } }"""
            : """{"purchase_units":[{"payments":{"refunds":[{"status":"COMPLETED","amount":{"value":"10.00"}},{"status":"PENDING","amount":{"value":"5.00"}},{"status":"FAILED","amount":{"value":"9.00"}}]}}]}"""));
        var gateway = new PayPalGateway(new HttpClient(answers), Options.Create(new PayPalOptions { ClientId = "id", ClientSecret = "s" }), NullLogger<PayPalGateway>.Instance);
        Assert.Equal(new ChargeMoney("C1", 5000, 224, 4776, "USD", null, refunded), await gateway.GetMoney("O1", "C1"));
    }

    [Fact]
    public async Task A_payment_without_figures_yet_has_none()
    {
        var (gateway, _) = Make(HttpStatusCode.OK, """{"status":"PENDING"}""");
        Assert.Null(await gateway.GetMoney("O1", "C1"));
    }

    [Theory]
    [InlineData(422, "INSTRUMENT_DECLINED", PayPalCapture.TryAnotherMethod)]
    [InlineData(422, "ORDER_ALREADY_CAPTURED", PayPalCapture.Taken)]
    [InlineData(422, "DUPLICATE_INVOICE_ID", PayPalCapture.Refused)]
    public async Task Refused_captures_are_told_apart(int status, string issue, PayPalCapture expected)
    {
        var (gateway, _) = Make((HttpStatusCode)status, $$"""{"details":[{"issue":"{{issue}}"}]}""");
        Assert.Equal(expected, await gateway.Capture("O1"));
    }

    // a server error says nothing about whether the money moved
    [Fact]
    public async Task A_server_error_is_unclear()
    {
        var (gateway, _) = Make(HttpStatusCode.BadGateway, "<html>");
        Assert.Null((await Assert.ThrowsAsync<PayPalException>(() => gateway.Capture("O1"))).Status);
        (gateway, _) = Make(HttpStatusCode.InternalServerError, "{}");
        Assert.Equal(HttpStatusCode.InternalServerError, (await Assert.ThrowsAsync<PayPalException>(() => gateway.Capture("O1"))).Status);
    }

    [Fact]
    public async Task A_webhook_is_sent_back_for_checking_exactly_as_it_came()
    {
        var (gateway, answers) = Make(HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");
        const string raw = """{"event_type":"X",  "resource":{"value":"1.50","n":1.0}}""";
        Assert.True(await gateway.IsFromPayPal(raw, new HeaderDictionary { ["PAYPAL-TRANSMISSION-ID"] = "t" }));
        Assert.Contains(raw, Assert.Single(answers.Sent).Body);
        Assert.Contains("\"webhook_id\":\"WH-1\"", answers.Sent[0].Body);
        Assert.False(await gateway.IsFromPayPal("not json", new HeaderDictionary()));
        (gateway, _) = Make(HttpStatusCode.OK, """{"verification_status":"FAILURE"}""");
        Assert.False(await gateway.IsFromPayPal(raw, new HeaderDictionary()));
    }
}

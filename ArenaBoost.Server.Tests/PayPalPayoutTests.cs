using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// tickets paid with PayPal or Venmo are paid out there too, each part exactly once. Stripe is off throughout
[Collection(AppCollection.Name)]
public sealed class PayPalPayoutTests : IDisposable
{
    private readonly AppFactory app;

    public PayPalPayoutTests(AppFactory app)
    {
        this.app = app;
        app.Stripe.Reset();
        app.PayPal.Reset();
        app.PayPal.Payouts = true;
    }

    public void Dispose()
    {
        app.PayPal.Reset();
        app.PayPal.Enabled = false;
    }

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<TestPlayer> Player(string role)
    {
        var p = await TestPlayer.Create(app);
        await app.GiveRole(p, role);
        return p;
    }

    private static Task<HttpResponseMessage> Save(TestPlayer who, PayPalPayoutWallet? wallet, string? sendTo, bool keep = false) =>
        who.Http.PostAsJsonAsync("/api/Payout/SavePayPal", new SavePayPalPayoutRequest { Wallet = wallet, SendTo = sendTo, KeepInBusiness = keep }, TestPlayer.Json);

    private async Task<(TestPlayer Player, long Id)> Payee(string role = RoleNames.Coach, bool ready = true)
    {
        var p = await Player(role);
        if (ready) Assert.True((await Save(p, PayPalPayoutWallet.PayPal, $"{p.Name}@example.com".Replace(" ", ""))).IsSuccessStatusCode);
        return (p, await app.UserId(p));
    }

    private sealed record Ticket(long Id, Guid Code, string Reference, string Capture);

    // paid $100 with PayPal ($4 fee): the site keeps 15% of 96
    private async Task<Ticket> Paid(long coach, long? second = null, long? referrer = null, Action<Order>? change = null, bool session = true)
    {
        var order = new Order
        {
            TrackingCode = Guid.NewGuid(), Reference = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), CustomerName = "Casey", DiscordId = "casey",
            CoachCount = second is null ? 1 : 2, BoosterId = coach, SecondCoachId = second, AdvertiserId = referrer, Hours = 2, QuotedPrice = 100, ListPrice = 100,
            Status = OrderStatus.InProgress, PayPalOrderId = $"O{Guid.NewGuid():N}"[..17], PayPalCaptureId = $"C{Guid.NewGuid():N}"[..17],
            PaidAt = DateTimeOffset.UtcNow.AddDays(-1), CreatedAt = DateTimeOffset.UtcNow.AddDays(-1), UpdatedAt = DateTimeOffset.UtcNow,
        };
        change?.Invoke(order);
        await Db(async db =>
        {
            order.ServiceId = await db.Services.Where(s => s.Name == "2v2 Hourly").Select(s => s.Id).FirstAsync();
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            if (session)
                db.TicketSessions.Add(new TicketSession { OrderId = order.Id, CoachId = coach, OtherCoachId = second, HeldAt = DateTimeOffset.UtcNow.AddHours(-5), Minutes = 60, Summary = "Openers", CreatedAt = DateTimeOffset.UtcNow });
            return await db.SaveChangesAsync();
        });
        app.PayPal.SetMoney(order.PayPalCaptureId!, new ChargeMoney(order.PayPalCaptureId!, 10000, 400, 9600, "USD", null));
        return new Ticket(order.Id, order.TrackingCode, order.Reference, order.PayPalCaptureId!);
    }

    private static Task<HttpResponseMessage> Post(TestPlayer admin, string action, Ticket t) =>
        admin.Http.PostAsJsonAsync($"/api/Admin/{action}", new TicketActionRequest { TrackingCode = t.Code }, TestPlayer.Json);

    private static async Task<AdminOrderDto> Complete(TestPlayer admin, Ticket t) => await TestPlayer.Read<AdminOrderDto>(await Post(admin, "CompleteOrder", t));

    private static Task<HttpResponseMessage> Settle(TestPlayer admin, long id) =>
        admin.Http.PostAsJsonAsync("/api/Admin/SettlePayout", new SettlePayoutRequest { PayoutId = id }, TestPlayer.Json);

    private Task<List<TicketPayout>> Rows(Ticket t) => Db(db => db.TicketPayouts.AsNoTracking().Where(p => p.OrderId == t.Id).OrderBy(p => p.Slot).ToListAsync());
    private async Task<TicketPayout> Row(Ticket t) => Assert.Single(await Rows(t));

    private Task<int> AgeClaims(Ticket t) => Db(db => db.TicketPayouts.Where(p => p.OrderId == t.Id && p.Status == PayoutStatus.Processing)
        .ExecuteUpdateAsync(x => x.SetProperty(p => p.ClaimedAt, DateTimeOffset.UtcNow.AddMinutes(-11))));

    private async Task Pass()
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PayoutService>().PayAllWaiting(CancellationToken.None);
    }

    private Task<int> SentEvents(Ticket t) => Db(db => db.TicketEvents.CountAsync(e => e.OrderId == t.Id && e.Kind == TicketEventKinds.PayoutSent));

    private List<PayPalPayoutRequest> SentFor(Ticket t) => app.PayPal.Sent.Where(s => s.Key.Contains(t.Reference)).ToList();

    [Fact]
    public async Task Everyone_is_paid_when_paypal_says_the_money_arrived()
    {
        var admin = await Player(RoleNames.Admin);
        var (a, b, r) = (await Payee(), await Payee(), await Payee(RoleNames.Advertiser));
        var t = await Paid(a.Id, b.Id, r.Id);
        var dto = await Complete(admin, t);
        Assert.Equal((OrderStatus.Completed, true), (dto.Status, dto.PaysOut));
        Assert.Equal((100m, 4m, 96m, 0m), (dto.Money!.Gross, dto.Money.Fee, dto.Money.Net, dto.Money.Refunded));
        // 10% to the advertiser, 15% kept, the rest halved
        Assert.Equal([960L, 3600L, 3600L], (await Rows(t)).Select(p => p.AmountCents));
        Assert.All(await Rows(t), p => Assert.Equal(PayoutStatus.Processing, p.Status));
        Assert.Equal(3, SentFor(t).Count);
        Assert.Contains(SentFor(t), s => s.Note == $"ConquestCoaching ticket {t.Reference}, coach payout");
        Assert.Equal(0, await SentEvents(t));

        // on its way: nothing is sent again, and an admin can't pay it by hand too
        await AgeClaims(t);
        await Pass();
        Assert.Equal(3, app.PayPal.PayoutAsks);
        Assert.Equal(HttpStatusCode.BadRequest, (await Settle(admin, (await Rows(t))[0].Id)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, "RemoveOrder", t)).StatusCode);

        foreach (var p in await Rows(t)) app.PayPal.SetPayout(p.PayPalBatchId!, new(PayPalPayoutProgress.Arrived, $"TX{p.Id}"));
        await Pass();
        await Pass();
        Assert.All(await Rows(t), p => Assert.Equal((PayoutStatus.Paid, $"TX{p.Id}"), (p.Status, p.PayPalPayoutId)));
        Assert.Equal(3, await SentEvents(t));
    }

    [Fact]
    public async Task The_webhook_settles_it_sooner()
    {
        var admin = await Player(RoleNames.Admin);
        var t = await Paid((await Payee()).Id);
        await Complete(admin, t);
        var batch = (await Row(t)).PayPalBatchId!;
        app.PayPal.SetPayout(batch, new(PayPalPayoutProgress.Arrived, $"TX-{batch}"));
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/Payment/PayPalWebhook")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { event_type = "PAYMENT.PAYOUTS-ITEM.SUCCEEDED", resource = new { payout_batch_id = batch } }), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("PAYPAL-TRANSMISSION-SIG", "good");
        Assert.True((await app.CreateClient().SendAsync(request)).IsSuccessStatusCode);
        Assert.Equal(PayoutStatus.Paid, (await Row(t)).Status);
    }

    [Fact]
    public async Task The_owners_part_stays_in_the_business_account()
    {
        var owner = await Player(RoleNames.Admin);
        Assert.True((await TestPlayer.Read<PayoutsDto>(await Save(owner, null, null, keep: true))).PayPal.KeepInBusiness);
        var t = await Paid(await app.UserId(owner), change: o => o.CustomTitle = "Five sessions");
        app.PayPal.Payouts = false;
        var dto = await Complete(owner, t);
        var p = Assert.Single(dto.Payouts!);
        Assert.Equal((PayoutStatus.KeptInBusiness, 96m), (p.Status, p.Amount));
        Assert.NotNull(p.PaidAt);
        await Pass();
        Assert.Equal(0, app.PayPal.PayoutAsks);
        Assert.True((await Post(owner, "RemoveOrder", t)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Only_admins_can_keep_it_in_the_business_and_only_while_they_are_one()
    {
        var coach = await Player(RoleNames.Coach);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(coach, null, null, keep: true)).StatusCode);
        var (admin, once) = (await Player(RoleNames.Admin), await Player(RoleNames.Admin));
        await Save(once, null, null, keep: true);
        await app.GiveRole(once, RoleNames.Coach);
        var t = await Paid(await app.UserId(once));
        await Complete(admin, t);
        Assert.Equal(PayoutStatus.Pending, (await Row(t)).Status);
        Assert.False((await TestPlayer.Read<PayoutsDto>(await once.Http.GetAsync("/api/Payout/Mine"))).PayPal.KeepInBusiness);
    }

    [Fact]
    public async Task Until_paypal_allows_payouts_an_admin_pays_by_hand()
    {
        app.PayPal.Payouts = false;
        var admin = await Player(RoleNames.Admin);
        var t = await Paid((await Payee()).Id);
        var p = Assert.Single((await Complete(admin, t)).Payouts!);
        Assert.Equal(PayoutStatus.Pending, p.Status);
        Assert.Contains("Pay it yourself", p.Note);
        Assert.Contains("@example.com", p.SendTo);
        Assert.Equal(PayPalPayoutWallet.PayPal, p.Wallet);
        Assert.True((await Settle(admin, p.Id)).IsSuccessStatusCode);
        app.PayPal.Payouts = true;
        await Pass();
        Assert.Equal((PayoutStatus.PaidOutside, 0), ((await Row(t)).Status, app.PayPal.PayoutAsks));
    }

    [Fact]
    public async Task It_waits_until_they_say_where_to_send_it()
    {
        var admin = await Player(RoleNames.Admin);
        var (coach, id) = await Payee(ready: false);
        var t = await Paid(id);
        var dto = await Complete(admin, t);
        Assert.False(Assert.Single(dto.Payouts!).RecipientReady);
        Assert.True((await Save(coach, PayPalPayoutWallet.Venmo, "(555) 123-4567")).IsSuccessStatusCode);
        Assert.Equal((PayPalPayoutWallet.Venmo, "555-123-4567"), (Assert.Single(SentFor(t)).Wallet, SentFor(t)[0].SendTo));
    }

    // the money may have been sent: the same key is asked again, and nothing else can pay it meanwhile
    [Fact]
    public async Task A_lost_answer_never_pays_twice()
    {
        var admin = await Player(RoleNames.Admin);
        var (coach, id) = await Payee();
        var t = await Paid(id);
        app.PayPal.PayoutLost = true;
        await Complete(admin, t);
        var row = await Row(t);
        Assert.Equal((PayoutStatus.Processing, null), (row.Status, row.PayPalBatchId));
        Assert.Equal(HttpStatusCode.BadRequest, (await Settle(admin, row.Id)).StatusCode);

        // a new address, a refund request or a refusal in between doesn't let go of it either
        await Save(coach, PayPalPayoutWallet.Venmo, "@someone-else");
        app.PayPal.PayoutLost = false;
        app.PayPal.PayoutFault = new PayPalException("No funds", HttpStatusCode.UnprocessableEntity, "INSUFFICIENT_FUNDS");
        await AgeClaims(t);
        await Pass();
        Assert.Equal((PayoutStatus.Processing, 1), ((await Row(t)).Status, (await Row(t)).KeyVersion));
        app.PayPal.PayoutFault = null;
        await Db(db => db.Orders.Where(o => o.Id == t.Id).ExecuteUpdateAsync(x => x.SetProperty(o => o.RefundRequestStatus, RefundRequestStatus.Pending)));
        await AgeClaims(t);
        await Pass();
        Assert.Equal(PayoutStatus.Processing, (await Row(t)).Status);
        await Db(db => db.Orders.Where(o => o.Id == t.Id).ExecuteUpdateAsync(x => x.SetProperty(o => o.RefundRequestStatus, (RefundRequestStatus?)null)));
        await AgeClaims(t);
        await Pass();
        Assert.NotNull((await Row(t)).PayPalBatchId);
        Assert.Equal(PayPalPayoutWallet.PayPal, Assert.Single(SentFor(t)).Wallet);
    }

    // PayPal forgets keys after 30 days, so then only a person can settle it
    [Fact]
    public async Task An_old_unanswered_try_is_left_to_an_admin()
    {
        var admin = await Player(RoleNames.Admin);
        var t = await Paid((await Payee()).Id);
        app.PayPal.PayoutLost = true;
        await Complete(admin, t);
        await Db(db => db.TicketPayouts.Where(p => p.OrderId == t.Id).ExecuteUpdateAsync(x => x.SetProperty(p => p.PayPalTriedAt, DateTimeOffset.UtcNow.AddDays(-26))));
        await AgeClaims(t);
        await Pass();
        Assert.Equal(1, app.PayPal.PayoutAsks);
        Assert.Contains("PayPal activity", (await Row(t)).LastError);
        Assert.True((await Settle(admin, (await Row(t)).Id)).IsSuccessStatusCode);
    }

    // PayPal's balance is often moved to the bank; the payout just waits for money
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_low_balance_is_tried_again_quietly(bool atOnce)
    {
        var admin = await Player(RoleNames.Admin);
        var t = await Paid((await Payee()).Id);
        async Task Refuse()
        {
            if (!atOnce) app.PayPal.SetPayout((await Row(t)).PayPalBatchId!, new(PayPalPayoutProgress.Failed, null, "INSUFFICIENT_FUNDS", "Sender does not have sufficient funds."));
        }
        if (atOnce) app.PayPal.PayoutFault = new PayPalException("Sender does not have sufficient funds.", HttpStatusCode.UnprocessableEntity, "INSUFFICIENT_FUNDS");
        await Complete(admin, t);
        if (!atOnce)
        {
            await Refuse();
            await CheckNow(t);
        }
        var row = await Row(t);
        Assert.Equal((PayoutStatus.Pending, false, 2), (row.Status, row.Stopped, row.KeyVersion));
        Assert.Contains("balance is too low", row.LastError);
        var events = await Db(db => db.TicketEvents.CountAsync(e => e.OrderId == t.Id));

        if (atOnce) await Pass();
        app.PayPal.PayoutFault = null;
        Assert.Equal(events, await Db(db => db.TicketEvents.CountAsync(e => e.OrderId == t.Id)));
        await Pass();
        row = await Row(t);
        Assert.Equal(PayoutStatus.Processing, row.Status);
        app.PayPal.SetPayout(row.PayPalBatchId!, new(PayPalPayoutProgress.Arrived, $"TX-{row.PayPalBatchId}"));
        await Pass();
        Assert.Equal(PayoutStatus.Paid, (await Row(t)).Status);
        Assert.Equal(events + 1, await Db(db => db.TicketEvents.CountAsync(e => e.OrderId == t.Id)));
    }

    private async Task CheckNow(Ticket t)
    {
        var batch = (await Row(t)).PayPalBatchId!;
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PayoutService>().CheckPayPal(batch);
    }

    [Fact]
    public async Task An_undeliverable_payout_waits_for_a_person()
    {
        var admin = await Player(RoleNames.Admin);
        var (coach, id) = await Payee();
        var t = await Paid(id);
        await Complete(admin, t);
        var first = (await Row(t)).PayPalBatchId!;
        app.PayPal.SetPayout(first, new(PayPalPayoutProgress.Unclaimed, "I1"));
        await Pass();
        Assert.Equal(PayoutStatus.Processing, (await Row(t)).Status);
        Assert.Contains("nobody has claimed it", (await Row(t)).LastError);

        app.PayPal.SetPayout(first, new(PayPalPayoutProgress.Failed, "I1", "RETURNED", "Not claimed in 30 days."));
        await Pass();
        await Pass();
        var row = await Row(t);
        Assert.Equal((PayoutStatus.Pending, true, 1), (row.Status, row.Stopped, SentFor(t).Count));
        Assert.Contains("couldn't deliver", row.LastError);

        // the right address, and it goes out under a new key
        await Save(coach, PayPalPayoutWallet.PayPal, "right@example.com");
        Assert.Equal(["right@example.com"], SentFor(t).Skip(1).Select(s => s.SendTo));
        Assert.EndsWith("-v2", SentFor(t)[1].Key);
        // late news about the first batch changes nothing
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PayoutService>().CheckPayPal(first);
        Assert.Equal(PayoutStatus.Processing, (await Row(t)).Status);
    }

    [Fact]
    public async Task Refunds_and_disputes_hold_it_and_double_clicks_pay_once()
    {
        var admin = await Player(RoleNames.Admin);
        var t = await Paid((await Payee()).Id, change: o => o.RefundRequestStatus = RefundRequestStatus.Pending);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, "CompleteOrder", t)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, "CompleteOrder", await Paid((await Payee()).Id, session: false))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/Admin/SetOrderStatus",
            new { TrackingCode = t.Code, Status = "Completed" }, TestPlayer.Json)).StatusCode);
        await Db(db => db.Orders.Where(o => o.Id == t.Id).ExecuteUpdateAsync(x => x.SetProperty(o => o.RefundRequestStatus, (RefundRequestStatus?)null)));
        // part of it was refunded on PayPal's own site
        app.PayPal.SetMoney(t.Capture, new ChargeMoney(t.Capture, 10000, 400, 9600, "USD", null, 1600));
        var answers = await Task.WhenAll(Post(admin, "CompleteOrder", t), Post(admin, "CompleteOrder", t));
        Assert.Single(answers, a => a.IsSuccessStatusCode);
        Assert.Equal(6800, Assert.Single(SentFor(t)).AmountCents);

        // waiting for an address when the customer opens a dispute
        var (coach, id) = await Payee(ready: false);
        var held = await Paid(id);
        await Complete(admin, held);
        await Db(db => db.Orders.Where(o => o.Id == held.Id).ExecuteUpdateAsync(x => x.SetProperty(o => o.DisputeStatus, "needs_response")));
        await Save(coach, PayPalPayoutWallet.PayPal, "c@example.com");
        await Pass();
        Assert.Empty(SentFor(held));
        Assert.Contains("PayPal dispute", (await Row(held)).LastError);
    }

    [Theory]
    [InlineData(PayPalPayoutWallet.PayPal, " Jamie@Example.com ", "jamie@example.com")]
    [InlineData(PayPalPayoutWallet.Venmo, "+1 (555) 123-4567", "555-123-4567")]
    [InlineData(PayPalPayoutWallet.Venmo, "jamie-p", "@jamie-p")]
    [InlineData(PayPalPayoutWallet.Venmo, "j@example.com", "j@example.com")]
    [InlineData(PayPalPayoutWallet.PayPal, "@jamie-p", null)]
    [InlineData(PayPalPayoutWallet.PayPal, "", null)]
    [InlineData(PayPalPayoutWallet.Venmo, "12345", null)]
    [InlineData(PayPalPayoutWallet.Venmo, "+44 20 7946 0958", null)]
    [InlineData(null, "j@example.com", null)]
    public async Task Addresses_are_checked_and_tidied(PayPalPayoutWallet? wallet, string sendTo, string? saved)
    {
        var coach = await Player(RoleNames.Coach);
        var response = await Save(coach, wallet, sendTo);
        if (saved is null) { Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); return; }
        var dto = (await TestPlayer.Read<PayoutsDto>(response)).PayPal;
        Assert.Equal((wallet, saved, true, true, false), (dto.Wallet, dto.SendTo, dto.Enabled, dto.Automatic, dto.CanKeepInBusiness));
        dto = (await TestPlayer.Read<PayoutsDto>(await Save(coach, null, null))).PayPal;
        Assert.Equal((null, null), (dto.Wallet, dto.SendTo));
    }
}

using System.Net;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// the statement an admin sets beside the bank statement. Each test has a period of its own, long ago, so other tests' tickets aren't in it
[Collection(AppCollection.Name)]
public sealed class StatementTests : IDisposable
{
    private static int periods;
    private readonly AppFactory app;
    private readonly DateTimeOffset from = new DateTimeOffset(2020, 1, 6, 5, 0, 0, TimeSpan.Zero).AddDays(28 * Interlocked.Increment(ref periods));
    private DateTimeOffset To => from.AddDays(14);

    public StatementTests(AppFactory app)
    {
        this.app = app;
        app.Stripe.Reset();
    }

    public void Dispose() => app.Stripe.Reset();

    private async Task<TestPlayer> Player(string role)
    {
        var p = await TestPlayer.Create(app);
        await app.GiveRole(p, role);
        return p;
    }

    private static Task<HttpResponseMessage> Ask(TestPlayer who, DateTimeOffset from, DateTimeOffset to) =>
        who.Http.GetAsync($"/api/Statement/Get?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}");

    private async Task<StatementDto> Statement() =>
        await TestPlayer.Read<StatementDto>(await Ask(await Player(RoleNames.Admin), from, To));

    private async Task<Order> Paid(DateTimeOffset at, Action<Order>? change = null, params (DateTimeOffset At, string Detail)[] refunds)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = new Order
        {
            TrackingCode = Guid.NewGuid(), Reference = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), CustomerName = "Casey Customer", DiscordId = "casey",
            ServiceId = await db.Services.Where(s => s.Name == "2v2 Hourly").Select(s => s.Id).SingleAsync(), Hours = 3,
            QuotedPrice = 75, ListPrice = 75, BoosterEarning = 75, Status = OrderStatus.InProgress, PaidAt = at, CreatedAt = at, UpdatedAt = at,
        };
        change?.Invoke(order);
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        db.TicketEvents.AddRange(refunds.Select(r => new TicketEvent { OrderId = order.Id, Kind = TicketEventKinds.Refunded, Detail = r.Detail, ActorRole = "Admin", At = r.At }));
        await db.SaveChangesAsync();
        return order;
    }

    private static Action<Order> Card(string intent, long? fee = null) => o =>
    {
        (o.StripePaymentIntentId, o.PaymentMethodType) = (intent, "card");
        if (fee is { } f) (o.GrossCents, o.StripeFeeCents, o.NetCents) = (7500, f, 7500 - f);
    };

    [Fact]
    public async Task Only_admins_and_only_a_sensible_period()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await Ask(await Player(RoleNames.Coach), from, To)).StatusCode);
        var admin = await Player(RoleNames.Admin);
        Assert.Equal(HttpStatusCode.BadRequest, (await Ask(admin, from, from)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Ask(admin, To, from)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Ask(admin, from, from.AddDays(367))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.GetAsync("/api/Statement/Get")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Ask(admin, from, from.AddDays(366))).StatusCode);
    }

    [Fact]
    public async Task The_start_is_in_and_the_end_is_out()
    {
        await Paid(from.AddSeconds(-1));
        var first = await Paid(from);
        var last = await Paid(To.AddSeconds(-1));
        await Paid(To);
        Assert.Equal([first.Reference, last.Reference], (await Statement()).Lines.Select(l => l.Reference));
        // the page sends the admin's own time zone
        var local = await TestPlayer.Read<StatementDto>(await Ask(await Player(RoleNames.Admin), from.ToOffset(TimeSpan.FromHours(-5)), To.ToOffset(TimeSpan.FromHours(-5))));
        Assert.Equal(2, local.Lines.Count);
    }

    [Fact]
    public async Task Each_payment_says_what_was_sold_how_and_where_the_money_is()
    {
        var card = await Paid(from.AddDays(1), Card("pi_card", fee: 248));
        await Paid(from.AddDays(2), o => (o.StripePaymentIntentId, o.PaymentMethodType, o.RemovedAt) = ("pi_bank", "us_bank_account", DateTimeOffset.UtcNow));
        await Paid(from.AddDays(3), o =>
        {
            (o.PayPalCaptureId, o.PaymentMethodType) = ("CAPVENMO", "venmo");
            (o.CustomTitle, o.CustomDescription, o.Hours) = ("Three 2v2 coaching sessions", "Three one-hour sessions on positioning.", null);
        });
        await Paid(from.AddDays(4), o => o.PayPalCaptureId = "CAPPAYPAL");
        await Paid(from.AddDays(5));

        var s = await Statement();
        Assert.Equal(["Card", "Bank (ACH)", "Venmo", "PayPal", "Outside the site"], s.Lines.Select(l => l.Method));
        Assert.Equal(["Stripe", "Stripe", "PayPal", "PayPal", "Outside the site"], s.Lines.Select(l => l.Account));
        Assert.Equal(["pi_card", "pi_bank", "CAPVENMO", "CAPPAYPAL", null], s.Lines.Select(l => l.ProviderId));
        var first = s.Lines[0];
        Assert.Equal((card.Reference, "2v2 Hourly", "3 hours of live coaching, playing together", "Casey Customer"), (first.Reference, first.Service, first.Details, first.Person));
        Assert.Equal((75m, 2.48m, 72.52m), (first.Amount, first.Fee, first.Net));
        Assert.Equal(("Three 2v2 coaching sessions", "Three one-hour sessions on positioning."), (s.Lines[2].Service, s.Lines[2].Details));
        // not known, so empty and said
        Assert.All(s.Lines.Skip(1).Take(3), l => Assert.True(l.Fee is null && l.Net is null));
        Assert.Contains(s.Notes, n => n.Contains("fee isn't known yet for 3 payments"));
        Assert.Equal((0m, 75m), (s.Lines[4].Fee, s.Lines[4].Net));
    }

    [Fact]
    public async Task Stripe_is_asked_for_a_fee_that_isnt_stored()
    {
        app.Stripe.Enabled = true;
        app.Stripe.SetCharge("pi_open", new ChargeMoney("ch_open", 7500, 248, 7252, "usd", null));
        await Paid(from.AddDays(1), Card("pi_open"));
        await Paid(from.AddDays(2), Card("pi_unsettled"));
        var s = await Statement();
        Assert.Equal([2.48m, null], s.Lines.Select(l => l.Fee));
        Assert.Contains(s.Notes, n => n.Contains("fee isn't known yet for 1 payment "));
        Assert.Equal(150m - 2.48m, Assert.Single(s.Totals).Net);
    }

    [Fact]
    public async Task Every_refund_is_a_line_on_its_own_day()
    {
        await Paid(from.AddDays(-20), o => { Card("pi_r", 248)(o); (o.RefundedAmount, o.RefundedAt) = (30m, from.AddDays(3)); },
            (from.AddDays(-1), "Refunded 5.00 through Stripe (refund re_1)"),
            (from.AddDays(2), "Refunded 10.00 through Stripe (refund re_2)"),
            (from.AddDays(3), "Refunded 15.00 through Stripe (refund re_3) and cancelled the ticket"));
        var s = await Statement();
        Assert.All(s.Lines, l => Assert.Equal(StatementLineKind.Refund, l.Kind));
        Assert.Equal([("re_2", -10m), ("re_3", -15m)], s.Lines.Select(l => (l.ProviderId!, l.Amount)));
        var total = Assert.Single(s.Totals);
        Assert.Equal((0m, 25m, -25m), (total.Payments, total.Refunds, total.Net));
    }

    [Fact]
    public async Task A_refund_without_its_own_record_is_one_line_with_a_note()
    {
        var o = await Paid(from.AddDays(1), o => { Card("pi_d", 248)(o); (o.RefundedAmount, o.CompletedAt) = (20m, from.AddDays(4)); });
        var s = await Statement();
        var refund = Assert.Single(s.Lines, l => l.Kind == StatementLineKind.Refund);
        Assert.Equal((-20m, from.AddDays(4)), (refund.Amount, refund.At));
        Assert.Contains(s.Notes, n => n.Contains(o.Reference) && n.Contains("$20.00"));
    }

    [Fact]
    public async Task Payouts_sent_are_money_out_and_the_owners_part_isnt()
    {
        var coach = await Player(RoleNames.Coach);
        var id = await app.UserId(coach);
        var order = await Paid(from.AddDays(1), Card("pi_p", 248));
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            TicketPayout Row(int slot, PayoutRole role, long cents, PayoutStatus status, DateTimeOffset? at, string? transfer = null) => new()
            {
                OrderId = order.Id, RecipientId = id, Role = role, Slot = slot, AmountCents = cents, Status = status, PaidAt = at, StripeTransferId = transfer,
                CreatedAt = from, UpdatedAt = from,
            };
            db.TicketPayouts.AddRange(
                Row(1, PayoutRole.Coach, 4000, PayoutStatus.Paid, from.AddDays(2), "tr_1"),
                Row(0, PayoutRole.Referrer, 700, PayoutStatus.PaidOutside, from.AddDays(3)),
                Row(2, PayoutRole.Coach, 900, PayoutStatus.KeptInBusiness, from.AddDays(3)),
                Row(1, PayoutRole.FormerCoach, 100, PayoutStatus.Pending, null));
            await db.SaveChangesAsync();
        }

        var s = await Statement();
        var sent = s.Lines.Where(l => l.Kind == StatementLineKind.PaidOut).ToList();
        Assert.Equal([("Stripe", -40m, "tr_1"), ("Outside the site", -7m, null)], sent.Select(l => (l.Account, l.Amount, l.ProviderId)));
        Assert.All(sent, l => Assert.Equal((coach.Name, "2v2 Hourly"), (l.Person, l.Service)));
        Assert.Equal(["Stripe", "Outside the site"], s.Totals.Select(t => t.Account));
        Assert.Equal(75m - 2.48m - 40m, s.Totals[0].Net);
        Assert.Equal((7m, -7m), (s.Totals[1].PaidOut, s.Totals[1].Net));
        // the totals are exactly the lines
        Assert.Equal(s.Lines.Sum(l => l.Net ?? l.Amount), s.Totals.Sum(t => t.Net));
    }

    [Fact]
    public async Task A_dispute_is_named()
    {
        var o = await Paid(from.AddDays(1), o => { Card("pi_x", 248)(o); (o.DisputeId, o.DisputeStatus, o.DisputedAt) = ("dp_x", "lost", from.AddDays(5)); });
        Assert.Contains((await Statement()).Notes, n => n.Contains("disputes") && n.Contains(o.Reference));
    }
}

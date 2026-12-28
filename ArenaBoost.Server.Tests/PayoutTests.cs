using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// completing a ticket pays its coaches and referrer, each exactly once. The test site keeps 15%.
[Collection(AppCollection.Name)]
public sealed class PayoutTests : IDisposable
{
    private readonly AppFactory app;

    public PayoutTests(AppFactory app)
    {
        this.app = app;
        app.Stripe.Reset();
        app.Stripe.Enabled = true;
    }

    // the other tests run without Stripe
    public void Dispose() => app.Stripe.Reset();

    private sealed record Ticket(long Id, Guid Code, string Reference, string Intent, string Charge)
    {
        public string Group => $"ticket_{Reference}";
    }

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> read)
    {
        using var scope = app.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<TestPlayer> Player(string role)
    {
        var p = await TestPlayer.Create(app);
        await app.GiveRole(p, role);
        return p;
    }

    private static string Account(long userId) => $"acct_{userId}";

    // a coach or advertiser, with a Stripe account that can be paid unless said otherwise
    private async Task<(TestPlayer Player, long Id)> Payee(string role = RoleNames.Coach, bool ready = true)
    {
        var p = await Player(role);
        var id = await app.UserId(p);
        await SetReady(id, ready);
        return (p, id);
    }

    private async Task SetReady(long id, bool ready)
    {
        app.Stripe.SetAccount(Account(id), true, ready, ready);
        await Db(db => db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(x => x
            .SetProperty(u => u.StripeAccountId, Account(id)).SetProperty(u => u.StripeDetailsSubmitted, true)
            .SetProperty(u => u.StripePayoutsEnabled, ready).SetProperty(u => u.StripeTransfersActive, ready)));
    }

    // a ticket paid $100 through Stripe ($3.20 fee), coached and with a session on record
    private async Task<Ticket> Paid(long[] coaches, long? referrer = null, bool session = true, int? places = null, Action<Order>? change = null, string? group = null)
    {
        var order = new Order
        {
            TrackingCode = Guid.NewGuid(), Reference = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), CustomerName = "Casey Customer", DiscordId = "casey",
            CoachCount = places ?? coaches.Length, BoosterId = coaches[0], SecondCoachId = coaches.Length > 1 ? coaches[1] : null, AdvertiserId = referrer, Hours = 2,
            QuotedPrice = 100, ListPrice = 100, SiteEarning = 15, AdvertiserEarning = referrer is null ? 0 : 10, BoosterEarning = referrer is null ? 85 : 75,
            Status = OrderStatus.InProgress, StripePaymentIntentId = $"pi_{Guid.NewGuid():N}",
            PaidAt = DateTimeOffset.UtcNow.AddDays(-1), CreatedAt = DateTimeOffset.UtcNow.AddDays(-1), UpdatedAt = DateTimeOffset.UtcNow,
        };
        change?.Invoke(order);
        await Db(async db =>
        {
            order.ServiceId = await db.Services.Where(s => s.Name == (coaches.Length > 1 ? "3v3 Hourly" : "2v2 Hourly")).Select(s => s.Id).FirstAsync();
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            if (session)
                db.TicketSessions.Add(new TicketSession
                {
                    OrderId = order.Id, CoachId = coaches[0], OtherCoachId = order.SecondCoachId, HeldAt = DateTimeOffset.UtcNow.AddHours(-5),
                    Minutes = 120, Summary = "Openers", CallScreenshotUrl = "https://imgur.com/a/call123", GameScreenshotUrl = "https://i.imgur.com/game123.png", CreatedAt = DateTimeOffset.UtcNow,
                });
            return await db.SaveChangesAsync();
        });
        var charge = $"ch_{order.Reference}";
        if (order.StripePaymentIntentId is { } pi) app.Stripe.SetCharge(pi, new ChargeMoney(charge, 10000, 320, 9680, "usd", group));
        return new Ticket(order.Id, order.TrackingCode, order.Reference, order.StripePaymentIntentId ?? "", charge);
    }

    private static Task<HttpResponseMessage> Post(TestPlayer who, string action, Ticket t) =>
        who.Http.PostAsJsonAsync($"/api/Admin/{action}", new TicketActionRequest { TrackingCode = t.Code }, TestPlayer.Json);

    private static async Task<AdminOrderDto> Complete(TestPlayer admin, Ticket t) => await TestPlayer.Read<AdminOrderDto>(await Post(admin, "CompleteOrder", t));

    private Task<List<TicketPayout>> Rows(Ticket t) => Db(db => db.TicketPayouts.AsNoTracking().Where(p => p.OrderId == t.Id).OrderBy(p => p.Slot).ToListAsync());

    private Task<Order> Order(Ticket t) => Db(db => db.Orders.AsNoTracking().SingleAsync(o => o.Id == t.Id));

    // as if the claim was cut off 11 minutes ago
    private Task<int> AgeClaims(Ticket t) => Db(db => db.TicketPayouts.Where(p => p.OrderId == t.Id && p.Status == PayoutStatus.Processing)
        .ExecuteUpdateAsync(x => x.SetProperty(p => p.ClaimedAt, DateTimeOffset.UtcNow.AddMinutes(-11))));

    private async Task BackgroundPass()
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PayoutService>().PayAllWaiting(CancellationToken.None);
    }

    [Fact]
    public async Task Completing_pays_both_coaches_and_the_referrer()
    {
        var admin = await Player(RoleNames.Admin);
        var (a, b, r) = (await Payee(), await Payee(), await Payee(RoleNames.Advertiser));
        var t = await Paid([a.Id, b.Id], r.Id);

        var dto = await Complete(admin, t);
        Assert.Equal(OrderStatus.Completed, dto.Status);
        Assert.Equal((100m, 3.20m, 96.80m, 0m), (dto.Money!.Gross, dto.Money.StripeFee, dto.Money.Net, dto.Money.Refunded));

        var order = await Order(t);
        Assert.Equal((10000L, 320L, 9680L, 0L), (order.GrossCents, order.StripeFeeCents, order.NetCents, order.PayoutRefundedCents));
        Assert.Equal((t.Charge, t.Group), (order.StripeChargeId, order.StripeTransferGroup));
        Assert.NotNull(order.CompletedAt);

        // 10% for the referrer; 100 - 10 - 15 = 75%, halved, for each coach
        var made = app.Stripe.Made(t.Group);
        Assert.Equal(new Dictionary<string, long> { [Account(r.Id)] = 968, [Account(a.Id)] = 3630, [Account(b.Id)] = 3630 },
            made.ToDictionary(m => m.Request.DestinationAccount, m => m.Request.AmountCents));
        var rows = await Rows(t);
        Assert.All(rows, p => Assert.Equal(PayoutStatus.Paid, p.Status));
        Assert.All(rows, p => Assert.NotNull(p.PaidAt));
        foreach (var m in made)
        {
            var row = rows.Single(p => p.StripeTransferId == m.Id);
            Assert.Equal((t.Charge, "usd"), (m.Request.SourceCharge, m.Request.Currency.ToLowerInvariant()));
            Assert.Equal($"transfer_{t.Reference}_{row.RecipientId}_{row.Id}_v1", m.Request.IdempotencyKey);
            Assert.Equal(row.Id.ToString(), m.Request.Metadata["payout_id"]);
            Assert.Equal(row.Role == PayoutRole.Referrer ? "referrer" : "coach", m.Request.Metadata["role"]);
            var text = $"{m.Request.Description} {string.Join(' ', m.Request.Metadata.Select(x => $"{x.Key} {x.Value}"))}";
            foreach (var word in new[] { "advertiser", "boost", "Casey" }) Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase);
        }

        // what the coach sees is what was sent
        var mine = await TestPlayer.Read<PayoutsDto>(await a.Player.Http.GetAsync("/api/Payout/Mine"));
        Assert.Equal((36.30m, PayoutStatus.Paid, t.Reference), (mine.Payouts.Single().Amount, mine.Payouts.Single().Status, mine.Payouts.Single().Reference));
        Assert.Equal(PayoutSetup.Ready, mine.Setup);
        var jobs = await TestPlayer.Read<BoosterJobsDto>(await a.Player.Http.GetAsync("/api/TicketBoard/MyJobs"));
        Assert.Equal(36.30m, jobs.Earnings!.Earned);
    }

    [Fact]
    public async Task A_custom_ticket_pays_its_coach_everything_after_the_fee()
    {
        var admin = await Payee(RoleNames.Admin);
        var t = await Paid([admin.Id], change: o => { o.CustomTitle = "Five sessions"; o.CustomDescription = "x"; o.Hours = null; o.SiteEarning = 0; o.BoosterEarning = 100; });
        await Complete(admin.Player, t);
        Assert.Equal(9680, app.Stripe.Made(t.Group).Single().Request.AmountCents);
    }

    [Fact]
    public async Task The_payments_own_transfer_group_is_kept()
    {
        var admin = await Player(RoleNames.Admin);
        var t = await Paid([(await Payee()).Id], group: "group_pi_old");
        await Complete(admin, t);
        Assert.Single(app.Stripe.Made("group_pi_old"));
    }

    [Theory]
    [InlineData("coach")]
    [InlineData("session")]
    [InlineData("questioned")]
    [InlineData("no proof")]
    [InlineData("refund request")]
    [InlineData("chargeback")]
    [InlineData("refunded")]
    [InlineData("status")]
    [InlineData("unsettled")]
    [InlineData("currency")]
    [InlineData("off")]
    [InlineData("outside")]
    public async Task Not_until_everything_is_in_order(string problem)
    {
        var admin = await Player(RoleNames.Admin);
        var coach = await Payee();
        var t = await Paid([coach.Id], session: problem != "session", places: problem == "coach" ? 2 : 1, change: o =>
        {
            if (problem == "refund request") o.RefundRequestStatus = RefundRequestStatus.Pending;
            if (problem == "chargeback") (o.DisputeId, o.DisputeStatus) = ("dp_1", "needs_response");
            if (problem == "refunded") o.RefundedAmount = 100;
            if (problem == "status") o.Status = OrderStatus.Open;
            if (problem == "outside") o.StripePaymentIntentId = null;
        });
        if (problem == "questioned") await Db(db => db.TicketSessions.Where(s => s.OrderId == t.Id).ExecuteUpdateAsync(x => x.SetProperty(s => s.QuestionedAt, DateTimeOffset.UtcNow)));
        if (problem == "no proof") await Db(db => db.TicketSessions.Where(s => s.OrderId == t.Id).ExecuteUpdateAsync(x => x
            .SetProperty(s => s.CallScreenshotUrl, (string?)null).SetProperty(s => s.GameScreenshotUrl, (string?)null)));
        if (problem == "unsettled") app.Stripe.SetCharge(t.Intent, null);
        if (problem == "currency") app.Stripe.SetCharge(t.Intent, new ChargeMoney(t.Charge, 10000, 320, 9680, "eur", null));
        if (problem == "off") app.Stripe.Enabled = false;

        var before = (await Order(t)).Status;
        var refused = await Post(admin, "CompleteOrder", t);
        Assert.True(refused.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.ServiceUnavailable, $"{refused.StatusCode}");
        Assert.False(string.IsNullOrWhiteSpace(await refused.Content.ReadAsStringAsync()));
        var order = await Order(t);
        Assert.Equal((before, (long?)null), (order.Status, order.NetCents));
        Assert.Empty(await Rows(t));
        Assert.Empty(app.Stripe.Calls(t.Group));

        // the admin sees why beforehand (Stripe's own figures are only asked for on the click)
        if (problem is "coach" or "session" or "questioned" or "no proof" or "refund request" or "chargeback" or "refunded")
        {
            var page = await TestPlayer.Read<AdminOrderPageDto>(await admin.Http.GetAsync("/api/Admin/GetOrders?pageSize=100"));
            Assert.False(string.IsNullOrWhiteSpace(page.Items.Single(o => o.Reference == t.Reference).CompleteBlocker));
        }
    }

    // new sessions carry screenshots; ones logged before that have a VOD link, a Discord link or a Discord log instead
    [Theory]
    [InlineData("call only")]
    [InlineData("vod")]
    [InlineData("discord link")]
    [InlineData("discord log")]
    public async Task Any_proof_a_session_was_logged_with_counts(string proof)
    {
        var admin = await Player(RoleNames.Admin);
        var t = await Paid([(await Payee()).Id]);
        await Db(db => db.TicketSessions.Where(s => s.OrderId == t.Id).ExecuteUpdateAsync(x => x
            .SetProperty(s => s.CallScreenshotUrl, proof == "call only" ? "https://imgur.com/a/call123" : null)
            .SetProperty(s => s.GameScreenshotUrl, (string?)null)
            .SetProperty(s => s.VodUrl, proof == "vod" ? "https://youtu.be/abc" : null)
            .SetProperty(s => s.DiscordUrl, proof == "discord link" ? "https://discord.com/channels/1/2/3" : null)
            .SetProperty(s => s.DiscordLog, proof == "discord log" ? "20:01 Coach joined the call" : null)));
        Assert.Equal(OrderStatus.Completed, (await Complete(admin, t)).Status);
        Assert.Single(app.Stripe.Made(t.Group));
    }

    [Theory]
    [InlineData("won")]
    [InlineData("warning_closed")]
    public async Task A_chargeback_that_went_our_way_doesnt_block(string status)
    {
        var admin = await Player(RoleNames.Admin);
        var t = await Paid([(await Payee()).Id], change: o => (o.DisputeId, o.DisputeStatus) = ("dp_1", status));
        await Complete(admin, t);
        Assert.Single(app.Stripe.Made(t.Group));
    }

    [Fact]
    public async Task A_double_click_pays_once()
    {
        var admin = await Player(RoleNames.Admin);
        var (a, b) = (await Payee(), await Payee());
        var t = await Paid([a.Id, b.Id]);
        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Post(admin, "CompleteOrder", t)));
        Assert.Single(answers, r => r.IsSuccessStatusCode);
        Assert.All(answers.Where(r => !r.IsSuccessStatusCode), r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, "CompleteOrder", t)).StatusCode);
        Assert.Equal(2, app.Stripe.Calls(t.Group).Count);
        Assert.Equal(2, (await Rows(t)).Count);
    }

    [Fact]
    public async Task Retries_at_the_same_moment_pay_once()
    {
        var admin = await Player(RoleNames.Admin);
        var coach = await Payee(ready: false);
        var t = await Paid([coach.Id]);
        await Complete(admin, t);
        await SetReady(coach.Id, true);
        await Task.WhenAll(Enumerable.Range(0, 5).Select(async i => { if (i % 2 == 0) await Post(admin, "RetryPayouts", t); else await BackgroundPass(); }));
        // not only one transfer: only one request, whatever the idempotency key would have caught
        Assert.Single(app.Stripe.Calls(t.Group));
        Assert.Equal(PayoutStatus.Paid, (await Rows(t)).Single().Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_lost_answer_never_pays_twice(bool keysForgotten)
    {
        var admin = await Player(RoleNames.Admin);
        var coach = await Payee();
        var t = await Paid([coach.Id]);
        app.Stripe.SetFault(Account(coach.Id), TransferFault.LostAnswer);
        Assert.Equal(OrderStatus.Completed, (await Complete(admin, t)).Status);
        var row = (await Rows(t)).Single();
        Assert.Equal((PayoutStatus.Processing, 1), (row.Status, row.KeyVersion));

        // the claim is still fresh, so nobody touches it; and nobody can call it paid another way
        await Post(admin, "RetryPayouts", t);
        Assert.Single(app.Stripe.Calls(t.Group));
        Assert.Equal(HttpStatusCode.BadRequest, (await Settle(admin, row.Id)).StatusCode);

        app.Stripe.SetFault(Account(coach.Id), TransferFault.None);
        if (keysForgotten) app.Stripe.ForgetKeys();
        await AgeClaims(t);
        await BackgroundPass();
        var made = Assert.Single(app.Stripe.Made(t.Group));
        row = (await Rows(t)).Single();
        Assert.Equal((PayoutStatus.Paid, made.Id, 1), (row.Status, row.StripeTransferId, row.KeyVersion));
    }

    [Fact]
    public async Task Stripe_being_down_keeps_the_same_key()
    {
        var admin = await Player(RoleNames.Admin);
        var coach = await Payee();
        var t = await Paid([coach.Id]);
        app.Stripe.SetFault(Account(coach.Id), TransferFault.ServerError);
        await Complete(admin, t);
        app.Stripe.SetFault(Account(coach.Id), TransferFault.None);
        await AgeClaims(t);
        await BackgroundPass();
        Assert.Single(app.Stripe.Calls(t.Group).Select(c => c.IdempotencyKey).Distinct());
        Assert.Single(app.Stripe.Made(t.Group));
    }

    [Fact]
    public async Task A_refusal_can_be_tried_again_and_doesnt_hold_up_the_others()
    {
        var admin = await Player(RoleNames.Admin);
        var (a, b) = (await Payee(), await Payee());
        var t = await Paid([a.Id, b.Id]);
        app.Stripe.SetFault(Account(a.Id), TransferFault.Refused);
        var dto = await Complete(admin, t);
        Assert.Equal(OrderStatus.Completed, dto.Status);
        var rows = await Rows(t);
        var refused = rows.Single(p => p.RecipientId == a.Id);
        Assert.Equal((PayoutStatus.Pending, 2), (refused.Status, refused.KeyVersion));
        Assert.False(string.IsNullOrWhiteSpace(refused.LastError));
        Assert.Equal(PayoutStatus.Paid, rows.Single(p => p.RecipientId == b.Id).Status);

        app.Stripe.SetFault(Account(a.Id), TransferFault.None);
        await TestPlayer.Read<AdminOrderDto>(await Post(admin, "RetryPayouts", t));
        Assert.All(await Rows(t), p => Assert.Equal(PayoutStatus.Paid, p.Status));
        Assert.Equal(2, app.Stripe.Made(t.Group).Count);
        Assert.EndsWith("_v2", app.Stripe.Made(t.Group).Single(m => m.Request.DestinationAccount == Account(a.Id)).Request.IdempotencyKey);
    }

    [Fact]
    public async Task Someone_without_Stripe_is_paid_once_they_finish()
    {
        var admin = await Player(RoleNames.Admin);
        var coach = await Payee(ready: false);
        var t = await Paid([coach.Id]);
        var dto = await Complete(admin, t);
        var waiting = Assert.Single(dto.Payouts);
        Assert.Equal((PayoutStatus.Pending, false, 82.28m), (waiting.Status, waiting.RecipientReady, waiting.Amount));
        Assert.False(string.IsNullOrWhiteSpace(waiting.Note));
        Assert.Empty(app.Stripe.Calls(t.Group));

        // the account can't be deleted with money waiting
        var delete = await coach.Player.Http.PostAsync("/api/Account/RequestAccountDeletion", null);
        Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);

        // payouts alone aren't enough: the account has to take transfers too
        app.Stripe.SetAccount(Account(coach.Id), true, true, false);
        Assert.Equal(PayoutSetup.Incomplete, (await TestPlayer.Read<PayoutsDto>(await coach.Player.Http.PostAsync("/api/Payout/Refresh", null))).Setup);
        Assert.Empty(app.Stripe.Calls(t.Group));

        app.Stripe.SetAccount(Account(coach.Id), true, true, true);
        Assert.Equal(PayoutSetup.Ready, (await TestPlayer.Read<PayoutsDto>(await coach.Player.Http.PostAsync("/api/Payout/Refresh", null))).Setup);
        Assert.Equal(8228, Assert.Single(app.Stripe.Made(t.Group)).Request.AmountCents);
    }

    private static Task<HttpResponseMessage> Settle(TestPlayer who, long payoutId) =>
        who.Http.PostAsJsonAsync("/api/Admin/SettlePayout", new SettlePayoutRequest { PayoutId = payoutId }, TestPlayer.Json);

    [Fact]
    public async Task Paid_another_way_is_never_sent()
    {
        var admin = await Player(RoleNames.Admin);
        var coach = await Payee(ready: false);
        var t = await Paid([coach.Id]);
        var id = (await Complete(admin, t)).Payouts.Single().Id;
        Assert.Equal(HttpStatusCode.Forbidden, (await Settle(coach.Player, id)).StatusCode);
        Assert.Equal(PayoutStatus.PaidOutside, (await TestPlayer.Read<AdminOrderDto>(await Settle(admin, id))).Payouts.Single().Status);
        await SetReady(coach.Id, true);
        await Post(admin, "RetryPayouts", t);
        await BackgroundPass();
        Assert.Empty(app.Stripe.Calls(t.Group));
        Assert.Equal(await app.UserId(admin), (await Rows(t)).Single().SettledById);
        Assert.Equal(HttpStatusCode.BadRequest, (await Settle(admin, id)).StatusCode);
    }

    [Theory]
    [InlineData("refund")]
    [InlineData("refund request")]
    [InlineData("chargeback")]
    public async Task Waiting_money_is_held_when_the_customer_wants_theirs_back(string what)
    {
        var admin = await Player(RoleNames.Admin);
        var coach = await Payee(ready: false);
        var t = await Paid([coach.Id]);
        await Complete(admin, t);
        await Db(async db =>
        {
            var o = await db.Orders.SingleAsync(x => x.Id == t.Id);
            if (what == "refund") o.RefundedAmount = 40;
            if (what == "refund request") o.RefundRequestStatus = RefundRequestStatus.Pending;
            if (what == "chargeback") (o.DisputeId, o.DisputeStatus) = ("dp_2", "needs_response");
            return await db.SaveChangesAsync();
        });
        await SetReady(coach.Id, true);
        await Post(admin, "RetryPayouts", t);
        await BackgroundPass();
        Assert.Empty(app.Stripe.Calls(t.Group));
        var row = (await Rows(t)).Single();
        Assert.Equal(PayoutStatus.Pending, row.Status);
        Assert.False(string.IsNullOrWhiteSpace(row.LastError));
    }

    // refunds made in the Stripe dashboard never reach the site by themselves
    [Fact]
    public async Task A_refund_made_in_Stripe_before_completion_counts()
    {
        var admin = await Player(RoleNames.Admin);
        var t = await Paid([(await Payee()).Id]);
        app.Stripe.SetCharge(t.Intent, new ChargeMoney(t.Charge, 10000, 320, 9680, "usd", null, 4000));
        Assert.Equal(40m, (await Complete(admin, t)).Money!.Refunded);
        // 85% of 96.80 - 40
        Assert.Equal(4828, app.Stripe.Made(t.Group).Single().Request.AmountCents);
        Assert.Equal(40m, (await Order(t)).RefundedAmount);

        var all = await Paid([(await Payee()).Id]);
        app.Stripe.SetCharge(all.Intent, new ChargeMoney(all.Charge, 10000, 320, 9680, "usd", null, 10000));
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, "CompleteOrder", all)).StatusCode);
        Assert.Equal(OrderStatus.InProgress, (await Order(all)).Status);
        Assert.Empty(await Rows(all));
    }

    [Fact]
    public async Task A_refund_made_in_Stripe_later_holds_waiting_money()
    {
        var admin = await Player(RoleNames.Admin);
        var coach = await Payee(ready: false);
        var t = await Paid([coach.Id]);
        await Complete(admin, t);
        await Db(db => db.Orders.Where(o => o.Id == t.Id).ExecuteUpdateAsync(x => x.SetProperty(o => o.CompletedAt, DateTimeOffset.UtcNow.AddHours(-1))));
        app.Stripe.SetCharge(t.Intent, new ChargeMoney(t.Charge, 10000, 320, 9680, "usd", null, 4000));
        await SetReady(coach.Id, true);
        await BackgroundPass();
        var row = Assert.Single(await Rows(t));
        Assert.Equal(PayoutStatus.Pending, row.Status);
        Assert.Contains("refunded", row.LastError);
        Assert.Empty(app.Stripe.Made(t.Group));
    }

    [Fact]
    public async Task A_refund_before_completion_lowers_the_payouts()
    {
        var admin = await Player(RoleNames.Admin);
        var t = await Paid([(await Payee()).Id], change: o => o.RefundedAmount = 40);
        var dto = await Complete(admin, t);
        Assert.Equal(40m, dto.Money!.Refunded);
        // 85% of $56.80
        Assert.Equal(4828, app.Stripe.Made(t.Group).Single().Request.AmountCents);
    }

    [Fact]
    public async Task A_replaced_coach_is_paid_on_completion_too()
    {
        var admin = await Player(RoleNames.Admin);
        var (former, now) = (await Payee(), await Payee());
        var t = await Paid([now.Id]);
        await Db(db =>
        {
            db.TicketCoachPayouts.Add(new TicketCoachPayout { OrderId = t.Id, CoachId = former.Id, Slot = 1, Minutes = 30, Amount = 21.25m, RemovedAt = DateTimeOffset.UtcNow });
            return db.SaveChangesAsync();
        });
        await Complete(admin, t);
        // the place is 8228 cents; they'd done a quarter
        Assert.Equal(new Dictionary<string, long> { [Account(former.Id)] = 2057, [Account(now.Id)] = 6171 },
            app.Stripe.Made(t.Group).ToDictionary(m => m.Request.DestinationAccount, m => m.Request.AmountCents));
    }

    [Fact]
    public async Task The_status_menu_cant_go_around_it()
    {
        var admin = await Player(RoleNames.Admin);
        var t = await Paid([(await Payee()).Id]);
        Task<HttpResponseMessage> Set(OrderStatus s) => admin.Http.PostAsJsonAsync("/api/Admin/SetOrderStatus", new SetOrderStatusRequest { TrackingCode = t.Code, Status = s }, TestPlayer.Json);
        Assert.Equal(HttpStatusCode.BadRequest, (await Set(OrderStatus.Completed)).StatusCode);
        Assert.Equal(OrderStatus.InProgress, (await Order(t)).Status);
        await Complete(admin, t);
        // and once it's paid out it can't be reopened and completed again
        Assert.Equal(HttpStatusCode.BadRequest, (await Set(OrderStatus.InProgress)).StatusCode);
        Assert.Equal(OrderStatus.Completed, (await Order(t)).Status);
    }

    [Fact]
    public async Task Only_admins_complete_and_only_earners_have_payouts()
    {
        var coach = await Payee();
        var buyer = await TestPlayer.Create(app);
        var t = await Paid([coach.Id]);
        foreach (var who in new[] { coach.Player, buyer })
            foreach (var action in new[] { "CompleteOrder", "RetryPayouts" })
                Assert.Equal(HttpStatusCode.Forbidden, (await Post(who, action, t)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.Http.GetAsync("/api/Payout/Mine")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.Http.PostAsync("/api/Payout/SetupLink", null)).StatusCode);
        Assert.Equal(OrderStatus.InProgress, (await Order(t)).Status);
    }

    [Fact]
    public async Task Setting_up_Stripe_makes_one_account_and_a_new_link_each_time()
    {
        var coach = await Player(RoleNames.Coach);
        Assert.Equal(PayoutSetup.NotStarted, (await TestPlayer.Read<PayoutsDto>(await coach.Http.GetAsync("/api/Payout/Mine"))).Setup);
        Assert.Equal(HttpStatusCode.BadRequest, (await coach.Http.PostAsync("/api/Payout/DashboardLink", null)).StatusCode);

        async Task<string> Link(string what) => (await TestPlayer.Read<StripeLinkDto>(await coach.Http.PostAsync($"/api/Payout/{what}", null))).Url;
        var first = await Link("SetupLink");
        Assert.NotEqual(first, await Link("SetupLink"));
        Assert.Equal(1, app.Stripe.AccountsCreated);
        Assert.All(app.Stripe.OnboardingLinks, l => Assert.EndsWith("/payouts?setup=refresh", l.Refresh));
        Assert.All(app.Stripe.OnboardingLinks, l => Assert.EndsWith("/payouts?setup=done", l.Return));

        // the dashboard only opens once Stripe has their details
        Assert.Equal(HttpStatusCode.BadRequest, (await coach.Http.PostAsync("/api/Payout/DashboardLink", null)).StatusCode);
        var id = await app.UserId(coach);
        var account = await Db(db => db.Users.Where(u => u.Id == id).Select(u => u.StripeAccountId).SingleAsync());
        app.Stripe.SetAccount(account!, true, false, false);
        var state = await TestPlayer.Read<PayoutsDto>(await coach.Http.PostAsync("/api/Payout/Refresh", null));
        Assert.Equal((PayoutSetup.Incomplete, true), (state.Setup, state.InReview));
        Assert.NotEqual(await Link("DashboardLink"), await Link("DashboardLink"));
    }

    private async Task<HttpResponseMessage> AccountUpdated(string account, bool saysReady, string? secret = null)
    {
        var flag = saysReady ? "true" : "false";
        var json = $$"""
            {"id":"evt_{{Guid.NewGuid():N}}","object":"event","api_version":"2025-01-27.acacia","created":{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}},"livemode":false,"pending_webhooks":1,"type":"account.updated","account":"{{account}}",
            "data":{"object":{"id":"{{account}}","object":"account","type":"express","details_submitted":{{flag}},"payouts_enabled":{{flag}},"charges_enabled":false,"capabilities":{"transfers":"{{(saysReady ? "active" : "pending")}}"} } } }
            """;
        var at = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var mac = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret ?? AppFactory.ConnectWebhookSecret), Encoding.UTF8.GetBytes($"{at}.{json}")));
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/Payment/ConnectWebhook") { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        request.Headers.TryAddWithoutValidation("Stripe-Signature", $"t={at},v1={mac}");
        return await app.CreateClient().SendAsync(request);
    }

    [Fact]
    public async Task Stripes_webhook_marks_a_coach_ready_and_pays_them()
    {
        var admin = await Player(RoleNames.Admin);
        var coach = await Payee(ready: false);
        var t = await Paid([coach.Id]);
        await Complete(admin, t);
        Task<bool> Ready() => Db(db => db.Users.Where(u => u.Id == coach.Id).Select(u => u.StripePayoutsEnabled && u.StripeTransfersActive).SingleAsync());

        // someone else's signature changes nothing, even though Stripe would say ready
        app.Stripe.SetAccount(Account(coach.Id), true, true, true);
        Assert.Equal(HttpStatusCode.BadRequest, (await AccountUpdated(Account(coach.Id), true, "whsec_wrong")).StatusCode);
        Assert.False(await Ready());

        // an event that says ready while Stripe itself says not: the account counts, not the event
        app.Stripe.SetAccount(Account(coach.Id), true, false, false);
        Assert.Equal(HttpStatusCode.OK, (await AccountUpdated(Account(coach.Id), true)).StatusCode);
        Assert.False(await Ready());
        Assert.Empty(app.Stripe.Calls(t.Group));

        // and an old "not ready" event arriving late
        app.Stripe.SetAccount(Account(coach.Id), true, true, true);
        Assert.Equal(HttpStatusCode.OK, (await AccountUpdated(Account(coach.Id), false)).StatusCode);
        Assert.True(await Ready());
        await BackgroundPass();
        Assert.Single(app.Stripe.Made(t.Group));

        // Stripe can take it back
        app.Stripe.SetAccount(Account(coach.Id), true, false, true);
        Assert.Equal(HttpStatusCode.OK, (await AccountUpdated(Account(coach.Id), true)).StatusCode);
        Assert.False(await Ready());

        // an account that isn't ours is ignored
        app.Stripe.SetAccount("acct_stranger", true, true, true);
        Assert.Equal(HttpStatusCode.OK, (await AccountUpdated("acct_stranger", true)).StatusCode);
    }

    [Fact]
    public async Task Coaches_connect_Stripe_before_asking_for_tickets()
    {
        var coach = await Payee(ready: false);
        var t = await Paid([coach.Id], change: o => (o.BoosterId, o.Status) = (null, OrderStatus.Open));
        Task<HttpResponseMessage> Ask() => coach.Player.Http.PostAsJsonAsync("/api/TicketBoard/Request", new RequestTicketRequest { Reference = t.Reference }, TestPlayer.Json);
        var refused = await Ask();
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("Stripe", await refused.Content.ReadAsStringAsync());
        Assert.True((await TestPlayer.Read<PayoutsDto>(await coach.Player.Http.GetAsync("/api/Payout/Mine"))).RequiredToClaim);
        await SetReady(coach.Id, true);
        await TestPlayer.Read<List<BoardTicketDto>>(await Ask());
    }

    [Fact]
    public async Task Without_Stripe_nothing_changes_for_coaches()
    {
        app.Stripe.Enabled = false;
        var coach = await Player(RoleNames.Coach);
        var t = await Paid([await app.UserId(coach)], change: o => (o.BoosterId, o.Status) = (null, OrderStatus.Open));
        await TestPlayer.Read<List<BoardTicketDto>>(await coach.Http.PostAsJsonAsync("/api/TicketBoard/Request", new RequestTicketRequest { Reference = t.Reference }, TestPlayer.Json));
        Assert.False((await TestPlayer.Read<PayoutsDto>(await coach.Http.GetAsync("/api/Payout/Mine"))).Enabled);
    }
}

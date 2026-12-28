using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// an admin takes a coach off a ticket so the customer can have another one
[Collection(AppCollection.Name)]
public class ChangeCoachTests(AppFactory app)
{
    private async Task<TestPlayer> Admin()
    {
        var admin = await TestPlayer.Create(app);
        await app.MakeAdmin(admin);
        await admin.SignInAgain();
        return admin;
    }

    // a paid, signed hourly ticket three coaches asked for; the first one got it
    private async Task<(TestPlayer Admin, TestPlayer[] Coaches, OrderStatusDto Ticket)> TakenTicket(string name = "2v2 Hourly")
    {
        var admin = await Admin();
        var coaches = new[] { await Admin(), await Admin(), await Admin() };
        var buyer = await TestPlayer.Create(app);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = await db.Services.AsNoTracking().FirstAsync(s => s.Name == name);
        var ticket = await TestPlayer.Read<OrderStatusDto>(await buyer.Http.PostAsJsonAsync("/api/Order/Place", new PlaceOrderRequest
        {
            ServiceId = service.Id,
            Hours = 2,
            CurrentRating = 1800,
            DiscordId = "buyer",
            CharacterUrl = "https://worldofwarcraft.blizzard.com/en-us/character/us/stormrage/brannoc",
        }, TestPlayer.Json));
        await db.Orders.Where(o => o.TrackingCode == ticket.TrackingCode).ExecuteUpdateAsync(u => u
            .SetProperty(o => o.Status, OrderStatus.Open)
            .SetProperty(o => o.PaidAt, DateTimeOffset.UtcNow.AddHours(-3)));
        db.TicketAgreements.Add(new TicketAgreement
        {
            OrderId = await db.Orders.Where(o => o.TrackingCode == ticket.TrackingCode).Select(o => o.Id).SingleAsync(),
            Version = CoachingAgreement.Version, Text = "text", TextSha256 = CoachingAgreement.Sha256("text"),
            SignedName = "Buyer", SignedAt = DateTimeOffset.UtcNow, ConfirmedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        foreach (var c in coaches)
            await TestPlayer.Read<List<BoardTicketDto>>(await c.Http.PostAsJsonAsync("/api/TicketBoard/Request",
                new RequestTicketRequest { Reference = ticket.Reference }, TestPlayer.Json));
        // the third is turned down by hand, then the first is approved, which declines the second
        await Decide(admin, await RequestId(coaches[2], ticket), false);
        await Decide(admin, await RequestId(coaches[0], ticket), true);
        return (admin, coaches, ticket);
    }

    private async Task<long> RequestId(TestPlayer coach, OrderStatusDto ticket)
    {
        var coachId = await app.UserId(coach);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.TicketRequests.Where(r => r.BoosterId == coachId
            && db.Orders.Any(o => o.Id == r.OrderId && o.TrackingCode == ticket.TrackingCode)).Select(r => r.Id).SingleAsync();
    }

    private static async Task<AdminOrderDto> Decide(TestPlayer admin, long id, bool approve) =>
        await TestPlayer.Read<AdminOrderDto>(await admin.Http.PostAsJsonAsync("/api/Admin/DecideRequest",
            new DecideRequestRequest { RequestId = id, Approve = approve }, TestPlayer.Json));

    private async Task<HttpResponseMessage> Remove(TestPlayer who, Guid code, TestPlayer coach, string reason = "The customer asked for another coach") =>
        await who.Http.PostAsJsonAsync("/api/Admin/RemoveCoach", new RemoveCoachRequest { TrackingCode = code, CoachId = await app.UserId(coach), Reason = reason }, TestPlayer.Json);

    [Fact]
    public async Task The_ticket_moves_to_another_coach()
    {
        var (admin, coaches, ticket) = await TakenTicket();

        var open = await TestPlayer.Read<AdminOrderDto>(await Remove(admin, ticket.TrackingCode, coaches[0]));
        Assert.Equal(OrderStatus.Open, open.Status);
        Assert.Null(open.BoosterName);
        var status = open.Requests.ToDictionary(r => r.BoosterName, r => r.Status);
        Assert.Equal(TicketRequestStatus.Declined, status[coaches[0].Name]);
        Assert.Equal(TicketRequestStatus.Pending, status[coaches[1].Name]);
        Assert.Equal(TicketRequestStatus.Declined, status[coaches[2].Name]);

        // the old coach is out of the ticket
        Assert.Equal(HttpStatusCode.NotFound,
            (await coaches[0].Http.GetAsync($"/api/TicketBoard/JobMessages?reference={ticket.Reference}")).StatusCode);

        var moved = await Decide(admin, await RequestId(coaches[1], ticket), true);
        Assert.Equal(OrderStatus.InProgress, moved.Status);
        Assert.Equal(coaches[1].Name, moved.BoosterName);

        var evidence = await TestPlayer.Read<TicketEvidenceDto>(
            await admin.Http.GetAsync($"/api/Admin/TicketEvidence?trackingCode={ticket.TrackingCode}"));
        Assert.Contains(evidence.Events, e => e.Kind == TicketEventKinds.CoachRemoved && e.Detail.Contains("asked for another coach"));
    }

    [Fact]
    public async Task Only_an_admin_can_and_only_when_there_is_a_coach()
    {
        var (admin, coaches, ticket) = await TakenTicket();
        Assert.Equal(HttpStatusCode.Forbidden, (await Remove(await TestPlayer.Create(app), ticket.TrackingCode, coaches[0])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Remove(admin, ticket.TrackingCode, coaches[0], "")).StatusCode);
        await TestPlayer.Read<AdminOrderDto>(await Remove(admin, ticket.TrackingCode, coaches[0]));
        var again = await Remove(admin, ticket.TrackingCode, coaches[0]);
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Contains("isn't on this ticket", await again.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> Log(TestPlayer coach, OrderStatusDto ticket, int minutes, int hoursAgo) =>
        coach.Http.PostAsJsonAsync("/api/TicketBoard/LogSession", new LogSessionRequest
        {
            Reference = ticket.Reference, HeldAt = DateTimeOffset.UtcNow.AddHours(-hoursAgo), Minutes = minutes,
            Summary = "Worked on opener timing.",
            CallScreenshotUrl = "https://imgur.com/a/call123", GameScreenshotUrl = "https://i.imgur.com/game123.png",
        }, TestPlayer.Json);

    private static async Task<BoosterJobsDto> Jobs(TestPlayer coach) =>
        await TestPlayer.Read<BoosterJobsDto>(await coach.Http.GetAsync("/api/TicketBoard/MyJobs"));

    [Fact]
    public async Task A_replaced_coach_is_paid_for_the_hours_they_did()
    {
        // 2 hours of 2v2 at $25: $50, less the 15% the test site keeps, is $42.50 for the coach
        var (admin, coaches, ticket) = await TakenTicket();
        await TestPlayer.Read<TicketSessionsDto>(await Log(coaches[0], ticket, 30, 2));
        var before = await Jobs(coaches[0]);
        Assert.Equal(42.50m, before.Earnings!.Pending);

        var open = await TestPlayer.Read<AdminOrderDto>(await Remove(admin, ticket.TrackingCode, coaches[0]));
        var former = Assert.Single(open.FormerCoaches);
        Assert.Equal((30, 10.62m), (former.Minutes, former.Amount));

        var after = await Jobs(coaches[0]);
        Assert.Empty(after.Jobs);
        Assert.Equal((10.62m, 0m), (after.Earnings!.Earned, after.Earnings.Pending));
        Assert.Equal(10.62m, Assert.Single(after.PastJobs!).Amount);

        var board = await TestPlayer.Read<List<BoardTicketDto>>(await coaches[1].Http.GetAsync("/api/TicketBoard/Open"));
        var listed = board.Single(t => t.Reference == ticket.Reference);
        Assert.Equal((31.88m, 30), (listed.Earning, listed.MinutesHeld));
        await Decide(admin, await RequestId(coaches[1], ticket), true);
        Assert.Equal(31.88m, (await Jobs(coaches[1])).Earnings!.Pending);
    }

    [Fact]
    public async Task Threes_takes_two_coaches_who_split_the_share()
    {
        // 2 hours of 3v3 at $50: $100, less 15%, is $85 for the two of them
        var (admin, coaches, ticket) = await TakenTicket("3v3 Hourly");
        var first = await Jobs(coaches[0]);
        Assert.Equal(OrderStatus.Open, first.Jobs.Single().Status);
        Assert.Equal(42.50m, first.Earnings!.Pending);

        // the second request is still waiting, and approving it starts the ticket
        var full = await Decide(admin, await RequestId(coaches[1], ticket), true);
        Assert.Equal(OrderStatus.InProgress, full.Status);
        Assert.Equal([42.50m, 42.50m], full.Coaches.Select(c => c.Share));

        // one log covers both, and can't be entered twice
        var sessions = await TestPlayer.Read<TicketSessionsDto>(await Log(coaches[0], ticket, 60, 2));
        Assert.Equal($"{coaches[0].Name} and {coaches[1].Name}", sessions.Sessions.Single().CoachName);
        Assert.Equal(HttpStatusCode.BadRequest, (await Log(coaches[1], ticket, 60, 2)).StatusCode);

        // the second coach leaves halfway with half of their half; the first one's is untouched
        var open = await TestPlayer.Read<AdminOrderDto>(await Remove(admin, ticket.TrackingCode, coaches[1]));
        Assert.Equal(OrderStatus.Open, open.Status);
        Assert.Equal(21.25m, Assert.Single(open.FormerCoaches).Amount);
        Assert.Equal((coaches[0].Name, 42.50m), (Assert.Single(open.Coaches).Name, open.Coaches[0].Share));

        // a third takes the empty place and gets the rest
        var last = await Admin();
        await TestPlayer.Read<List<BoardTicketDto>>(await last.Http.PostAsJsonAsync("/api/TicketBoard/Request",
            new RequestTicketRequest { Reference = ticket.Reference }, TestPlayer.Json));
        var again = await Decide(admin, await RequestId(last, ticket), true);
        Assert.Equal(OrderStatus.InProgress, again.Status);
        Assert.Equal(21.25m, again.Coaches.Single(c => c.Name == last.Name).Share);
    }

    // no site cut, as the site runs: 50% each, or 45% each when an advertiser takes 10%
    [Theory]
    [InlineData(100, 50)]
    [InlineData(90, 45)]
    public void Two_coaches_get_half_each(int coaches, int each)
    {
        var order = new Order { CoachCount = 2, BoosterEarning = coaches };
        Assert.Equal((each, each), (CoachPay.Share(order, 1), CoachPay.Share(order, 2)));
    }

    [Fact]
    public void The_chargeback_evidence_says_which_boxes_were_ticked()
    {
        var at = DateTimeOffset.UtcNow;
        AdminOrderDto Order(DateTimeOffset? refunds) => new()
        {
            ServiceName = "3v3 Hourly", ServiceKind = ServiceKind.Hourly, Hours = 2, PolicyVersion = ServicePolicy.Version,
            PolicyAcceptedAt = at, RefundTermsAcceptedAt = refunds,
        };
        var both = DisputeEvidenceText.Build(new TicketEvidenceDto { Order = Order(at) });
        Assert.Contains("two separate boxes", both.RefundPolicy);
        Assert.Contains("with two coaches", both.Product);
        // a ticket paid when there was one box doesn't claim two
        Assert.DoesNotContain("two separate boxes", DisputeEvidenceText.Build(new TicketEvidenceDto { Order = Order(null) }).RefundPolicy);
    }
}

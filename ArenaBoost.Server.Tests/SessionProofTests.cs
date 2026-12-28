using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// a coach logs each session, with a suggested Imgur screenshot, and a ticket can't be finished without a logged session
[Collection(AppCollection.Name)]
public class SessionProofTests(AppFactory app)
{
    private const string Done = "https://imgur.com/a/done123";

    // a paid ticket this coach is working on, hourly unless said otherwise
    private async Task<(TestPlayer Coach, OrderStatusDto Ticket)> Job(ServiceKind kind = ServiceKind.Hourly)
    {
        var coach = await TestPlayer.Create(app);
        await app.MakeAdmin(coach);
        await coach.SignInAgain();
        var buyer = await TestPlayer.Create(app);
        var coachId = await app.UserId(coach);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = await db.Services.AsNoTracking().FirstAsync(s => s.Kind == kind && s.IsActive);
        var ticket = await TestPlayer.Read<OrderStatusDto>(await buyer.Http.PostAsJsonAsync("/api/Order/Place", new PlaceOrderRequest
        {
            ServiceId = service.Id,
            Hours = 2,
            CurrentRating = 1800,
            DiscordId = "buyer",
            CharacterUrl = "https://worldofwarcraft.blizzard.com/en-us/character/us/stormrage/brannoc",
        }, TestPlayer.Json));
        await db.Orders.Where(o => o.TrackingCode == ticket.TrackingCode).ExecuteUpdateAsync(u => u
            .SetProperty(o => o.Status, OrderStatus.InProgress)
            .SetProperty(o => o.PaidAt, DateTimeOffset.UtcNow.AddHours(-3))
            .SetProperty(o => o.BoosterId, coachId));
        return (coach, ticket);
    }

    private static Task<HttpResponseMessage> Log(TestPlayer coach, string reference, string? screenshot = null) =>
        coach.Http.PostAsJsonAsync("/api/TicketBoard/LogSession", new LogSessionRequest
        {
            Reference = reference,
            HeldAt = DateTimeOffset.UtcNow.AddHours(-1),
            Minutes = 60,
            Summary = "Worked on opener timing and trades.",
            ScreenshotUrl = screenshot,
        }, TestPlayer.Json);

    // a session as it was logged before screenshots were asked for
    private async Task LogTheOldWay(TestPlayer coach, OrderStatusDto ticket, string? vod = null, string? discord = null, string? log = null)
    {
        var coachId = await app.UserId(coach);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.TicketSessions.Add(new TicketSession
        {
            OrderId = await db.Orders.Where(o => o.TrackingCode == ticket.TrackingCode).Select(o => o.Id).SingleAsync(),
            CoachId = coachId, HeldAt = DateTimeOffset.UtcNow.AddHours(-2), Minutes = 60, Summary = "Openers",
            VodUrl = vod, DiscordUrl = discord, DiscordLog = log, CreatedAt = DateTimeOffset.UtcNow.AddHours(-1),
        });
        await db.SaveChangesAsync();
    }

    private async Task<List<TicketSessionDto>> SeenByCustomer(OrderStatusDto ticket) =>
        (await TestPlayer.Read<TicketSessionsDto>(await app.CreateClient().GetAsync($"/api/Order/Sessions?trackingCode={ticket.TrackingCode}"))).Sessions;

    private static Task<HttpResponseMessage> Finish(TestPlayer coach, string reference) =>
        coach.Http.PostAsJsonAsync("/api/TicketBoard/MarkFinished", new RequestTicketRequest { Reference = reference }, TestPlayer.Json);

    private static async Task<string> Problem(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData($" {Done} ", Done)]
    public async Task The_screenshot_is_a_suggestion(string? link, string? kept)
    {
        var (coach, ticket) = await Job();
        await TestPlayer.Read<TicketSessionsDto>(await Log(coach, ticket.Reference, link));
        Assert.Equal(kept, Assert.Single(await SeenByCustomer(ticket)).ScreenshotUrl);
    }

    [Theory]
    [InlineData("https://imgur.com.evil.com/a/call123")]
    [InlineData("https://evil.com/imgur.com/a/call123")]
    [InlineData("https://evil.com/?https://imgur.com/a/call123")]
    [InlineData("https://notimgur.com/a/call123")]
    [InlineData("https://imgur.com@evil.com/a/call123")]
    [InlineData("http://imgur.com/a/call123")]
    [InlineData("http://i.imgur.com/call123.png")]
    [InlineData("https://imgur.com")]
    [InlineData("https://imgur.com/")]
    [InlineData("imgur.com/a/call123")]
    [InlineData("//imgur.com/a/call123")]
    [InlineData("javascript:alert(1)//imgur.com/a")]
    [InlineData("https://discord.com/channels/1/2/3")]
    public async Task A_screenshot_has_to_be_on_Imgur(string link)
    {
        var (coach, ticket) = await Job();
        Assert.Contains("Imgur link", await Problem(await Log(coach, ticket.Reference, link)));
        Assert.Empty(await SeenByCustomer(ticket));
    }

    [Theory]
    [InlineData("https://imgur.com/call123")]
    [InlineData("https://imgur.com/gallery/call123")]
    [InlineData("https://i.imgur.com/call123.png")]
    [InlineData("https://m.imgur.com/call123")]
    [InlineData("https://IMGUR.com/a/call123")]
    public async Task Any_Imgur_page_or_image_will_do(string link)
    {
        var (coach, ticket) = await Job();
        await TestPlayer.Read<TicketSessionsDto>(await Log(coach, ticket.Reference, link));
        Assert.Single(await SeenByCustomer(ticket));
    }

    [Fact]
    public async Task An_old_sessions_proof_stays_visible()
    {
        var (coach, ticket) = await Job();
        await LogTheOldWay(coach, ticket, "https://youtu.be/abc", "https://discord.com/channels/1/2/3", "20:01 Coach joined the call");
        var session = Assert.Single(await SeenByCustomer(ticket));
        Assert.Equal("https://youtu.be/abc", session.VodUrl);
        Assert.Equal("https://discord.com/channels/1/2/3", session.DiscordUrl);
        Assert.Equal("20:01 Coach joined the call", session.DiscordLog);
        Assert.Null(session.ScreenshotUrl);
    }

    [Fact]
    public async Task A_ticket_is_finished_only_after_a_logged_session()
    {
        var (coach, ticket) = await Job();
        Assert.Contains("Log at least one session", await Problem(await Finish(coach, ticket.Reference)));

        // another coach learns nothing about the ticket
        var (other, _) = await Job();
        Assert.Contains("isn't one of your tickets", await Problem(await Finish(other, ticket.Reference)));

        await TestPlayer.Read<TicketSessionsDto>(await Log(coach, ticket.Reference));
        var jobs = await TestPlayer.Read<BoosterJobsDto>(await Finish(coach, ticket.Reference));
        Assert.NotNull(jobs.Jobs.Single(j => j.Reference == ticket.Reference).CoachFinishedAt);
    }

    [Fact]
    public async Task An_old_session_with_a_Discord_log_still_finishes_a_ticket()
    {
        var (coach, ticket) = await Job();
        await LogTheOldWay(coach, ticket, log: "20:01 Coach joined the call");
        var jobs = await TestPlayer.Read<BoosterJobsDto>(await Finish(coach, ticket.Reference));
        Assert.NotNull(jobs.Jobs.Single(j => j.Reference == ticket.Reference).CoachFinishedAt);
    }
}

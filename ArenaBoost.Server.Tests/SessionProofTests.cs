using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// every session a coach logs carries proof that it took place, and a ticket can't be finished without one
[Collection(AppCollection.Name)]
public class SessionProofTests(AppFactory app)
{
    // a paid hourly ticket this coach is working on
    private async Task<(TestPlayer Coach, OrderStatusDto Ticket)> Job()
    {
        var coach = await TestPlayer.Create(app);
        await app.MakeAdmin(coach);
        await coach.SignInAgain();
        var buyer = await TestPlayer.Create(app);
        var coachId = await app.UserId(coach);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = await db.Services.AsNoTracking().FirstAsync(s => s.Kind == ServiceKind.Hourly && s.IsActive);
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

    private static Task<HttpResponseMessage> Log(TestPlayer coach, string reference, string? vod = null, string? discord = null, string? log = null) =>
        coach.Http.PostAsJsonAsync("/api/TicketBoard/LogSession", new LogSessionRequest
        {
            Reference = reference,
            HeldAt = DateTimeOffset.UtcNow.AddHours(-1),
            Minutes = 60,
            Summary = "Worked on opener timing and trades.",
            VodUrl = vod,
            DiscordUrl = discord,
            DiscordLog = log,
        }, TestPlayer.Json);

    private static Task<HttpResponseMessage> Finish(TestPlayer coach, string reference) =>
        coach.Http.PostAsJsonAsync("/api/TicketBoard/MarkFinished", new RequestTicketRequest { Reference = reference }, TestPlayer.Json);

    private static async Task<string> Problem(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task A_session_needs_proof()
    {
        var (coach, ticket) = await Job();
        Assert.Contains("Add proof", await Problem(await Log(coach, ticket.Reference)));
        Assert.Contains("Add proof", await Problem(await Log(coach, ticket.Reference, vod: "  ", log: " ")));
        Assert.Contains("VOD link", await Problem(await Log(coach, ticket.Reference, vod: "javascript:alert(1)")));
    }

    [Theory]
    [InlineData("https://example.com/channels/1/2/3")]
    [InlineData("https://notdiscord.com/channels/1/2/3")]
    [InlineData("https://discord.com.example.com/channels/1/2/3")]
    [InlineData("https://discord.com@example.com/channels/1/2/3")]
    [InlineData("http://discord.com/channels/1/2/3")]
    public async Task A_discord_link_has_to_point_at_discord(string link)
    {
        var (coach, ticket) = await Job();
        Assert.Contains("Discord link", await Problem(await Log(coach, ticket.Reference, discord: link)));
    }

    [Fact]
    public async Task The_customer_sees_the_proof()
    {
        var (coach, ticket) = await Job();
        await TestPlayer.Read<TicketSessionsDto>(await Log(coach, ticket.Reference,
            vod: "https://youtu.be/abc", discord: "https://discord.com/channels/1/2/3", log: "20:01 Coach joined the call"));
        var seen = await TestPlayer.Read<TicketSessionsDto>(await app.CreateClient().GetAsync($"/api/Order/Sessions?trackingCode={ticket.TrackingCode}"));
        var session = Assert.Single(seen.Sessions);
        Assert.Equal("https://youtu.be/abc", session.VodUrl);
        Assert.Equal("https://discord.com/channels/1/2/3", session.DiscordUrl);
        Assert.Equal("20:01 Coach joined the call", session.DiscordLog);
    }

    [Fact]
    public async Task A_ticket_is_finished_only_after_a_logged_session()
    {
        var (coach, ticket) = await Job();
        Assert.Contains("Log at least one session", await Problem(await Finish(coach, ticket.Reference)));

        // another coach learns nothing about the ticket
        var (other, _) = await Job();
        Assert.Contains("isn't one of your tickets", await Problem(await Finish(other, ticket.Reference)));

        await TestPlayer.Read<TicketSessionsDto>(await Log(coach, ticket.Reference, log: "20:01 Coach joined the call"));
        var jobs = await TestPlayer.Read<BoosterJobsDto>(await Finish(coach, ticket.Reference));
        Assert.NotNull(jobs.Jobs.Single(j => j.Reference == ticket.Reference).CoachFinishedAt);
    }
}

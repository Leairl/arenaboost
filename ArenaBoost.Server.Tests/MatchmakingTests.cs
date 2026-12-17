using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Tests.Infrastructure;

namespace ArenaBoost.Server.Tests;

// the Matchmaking membership: members ask staff for partners and a VOD review each month, staff reply
[Collection(LfgCollection.Name)]
public class MatchmakingTests(LfgAppFactory app)
{
    private static readonly DateTimeOffset NextMonth = DateTimeOffset.UtcNow.AddDays(20);

    private static Task<HttpResponseMessage> Ask(TestPlayer p, MatchmakingKind kind, string details = "Weeknights after 8pm EST", string? vod = null, long? characterId = null) =>
        p.Http.PostAsJsonAsync("/api/Lfg/RequestMatchmaking", new CreateMatchmakingRequest
        {
            Kind = kind,
            Bracket = LfgBracket.ThreeVsThree,
            Details = details,
            VodUrl = vod,
            CharacterId = characterId,
        }, TestPlayer.Json);

    private static async Task<MatchmakingDto> Mine(TestPlayer p) =>
        await TestPlayer.Read<MatchmakingDto>(await p.Http.GetAsync("/api/Lfg/Matchmaking"));

    private static async Task<string> Problem(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task Only_members_can_ask()
    {
        var player = await TestPlayer.Create(app);
        Assert.False((await Mine(player)).Member);
        Assert.Contains("for members", await Problem(await Ask(player, MatchmakingKind.Session)));

        await app.GiveMembership(player, NextMonth);
        var mine = await Mine(player);
        Assert.True(mine.Member);
        Assert.Equal(1, mine.VodReviewsLeft);
        await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.Session));
    }

    [Fact]
    public async Task A_lapsed_membership_can_no_longer_ask()
    {
        var player = await TestPlayer.Create(app);
        await app.GiveMembership(player, DateTimeOffset.UtcNow.AddDays(-1));
        Assert.False((await Mine(player)).Member);
        Assert.Contains("for members", await Problem(await Ask(player, MatchmakingKind.Session)));
    }

    [Fact]
    public async Task Session_requests_are_capped_and_can_be_cancelled_while_waiting()
    {
        var c = TestCharacter.Of("Rogue", "Subtlety", rating3v3: 2100);
        var player = await TestPlayer.Create(app, c);
        await app.GiveMembership(player, NextMonth);
        var characterId = (await player.Character(c)).Id;

        var first = await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.Session, characterId: characterId));
        var request = Assert.Single(first.Requests);
        Assert.Equal(MatchmakingStatus.Open, request.Status);
        Assert.Equal(c.Name, request.Character?.Name);

        await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.Session));
        await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.Session));
        Assert.Contains("3 session requests waiting", await Problem(await Ask(player, MatchmakingKind.Session)));

        var cancelled = await TestPlayer.Read<MatchmakingDto>(await player.Http.PostAsJsonAsync("/api/Lfg/CancelMatchmaking", new LfgIdRequest { Id = request.Id }, TestPlayer.Json));
        Assert.Equal(MatchmakingStatus.Cancelled, cancelled.Requests.Single(r => r.Id == request.Id).Status);
        await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.Session));
    }

    [Fact]
    public async Task Someone_elses_character_and_short_details_are_refused()
    {
        var other = TestCharacter.Of("Mage", "Frost", rating3v3: 2000);
        var stranger = await TestPlayer.Create(app, other);
        var player = await TestPlayer.Create(app);
        await app.GiveMembership(player, NextMonth);

        Assert.Contains("isn't one of yours", await Problem(await Ask(player, MatchmakingKind.Session, characterId: (await stranger.Character(other)).Id)));
        Assert.Equal(HttpStatusCode.BadRequest, (await Ask(player, MatchmakingKind.Session, details: "hi")).StatusCode);
    }

    [Fact]
    public async Task One_vod_review_a_month_and_it_needs_a_link()
    {
        var player = await TestPlayer.Create(app);
        await app.GiveMembership(player, NextMonth);

        Assert.Contains("link to your VOD", await Problem(await Ask(player, MatchmakingKind.VodReview, "Watch my 3v3 games")));
        Assert.Contains("link to your VOD", await Problem(await Ask(player, MatchmakingKind.VodReview, "Watch my 3v3 games", vod: "javascript:alert(1)")));

        var sent = await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.VodReview, "Watch my 3v3 games", vod: "https://youtu.be/abc"));
        Assert.Equal(0, sent.VodReviewsLeft);
        Assert.Contains("this month's VOD review", await Problem(await Ask(player, MatchmakingKind.VodReview, "And these", vod: "https://youtu.be/def")));

        // the membership renews: a new month, a new review
        await app.GiveMembership(player, NextMonth.AddMonths(1));
        Assert.Equal(1, (await Mine(player)).VodReviewsLeft);
        await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.VodReview, "And these", vod: "https://youtu.be/def"));
    }

    [Fact]
    public async Task A_cancelled_vod_review_gives_the_month_back()
    {
        var player = await TestPlayer.Create(app);
        await app.GiveMembership(player, NextMonth);
        var sent = await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.VodReview, "Watch my games", vod: "https://twitch.tv/videos/1"));
        var id = sent.Requests.Single().Id;
        var after = await TestPlayer.Read<MatchmakingDto>(await player.Http.PostAsJsonAsync("/api/Lfg/CancelMatchmaking", new LfgIdRequest { Id = id }, TestPlayer.Json));
        Assert.Equal(1, after.VodReviewsLeft);
    }

    [Fact]
    public async Task Staff_answer_and_the_member_sees_the_reply()
    {
        var member = await TestPlayer.Create(app);
        await app.GiveMembership(member, NextMonth);
        var id = (await TestPlayer.Read<MatchmakingDto>(await Ask(member, MatchmakingKind.Session, "Friday 9pm, pushing 2100"))).Requests.Single().Id;

        // a player who isn't staff can't see the requests
        Assert.Equal(HttpStatusCode.Forbidden, (await member.Http.GetAsync("/api/Lfg/AdminMatchmaking")).StatusCode);

        var staff = await TestPlayer.Create(app);
        await app.MakeAdmin(staff);
        await staff.SignInAgain();
        var list = await TestPlayer.Read<List<AdminMatchmakingRequestDto>>(await staff.Http.GetAsync("/api/Lfg/AdminMatchmaking"));
        var item = list.Single(i => i.Request.Id == id);
        Assert.Equal(member.Name, item.MemberName);

        // done needs a reply
        var noReply = await staff.Http.PostAsJsonAsync("/api/Lfg/AdminUpdateMatchmaking",
            new AdminUpdateMatchmakingRequest { Id = id, Status = MatchmakingStatus.Done }, TestPlayer.Json);
        Assert.Contains("reply", await Problem(noReply));

        await TestPlayer.Read<List<AdminMatchmakingRequestDto>>(await staff.Http.PostAsJsonAsync("/api/Lfg/AdminUpdateMatchmaking",
            new AdminUpdateMatchmakingRequest { Id = id, Status = MatchmakingStatus.InProgress }, TestPlayer.Json));
        // once staff are on it, the member can't cancel it
        Assert.Contains("already working", await Problem(await member.Http.PostAsJsonAsync("/api/Lfg/CancelMatchmaking", new LfgIdRequest { Id = id }, TestPlayer.Json)));

        var done = await TestPlayer.Read<List<AdminMatchmakingRequestDto>>(await staff.Http.PostAsJsonAsync("/api/Lfg/AdminUpdateMatchmaking",
            new AdminUpdateMatchmakingRequest { Id = id, Status = MatchmakingStatus.Done, StaffReply = "Friday 9pm EST with a resto druid and a fury warrior. Invite: discord.gg/x" }, TestPlayer.Json));
        Assert.DoesNotContain(done, i => i.Request.Id == id);

        var seen = (await Mine(member)).Requests.Single(r => r.Id == id);
        Assert.Equal(MatchmakingStatus.Done, seen.Status);
        Assert.Contains("resto druid", seen.StaffReply);
    }

    [Fact]
    public async Task The_catalog_shows_the_price_only_while_it_is_on_sale()
    {
        try
        {
            await app.SetMembership(enabled: true, price: 10m);
            var on = await TestPlayer.Read<LfgCatalogDto>(await app.CreateClient().GetAsync("/api/Lfg/Catalog"));
            Assert.Equal(10m, on.MatchmakingPrice);
            await app.SetMembership(enabled: false);
            var off = await TestPlayer.Read<LfgCatalogDto>(await app.CreateClient().GetAsync("/api/Lfg/Catalog"));
            Assert.Equal(0m, off.MatchmakingPrice);
        }
        finally
        {
            await app.SetMembership(enabled: false);
        }
    }
}

using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Tests.Infrastructure;

namespace ArenaBoost.Server.Tests;

// the Matchmaking subscription: subscribers ask staff for partners and a VOD review each month, staff reply
[Collection(AppCollection.Name)]
public class MatchmakingTests(AppFactory app)
{
    private static readonly DateTimeOffset NextMonth = DateTimeOffset.UtcNow.AddDays(20);

    private const string Rogue = "Brannoc-Stormrage, Subtlety Rogue, 2100 in 3v3";

    private static Task<HttpResponseMessage> Ask(TestPlayer p, MatchmakingKind kind, string details = "Weeknights after 8pm EST", string? vod = null, string character = Rogue) =>
        p.Http.PostAsJsonAsync("/api/Matchmaking/Request", new CreateMatchmakingRequest
        {
            Kind = kind,
            Character = character,
            Details = details,
            VodUrl = vod,
        }, TestPlayer.Json);

    private static Task<HttpResponseMessage> Cancel(TestPlayer p, long id) =>
        p.Http.PostAsJsonAsync("/api/Matchmaking/CancelRequest", new MatchmakingIdRequest { Id = id }, TestPlayer.Json);

    private static async Task<MatchmakingDto> Mine(TestPlayer p) =>
        await TestPlayer.Read<MatchmakingDto>(await p.Http.GetAsync("/api/Matchmaking/Mine"));

    private static async Task<string> Problem(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task Only_subscribers_can_ask()
    {
        var player = await TestPlayer.Create(app);
        var before = await Mine(player);
        Assert.False(before.Member);
        Assert.Equal(10m, before.MonthlyPrice);
        Assert.Contains("for subscribers", await Problem(await Ask(player, MatchmakingKind.Session)));

        await app.Subscribe(player, NextMonth);
        var mine = await Mine(player);
        Assert.True(mine.Member);
        Assert.Equal(1, mine.VodReviewsLeft);
        // no bracket to pick: it isn't recorded as one they never chose
        var sent = await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.Session));
        Assert.Null(Assert.Single(sent.Requests).Bracket);
    }

    [Fact]
    public async Task A_lapsed_subscription_can_no_longer_ask()
    {
        var player = await TestPlayer.Create(app);
        await app.Subscribe(player, DateTimeOffset.UtcNow.AddDays(-1));
        Assert.False((await Mine(player)).Member);
        Assert.Contains("for subscribers", await Problem(await Ask(player, MatchmakingKind.Session)));
    }

    [Fact]
    public async Task Session_requests_are_capped_and_can_be_cancelled_while_waiting()
    {
        var player = await TestPlayer.Create(app);
        await app.Subscribe(player, NextMonth);

        var first = await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.Session));
        var request = Assert.Single(first.Requests);
        Assert.Equal(MatchmakingStatus.Open, request.Status);
        Assert.Equal(Rogue, request.Character);

        await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.Session));
        await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.Session));
        Assert.Contains("3 session requests waiting", await Problem(await Ask(player, MatchmakingKind.Session)));

        var cancelled = await TestPlayer.Read<MatchmakingDto>(await Cancel(player, request.Id));
        Assert.Equal(MatchmakingStatus.Cancelled, cancelled.Requests.Single(r => r.Id == request.Id).Status);
        await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.Session));
    }

    [Fact]
    public async Task A_missing_character_and_short_details_are_refused()
    {
        var player = await TestPlayer.Create(app);
        await app.Subscribe(player, NextMonth);

        Assert.Contains("Add your character", await Problem(await Ask(player, MatchmakingKind.Session, character: "")));
        Assert.Contains("a little more", await Problem(await Ask(player, MatchmakingKind.Session, details: "hi")));
        Assert.Empty((await Mine(player)).Requests);
    }

    [Fact]
    public async Task One_vod_review_a_month_and_it_needs_a_link()
    {
        var player = await TestPlayer.Create(app);
        await app.Subscribe(player, NextMonth);

        Assert.Contains("link to your VOD", await Problem(await Ask(player, MatchmakingKind.VodReview, "Watch my 3v3 games")));
        Assert.Contains("link to your VOD", await Problem(await Ask(player, MatchmakingKind.VodReview, "Watch my 3v3 games", vod: "javascript:alert(1)")));

        var sent = await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.VodReview, "Watch my 3v3 games", vod: "https://youtu.be/abc"));
        Assert.Equal(0, sent.VodReviewsLeft);
        Assert.Contains("this month's VOD review", await Problem(await Ask(player, MatchmakingKind.VodReview, "And these", vod: "https://youtu.be/def")));

        // the subscription renews: a new month, a new review
        await app.Subscribe(player, NextMonth.AddMonths(1));
        Assert.Equal(1, (await Mine(player)).VodReviewsLeft);
        await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.VodReview, "And these", vod: "https://youtu.be/def"));
    }

    [Fact]
    public async Task A_cancelled_vod_review_gives_the_month_back()
    {
        var player = await TestPlayer.Create(app);
        await app.Subscribe(player, NextMonth);
        var sent = await TestPlayer.Read<MatchmakingDto>(await Ask(player, MatchmakingKind.VodReview, "Watch my games", vod: "https://twitch.tv/videos/1"));
        var id = sent.Requests.Single().Id;
        var after = await TestPlayer.Read<MatchmakingDto>(await Cancel(player, id));
        Assert.Equal(1, after.VodReviewsLeft);
    }

    [Fact]
    public async Task Staff_answer_and_the_member_sees_the_reply()
    {
        var member = await TestPlayer.Create(app);
        await app.Subscribe(member, NextMonth);
        var id = (await TestPlayer.Read<MatchmakingDto>(await Ask(member, MatchmakingKind.Session, "Friday 9pm, pushing 2100"))).Requests.Single().Id;

        // a player who isn't staff can't see the requests
        Assert.Equal(HttpStatusCode.Forbidden, (await member.Http.GetAsync("/api/Matchmaking/AdminRequests")).StatusCode);

        var staff = await TestPlayer.Create(app);
        await app.MakeAdmin(staff);
        await staff.SignInAgain();
        var list = await TestPlayer.Read<List<AdminMatchmakingRequestDto>>(await staff.Http.GetAsync("/api/Matchmaking/AdminRequests"));
        var item = list.Single(i => i.Request.Id == id);
        Assert.Equal(member.Name, item.MemberName);

        // done needs a reply
        var noReply = await staff.Http.PostAsJsonAsync("/api/Matchmaking/AdminUpdateRequest",
            new AdminUpdateMatchmakingRequest { Id = id, Status = MatchmakingStatus.Done }, TestPlayer.Json);
        Assert.Contains("reply", await Problem(noReply));

        await TestPlayer.Read<List<AdminMatchmakingRequestDto>>(await staff.Http.PostAsJsonAsync("/api/Matchmaking/AdminUpdateRequest",
            new AdminUpdateMatchmakingRequest { Id = id, Status = MatchmakingStatus.InProgress }, TestPlayer.Json));
        // once staff are on it, the member can't cancel it
        Assert.Contains("already working", await Problem(await Cancel(member, id)));

        var done = await TestPlayer.Read<List<AdminMatchmakingRequestDto>>(await staff.Http.PostAsJsonAsync("/api/Matchmaking/AdminUpdateRequest",
            new AdminUpdateMatchmakingRequest { Id = id, Status = MatchmakingStatus.Done, StaffReply = "Friday 9pm EST with a resto druid and a fury warrior. Invite: discord.gg/x" }, TestPlayer.Json));
        Assert.DoesNotContain(done, i => i.Request.Id == id);

        var seen = (await Mine(member)).Requests.Single(r => r.Id == id);
        Assert.Equal(MatchmakingStatus.Done, seen.Status);
        Assert.Contains("resto druid", seen.StaffReply);
    }

    [Fact]
    public async Task The_services_list_shows_the_price_only_while_it_is_on_sale()
    {
        try
        {
            var on = await TestPlayer.Read<MatchmakingOfferDto>(await app.CreateClient().GetAsync("/api/Matchmaking/Offer"));
            Assert.Equal(10m, on.MonthlyPrice);
            await app.SetOnSale(false);
            var off = await TestPlayer.Read<MatchmakingOfferDto>(await app.CreateClient().GetAsync("/api/Matchmaking/Offer"));
            Assert.Equal(0m, off.MonthlyPrice);
        }
        finally
        {
            await app.SetOnSale(true);
        }
    }

    [Fact]
    public async Task Only_staff_change_the_price_and_it_has_to_be_chargeable()
    {
        var player = await TestPlayer.Create(app);
        var change = new MatchmakingSettingsDto { OnSale = true, MonthlyPrice = 12m };
        Assert.Equal(HttpStatusCode.Forbidden, (await player.Http.PostAsJsonAsync("/api/Matchmaking/AdminUpdateSettings", change, TestPlayer.Json)).StatusCode);

        var staff = await TestPlayer.Create(app);
        await app.MakeAdmin(staff);
        await staff.SignInAgain();
        try
        {
            Assert.Contains("at least $0.50", await Problem(await staff.Http.PostAsJsonAsync("/api/Matchmaking/AdminUpdateSettings",
                new MatchmakingSettingsDto { OnSale = true, MonthlyPrice = 0.2m }, TestPlayer.Json)));
            var saved = await TestPlayer.Read<MatchmakingSettingsDto>(await staff.Http.PostAsJsonAsync("/api/Matchmaking/AdminUpdateSettings", change, TestPlayer.Json));
            Assert.Equal(12m, saved.MonthlyPrice);
            Assert.Equal(12m, (await TestPlayer.Read<MatchmakingOfferDto>(await app.CreateClient().GetAsync("/api/Matchmaking/Offer"))).MonthlyPrice);
        }
        finally
        {
            await app.SetOnSale(true);
        }
    }

    // Stripe is off in tests, so agreeing gets as far as "payments unavailable"
    [Fact]
    public async Task Subscribing_needs_the_policy_box_ticked()
    {
        var player = await TestPlayer.Create(app);
        Assert.Contains("service policy", await Problem(await player.Http.PostAsync("/api/Matchmaking/Subscribe", null)));
        Assert.Contains("service policy", await Problem(await player.Http.PostAsync("/api/Matchmaking/Subscribe?acceptPolicy=false", null)));
        // the cancellation and refund policy has a box of its own
        Assert.Contains("cancellation and refund policy", await Problem(await player.Http.PostAsync("/api/Matchmaking/Subscribe?acceptPolicy=true", null)));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await player.Http.PostAsync("/api/Matchmaking/Subscribe?acceptPolicy=true&acceptRefunds=true", null)).StatusCode);
        Assert.False((await Mine(player)).Member);
    }

    // staff answer requests without a subscription of their own
    [Fact]
    public async Task Staff_need_no_subscription()
    {
        var staff = await TestPlayer.Create(app);
        await app.MakeAdmin(staff);
        await staff.SignInAgain();
        var mine = await Mine(staff);
        Assert.True(mine.Member);
        Assert.True(mine.Exempt);
        await TestPlayer.Read<MatchmakingDto>(await Ask(staff, MatchmakingKind.Session));
    }
}

using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Tests.Infrastructure;

namespace ArenaBoost.Server.Tests;

// guaranteed rating is priced by brackets: every point costs the rate of the bracket it falls in
[Collection(AppCollection.Name)]
public class RatingPricingTests(AppFactory app)
{
    private static readonly RatingBracket[] TwoVsTwo =
    [
        new() { From = 0, To = 1400, PricePerPoint = 0.016m }, new() { From = 1400, To = 1600, PricePerPoint = 0.09m },
        new() { From = 1600, To = 1800, PricePerPoint = 0.12m }, new() { From = 1800, To = 2000, PricePerPoint = 0.19m },
        new() { From = 2000, To = 2100, PricePerPoint = 0.28m }, new() { From = 2100, To = 2200, PricePerPoint = 0.38m },
        new() { From = 2200, To = 2300, PricePerPoint = 0.52m },
    ];

    [Theory]
    // the milestone totals from the price sheet
    [InlineData(0, 1800, 64.40)]
    [InlineData(0, 2100, 130.40)]
    [InlineData(0, 2300, 220.40)]
    // a climb that starts and ends inside brackets pays only for its own points in each
    [InlineData(1550, 2050, 80.50)]
    [InlineData(1450, 1500, 4.50)]
    [InlineData(2100, 2100, 0)]
    public void A_climb_costs_each_brackets_rate_for_the_points_inside_it(int from, int to, decimal price) =>
        Assert.Equal(price, RatingPricing.Price(TwoVsTwo, from, to));

    [Fact]
    public async Task The_seeded_services_price_tickets_by_bracket()
    {
        var buyer = await TestPlayer.Create(app);
        async Task<decimal?> Quote(long serviceId, int from, int to) =>
            (await TestPlayer.Read<OrderStatusDto>(await buyer.Http.PostAsJsonAsync("/api/Order/Place", new PlaceOrderRequest
            {
                ServiceId = serviceId, CurrentRating = from, TargetRating = to,
                DiscordId = "pricing#1", CharacterUrl = "https://worldofwarcraft.blizzard.com/character/us/a/b",
            }, TestPlayer.Json))).QuotedPrice;

        // the price sheet's bracket totals: 1400–1600, 1600–1800 and 1800–2000 in 2v2
        Assert.Equal(80.00m, await Quote(1, 1400, 2000));
        Assert.Equal(319.00m, await Quote(2, 0, 2300));

        // a climb only starts and ends on a bracket's edge
        var offEdge = await buyer.Http.PostAsJsonAsync("/api/Order/Place", new PlaceOrderRequest
        {
            ServiceId = 1, CurrentRating = 1550, TargetRating = 2000,
            DiscordId = "pricing#1", CharacterUrl = "https://worldofwarcraft.blizzard.com/character/us/a/b",
        }, TestPlayer.Json);
        Assert.Equal(HttpStatusCode.BadRequest, offEdge.StatusCode);
        Assert.Contains("0, 1400, 1600, 1800, 2000, 2100, 2200, 2300", await offEdge.Content.ReadAsStringAsync());

        // nothing past the top bracket
        var tooHigh = await buyer.Http.PostAsJsonAsync("/api/Order/Place", new PlaceOrderRequest
        {
            ServiceId = 1, CurrentRating = 2000, TargetRating = 2400,
            DiscordId = "pricing#1", CharacterUrl = "https://worldofwarcraft.blizzard.com/character/us/a/b",
        }, TestPlayer.Json);
        Assert.Equal(HttpStatusCode.BadRequest, tooHigh.StatusCode);
    }

    [Theory]
    // 3v3 only, and only for climbs from the bottom to a rating with a promise
    [InlineData(2, 0, 1600, 3)]
    [InlineData(2, 0, 1800, 5)]
    [InlineData(2, 0, 2100, 7)]
    [InlineData(2, 0, 2200, 8)]
    [InlineData(2, 0, 1400, null)]
    [InlineData(2, 0, 2300, 9)]
    [InlineData(2, 0, 2000, 6)]
    [InlineData(2, 1600, 1800, null)]
    [InlineData(1, 0, 1800, null)]
    public async Task Time_guarantees_are_kept_on_the_ticket(long serviceId, int from, int to, int? hours)
    {
        var buyer = await TestPlayer.Create(app);
        var order = await TestPlayer.Read<OrderStatusDto>(await buyer.Http.PostAsJsonAsync("/api/Order/Place", new PlaceOrderRequest
        {
            ServiceId = serviceId, CurrentRating = from, TargetRating = to,
            DiscordId = "pricing#1", CharacterUrl = "https://worldofwarcraft.blizzard.com/character/us/a/b",
        }, TestPlayer.Json));
        Assert.Equal((decimal?)hours, order.GuaranteedHours);
    }

    [Fact]
    public async Task Road_to_Gladiator_is_one_price_and_VOD_reviews_are_paid_by_the_hour()
    {
        var buyer = await TestPlayer.Create(app);
        Task<HttpResponseMessage> Place(long serviceId, int? hours) =>
            buyer.Http.PostAsJsonAsync("/api/Order/Place", new PlaceOrderRequest
            {
                ServiceId = serviceId, Hours = hours,
                DiscordId = "pricing#1", CharacterUrl = "https://worldofwarcraft.blizzard.com/character/us/a/b",
            }, TestPlayer.Json);

        // no account sharing to accept: the customer plays on their own character
        var glad = await TestPlayer.Read<OrderStatusDto>(await Place(8, null));
        Assert.Equal(575.73m, glad.QuotedPrice);
        Assert.False(glad.IsPilot);
        Assert.Null(glad.Hours);
        Assert.Equal(0, glad.TargetRating);

        var vod = await TestPlayer.Read<OrderStatusDto>(await Place(9, 2));
        Assert.Equal(60.00m, vod.QuotedPrice);
        Assert.Equal(2, vod.Hours);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(9, null)).StatusCode);
    }

    [Fact]
    public void The_agreement_says_what_was_promised()
    {
        var climb = new Order { CurrentRating = 0, TargetRating = 1800, GuaranteedHours = 5 };
        Assert.Contains("from a rating of 0 to 1800, reached within 5 hours of play or refunded in full",
            CoachingAgreement.Render(climb, "3v3 Guaranteed rating", ""));
        Assert.DoesNotContain("hours of play", CoachingAgreement.Render(new Order { TargetRating = 2000 }, "3v3 Guaranteed rating", ""));
        var title = CoachingAgreement.Render(new Order(), "Road to Gladiator", "");
        Assert.Contains("alongside our coaches until they earn the title", title);
        Assert.Contains("No one logs in to the Client's account", title);
    }

    [Fact]
    public async Task Admins_cannot_save_brackets_with_gaps_and_the_brackets_set_the_rating_range()
    {
        var admin = await TestPlayer.Create(app);
        await app.MakeAdmin(admin);
        await admin.SignInAgain();
        ServiceInput Input(params RatingBracket[] brackets) => new()
        {
            Game = "World of Warcraft", Name = "Bracket test", Kind = ServiceKind.GuaranteedRating,
            MinRating = 0, MaxRating = 1, RatingBrackets = [.. brackets], IsActive = false,
        };

        var gap = await admin.Http.PostAsJsonAsync("/api/Admin/CreateService", Input(
            new() { From = 0, To = 1500, PricePerPoint = 0.02m }, new() { From = 1600, To = 2000, PricePerPoint = 0.2m }), TestPlayer.Json);
        Assert.Equal(HttpStatusCode.BadRequest, gap.StatusCode);
        Assert.Contains("must start at 1500", await gap.Content.ReadAsStringAsync());

        var free = await admin.Http.PostAsJsonAsync("/api/Admin/CreateService", Input(
            new RatingBracket { From = 0, To = 1500, PricePerPoint = 0m }), TestPlayer.Json);
        Assert.Equal(HttpStatusCode.BadRequest, free.StatusCode);

        var saved = await TestPlayer.Read<BoostService>(await admin.Http.PostAsJsonAsync("/api/Admin/CreateService", Input(
            new() { From = 1000, To = 1500, PricePerPoint = 0.02m }, new() { From = 1500, To = 2000, PricePerPoint = 0.2m }), TestPlayer.Json));
        Assert.Equal(1000, saved.MinRating);
        Assert.Equal(2000, saved.MaxRating);
        Assert.Equal(2, saved.RatingBrackets.Count);
    }
}

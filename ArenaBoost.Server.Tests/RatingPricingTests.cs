using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Tests.Infrastructure;

namespace ArenaBoost.Server.Tests;

// what can be ordered and what it costs. Guaranteed rating isn't sold any more; its bracket records are still checked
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

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(BoostService.CustomId)]
    public async Task Rating_title_pilot_and_custom_services_cannot_be_ordered(long serviceId)
    {
        var buyer = await TestPlayer.Create(app);
        var refused = await Place(buyer, serviceId, 2);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("isn't available", await refused.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Hourly_coaching_and_VOD_reviews_are_paid_by_the_hour()
    {
        var buyer = await TestPlayer.Create(app);
        Assert.Equal(50.00m, (await TestPlayer.Read<OrderStatusDto>(await Place(buyer, 4, 2, 1800))).QuotedPrice);

        var vod = await TestPlayer.Read<OrderStatusDto>(await Place(buyer, 9, 2));
        Assert.Equal(60.00m, vod.QuotedPrice);
        Assert.Equal(2, vod.Hours);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(buyer, 9, null)).StatusCode);
    }

    [Theory]
    [InlineData(4, 0, 50)]
    [InlineData(4, 2299, 50)]
    [InlineData(4, 2300, 60)]
    [InlineData(5, 2299, 100)]
    [InlineData(5, 2300, 120)]
    [InlineData(5, 2900, 120)]
    public async Task Hourly_coaching_costs_more_from_2300(long serviceId, int rating, decimal price)
    {
        var buyer = await TestPlayer.Create(app);
        var ticket = await TestPlayer.Read<OrderStatusDto>(await Place(buyer, serviceId, 2, rating));
        Assert.Equal((price, rating), (ticket.QuotedPrice, ticket.CurrentRating));
    }

    [Fact]
    public async Task Hourly_coaching_needs_a_rating()
    {
        var refused = await Place(await TestPlayer.Create(app), 4, 2);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("current rating", await refused.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> Place(TestPlayer buyer, long serviceId, int? hours, int? rating = null) =>
        buyer.Http.PostAsJsonAsync("/api/Order/Place", new PlaceOrderRequest
        {
            ServiceId = serviceId, Hours = hours, CurrentRating = rating,
            DiscordId = "pricing#1", CharacterUrl = "https://worldofwarcraft.blizzard.com/character/us/a/b",
        }, TestPlayer.Json);

    [Fact]
    public void The_agreement_says_what_was_promised()
    {
        var climb = new Order { CurrentRating = 0, TargetRating = 1800, GuaranteedHours = 5 };
        Assert.Contains("from a rating of 0 to 1800, reached within 5 hours of play or refunded in full",
            CoachingAgreement.Render(climb, "3v3 Guaranteed rating", ServiceKind.GuaranteedRating, ""));
        Assert.DoesNotContain("hours of play", CoachingAgreement.Render(new Order { TargetRating = 2000 }, "3v3 Guaranteed rating", ServiceKind.GuaranteedRating, ""));
        var title = CoachingAgreement.Render(new Order(), "Road to Gladiator", ServiceKind.Title, "");
        Assert.Contains("alongside our coaches until they earn the title", title);
        Assert.Contains("No one logs in to the Client's account", title);
    }

    [Fact]
    public void Only_live_coaching_is_limited_to_NA_accounts()
    {
        var order = new Order { Hours = 2 };
        Assert.Contains("North American (NA) region", CoachingAgreement.Render(order, "2v2 Hourly", ServiceKind.Hourly, ""));
        Assert.DoesNotContain("North American", CoachingAgreement.Render(order, "VOD review", ServiceKind.VodReview, ""));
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

        // the record can be kept, but not put back on sale
        var onSale = Input(new RatingBracket { From = 1000, To = 1500, PricePerPoint = 0.02m });
        onSale.IsActive = true;
        var refused = await admin.Http.PostAsJsonAsync("/api/Admin/CreateService", onSale, TestPlayer.Json);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("no longer sold", await refused.Content.ReadAsStringAsync());
    }
}

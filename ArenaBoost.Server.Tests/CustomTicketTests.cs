using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// custom tickets: an admin sets the title, description and price, sends the customer the link, and earns all of it
[Collection(AppCollection.Name)]
public class CustomTicketTests(AppFactory app)
{
    private async Task<TestPlayer> Admin()
    {
        var admin = await TestPlayer.Create(app);
        await app.MakeAdmin(admin);
        await admin.SignInAgain();
        return admin;
    }

    private static PlaceCustomOrderRequest Request(decimal price = 137.50m) => new()
    {
        CustomerName = "Jamie Customer",
        DiscordId = "jamie",
        Title = "Healer coaching package",
        Description = "Three live sessions on positioning and cooldowns, plus a written plan.",
        Price = price,
    };

    private static Task<HttpResponseMessage> Place(TestPlayer p, PlaceCustomOrderRequest r) =>
        p.Http.PostAsJsonAsync("/api/Order/PlaceCustom", r, TestPlayer.Json);

    private static async Task<AdvertisedTicketDto> Placed(TestPlayer admin) =>
        await TestPlayer.Read<AdvertisedTicketDto>(await Place(admin, Request()));

    private static async Task<BoosterJobsDto> Jobs(TestPlayer p) =>
        await TestPlayer.Read<BoosterJobsDto>(await p.Http.GetAsync("/api/TicketBoard/MyJobs"));

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> read)
    {
        using var scope = app.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task Only_admins_can_open_one()
    {
        var buyer = await TestPlayer.Create(app);
        Assert.Equal(HttpStatusCode.Forbidden, (await Place(buyer, Request())).StatusCode);
    }

    [Fact]
    public async Task Whoever_opens_it_earns_the_whole_price()
    {
        var admin = await Admin();
        var ticket = await Placed(admin);
        Assert.Equal(137.50m, ticket.QuotedPrice);
        Assert.Equal(137.50m, ticket.Earning);
        Assert.Equal(0, ticket.DiscountPercent);

        var adminId = await app.UserId(admin);
        var order = await Db(db => db.Orders.SingleAsync(o => o.TrackingCode == ticket.TrackingCode));
        Assert.Equal(adminId, order.BoosterId);
        Assert.Equal(137.50m, order.BoosterEarning);
        Assert.Equal(0, order.SiteEarning);
        Assert.Equal(0, order.AdvertiserEarning);
        Assert.Null(order.AdvertiserId);
        Assert.False(order.IsTitle);
    }

    [Fact]
    public async Task The_customer_sees_what_was_agreed_from_the_link_alone()
    {
        var ticket = await Placed(await Admin());
        var visitor = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var seen = await TestPlayer.Read<OrderStatusDto>(await visitor.GetAsync($"/api/Order/GetStatus?trackingCode={ticket.TrackingCode}"));
        Assert.True(seen.IsCustom);
        Assert.Equal(ServiceKind.Custom, seen.ServiceKind);
        Assert.Equal("Healer coaching package", seen.ServiceName);
        Assert.Equal(Request().Description, seen.CustomDescription);
        Assert.Equal(137.50m, seen.QuotedPrice);
        Assert.Equal(OrderStatus.AwaitingPayment, seen.Status);
        Assert.Equal("", seen.CharacterUrl);
    }

    [Fact]
    public async Task Payment_starts_the_work_without_the_coach_board()
    {
        var admin = await Admin();
        var ticket = await Placed(admin);
        // unpaid: listed, but not money yet
        var before = await Jobs(admin);
        Assert.Equal(OrderStatus.AwaitingPayment, Assert.Single(before.Jobs).Status);
        Assert.Equal(0, before.Earnings!.Pending);

        // what a paid Stripe session does; a second notice of the same payment changes nothing
        using (var scope = app.Services.CreateScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
            Assert.True(await orders.MarkPaid(ticket.TrackingCode, "cs_test_custom", "pi_test_custom"));
            Assert.False(await orders.MarkPaid(ticket.TrackingCode, "cs_test_custom", "pi_test_custom"));
        }

        var after = await Jobs(admin);
        Assert.Equal(OrderStatus.InProgress, Assert.Single(after.Jobs).Status);
        Assert.Equal(137.50m, after.Earnings!.Pending);
        var board = await TestPlayer.Read<List<BoardTicketDto>>(await admin.Http.GetAsync("/api/TicketBoard/Open"));
        Assert.DoesNotContain(board, t => t.Reference == ticket.Reference);
    }

    [Fact]
    public async Task A_session_can_be_logged_once_its_paid()
    {
        var admin = await Admin();
        var ticket = await Placed(admin);
        await Db(db => db.Orders.Where(o => o.TrackingCode == ticket.TrackingCode).ExecuteUpdateAsync(u => u
            .SetProperty(o => o.Status, OrderStatus.InProgress).SetProperty(o => o.PaidAt, DateTimeOffset.UtcNow.AddHours(-3))));
        Task<HttpResponseMessage> Log() => admin.Http.PostAsJsonAsync("/api/TicketBoard/LogSession", new LogSessionRequest
        {
            Reference = ticket.Reference, HeldAt = DateTimeOffset.UtcNow.AddHours(-1), Minutes = 60,
            Summary = "Positioning and cooldowns.", VodUrl = "https://youtu.be/abc",
        }, TestPlayer.Json);
        var agreement = await TestPlayer.Read<AgreementDto>(await app.CreateClient().GetAsync($"/api/Order/Agreement?trackingCode={ticket.TrackingCode}"));
        Assert.Contains("Healer coaching package", agreement.Text);
        Assert.Contains("North American (NA) region", agreement.Text);
        await TestPlayer.Read<TicketSessionsDto>(await Log());
    }

    [Fact]
    public async Task Paid_outside_Stripe_it_goes_in_progress_too()
    {
        var admin = await Admin();
        var ticket = await Placed(admin);
        var updated = await TestPlayer.Read<AdminOrderDto>(await admin.Http.PostAsJsonAsync("/api/Admin/SetOrderStatus",
            new SetOrderStatusRequest { TrackingCode = ticket.TrackingCode, Status = OrderStatus.Open }, TestPlayer.Json));
        Assert.Equal(OrderStatus.InProgress, updated.Status);
        Assert.NotNull(updated.PaidAt);
    }

    [Fact]
    public async Task The_public_catalog_lists_only_hourly_coaching_and_VOD_reviews()
    {
        var visitor = app.CreateClient();
        var services = await TestPlayer.Read<List<BoostService>>(await visitor.GetAsync("/api/Catalog/GetServices"));
        Assert.NotEmpty(services);
        Assert.All(services, s => Assert.True(s.Kind is ServiceKind.Hourly or ServiceKind.VodReview));
    }

    [Fact]
    public async Task Price_description_and_character_link_are_checked()
    {
        var admin = await Admin();
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(admin, Request(price: 0))).StatusCode);

        var vague = Request();
        vague.Description = "stuff";
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(admin, vague)).StatusCode);

        var badLink = Request();
        badLink.CharacterUrl = "javascript:alert(1)";
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(admin, badLink)).StatusCode);

        Assert.Equal(12.35m, (await TestPlayer.Read<AdvertisedTicketDto>(await Place(admin, Request(price: 12.345m)))).QuotedPrice);
    }
}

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
        Task<HttpResponseMessage> Log(string? call, string? game = null) => admin.Http.PostAsJsonAsync("/api/TicketBoard/LogSession", new LogSessionRequest
        {
            Reference = ticket.Reference, HeldAt = DateTimeOffset.UtcNow.AddHours(-1), Minutes = 60,
            Summary = "Positioning and cooldowns.", CallScreenshotUrl = call, GameScreenshotUrl = game,
        }, TestPlayer.Json);
        var agreement = await TestPlayer.Read<AgreementDto>(await app.CreateClient().GetAsync($"/api/Order/Agreement?trackingCode={ticket.TrackingCode}"));
        Assert.Contains("Healer coaching package", agreement.Text);
        Assert.Contains("North American (NA) region", agreement.Text);

        // the call is always needed; the last game only if there is one
        const string call = "https://imgur.com/a/call123";
        foreach (var (without, says) in new[] { (await Log(null), "Add a screenshot"), (await Log(call, "https://imgur.com.evil.com/a/game123"), "Imgur link") })
        {
            Assert.Equal(HttpStatusCode.BadRequest, without.StatusCode);
            Assert.Contains(says, await without.Content.ReadAsStringAsync());
        }
        var logged = await TestPlayer.Read<TicketSessionsDto>(await Log(call));
        Assert.Equal((call, (string?)null), (Assert.Single(logged.Sessions).CallScreenshotUrl, logged.Sessions[0].GameScreenshotUrl));
    }

    private static Task<HttpResponseMessage> Write(HttpClient http, Guid code) =>
        http.PostAsJsonAsync("/api/Order/PostMessage", new PostMessageRequest { TrackingCode = code, Body = "When do we start?" }, TestPlayer.Json);

    private static Task<HttpResponseMessage> WriteAsCoach(TestPlayer coach, string reference) =>
        coach.Http.PostAsJsonAsync("/api/TicketBoard/PostJobMessage", new PostJobMessageRequest { Reference = reference, Body = "Tonight at 8." }, TestPlayer.Json);

    private Task<int> Messages(Guid code) =>
        Db(db => db.TicketMessages.CountAsync(m => db.Orders.Any(o => o.Id == m.OrderId && o.TrackingCode == code)));

    [Fact]
    public async Task It_has_no_messages()
    {
        var admin = await Admin();
        var otherAdmin = await Admin();
        var buyer = await TestPlayer.Create(app);
        var buyerId = await app.UserId(buyer);
        var ticket = await Placed(admin);
        await Db(db => db.Orders.Where(o => o.TrackingCode == ticket.TrackingCode).ExecuteUpdateAsync(u => u.SetProperty(o => o.BuyerId, buyerId)));

        // from the link alone, as the customer with an account, as an admin, and as its coach
        foreach (var refused in new[]
        {
            await Write(app.CreateClient(), ticket.TrackingCode), await Write(buyer.Http, ticket.TrackingCode),
            await Write(otherAdmin.Http, ticket.TrackingCode), await Write(admin.Http, ticket.TrackingCode),
            await WriteAsCoach(admin, ticket.Reference),
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("support@conquestcoaching.io", await refused.Content.ReadAsStringAsync());
        }
        Assert.Equal(0, await Messages(ticket.TrackingCode));
    }

    // what each side's lists count as new on a ticket
    private static async Task<(int Customer, int Coach, int Admin)> Unread(TestPlayer buyer, TestPlayer coach, TestPlayer admin, string reference)
    {
        var mine = await TestPlayer.Read<List<OrderStatusDto>>(await buyer.Http.GetAsync("/api/Order/Mine"));
        var page = await TestPlayer.Read<AdminOrderPageDto>(await admin.Http.GetAsync("/api/Admin/GetOrders?pageSize=100"));
        return (mine.Single(o => o.Reference == reference).UnreadMessages, (await Jobs(coach)).Jobs.Single(j => j.Reference == reference).UnreadMessages,
            page.Items.Single(o => o.Reference == reference).UnreadMessages);
    }

    // two paid tickets for the same buyer with the same coach, alike except that one is custom
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Messages_from_before_dont_count_as_new_but_a_normal_tickets_do(bool custom)
    {
        var coach = await Admin();
        var admin = await Admin();
        var buyer = await TestPlayer.Create(app);
        var (coachId, buyerId) = (await app.UserId(coach), await app.UserId(buyer));
        var ticket = await Placed(coach);
        await Db(async db =>
        {
            var order = await db.Orders.SingleAsync(o => o.TrackingCode == ticket.TrackingCode);
            order.BuyerId = buyerId;
            (order.Status, order.PaidAt) = (OrderStatus.InProgress, DateTimeOffset.UtcNow.AddHours(-3));
            if (!custom)
            {
                order.ServiceId = await db.Services.Where(s => s.Kind == ServiceKind.Hourly && s.IsActive).Select(s => s.Id).FirstAsync();
                (order.CustomTitle, order.CustomDescription, order.Hours) = (null, null, 2);
            }
            db.TicketMessages.AddRange(
                new TicketMessage { OrderId = order.Id, AuthorId = buyerId, AuthorName = buyer.Name, AuthorRole = "Customer", Body = "Hi", CreatedAt = DateTimeOffset.UtcNow.AddHours(-2) },
                new TicketMessage { OrderId = order.Id, AuthorId = coachId, AuthorName = coach.Name, AuthorRole = "Coach", Body = "Hello", CreatedAt = DateTimeOffset.UtcNow.AddHours(-1) });
            return await db.SaveChangesAsync();
        });
        Assert.Equal(custom ? (0, 0, 0) : (1, 1, 2), await Unread(buyer, coach, admin, ticket.Reference));
    }

    [Fact]
    public async Task A_normal_ticket_still_has_messages()
    {
        var coach = await Admin();
        var admin = await Admin();
        var buyer = await TestPlayer.Create(app);
        var coachId = await app.UserId(coach);
        var serviceId = await Db(db => db.Services.Where(s => s.Kind == ServiceKind.Hourly && s.IsActive).Select(s => s.Id).FirstAsync());
        var ticket = await TestPlayer.Read<OrderStatusDto>(await buyer.Http.PostAsJsonAsync("/api/Order/Place", new PlaceOrderRequest
        {
            ServiceId = serviceId, Hours = 2, CurrentRating = 1800, DiscordId = "buyer",
            CharacterUrl = "https://worldofwarcraft.blizzard.com/en-us/character/us/stormrage/brannoc",
        }, TestPlayer.Json));
        await Db(db => db.Orders.Where(o => o.TrackingCode == ticket.TrackingCode).ExecuteUpdateAsync(u => u
            .SetProperty(o => o.Status, OrderStatus.InProgress).SetProperty(o => o.PaidAt, DateTimeOffset.UtcNow).SetProperty(o => o.BoosterId, coachId)));

        Assert.Equal("Customer", (await TestPlayer.Read<TicketMessageDto>(await Write(buyer.Http, ticket.TrackingCode))).AuthorRole);
        Assert.Equal("Coach", (await TestPlayer.Read<TicketMessageDto>(await WriteAsCoach(coach, ticket.Reference))).AuthorRole);
        Assert.Equal("Admin", (await TestPlayer.Read<TicketMessageDto>(await Write(admin.Http, ticket.TrackingCode))).AuthorRole);
        Assert.Equal(3, await Messages(ticket.TrackingCode));
        Assert.Equal((2, 2, 2), await Unread(buyer, coach, admin, ticket.Reference));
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

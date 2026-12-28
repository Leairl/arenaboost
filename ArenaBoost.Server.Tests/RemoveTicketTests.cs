using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// an admin takes tickets nobody needs off the list, without losing their records
[Collection(AppCollection.Name)]
public class RemoveTicketTests(AppFactory app)
{
    private async Task<(TestPlayer Buyer, OrderStatusDto Ticket)> Placed(Action<Order>? change = null)
    {
        var buyer = await TestPlayer.Create(app);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ticket = await TestPlayer.Read<OrderStatusDto>(await buyer.Http.PostAsJsonAsync("/api/Order/Place", new PlaceOrderRequest
        {
            ServiceId = await db.Services.Where(s => s.Name == "2v2 Hourly").Select(s => s.Id).SingleAsync(), Hours = 2, CurrentRating = 1800,
            DiscordId = "buyer", CharacterUrl = "https://worldofwarcraft.blizzard.com/en-us/character/us/stormrage/brannoc",
        }, TestPlayer.Json));
        change?.Invoke(await db.Orders.SingleAsync(o => o.TrackingCode == ticket.TrackingCode));
        await db.SaveChangesAsync();
        return (buyer, ticket);
    }

    private async Task<TestPlayer> Admin()
    {
        var admin = await TestPlayer.Create(app);
        await app.GiveRole(admin, RoleNames.Admin);
        return admin;
    }

    private static Task<HttpResponseMessage> Post(TestPlayer who, string action, OrderStatusDto t) =>
        who.Http.PostAsJsonAsync($"/api/Admin/{action}", new TicketActionRequest { TrackingCode = t.TrackingCode }, TestPlayer.Json);

    private static async Task<bool> Listed(TestPlayer admin, OrderStatusDto t, bool removed = false) =>
        (await TestPlayer.Read<AdminOrderPageDto>(await admin.Http.GetAsync($"/api/Admin/GetOrders?pageSize=100&removed={removed}"))).Items.Any(o => o.Reference == t.Reference);

    private static async Task<int> Mine(TestPlayer buyer) =>
        (await TestPlayer.Read<List<OrderStatusDto>>(await buyer.Http.GetAsync("/api/Order/Mine"))).Count;

    [Fact]
    public async Task An_unpaid_ticket_goes_and_can_come_back()
    {
        var admin = await Admin();
        var (buyer, ticket) = await Placed();
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(buyer, "RemoveOrder", ticket)).StatusCode);

        var dto = await TestPlayer.Read<AdminOrderDto>(await Post(admin, "RemoveOrder", ticket));
        // its link can't be paid any more
        Assert.Equal(OrderStatus.Cancelled, dto.Status);
        Assert.NotNull(dto.RemovedAt);
        Assert.False(await Listed(admin, ticket));
        Assert.True(await Listed(admin, ticket, removed: true));
        Assert.Equal(0, await Mine(buyer));

        await TestPlayer.Read<AdminOrderDto>(await Post(admin, "PutBackOrder", ticket));
        Assert.True(await Listed(admin, ticket));
        Assert.Equal(1, await Mine(buyer));
    }

    [Theory]
    [InlineData("in progress")]
    [InlineData("clearing")]
    [InlineData("dispute")]
    [InlineData("refund request")]
    public async Task Not_while_something_needs_doing(string problem)
    {
        var admin = await Admin();
        var (_, ticket) = await Placed(o =>
        {
            if (problem == "clearing") { o.PaymentProcessingAt = DateTimeOffset.UtcNow; return; }
            (o.PaidAt, o.Status) = (DateTimeOffset.UtcNow, problem == "in progress" ? OrderStatus.InProgress : OrderStatus.Completed);
            if (problem == "dispute") (o.DisputeId, o.DisputeStatus) = ("dp_remove", "needs_response");
            if (problem == "refund request") o.RefundRequestStatus = RefundRequestStatus.Pending;
        });
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, "RemoveOrder", ticket)).StatusCode);
        Assert.True(await Listed(admin, ticket));
    }

    // the customer keeps their receipt, and a later dispute brings it back to the admins
    [Fact]
    public async Task A_paid_one_stays_with_its_customer_and_returns_for_a_dispute()
    {
        var admin = await Admin();
        var (buyer, ticket) = await Placed(o => (o.PaidAt, o.Status) = (DateTimeOffset.UtcNow, OrderStatus.Completed));
        Assert.Equal(OrderStatus.Completed, (await TestPlayer.Read<AdminOrderDto>(await Post(admin, "RemoveOrder", ticket))).Status);
        Assert.False(await Listed(admin, ticket));
        Assert.Equal(1, await Mine(buyer));

        using var scope = app.Services.CreateScope();
        var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
        await orders.RecordDispute((await orders.Find(ticket.TrackingCode))!.Id, "dp_late", "needs_response", "fraudulent", 50m, null);
        Assert.True(await Listed(admin, ticket));
    }
}

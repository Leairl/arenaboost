using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// guaranteed rating, titles and pilots are no longer sold: nothing may put one back on sale or start an unpaid one
[Collection(AppCollection.Name)]
public class RetiredSalesTests(AppFactory app)
{
    [Theory]
    [InlineData("Gladiator pilot for season 3")]
    [InlineData("2400 rating guaranteed in a week")]
    [InlineData("Arena boosting, five wins")]
    [InlineData("We connect through a VPN")]
    [InlineData("Account sharing, five sessions")]
    public void Wording_that_offers_something_else_is_refused(string text) => Assert.NotNull(SalesWording.Problem(text));

    [Theory]
    [InlineData("Five one-hour 2v2 coaching sessions, played alongside your coach")]
    [InlineData("No rating is guaranteed. You play your own character.")]
    [InlineData("Results are not guaranteed, and there is no account sharing")]
    [InlineData("How to carry your team when you're trained in the opener")]
    public void Coaching_is_fine(string text) => Assert.Null(SalesWording.Problem(text));

    [Fact]
    public async Task An_unpaid_retired_ticket_can_only_be_cancelled()
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
        var order = Ticket();
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<OrderValidationException>(() => orders.SetStatus(order.TrackingCode, OrderStatus.Open));
        await Assert.ThrowsAsync<OrderValidationException>(() => orders.SetStatus(order.TrackingCode, OrderStatus.InProgress));
        Assert.Equal(OrderStatus.Cancelled, (await orders.SetStatus(order.TrackingCode, OrderStatus.Cancelled))!.Status);

        // one already paid for is still delivered
        var paid = Ticket();
        paid.PaidAt = DateTimeOffset.UtcNow;
        db.Orders.Add(paid);
        await db.SaveChangesAsync();
        Assert.Equal(OrderStatus.InProgress, (await orders.SetStatus(paid.TrackingCode, OrderStatus.InProgress))!.Status);
    }

    [Fact]
    public async Task A_retired_service_cannot_become_an_hourly_one()
    {
        using var scope = app.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();
        var retired = (await catalog.GetAll()).First(s => ServiceKinds.IsRetired(s.Kind));
        await Assert.ThrowsAsync<OrderValidationException>(() => catalog.Update(retired.Id, new ServiceInput
        {
            Game = retired.Game, Name = "2v2 coaching", Description = "Coaching", Kind = ServiceKind.Hourly,
            MinRating = 0, MaxRating = 2000, PricePerHour = 20, IsActive = true,
        }));
    }

    [Fact]
    public void Custom_tickets_are_refunded_by_the_part_not_delivered()
    {
        var custom = new Order { CustomTitle = "Five sessions", CustomDescription = "Five coaching sessions" };
        Assert.Contains("the part not yet delivered", CoachingAgreement.Render(custom, "Custom service", ServiceKind.Custom, ""));
        Assert.Contains("unused time", CoachingAgreement.Render(new Order { Hours = 2 }, "2v2 Hourly", ServiceKind.Hourly, ""));
    }

    private static Order Ticket() => new()
    {
        TrackingCode = Guid.NewGuid(), Reference = AccountService.RandomCode(8), ServiceId = 1, CustomerName = "Old customer",
        DiscordId = "old", CurrentRating = 1500, TargetRating = 1800, QuotedPrice = 50, ListPrice = 50,
        Status = OrderStatus.AwaitingPayment, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };
}

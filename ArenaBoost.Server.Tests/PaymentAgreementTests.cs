using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// the coaching agreement is signed on the payment page, and counts once the ticket is paid
[Collection(AppCollection.Name)]
public class PaymentAgreementTests(AppFactory app)
{
    private const string Character = "https://worldofwarcraft.blizzard.com/en-us/character/us/stormrage/brannoc";

    private async Task<(OrderStatusDto Ticket, AgreementDto Shown)> Placed(int rating = 1800)
    {
        var buyer = await TestPlayer.Create(app);
        long serviceId;
        using (var scope = app.Services.CreateScope())
            serviceId = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Services.Where(s => s.Name == "2v2 Hourly").Select(s => s.Id).SingleAsync();
        var shown = await TestPlayer.Read<AgreementDto>(await buyer.Http.PostAsJsonAsync("/api/Order/PreviewAgreement",
            new AgreementPreviewRequest { ServiceId = serviceId, Hours = 2, CurrentRating = rating, CharacterUrl = Character }, TestPlayer.Json));
        var ticket = await TestPlayer.Read<OrderStatusDto>(await buyer.Http.PostAsJsonAsync("/api/Order/Place",
            new PlaceOrderRequest { ServiceId = serviceId, Hours = 2, CurrentRating = rating, DiscordId = "buyer", CharacterUrl = Character }, TestPlayer.Json));
        return (ticket, shown);
    }

    // runs as the checkout does, without Stripe
    private async Task<T> With<T>(Func<TicketAgreementService, OrderService, AppDbContext, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();
        var s = scope.ServiceProvider;
        return await action(s.GetRequiredService<TicketAgreementService>(), s.GetRequiredService<OrderService>(), s.GetRequiredService<AppDbContext>());
    }

    private Task<bool> Sign(Guid code, string? name, string? sha) => With(async (agreements, orders, _) =>
    {
        await agreements.SignBeforePaying((await orders.Find(code))!, name, sha);
        return true;
    });

    private Task<bool> Pay(Guid code, string cardholder) => With(async (agreements, _, db) =>
    {
        await db.Orders.Where(o => o.TrackingCode == code).ExecuteUpdateAsync(u => u.SetProperty(o => o.Status, OrderStatus.Open)
            .SetProperty(o => o.PaidAt, DateTimeOffset.UtcNow).SetProperty(o => o.BillingName, cardholder));
        await agreements.ConfirmAfterPayment(await db.Orders.Where(o => o.TrackingCode == code).Select(o => o.Id).SingleAsync());
        return true;
    });

    private async Task<AgreementDto> Agreement(Guid code) =>
        await TestPlayer.Read<AgreementDto>(await app.CreateClient().GetAsync($"/api/Order/Agreement?trackingCode={code}"));

    [Theory]
    [InlineData(1800, "50.00")]
    [InlineData(2300, "60.00")]
    public async Task What_was_shown_before_ordering_is_what_gets_signed(int rating, string price)
    {
        var (ticket, shown) = await Placed(rating);
        Assert.Contains($"{price} USD, charged once", shown.Text);
        Assert.Contains(Character, shown.Text);
        // the ticket page of an unpaid ticket shows the same text
        Assert.Equal(shown.TextSha256, (await Agreement(ticket.TrackingCode)).TextSha256);

        await Sign(ticket.TrackingCode, "Jamie Customer", shown.TextSha256);
        // it doesn't count until the ticket is paid
        Assert.Null((await Agreement(ticket.TrackingCode)).SignedAt);

        await Pay(ticket.TrackingCode, "JAMIE Q CUSTOMER");
        var signed = await Agreement(ticket.TrackingCode);
        Assert.Equal("Jamie Customer", signed.SignedName);
        Assert.Equal(shown.Text.Replace("the person signing below", "Jamie Customer"), signed.Text);
    }

    [Fact]
    public async Task Checkout_needs_a_full_name_and_the_current_text()
    {
        var (ticket, shown) = await Placed();
        foreach (var name in new[] { null, "", "Jamie" })
            Assert.Contains("full name", (await Assert.ThrowsAsync<OrderValidationException>(() => Sign(ticket.TrackingCode, name, shown.TextSha256))).Message);
        foreach (var sha in new[] { null, new string('0', 64) })
            Assert.Contains("was updated", (await Assert.ThrowsAsync<OrderValidationException>(() => Sign(ticket.TrackingCode, "Jamie Customer", sha))).Message);
    }

    // someone else's card: the signature still stands, both names are kept, and nobody signs again
    [Fact]
    public async Task Someone_elses_card_changes_nothing()
    {
        var (ticket, shown) = await Placed();
        await Sign(ticket.TrackingCode, "Jamie Customer", shown.TextSha256);
        await Pay(ticket.TrackingCode, "Robin Parent");
        Assert.Equal("Jamie Customer", (await Agreement(ticket.TrackingCode)).SignedName);
        var row = await With((_, _, db) => db.TicketAgreements.AsNoTracking()
            .SingleAsync(a => db.Orders.Any(o => o.Id == a.OrderId && o.TrackingCode == ticket.TrackingCode)));
        Assert.Equal("Robin Parent", row.BillingName);
        Assert.NotNull(row.ConfirmedAt);
    }

    // trying to pay again signs again, and the last one counts
    [Fact]
    public async Task A_second_try_replaces_the_signature()
    {
        var (ticket, shown) = await Placed();
        await Sign(ticket.TrackingCode, "Jamie Customer", shown.TextSha256);
        await Sign(ticket.TrackingCode, "Robin Parent", shown.TextSha256);
        await Pay(ticket.TrackingCode, "Robin Parent");
        Assert.Equal("Robin Parent", (await Agreement(ticket.TrackingCode)).SignedName);
    }
}

using System.Security.Claims;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes ticket_messages. The tracking code is the key to a ticket's
// conversation, so a customer without an account can still talk to their advertiser.
public class TicketMessageService(AppDbContext db, OrderService orders, AccountService accounts, PermissionService permissions)
{
    // someone deleted their account: their messages stay on the ticket, under "Deleted user"
    public Task AnonymizeAuthor(long userId) => db.TicketMessages
        .Where(m => m.AuthorId == userId)
        .ExecuteUpdateAsync(s => s.SetProperty(m => m.AuthorName, AccountService.DeletedName));

    public async Task<List<TicketMessageDto>> List(Guid trackingCode, ClaimsPrincipal viewer)
    {
        var order = await orders.Find(trackingCode) ?? throw new OrderNotFoundException();
        var viewerId = AccountService.Id(viewer);
        return await db.TicketMessages.AsNoTracking()
            .Where(m => m.OrderId == order.Id)
            .OrderBy(m => m.CreatedAt)
            .Select(m => new TicketMessageDto
            {
                AuthorName = m.AuthorName,
                AuthorRole = m.AuthorRole,
                Body = m.Body,
                Mine = viewerId != null && m.AuthorId == viewerId,
                CreatedAt = m.CreatedAt,
            })
            .ToListAsync();
    }

    public async Task<TicketMessageDto> Post(PostMessageRequest request, ClaimsPrincipal viewer)
    {
        var order = await orders.Find(request.TrackingCode) ?? throw new OrderNotFoundException();
        if (order.Status == OrderStatus.Cancelled)
            throw new OrderValidationException("This ticket is cancelled.");

        var user = await accounts.Get(viewer);
        var (name, role) = await Author(order, user, viewer);
        var message = new TicketMessage
        {
            OrderId = order.Id,
            AuthorId = user?.Id,
            AuthorName = name,
            AuthorRole = role,
            Body = request.Body.Trim(),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.TicketMessages.Add(message);
        await db.SaveChangesAsync();
        return new TicketMessageDto
        {
            AuthorName = name, AuthorRole = role, Body = message.Body, Mine = true, CreatedAt = message.CreatedAt,
        };
    }

    // who the message is from: staff and the ticket's own people need tickets.message; anyone else holding
    // the tracking code is the customer
    private async Task<(string Name, string Role)> Author(Order order, AppUser? user, ClaimsPrincipal viewer)
    {
        if (user is null) return (order.CustomerName, "Customer");

        var roles = viewer.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        string role;
        if (roles.Contains(RoleNames.Admin)) role = "Admin";
        else if (user.Id == order.AdvertiserId) role = "Advertiser";
        else if (user.Id == order.BuyerId) role = "Customer";
        else return (order.CustomerName, "Customer");

        if (!await permissions.Has(roles, Permissions.TicketsMessage)) throw new TicketForbiddenException();
        return (user.DisplayName, role);
    }
}

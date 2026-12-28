using System.Security.Claims;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes ticket_messages and ticket_message_reads. The tracking code is the key to a
// ticket's conversation, so a customer without an account can still talk to their advertiser; the assigned coach
// reaches it by reference instead. Custom tickets take no new messages: those customers write to support.
public class TicketMessageService(AppDbContext db, OrderService orders, AccountService accounts, PermissionService permissions)
{
    // author roles, as stored on each message
    public const string CustomerRole = "Customer";
    public const string AdvertiserRole = "Advertiser";
    public const string AdminRole = "Admin";
    public const string CoachRole = "Coach";

    // whose messages count as new for whom: admins hear from both sides, coaches from the customer side and
    // admins, customers from their coach and admins
    public static readonly string[] ForAdmins = [CustomerRole, AdvertiserRole, CoachRole];
    public static readonly string[] ForCoaches = [CustomerRole, AdvertiserRole, AdminRole];
    public static readonly string[] ForCustomers = [AdminRole, CoachRole];

    // someone deleted their account: their messages stay on the ticket, under "Deleted user"
    public Task AnonymizeAuthor(long userId) => db.TicketMessages
        .Where(m => m.AuthorId == userId)
        .ExecuteUpdateAsync(s => s.SetProperty(m => m.AuthorName, AccountService.DeletedName));

    public async Task<List<TicketMessageDto>> List(Guid trackingCode, ClaimsPrincipal viewer)
    {
        var order = await orders.Find(trackingCode) ?? throw new OrderNotFoundException();
        return await ListAndMarkRead(order, AccountService.Id(viewer));
    }

    public async Task<TicketMessageDto> Post(PostMessageRequest request, ClaimsPrincipal viewer)
    {
        var order = await orders.Find(request.TrackingCode) ?? throw new OrderNotFoundException();
        var user = await accounts.Get(viewer);
        var (name, role) = await Author(order, user, viewer);
        return await Add(order, user?.Id, name, role, request.Body);
    }

    // every message on a ticket, for the dispute evidence; doesn't mark anything read
    public Task<List<TicketMessageDto>> AllFor(long orderId) => db.TicketMessages.AsNoTracking()
        .Where(m => m.OrderId == orderId)
        .OrderBy(m => m.CreatedAt)
        .Select(m => new TicketMessageDto { AuthorName = m.AuthorName, AuthorRole = m.AuthorRole, Body = m.Body, CreatedAt = m.CreatedAt })
        .ToListAsync();

    // the coach's view of a ticket they're assigned to
    public async Task<List<TicketMessageDto>> ListForCoach(string reference, long coachId) =>
        await ListAndMarkRead(await CoachOrder(reference, coachId), coachId);

    public async Task<TicketMessageDto> PostForCoach(PostJobMessageRequest request, AppUser coach)
    {
        var order = await CoachOrder(request.Reference, coach.Id);
        return await Add(order, coach.Id, coach.DisplayName, CoachRole, request.Body);
    }

    // per ticket reference: messages the viewer hasn't read yet, from the given author roles, never their own; custom tickets
    // are left out
    public async Task<Dictionary<string, int>> Unread(IEnumerable<string> references, long viewerId, string[] fromRoles)
    {
        var ids = await orders.IdsTakingMessages(references);
        if (ids.Count == 0) return [];
        var orderIds = ids.Values.ToList();
        var counts = await db.TicketMessages.AsNoTracking()
            .Where(m => orderIds.Contains(m.OrderId) && fromRoles.Contains(m.AuthorRole)
                && (m.AuthorId == null || m.AuthorId != viewerId)
                && !db.TicketMessageReads.Any(r => r.OrderId == m.OrderId && r.UserId == viewerId && r.LastReadAt >= m.CreatedAt))
            .GroupBy(m => m.OrderId)
            .Select(g => new { OrderId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.OrderId, x => x.Count);
        return ids.Where(x => counts.ContainsKey(x.Value)).ToDictionary(x => x.Key, x => counts[x.Value]);
    }

    private async Task<Order> CoachOrder(string reference, long coachId)
    {
        var order = await orders.FindByReference(reference) ?? throw new OrderNotFoundException();
        // a ticket that isn't theirs looks the same as one that doesn't exist
        if (!order.HasCoach(coachId)) throw new OrderNotFoundException();
        return order;
    }

    private async Task<List<TicketMessageDto>> ListAndMarkRead(Order order, long? viewerId)
    {
        var list = await db.TicketMessages.AsNoTracking()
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
        if (viewerId is { } id && list.Count > 0) await MarkRead(order.Id, id, list[^1].CreatedAt);
        return list;
    }

    // the conversation is polled every few seconds, so only write when there's something newer than last time
    private async Task MarkRead(long orderId, long userId, DateTimeOffset upTo)
    {
        var read = await db.TicketMessageReads.FirstOrDefaultAsync(r => r.OrderId == orderId && r.UserId == userId);
        if (read is null) db.TicketMessageReads.Add(new TicketMessageRead { OrderId = orderId, UserId = userId, LastReadAt = upTo });
        else if (read.LastReadAt < upTo) read.LastReadAt = upTo;
        else return;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // two tabs marked it read at the same moment; either write is fine
            db.ChangeTracker.Clear();
        }
    }

    private async Task<TicketMessageDto> Add(Order order, long? authorId, string name, string role, string body)
    {
        if (order.IsCustom)
            throw new OrderValidationException("Custom tickets don't have messages. Email support@conquestcoaching.io and we'll help you there.");
        if (order.Status == OrderStatus.Cancelled)
            throw new OrderValidationException("This ticket is cancelled.");
        var message = new TicketMessage
        {
            OrderId = order.Id,
            AuthorId = authorId,
            AuthorName = name,
            AuthorRole = role,
            Body = body.Trim(),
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
        if (user is null) return (order.CustomerName, CustomerRole);

        var roles = viewer.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        string role;
        if (roles.Contains(RoleNames.Admin)) role = AdminRole;
        else if (order.HasCoach(user.Id)) return (user.DisplayName, CoachRole);
        else if (user.Id == order.AdvertiserId) role = AdvertiserRole;
        else if (user.Id == order.BuyerId) role = CustomerRole;
        else return (order.CustomerName, CustomerRole);

        if (!await permissions.Has(roles, Permissions.TicketsMessage)) throw new TicketForbiddenException();
        return (user.DisplayName, role);
    }
}

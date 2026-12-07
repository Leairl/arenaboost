using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes ticket_requests: boosters asking for tickets, admins deciding
public class TicketRequestService(AppDbContext db, OrderService orders, AccountService accounts, ILogger<TicketRequestService> logger)
{
    // the booster board: open tickets, with this booster's own request on each
    public async Task<List<BoardTicketDto>> Board(long boosterId, bool includeEarnings)
    {
        var open = await orders.ListOpen(includeEarnings);
        var ids = open.Select(x => x.Order.Id).ToList();
        var mine = await db.TicketRequests.AsNoTracking()
            .Where(r => r.BoosterId == boosterId && ids.Contains(r.OrderId))
            .ToDictionaryAsync(r => r.OrderId, r => r.Status);
        return open.Select(x =>
        {
            x.Dto.MyRequest = mine.TryGetValue(x.Order.Id, out var s) ? s : null;
            return x.Dto;
        }).ToList();
    }

    public async Task Request(string reference, AppUser booster)
    {
        if (string.IsNullOrWhiteSpace(booster.DiscordId))
            throw new OrderValidationException("Add your Discord ID to your profile first, so admins can add you to the customer's group.");
        var order = await orders.FindByReference(reference);
        if (order is null || order.Status != OrderStatus.Open || order.BoosterId is not null)
            throw new OrderValidationException("That ticket isn't available any more.");
        if (await db.TicketRequests.AnyAsync(r => r.OrderId == order.Id && r.BoosterId == booster.Id))
            throw new OrderValidationException("You've already asked for this ticket.");

        db.TicketRequests.Add(new TicketRequest
        {
            OrderId = order.Id,
            BoosterId = booster.Id,
            Status = TicketRequestStatus.Pending,
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    // every ticket for the admin area, each with its booster requests
    public async Task<List<AdminOrderDto>> AdminList(OrderStatus? status)
    {
        var list = await orders.ListForAdmin(status);
        var ids = list.Select(x => x.Order.Id).ToList();
        var requests = await RequestsFor(ids);
        return list.Select(x =>
        {
            x.Dto.Requests = requests.GetValueOrDefault(x.Order.Id) ?? [];
            return x.Dto;
        }).ToList();
    }

    public async Task<AdminOrderDto> AdminOne(Order order)
    {
        var dto = await orders.ToAdminDto(order);
        dto.Requests = (await RequestsFor([order.Id])).GetValueOrDefault(order.Id) ?? [];
        return dto;
    }

    // approving gives the ticket to that booster and declines everyone else's request for it
    public async Task<AdminOrderDto> Decide(long requestId, bool approve, long adminId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var request = await db.TicketRequests.FirstOrDefaultAsync(r => r.Id == requestId)
            ?? throw new OrderValidationException("There's no such request.");
        if (request.Status != TicketRequestStatus.Pending)
            throw new OrderValidationException("That request was already decided.");

        var now = DateTimeOffset.UtcNow;
        if (approve)
        {
            if (!await orders.AssignBooster(request.OrderId, request.BoosterId))
                throw new OrderValidationException("That ticket isn't open any more, or another booster has it.");
            await db.TicketRequests
                .Where(r => r.OrderId == request.OrderId && r.Id != request.Id && r.Status == TicketRequestStatus.Pending)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(r => r.Status, TicketRequestStatus.Declined)
                    .SetProperty(r => r.DecidedById, adminId)
                    .SetProperty(r => r.DecidedAt, now));
        }
        request.Status = approve ? TicketRequestStatus.Approved : TicketRequestStatus.Declined;
        request.DecidedById = adminId;
        request.DecidedAt = now;
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        logger.LogInformation("Admin {AdminId} {Decision} booster {BoosterId} for order {OrderId}",
            adminId, approve ? "approved" : "declined", request.BoosterId, request.OrderId);
        var order = await orders.FindById(request.OrderId);
        return await AdminOne(order!);
    }

    private async Task<Dictionary<long, List<TicketRequestDto>>> RequestsFor(List<long> orderIds)
    {
        var rows = await db.TicketRequests.AsNoTracking()
            .Where(r => orderIds.Contains(r.OrderId))
            .OrderBy(r => r.CreatedAt)
            .ToListAsync();
        var names = await accounts.Names(rows.Select(r => (long?)r.BoosterId));
        return rows.GroupBy(r => r.OrderId).ToDictionary(g => g.Key, g => g.Select(r => new TicketRequestDto
        {
            Id = r.Id,
            BoosterName = names.GetValueOrDefault(r.BoosterId).Name ?? "",
            BoosterDiscordId = names.GetValueOrDefault(r.BoosterId).DiscordId,
            Status = r.Status,
            CreatedAt = r.CreatedAt,
        }).ToList());
    }
}

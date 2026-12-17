using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes ticket_requests: boosters asking for tickets, admins deciding
public class TicketRequestService(AppDbContext db, OrderService orders, AccountService accounts, DiscordService discord,
    NotificationService notify,
    TicketAgreementService agreements,
    TicketEvidenceService evidence,
    ILogger<TicketRequestService> logger)
{
    // a coach deleting their account: their open requests are declined so admins don't approve someone who's gone
    public Task WithdrawPending(long boosterId) => db.TicketRequests
        .Where(r => r.BoosterId == boosterId && r.Status == TicketRequestStatus.Pending)
        .ExecuteUpdateAsync(s => s
            .SetProperty(r => r.Status, TicketRequestStatus.Declined)
            .SetProperty(r => r.DecidedAt, DateTimeOffset.UtcNow));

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

    // one page of tickets for the admin area, each with its coach requests
    public async Task<AdminOrderPageDto> AdminPage(OrderStatus? status, ServiceKind? kind, TicketSort sort, int page, int pageSize,
        bool refundRequestsOnly = false)
    {
        var (items, total) = await orders.PageForAdmin(status, kind, sort, page, pageSize, refundRequestsOnly);
        var requests = await RequestsFor(items.Select(x => x.Order.Id).ToList());
        var signed = await agreements.SignedFor(items.Select(x => x.Order.Id));
        return new AdminOrderPageDto
        {
            Items = items.Select(x =>
            {
                x.Dto.Requests = requests.GetValueOrDefault(x.Order.Id) ?? [];
                if (signed.TryGetValue(x.Order.Id, out var a)) (x.Dto.AgreementSignedAt, x.Dto.AgreementSignedName) = (a.At, a.Name);
                return x.Dto;
            }).ToList(),
            Total = total,
            Page = Math.Max(page, 1),
            PageSize = Math.Clamp(pageSize, 1, OrderService.MaxPageSize),
        };
    }

    public async Task<AdminOrderDto> AdminOne(Order order)
    {
        var dto = await orders.ToAdminDto(order);
        dto.Requests = (await RequestsFor([order.Id])).GetValueOrDefault(order.Id) ?? [];
        if ((await agreements.SignedFor([order.Id])).TryGetValue(order.Id, out var a))
            (dto.AgreementSignedAt, dto.AgreementSignedName) = (a.At, a.Name);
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
            // the first session needs the payer's signed coaching agreement (chargeback protection)
            if (!await agreements.IsSigned(request.OrderId))
                throw new OrderValidationException("The customer hasn't signed the coaching agreement yet. They sign it on their ticket page; approve a coach after that.");
            if (!await orders.AssignBooster(request.OrderId, request.BoosterId))
                throw new OrderValidationException("That ticket isn't open any more, or another coach has it.");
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
        if (approve && order is not null)
        {
            var coachName = (await accounts.Names([request.BoosterId])).GetValueOrDefault(request.BoosterId).Name;
            await evidence.Record(order.Id, TicketEventKinds.CoachApproved, $"Approved coach {coachName} for the ticket",
                TicketEvidenceService.AdminRole, adminId);
            order = await OpenDiscordChannel(order, request.BoosterId);
            await notify.CoachApproved(order, request.BoosterId);
        }
        return await AdminOne(order!);
    }

    // after approval the bot makes the customer + coach channel; without the bot, admins do it by hand
    private async Task<Order> OpenDiscordChannel(Order order, long coachId)
    {
        if (!discord.Enabled || order.DiscordChannelId is not null) return order;
        var coach = (await accounts.Names([coachId])).GetValueOrDefault(coachId);
        var result = await discord.CreateTicketChannel(order.Reference, order.DiscordId, coach.DiscordId,
            order.CustomerName, coach.Name ?? "your coach");
        if (result is null) return order;
        await orders.SetDiscordChannel(order.Id, result.ChannelId, result.CustomerFound && result.CoachFound);
        if (result.CustomerFound && result.CoachFound)
            await evidence.Record(order.Id, TicketEventKinds.DiscordReady,
                $"The bot made private Discord channel {result.ChannelId} with the customer and the coach", TicketEvidenceService.SystemRole);
        return await orders.FindById(order.Id) ?? order;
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

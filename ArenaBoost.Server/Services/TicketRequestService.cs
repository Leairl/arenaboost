using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes ticket_requests: boosters asking for tickets, admins deciding
public class TicketRequestService(AppDbContext db, OrderService orders, AccountService accounts, DiscordService discord,
    NotificationService notify,
    ConnectService connect,
    PayoutService payouts,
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
        var open = await orders.ListOpen(boosterId, includeEarnings);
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
        await connect.RequireReadyToClaim(booster);
        var order = await orders.FindByReference(reference);
        if (order is null || order.Status != OrderStatus.Open || order.HasAllCoaches || order.HasCoach(booster.Id))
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
        bool refundRequestsOnly = false, bool removed = false)
    {
        var (items, total) = await orders.PageForAdmin(status, kind, sort, page, pageSize, refundRequestsOnly, removed);
        var requests = await RequestsFor(items.Select(x => x.Order.Id).ToList());
        var signed = await agreements.SignedFor(items.Select(x => x.Order.Id));
        await payouts.FillAdmin(items);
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
        await payouts.FillAdmin([(order, dto)]);
        return dto;
    }

    // approving gives the ticket to that coach; once it has all its coaches, everyone else's request is declined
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
                throw new OrderValidationException("That ticket isn't open any more, or it already has its coaches.");
            if ((await orders.FindById(request.OrderId))!.HasAllCoaches) await db.TicketRequests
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
            if (order.HasAllCoaches) order = await OpenDiscordChannel(order, request.BoosterId);
            await notify.CoachApproved(order, request.BoosterId);
        }
        return await AdminOne(order!);
    }

    // takes the coach off a ticket so another one can have it. Coaches who had asked for it when this one was approved
    // are waiting again; the removed coach can't ask again.
    // They're paid for the hours they did, and the next coach gets the rest of that share.
    public async Task<AdminOrderDto> RemoveCoach(RemoveCoachRequest request, long adminId)
    {
        var coachId = request.CoachId;
        var order = await orders.Find(request.TrackingCode) ?? throw new OrderNotFoundException();
        if (order.IsCustom)
            throw new OrderValidationException("A custom ticket belongs to the admin who opened it. Cancel it and open a new one to change who does it.");
        if (order.Status is not (OrderStatus.Open or OrderStatus.InProgress) || !order.HasCoach(coachId))
            throw new OrderValidationException("That coach isn't on this ticket, or it's no longer in progress.");

        await using var tx = await db.Database.BeginTransactionAsync();
        var payout = await orders.UnassignCoach(order, coachId, request.Amount)
            ?? throw new OrderValidationException("Someone just changed this ticket. Refresh and try again.");
        var approved = await db.TicketRequests.Where(r => r.OrderId == order.Id && r.Status == TicketRequestStatus.Approved).ToListAsync();
        if (approved.FirstOrDefault(r => r.BoosterId == coachId) is { } theirs)
        {
            // approving the last coach declined everyone else at that same moment; coaches an admin turned down
            // themselves stay declined
            var moments = approved.Select(r => r.DecidedAt).ToList();
            await db.TicketRequests
                .Where(r => r.OrderId == order.Id && r.Status == TicketRequestStatus.Declined && moments.Contains(r.DecidedAt)
                    && db.Users.Any(u => u.Id == r.BoosterId && u.DeletedAt == null))
                .ExecuteUpdateAsync(u => u
                    .SetProperty(r => r.Status, TicketRequestStatus.Pending)
                    .SetProperty(r => r.DecidedById, (long?)null)
                    .SetProperty(r => r.DecidedAt, (DateTimeOffset?)null));
            theirs.Status = TicketRequestStatus.Declined;
            theirs.DecidedById = adminId;
            theirs.DecidedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();

        logger.LogInformation("Admin {AdminId} took coach {CoachId} off order {OrderId}", adminId, coachId, order.Id);
        var coach = (await accounts.Names([coachId])).GetValueOrDefault(coachId);
        await evidence.Record(order.Id, TicketEventKinds.CoachRemoved, $"Took coach {coach.Name} off the ticket to assign another, after {payout.Minutes} logged minutes: {request.Reason.Trim()}",
            TicketEvidenceService.AdminRole, adminId);
        if (order.DiscordChannelId is { } channel) await discord.RemoveMember(channel, coach.DiscordId);
        order = await orders.FindById(order.Id) ?? order;
        await notify.CoachRemoved(order, coachId, payout);
        return await AdminOne(order);
    }

    // a custom ticket has its coach from the start, so its channel opens when it's paid instead of on approval
    public async Task OpenChannelForCustomTicket(Order order)
    {
        if (order is { IsCustom: true, BoosterId: { } coachId }) await OpenDiscordChannel(order, coachId);
    }

    // once a ticket has its coaches the bot makes the channel with them and the customer, or adds a new coach to the one
    // there is; without the bot, admins do it by hand
    private async Task<Order> OpenDiscordChannel(Order order, long newCoachId)
    {
        if (!discord.Enabled) return order;
        var coaches = await accounts.Names(order.CoachIds.Select(id => (long?)id));
        var channel = order.DiscordChannelId;
        bool everyone;
        if (channel is null)
        {
            var first = coaches.GetValueOrDefault(order.CoachIds[0]);
            var result = await discord.CreateTicketChannel(order.Reference, order.DiscordId, first.DiscordId,
                order.CustomerName, first.Name ?? "your coach");
            if (result is null) return order;
            channel = result.ChannelId;
            everyone = result.CustomerFound && result.CoachFound;
            foreach (var id in order.CoachIds.Skip(1))
                everyone &= await discord.AddCoach(channel, coaches.GetValueOrDefault(id).DiscordId, coaches.GetValueOrDefault(id).Name ?? "your coach");
        }
        else
        {
            var added = coaches.GetValueOrDefault(newCoachId);
            everyone = await discord.AddCoach(channel, added.DiscordId, added.Name ?? "your coach");
            // the others are normally in it already; adding them again changes nothing
            everyone &= await discord.Allow(channel, order.DiscordId);
            foreach (var id in order.CoachIds.Where(id => id != newCoachId))
                everyone &= await discord.Allow(channel, coaches.GetValueOrDefault(id).DiscordId);
        }
        await orders.SetDiscordChannel(order.Id, channel, everyone);
        if (everyone)
            await evidence.Record(order.Id, TicketEventKinds.DiscordReady,
                $"The bot put the customer and the coach{(order.CoachCount > 1 ? "es" : "")} in private Discord channel {channel}", TicketEvidenceService.SystemRole);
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

using System.Linq.Expressions;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

public class EarningsOptions
{
    // the advertiser's share of a ticket they opened or referred
    public decimal AdvertiserCutPercent { get; set; } = 10m;
    // what the site keeps from every ticket; the coach gets what's left after this and the advertiser's share
    public decimal SiteCutPercent { get; set; } = 0m;
}

public class DiscountOptions
{
    // off every ticket a signed-in buyer opens once they have paid for one before; 0 turns it off
    public decimal ReturningCustomerPercent { get; set; } = 5m;
}

// the only class that reads and writes the orders table (tickets)
public class OrderService(
    AppDbContext db,
    CatalogService catalog,
    AccountService accounts,
    Microsoft.Extensions.Options.IOptions<EarningsOptions> earnings,
    Microsoft.Extensions.Options.IOptions<DiscountOptions> discounts,
    Microsoft.Extensions.Options.IOptions<StripeOptions> stripe,
    DiscordService discord)
{
    // tickets someone is still part of: paid and not finished, as the buyer or the coach
    public Task<List<string>> ActiveTicketsOf(long userId) => db.Orders.AsNoTracking()
        .Where(o => (o.BuyerId == userId || o.BoosterId == userId || o.SecondCoachId == userId)
            && (o.Status == OrderStatus.Open || o.Status == OrderStatus.InProgress))
        .OrderBy(o => o.Id)
        .Select(o => o.Reference)
        .ToListAsync();

    // ids of every ticket this user bought
    public Task<List<long>> BoughtBy(long userId) =>
        db.Orders.AsNoTracking().Where(o => o.BuyerId == userId).Select(o => o.Id).ToListAsync();

    // the returning-customer discount this buyer gets on their next ticket, in percent (0 when none)
    public async Task<decimal> DiscountFor(long buyerId)
    {
        var percent = discounts.Value.ReturningCustomerPercent;
        if (percent <= 0) return 0;
        var returning = await db.Orders.AnyAsync(o =>
            o.BuyerId == buyerId && o.PaidAt != null && o.Status != OrderStatus.Cancelled);
        return returning ? Math.Min(percent, 100) : 0;
    }

    // the ticket this order would make, without saving it, so its agreement can be read before paying
    public async Task<Order> Draft(AgreementPreviewRequest request, AppUser buyer)
    {
        // the link may still be half typed; it's checked when the ticket is placed
        var hasLink = Uri.TryCreate(request.CharacterUrl?.Trim(), UriKind.Absolute, out var link) && link.Scheme is "http" or "https";
        var (order, _) = await Build(new PlaceOrderRequest
        {
            ServiceId = request.ServiceId, Hours = request.Hours, CharacterUrl = hasLink ? link!.ToString() : "https://example.com",
            CurrentRating = request.CurrentRating,
        }, buyer.DisplayName, buyer.Id, advertiserId: null);
        if (!hasLink) order.CharacterUrl = "";
        return order;
    }

    // a buyer opening a ticket for themselves; a buyer an advertiser referred is credited to that advertiser
    public async Task<OrderStatusDto> Place(PlaceOrderRequest request, AppUser buyer)
    {
        var advertiserId = await accounts.ReferringAdvertiser(buyer);
        var (order, service) = await Build(request, buyer.DisplayName, buyerId: buyer.Id, advertiserId);
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        var dto = Fill(new OrderStatusDto(), order, service);
        dto.PayByBank = PayByBank(order);
        return dto;
    }

    // an advertiser opening a ticket for a customer who won't use the site; they send the customer the tracking link
    public async Task<AdvertisedTicketDto> PlaceForCustomer(PlaceOrderRequest request, AppUser advertiser)
    {
        if (string.IsNullOrWhiteSpace(request.CustomerName))
            throw new OrderValidationException("Enter the customer's name.");
        var (order, service) = await Build(request, request.CustomerName, buyerId: null, advertiserId: advertiser.Id);
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        var dto = ToAdvertised(order, service, includeEarning: true);
        dto.PayByBank = PayByBank(order);
        return dto;
    }

    // an admin opening a ticket for agreed work at their own price. They do the work, so they're its coach from the
    // start and earn the whole price: no site or advertiser share, and it never goes on the coach board
    public async Task<AdvertisedTicketDto> PlaceCustom(PlaceCustomOrderRequest request, AppUser admin)
    {
        var customer = request.CustomerName.Trim();
        var discordId = request.DiscordId.Trim();
        var title = request.Title.Trim();
        var description = request.Description.Trim();
        if (customer.Length == 0) throw new OrderValidationException("Enter the customer's name.");
        if (discordId.Length < 2) throw new OrderValidationException("Enter the customer's Discord ID.");
        if (title.Length < 3) throw new OrderValidationException("Give the service a title of at least 3 characters.");
        if (description.Length < 20)
            throw new OrderValidationException("Describe what the customer is buying in at least 20 characters. They see it before paying.");
        if (SalesWording.Problem(title, description) is { } wording) throw new OrderValidationException(wording);
        var price = Math.Round(request.Price, 2, MidpointRounding.AwayFromZero);
        var service = await catalog.Get(BoostService.CustomId)
            ?? throw new InvalidOperationException("The seeded custom service is missing.");

        var now = DateTimeOffset.UtcNow;
        var order = new Order
        {
            TrackingCode = Guid.NewGuid(),
            Reference = AccountService.RandomCode(8),
            ServiceId = service.Id,
            BoosterId = admin.Id,
            CustomerName = customer,
            DiscordId = discordId,
            CharacterUrl = string.IsNullOrWhiteSpace(request.CharacterUrl) ? "" : CheckCharacterUrl(request.CharacterUrl),
            CustomTitle = title,
            CustomDescription = description,
            ListPrice = price,
            QuotedPrice = price,
            BoosterEarning = price,
            Status = OrderStatus.AwaitingPayment,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        var dto = ToAdvertised(order, service, includeEarning: true);
        dto.OpenedByAdvertiser = false;
        dto.Earning = order.BoosterEarning;
        dto.PayByBank = PayByBank(order);
        return dto;
    }

    public async Task<OrderStatusDto?> GetByTrackingCode(Guid trackingCode)
    {
        var order = await Find(trackingCode);
        if (order is null) return null;
        var dto = Fill(new OrderStatusDto(), order, await catalog.Get(order.ServiceId));
        dto.PayByBank = PayByBank(order);
        return dto;
    }

    // big tickets are paid by bank (no card chargebacks); Stripe:LargeOrderAmount = 0 turns it off
    public bool PayByBank(Order order) => stripe.Value.LargeOrderAmount > 0 && order.QuotedPrice >= stripe.Value.LargeOrderAmount;

    public Task<Order?> FindByPaymentIntent(string paymentIntentId) =>
        db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.StripePaymentIntentId == paymentIntentId);

    public Task<Order?> Find(Guid trackingCode) =>
        db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.TrackingCode == trackingCode);

    public Task<Order?> FindById(long id) =>
        db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);

    public Task<List<Order>> FindByIds(IEnumerable<long> ids)
    {
        var set = ids.Distinct().ToList();
        return db.Orders.AsNoTracking().Where(o => set.Contains(o.Id)).ToListAsync();
    }

    // order ids for public references, for looking up things keyed by order
    // leaves out custom tickets, which have no messages
    public Task<Dictionary<string, long>> IdsTakingMessages(IEnumerable<string> references)
    {
        var set = references.Distinct().ToList();
        return db.Orders.AsNoTracking().Where(o => set.Contains(o.Reference) && o.CustomTitle == null)
            .ToDictionaryAsync(o => o.Reference, o => o.Id);
    }

    public Task<Order?> FindByReference(string reference) =>
        db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Reference == reference.Trim().ToUpper());

    // a removed ticket that was never paid is gone for everyone; a paid one stays on its customer's and coach's lists
    private static readonly Expression<Func<Order, bool>> Shown = o => o.RemovedAt == null || o.PaidAt != null;

    public async Task<List<OrderStatusDto>> ListMine(long buyerId)
    {
        var (list, services) = await Load(db.Orders.Where(o => o.BuyerId == buyerId).Where(Shown));
        return list.Select(o => Fill(new OrderStatusDto(), o, services.GetValueOrDefault(o.ServiceId))).ToList();
    }

    public async Task<(List<AdvertisedTicketDto> Tickets, EarningsDto Earnings)> ListAdvertised(long advertiserId, bool includeEarnings)
    {
        var (list, services) = await Load(db.Orders.Where(o => o.AdvertiserId == advertiserId).Where(Shown));
        var paid = await PaidOut(advertiserId);
        decimal Mine(Order o) => o.NetCents is null ? o.AdvertiserEarning : paid.GetValueOrDefault((o.Id, PayoutRole.Referrer));
        var tickets = list.Select(o =>
        {
            var dto = ToAdvertised(o, services.GetValueOrDefault(o.ServiceId), includeEarnings);
            if (includeEarnings) dto.Earning = Mine(o);
            return dto;
        }).ToList();
        return (tickets, Sum(list, Mine));
    }

    // what someone really gets from their completed tickets, after Stripe's fee; before completion there's only the
    // share of the price to go by
    private async Task<Dictionary<(long OrderId, PayoutRole Role), decimal>> PaidOut(long userId) =>
        (await db.TicketPayouts.AsNoTracking().Where(p => p.RecipientId == userId).ToListAsync())
        .GroupBy(p => (p.OrderId, p.Role)).ToDictionary(g => g.Key, g => g.Sum(p => p.AmountCents) / 100m);

    // paid tickets still missing a coach, oldest first, without the ones this coach is already on
    public async Task<List<(Order Order, BoardTicketDto Dto)>> ListOpen(long coachId, bool includeEarnings)
    {
        var (list, services) = await Load(db.Orders.Where(o => o.Status == OrderStatus.Open
            && (o.BoosterId == null || (o.CoachCount == 2 && o.SecondCoachId == null))
            && (o.BoosterId == null || o.BoosterId != coachId) && (o.SecondCoachId == null || o.SecondCoachId != coachId)), newestFirst: false);
        var ids = list.Select(o => o.Id).ToList();
        var payouts = await Payouts(ids);
        var held = await db.TicketSessions.Where(s => ids.Contains(s.OrderId))
            .GroupBy(s => s.OrderId).Select(g => new { g.Key, Minutes = g.Sum(s => s.Minutes) }).ToDictionaryAsync(x => x.Key, x => x.Minutes);
        return list.Select(o =>
        {
            var dto = FillBoard(new BoardTicketDto(), o, services.GetValueOrDefault(o.ServiceId),
                includeEarnings ? CoachPay.Left(o, o.BoosterId is null ? 1 : 2, payouts) : null);
            dto.MinutesHeld = held.GetValueOrDefault(o.Id);
            return (o, dto);
        }).ToList();
    }

    private Task<List<TicketCoachPayout>> Payouts(List<long> orderIds) =>
        db.TicketCoachPayouts.AsNoTracking().Where(p => orderIds.Contains(p.OrderId)).OrderBy(p => p.RemovedAt).ToListAsync();

    // minutes logged per ticket and coach; a session logged by one of two coaches counts for both
    private async Task<Dictionary<(long OrderId, long CoachId), int>> MinutesHeld(List<long> orderIds) =>
        (await db.TicketSessions.AsNoTracking().Where(s => orderIds.Contains(s.OrderId))
            .Select(s => new { s.OrderId, s.CoachId, s.OtherCoachId, s.Minutes }).ToListAsync())
        .SelectMany(s => new[] { (s.OrderId, Coach: (long?)s.CoachId, s.Minutes), (s.OrderId, Coach: s.OtherCoachId, s.Minutes) })
        .Where(x => x.Coach is not null)
        .GroupBy(x => (x.OrderId, x.Coach!.Value))
        .ToDictionary(g => g.Key, g => g.Sum(x => x.Minutes));

    private static int SlotOf(Order o, long coachId) => o.SecondCoachId == coachId ? 2 : 1;

    public async Task<(List<BoosterJobDto> Jobs, List<PastJobDto> Past, EarningsDto Earnings)> ListAssigned(long boosterId, bool includeEarnings)
    {
        var (list, services) = await Load(db.Orders.Where(o => o.BoosterId == boosterId || o.SecondCoachId == boosterId).Where(Shown));
        var payouts = await Payouts(list.Select(o => o.Id).ToList());
        var paid = await PaidOut(boosterId);
        decimal Mine(Order o) => o.NetCents is null ? CoachPay.Left(o, SlotOf(o, boosterId), payouts)
            : paid.GetValueOrDefault((o.Id, PayoutRole.Coach));
        var past = await db.TicketCoachPayouts.AsNoTracking().Where(p => p.CoachId == boosterId && p.Amount > 0)
            .Join(db.Orders, p => p.OrderId, o => o.Id, (p, o) => new { p, o }).OrderByDescending(x => x.p.RemovedAt).ToListAsync();
        var pastJobs = past.Select(x => new PastJobDto
        {
            Reference = x.o.Reference,
            ServiceName = NameOf(x.o, services.GetValueOrDefault(x.o.ServiceId)),
            Minutes = x.p.Minutes,
            Amount = x.o.NetCents is null ? x.p.Amount : paid.GetValueOrDefault((x.o.Id, PayoutRole.FormerCoach)),
            RemovedAt = x.p.RemovedAt,
        }).ToList();
        var jobs = list.Select(o =>
        {
            var dto = FillBoard(new BoosterJobDto(), o, services.GetValueOrDefault(o.ServiceId), includeEarnings ? Mine(o) : null);
            dto.Status = o.Status;
            dto.DiscordGroupReadyAt = o.DiscordGroupReadyAt;
            dto.CoachFinishedAt = o.CoachFinishedAt;
            return dto;
        }).ToList();
        var earnings = Sum(list, Mine);
        // work done on tickets they left is theirs already
        earnings.Earned += pastJobs.Sum(p => p.Amount);
        return (jobs, pastJobs, earnings);
    }

    public const int MaxPageSize = 100;

    // one page of tickets for the admin area; requests are filled in by TicketRequestService
    public async Task<(List<(Order Order, AdminOrderDto Dto)> Items, int Total)> PageForAdmin(
        OrderStatus? status, ServiceKind? kind, TicketSort sort, int page, int pageSize, bool refundRequestsOnly = false, bool removed = false)
    {
        var query = await AdminQuery(status, kind, refundRequestsOnly, removed);
        var total = await query.CountAsync();
        query = sort switch
        {
            TicketSort.PriceHighest => query.OrderByDescending(o => o.QuotedPrice).ThenByDescending(o => o.CreatedAt),
            TicketSort.PriceLowest => query.OrderBy(o => o.QuotedPrice).ThenByDescending(o => o.CreatedAt),
            _ => query.OrderByDescending(o => o.CreatedAt),
        };
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        page = Math.Max(page, 1);
        var list = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var services = (await catalog.GetAll()).ToDictionary(s => s.Id);
        var names = await accounts.Names(list.SelectMany(o => new[] { o.BuyerId, o.AdvertiserId, o.BoosterId, o.SecondCoachId }));
        var dtos = list.Select(o => (o, ToAdminDto(o, services.GetValueOrDefault(o.ServiceId), names))).ToList();
        await FillCoaches(dtos);
        return (dtos, total);
    }

    // ticket counts per status and money totals, over every ticket of that kind
    public async Task<AdminOrderSummaryDto> AdminSummary(ServiceKind? kind, bool refundRequestsOnly = false, bool removed = false)
    {
        var query = await AdminQuery(null, kind, refundRequestsOnly, removed);
        var counts = await query.GroupBy(o => o.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        var paid = query.Where(o => o.PaidAt != null && o.Status != OrderStatus.Cancelled);
        var money = await paid.GroupBy(_ => 1).Select(g => new
        {
            Revenue = g.Sum(o => o.QuotedPrice),
            Coach = g.Sum(o => o.BoosterEarning),
            Advertiser = g.Sum(o => o.AdvertiserEarning),
            Site = g.Sum(o => o.SiteEarning),
        }).FirstOrDefaultAsync();
        return new AdminOrderSummaryDto
        {
            Counts = counts.ToDictionary(c => c.Key, c => c.Count),
            PaidRevenue = money?.Revenue ?? 0,
            CoachEarnings = money?.Coach ?? 0,
            AdvertiserEarnings = money?.Advertiser ?? 0,
            SiteEarnings = money?.Site ?? 0,
            Refunded = await query.SumAsync(o => o.RefundedAmount),
            Removed = await (await AdminQuery(null, kind, false, true)).CountAsync(),
            // over every kind and status, so the admin sees requests waiting whatever the filter
            PendingRefundRequests = await db.Orders.CountAsync(o => o.RefundRequestStatus == RefundRequestStatus.Pending),
        };
    }

    private async Task<IQueryable<Order>> AdminQuery(OrderStatus? status, ServiceKind? kind, bool refundRequestsOnly, bool removed)
    {
        var query = db.Orders.AsNoTracking().Where(o => o.RemovedAt != null == removed);
        if (refundRequestsOnly) query = query.Where(o => o.RefundRequestStatus == RefundRequestStatus.Pending);
        if (status is not null) query = query.Where(o => o.Status == status);
        if (kind is not null)
        {
            var ids = (await catalog.GetAll()).Where(s => s.Kind == kind).Select(s => s.Id).ToList();
            query = query.Where(o => ids.Contains(o.ServiceId));
        }
        return query;
    }

    public async Task<AdminOrderDto> ToAdminDto(Order order)
    {
        var names = await accounts.Names([order.BuyerId, order.AdvertiserId, order.BoosterId, order.SecondCoachId]);
        var dto = ToAdminDto(order, await catalog.Get(order.ServiceId), names);
        await FillCoaches([(order, dto)]);
        return dto;
    }

    // who's on each ticket and who was, with what each has earned
    private async Task FillCoaches(List<(Order Order, AdminOrderDto Dto)> items)
    {
        var ids = items.Select(x => x.Order.Id).ToList();
        var payouts = await Payouts(ids);
        var minutes = await MinutesHeld(ids);
        var coachIds = items.SelectMany(x => x.Order.CoachIds).Distinct().ToList();
        var ready = (await db.Users.Where(u => coachIds.Contains(u.Id) && u.StripeAccountId != null && u.StripePayoutsEnabled && u.StripeTransfersActive)
            .Select(u => u.Id).ToListAsync()).ToHashSet();
        // a ticket paid with PayPal is paid out there, so for those it's about having said where
        var payPalReady = (await db.PayPalPayable().Where(u => coachIds.Contains(u.Id)).Select(u => u.Id).ToListAsync()).ToHashSet();
        var names = await accounts.Names(items.SelectMany(x => x.Order.CoachIds).Concat(payouts.Select(p => p.CoachId)).Select(id => (long?)id));
        foreach (var (order, dto) in items)
        {
            dto.CoachCount = order.CoachCount;
            dto.Coaches = order.CoachIds.Select(id =>
            {
                var slot = SlotOf(order, id);
                var held = minutes.GetValueOrDefault((order.Id, id));
                return new TicketCoachDto
                {
                    CoachId = id,
                    Name = names.GetValueOrDefault(id).Name ?? "Coach",
                    DiscordId = names.GetValueOrDefault(id).DiscordId,
                    Share = CoachPay.Left(order, slot, payouts),
                    MinutesHeld = held,
                    CompletedPay = CoachPay.Completed(order, slot, held, payouts),
                    PayoutsReady = (order.PayPalCaptureId is null ? ready : payPalReady).Contains(id),
                };
            }).ToList();
            dto.FormerCoaches = payouts.Where(p => p.OrderId == order.Id).Select(p => new FormerCoachDto
            {
                Name = names.GetValueOrDefault(p.CoachId).Name ?? "Coach",
                Minutes = p.Minutes,
                Amount = p.Amount,
                RemovedAt = p.RemovedAt,
            }).ToList();
        }
    }

    // an admin moving a ticket along; moving an unpaid one forward records it as paid outside Stripe
    public async Task<Order?> SetStatus(Guid trackingCode, OrderStatus status)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.TrackingCode == trackingCode);
        if (order is null) return null;
        // an unpaid ticket for something we stopped selling can only be cancelled
        if (order.PaidAt is null && order.IsRetiredSale && status is OrderStatus.Open or OrderStatus.InProgress or OrderStatus.Completed)
            throw new OrderValidationException("We no longer sell this service, so an unpaid ticket for it can only be cancelled.");
        if (status != order.Status)
        {
            // completing one of these pays people, so it has its own step (PayoutService.Complete)
            if (status == OrderStatus.Completed && order.StripePaymentIntentId is not null)
                throw new OrderValidationException("This ticket was paid through Stripe. Use the complete button, which also pays its coaches.");
            if (status == OrderStatus.Completed && order.PayPalCaptureId is not null)
                throw new OrderValidationException("This ticket was paid through PayPal. Use the complete button, which also pays its coaches.");
            if (await db.TicketPayouts.AnyAsync(p => p.OrderId == order.Id))
                throw new OrderValidationException("This ticket's payouts are already set up, so its status can't change any more.");
        }
        var now = DateTimeOffset.UtcNow;
        if (order.PaidAt is null && status is OrderStatus.Open or OrderStatus.InProgress or OrderStatus.Completed)
            order.PaidAt = now;
        // a custom ticket already has its coach, so there's nothing to wait for on the board
        if (order.IsCustom && status == OrderStatus.Open) status = OrderStatus.InProgress;
        if (status != order.Status) order.CompletedAt = status == OrderStatus.Completed ? now : null;
        order.Status = status;
        order.UpdatedAt = now;
        await db.SaveChangesAsync();
        return order;
    }

    // why a ticket can't be removed from the list yet: something on it still needs an admin
    public async Task<string?> RemoveBlocker(Order o)
    {
        if (o.PaymentProcessingAt is not null) return "A payment for this ticket is on its way. Wait until it's done.";
        if (o.Status is OrderStatus.Open or OrderStatus.InProgress) return "This ticket is paid and still open. Complete or cancel it first.";
        if (o.DisputeStatus is not (null or "won" or "lost" or "warning_closed")) return "There's an open payment dispute on this ticket. Settle that first.";
        if (o.RefundRequestStatus == RefundRequestStatus.Pending) return "The customer asked for a refund. Answer that first.";
        if (await db.TicketPayouts.AnyAsync(p => p.OrderId == o.Id && (p.Status == PayoutStatus.Pending || p.Status == PayoutStatus.Processing)))
            return "Someone on this ticket still has to be paid.";
        return null;
    }

    // takes a ticket off the list; an unpaid one is cancelled, so its link can't be paid any more. False when it changed meanwhile
    public async Task<bool> Remove(Order order)
    {
        var now = DateTimeOffset.UtcNow;
        return await db.Orders.Where(o => o.Id == order.Id && o.Status == order.Status && o.PaymentProcessingAt == null)
            .ExecuteUpdateAsync(u => u
                .SetProperty(o => o.RemovedAt, now)
                .SetProperty(o => o.Status, o => o.Status == OrderStatus.AwaitingPayment ? OrderStatus.Cancelled : o.Status)
                .SetProperty(o => o.UpdatedAt, now)) > 0;
    }

    public Task PutBack(long orderId) => db.Orders.Where(o => o.Id == orderId)
        .ExecuteUpdateAsync(u => u.SetProperty(o => o.RemovedAt, (DateTimeOffset?)null).SetProperty(o => o.UpdatedAt, DateTimeOffset.UtcNow));

    // gives a place on an open ticket to a coach, and starts it once every place is taken; false when it's no longer
    // open or already has its coaches. Call it in a transaction.
    public async Task<bool> AssignBooster(long orderId, long boosterId)
    {
        var now = DateTimeOffset.UtcNow;
        var open = db.Orders.Where(o => o.Id == orderId && o.Status == OrderStatus.Open);
        var updated = await open.Where(o => o.BoosterId == null && (o.SecondCoachId == null || o.SecondCoachId != boosterId))
            .ExecuteUpdateAsync(u => u.SetProperty(o => o.BoosterId, boosterId).SetProperty(o => o.UpdatedAt, now));
        if (updated == 0)
            updated = await open.Where(o => o.CoachCount == 2 && o.SecondCoachId == null && o.BoosterId != boosterId)
                .ExecuteUpdateAsync(u => u.SetProperty(o => o.SecondCoachId, boosterId).SetProperty(o => o.UpdatedAt, now));
        if (updated == 0) return false;
        await open.Where(o => o.BoosterId != null && (o.CoachCount < 2 || o.SecondCoachId != null))
            .ExecuteUpdateAsync(u => u.SetProperty(o => o.Status, OrderStatus.InProgress));
        return true;
    }

    // takes a coach off a ticket, pays them for the minutes they did and puts the ticket back on the board; null when
    // someone changed it first. `amount` is only for tickets that aren't sold by the hour. Call it in a transaction.
    public async Task<TicketCoachPayout?> UnassignCoach(Order order, long coachId, decimal? amount)
    {
        var slot = SlotOf(order, coachId);
        var updated = await db.Orders
            .Where(o => o.Id == order.Id && (o.Status == OrderStatus.InProgress || o.Status == OrderStatus.Open)
                && (slot == 1 ? o.BoosterId : o.SecondCoachId) == coachId && o.CustomTitle == null)
            .ExecuteUpdateAsync(u => u
                .SetProperty(o => o.BoosterId, o => slot == 1 ? null : o.BoosterId)
                .SetProperty(o => o.SecondCoachId, o => slot == 2 ? null : o.SecondCoachId)
                .SetProperty(o => o.Status, OrderStatus.Open)
                .SetProperty(o => o.CoachFinishedAt, (DateTimeOffset?)null)
                // the group has to be set up again with the next coach
                .SetProperty(o => o.DiscordGroupReadyAt, (DateTimeOffset?)null)
                .SetProperty(o => o.UpdatedAt, DateTimeOffset.UtcNow));
        if (updated == 0) return null;
        var payouts = await Payouts([order.Id]);
        var minutes = (await MinutesHeld([order.Id])).GetValueOrDefault((order.Id, coachId));
        var left = CoachPay.Left(order, slot, payouts);
        var pay = CoachPay.Completed(order, slot, minutes, payouts) ?? amount
            ?? throw new OrderValidationException("This ticket isn't sold by the hour, so say what the coach gets for the work they did.");
        if (pay > left) throw new OrderValidationException($"This coach's share of the ticket is {left:0.00}, so they can't get more than that.");
        var payout = new TicketCoachPayout
        {
            OrderId = order.Id, CoachId = coachId, Slot = slot, Minutes = minutes, Amount = Math.Round(pay, 2), RemovedAt = DateTimeOffset.UtcNow,
        };
        db.TicketCoachPayouts.Add(payout);
        await db.SaveChangesAsync();
        return payout;
    }

    // the assigned coach says the job is done; admins see it and confirm by completing the ticket
    public async Task<Order> MarkFinishedByCoach(string reference, long coachId)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Reference == reference.Trim().ToUpper() && (o.BoosterId == coachId || o.SecondCoachId == coachId))
            ?? throw new OrderValidationException("That isn't one of your tickets.");
        if (order.Status != OrderStatus.InProgress)
            throw new OrderValidationException("Only a ticket in progress can be marked finished.");
        order.CoachFinishedAt ??= DateTimeOffset.UtcNow;
        order.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return order;
    }

    public async Task<Order?> MarkDiscordGroupReady(Guid trackingCode)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.TrackingCode == trackingCode);
        if (order is null) return null;
        if (!order.HasAllCoaches)
            throw new OrderValidationException(order.CoachCount > 1 ? "Approve both coaches for this ticket first." : "Approve a coach for this ticket first.");
        order.DiscordGroupReadyAt ??= DateTimeOffset.UtcNow;
        order.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return order;
    }

    // Stripe refunded part or all of the payment; cancelling is the admin's choice
    public async Task RecordRefund(long orderId, decimal amount, string refundId, bool cancel)
    {
        var order = await db.Orders.FirstAsync(o => o.Id == orderId);
        // a double click gets the same refund back from Stripe (same idempotency key); count it once
        if (order.StripeRefundId == refundId) return;
        var now = DateTimeOffset.UtcNow;
        order.RefundedAmount += amount;
        order.RefundedAt = now;
        order.StripeRefundId = refundId;
        if (cancel) order.Status = OrderStatus.Cancelled;
        // a refund answers the customer's request, if they made one
        if (order.RefundRequestStatus == RefundRequestStatus.Pending)
        {
            order.RefundRequestStatus = RefundRequestStatus.Refunded;
            order.RefundRequestDecidedAt = now;
        }
        order.UpdatedAt = now;
        await db.SaveChangesAsync();
    }

    // the customer (whoever holds the tracking code) asks for money back; an admin decides
    public async Task<Order> RequestRefund(Guid trackingCode, string reason)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.TrackingCode == trackingCode) ?? throw new OrderNotFoundException();
        if (order.PaidAt is null || (order.StripePaymentIntentId ?? order.PayPalCaptureId) is null)
            throw new OrderValidationException("This ticket hasn't been paid online, so there's nothing to refund.");
        if (order.Status == OrderStatus.Cancelled)
            throw new OrderValidationException("This ticket is cancelled. Email support@conquestcoaching.io if something's wrong with your refund.");
        if (order.RefundedAmount >= order.QuotedPrice)
            throw new OrderValidationException("This ticket is already fully refunded.");
        if (order.RefundRequestStatus == RefundRequestStatus.Pending)
            throw new OrderValidationException("You've already asked for a refund on this ticket. An admin will get back to you.");

        // a new request replaces the last one's answer (after a decline, or a partial refund)
        var now = DateTimeOffset.UtcNow;
        order.RefundRequestStatus = RefundRequestStatus.Pending;
        order.RemovedAt = null;
        order.RefundRequestReason = reason.Trim();
        order.RefundRequestedAt = now;
        order.RefundRequestDecidedAt = null;
        order.RefundRequestReply = null;
        order.UpdatedAt = now;
        await db.SaveChangesAsync();
        return order;
    }

    public async Task<Order> DeclineRefundRequest(Guid trackingCode, string reply)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.TrackingCode == trackingCode) ?? throw new OrderNotFoundException();
        if (order.RefundRequestStatus != RefundRequestStatus.Pending)
            throw new OrderValidationException("There's no refund request waiting on this ticket.");
        var now = DateTimeOffset.UtcNow;
        order.RefundRequestStatus = RefundRequestStatus.Declined;
        order.RefundRequestDecidedAt = now;
        order.RefundRequestReply = reply.Trim();
        order.UpdatedAt = now;
        await db.SaveChangesAsync();
        return order;
    }

    // the bot made the ticket's channel; when it could add both people, the Discord step is done
    public async Task SetDiscordChannel(long orderId, string channelId, bool groupReady)
    {
        var now = DateTimeOffset.UtcNow;
        await db.Orders.Where(o => o.Id == orderId).ExecuteUpdateAsync(u => u
            .SetProperty(o => o.DiscordChannelId, channelId)
            .SetProperty(o => o.DiscordGroupReadyAt, o => groupReady ? (o.DiscordGroupReadyAt ?? now) : o.DiscordGroupReadyAt)
            .SetProperty(o => o.UpdatedAt, now));
    }

    public async Task SetCheckoutSession(long orderId, string sessionId)
    {
        await db.Orders.Where(o => o.Id == orderId).ExecuteUpdateAsync(u => u
            .SetProperty(o => o.StripeCheckoutSessionId, sessionId)
            .SetProperty(o => o.UpdatedAt, DateTimeOffset.UtcNow));
    }

    // a buyer added an advertiser's referral after signing up: their unpaid tickets are credited to that
    // advertiser and the split is worked out again. Paid tickets keep the split they were paid under.
    public async Task CreditUnpaidToAdvertiser(long buyerId, long advertiserId)
    {
        var unpaid = await db.Orders
            .Where(o => o.BuyerId == buyerId && o.AdvertiserId == null && o.Status == OrderStatus.AwaitingPayment)
            .ToListAsync();
        var now = DateTimeOffset.UtcNow;
        foreach (var o in unpaid)
        {
            o.AdvertiserId = advertiserId;
            (o.AdvertiserEarning, o.SiteEarning, o.BoosterEarning) = Split(o.QuotedPrice, hasAdvertiser: true);
            o.UpdatedAt = now;
        }
        await db.SaveChangesAsync();
    }

    // the payer ticked both boxes (service policy; cancellation and refunds); called before every checkout
    public async Task RecordPolicyAcceptance(long orderId)
    {
        var now = DateTimeOffset.UtcNow;
        await db.Orders.Where(o => o.Id == orderId).ExecuteUpdateAsync(u => u
            .SetProperty(o => o.PolicyVersion, ServicePolicy.Version)
            .SetProperty(o => o.PolicyAcceptedAt, now)
            .SetProperty(o => o.RefundTermsAcceptedAt, now)
            .SetProperty(o => o.UpdatedAt, now));
    }

    // moves a ticket from AwaitingPayment to Open, or to InProgress when it's custom (it has its coach already); safe to call more than once for the same payment
    public async Task<bool> MarkPaid(Guid trackingCode, string? sessionId, string? paymentIntentId)
    {
        var now = DateTimeOffset.UtcNow;
        var custom = await db.Orders.AnyAsync(o => o.TrackingCode == trackingCode && o.CustomTitle != null);
        var next = custom ? OrderStatus.InProgress : OrderStatus.Open;
        var updated = await db.Orders
            .Where(o => o.TrackingCode == trackingCode && o.Status == OrderStatus.AwaitingPayment)
            .ExecuteUpdateAsync(u => u
                .SetProperty(o => o.Status, next)
                .SetProperty(o => o.PaidAt, now)
                .SetProperty(o => o.PaymentProcessingAt, (DateTimeOffset?)null)
                .SetProperty(o => o.StripeCheckoutSessionId, o => sessionId ?? o.StripeCheckoutSessionId)
                .SetProperty(o => o.StripePaymentIntentId, paymentIntentId)
                .SetProperty(o => o.UpdatedAt, now));
        return updated > 0;
    }

    public async Task<bool> MarkPaidByPayPal(Guid trackingCode, string payPalOrderId, string captureId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        if (!await MarkPaid(trackingCode, null, null)) return false;
        await db.Orders.Where(o => o.TrackingCode == trackingCode).ExecuteUpdateAsync(u => u
            .SetProperty(o => o.PayPalOrderId, payPalOrderId)
            .SetProperty(o => o.PayPalCaptureId, captureId));
        await tx.CommitAsync();
        return true;
    }

    // holds an unpaid ticket while PayPal takes the money, so nothing else can be paid on it; false when it's paid or held
    public async Task<bool> ClaimForPayPal(long orderId, string payPalOrderId)
    {
        var now = DateTimeOffset.UtcNow;
        return await db.Orders.Where(o => o.Id == orderId && o.Status == OrderStatus.AwaitingPayment && o.PaymentProcessingAt == null)
            .ExecuteUpdateAsync(u => u
                .SetProperty(o => o.PaymentProcessingAt, now)
                .SetProperty(o => o.PayPalClaimedAt, now)
                .SetProperty(o => o.PayPalOrderId, payPalOrderId)
                .SetProperty(o => o.UpdatedAt, now)) > 0;
    }

    public Task ReleasePayPal(long orderId, string payPalOrderId) =>
        db.Orders.Where(o => o.Id == orderId && o.Status == OrderStatus.AwaitingPayment && o.PayPalOrderId == payPalOrderId && o.PayPalClaimedAt != null)
            .ExecuteUpdateAsync(u => u
                .SetProperty(o => o.PaymentProcessingAt, (DateTimeOffset?)null)
                .SetProperty(o => o.PayPalClaimedAt, (DateTimeOffset?)null)
                .SetProperty(o => o.UpdatedAt, DateTimeOffset.UtcNow));

    public Task<List<Guid>> WaitingOnPayPal() =>
        db.Orders.Where(o => o.Status == OrderStatus.AwaitingPayment && o.PayPalClaimedAt != null).Select(o => o.TrackingCode).ToListAsync();

    public Task<Order?> FindByPayPalCapture(string captureId) =>
        db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.PayPalCaptureId == captureId);

    // what Stripe or PayPal recorded about the payment, kept for chargebacks
    public async Task RecordPaymentDetails(long orderId, PaymentDetails d)
    {
        var order = await db.Orders.FirstAsync(o => o.Id == orderId);
        order.BillingName = Cut(d.BillingName, 200);
        order.BillingEmail = Cut(d.BillingEmail, 256);
        order.PaymentMethodType = Cut(d.MethodType, 40);
        order.CardBrand = Cut(d.CardBrand, 40);
        order.PaymentLast4 = Cut(d.Last4, 4);
        order.CardCountry = Cut(d.Country, 2);
        order.ThreeDSecureResult = Cut(d.ThreeDSecureResult, 40);
        await db.SaveChangesAsync();
    }

    // a bank payment was made and is clearing, or it failed (null)
    public async Task SetPaymentProcessing(long orderId, bool processing)
    {
        var now = DateTimeOffset.UtcNow;
        await db.Orders.Where(o => o.Id == orderId && o.Status == OrderStatus.AwaitingPayment).ExecuteUpdateAsync(u => u
            .SetProperty(o => o.PaymentProcessingAt, processing ? now : null)
            .SetProperty(o => o.UpdatedAt, now));
    }

    // a chargeback was opened, changed or closed on the ticket's payment
    public async Task RecordDispute(long orderId, string disputeId, string status, string reason, decimal amount, DateTimeOffset? dueBy)
    {
        var order = await db.Orders.FirstAsync(o => o.Id == orderId);
        // something to deal with, so it's back on the list
        order.RemovedAt = null;
        if (order.DisputeId != disputeId) order.DisputedAt = DateTimeOffset.UtcNow;
        order.DisputeId = disputeId;
        order.DisputeStatus = Cut(status, 40);
        order.DisputeReason = Cut(reason, 60);
        order.DisputeAmount = amount;
        order.DisputeEvidenceDueBy = dueBy;
        order.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    private static string? Cut(string? text, int max) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Length <= max ? text : text[..max];

    // "3 hours of live coaching, playing together", a custom ticket's title, or what a ticket of a retired kind was, for
    // receipts and emails. The ticket itself doesn't say hourly from VOD review, so pass the service's kind when it's known
    public static string Describe(Order o, ServiceKind? kind = null) =>
        o.CustomTitle is { } custom ? custom
        : o.IsPilot ? "Pilot (account sharing)"
        : o.IsTitle ? "Playing alongside our coaches until the title is earned"
        : o.Hours is { } h ? $"{h} hour{(h == 1 ? "" : "s")} of " + kind switch
        {
            ServiceKind.Hourly => "live coaching, playing together",
            ServiceKind.VodReview => "one-on-one review of your recorded games",
            _ => "live coaching",
        }
        : $"Rating {o.CurrentRating} to {o.TargetRating}"
          + (o.GuaranteedHours is { } g ? $", within {g:0.#} hours of play or a full refund" : "");

    // what a payment is called at Stripe and PayPal, so it's clear there what was sold and where it came from
    public static string PaymentLabel(Order o, BoostService? s) => $"ConquestCoaching ticket {o.Reference}: {Sold(o, s)}";
    public static string PaymentItem(Order o, BoostService? s) => $"ConquestCoaching: {Sold(o, s)}";
    private static string Sold(Order o, BoostService? s) =>
        o.CustomTitle ?? (s is null ? Describe(o) : $"{s.Name}, {Describe(o, s.Kind)}");

    private async Task<(Order Order, BoostService Service)> Build(
        PlaceOrderRequest request, string customerName, long? buyerId, long? advertiserId)
    {
        var service = await catalog.Get(request.ServiceId);
        if (service is null || !service.IsActive || service.Kind is not (ServiceKind.Hourly or ServiceKind.VodReview))
            throw new OrderValidationException("That service isn't available.");

        var characterUrl = CheckCharacterUrl(request.CharacterUrl);

        // Hourly and VodReview are the only kinds customers can order, both paid by the hour
        if (request.Hours is not { } hours) throw new OrderValidationException("Choose how many hours.");
        if (service.HighRating is not null && request.CurrentRating is null)
            throw new OrderValidationException("Enter your current rating. If you don't have one yet, enter 0.");
        var price = hours * service.HourPriceAt(request.CurrentRating ?? 0);
        price = Math.Round(price, 2);

        // returning customers pay less; everyone's earnings come from what is actually paid
        var discountPercent = buyerId is { } b ? await DiscountFor(b) : 0m;
        var discount = Math.Round(price * discountPercent / 100m, 2);
        var listPrice = price;
        price -= discount;

        var (advertiserEarning, siteEarning, coachEarning) = Split(price, advertiserId is not null);

        var now = DateTimeOffset.UtcNow;
        var order = new Order
        {
            TrackingCode = Guid.NewGuid(),
            Reference = AccountService.RandomCode(8),
            ServiceId = service.Id,
            BuyerId = buyerId,
            AdvertiserId = advertiserId,
            CustomerName = customerName.Trim(),
            DiscordId = request.DiscordId.Trim(),
            CharacterUrl = characterUrl,
            CurrentRating = request.CurrentRating ?? 0,
            Hours = hours,
            ListPrice = listPrice,
            DiscountPercent = discountPercent,
            QuotedPrice = price,
            AdvertiserEarning = advertiserEarning,
            SiteEarning = siteEarning,
            BoosterEarning = coachEarning,
            CoachCount = service.Kind == ServiceKind.Hourly && CoachingAgreement.IsThrees(service.Name) ? 2 : 1,
            Status = OrderStatus.AwaitingPayment,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            CreatedAt = now,
            UpdatedAt = now,
        };
        return (order, service);
    }

    private static string CheckCharacterUrl(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed) && parsed.Scheme is "http" or "https"
            ? parsed.ToString()
            : throw new OrderValidationException("Character link must be a web address starting with https://.");

    // what the ticket is called: a custom ticket has its own title
    public static string NameOf(Order o, BoostService? s) => o.CustomTitle ?? s?.Name ?? "";

    // who gets what from a ticket's price: advertiser (if any) and site take their percentages, the coach the rest
    private (decimal Advertiser, decimal Site, decimal Coach) Split(decimal price, bool hasAdvertiser)
    {
        var advertiser = hasAdvertiser ? Math.Round(price * earnings.Value.AdvertiserCutPercent / 100m, 2) : 0m;
        var site = Math.Round(price * earnings.Value.SiteCutPercent / 100m, 2);
        if (advertiser + site > price)
            throw new InvalidOperationException("Earnings:AdvertiserCutPercent + SiteCutPercent is more than 100%.");
        return (advertiser, site, price - advertiser - site);
    }

    private async Task<(List<Order>, Dictionary<long, BoostService>)> Load(IQueryable<Order> query, bool newestFirst = true)
    {
        query = query.AsNoTracking();
        query = newestFirst ? query.OrderByDescending(o => o.CreatedAt) : query.OrderBy(o => o.PaidAt ?? o.CreatedAt);
        var list = await query.Take(500).ToListAsync();
        var services = (await catalog.GetAll()).ToDictionary(s => s.Id);
        return (list, services);
    }

    // earned = completed tickets; pending = paid tickets still in play
    private static EarningsDto Sum(List<Order> list, Func<Order, decimal> amount) => new()
    {
        Earned = list.Where(o => o.Status == OrderStatus.Completed).Sum(amount),
        Pending = list.Where(o => o.Status is OrderStatus.Open or OrderStatus.InProgress).Sum(amount),
    };

    private static AdvertisedTicketDto ToAdvertised(Order o, BoostService? s, bool includeEarning)
    {
        var dto = Fill(new AdvertisedTicketDto(), o, s);
        dto.CustomerName = o.CustomerName;
        dto.DiscordId = o.DiscordId;
        dto.OpenedByAdvertiser = o.BuyerId is null;
        dto.Earning = includeEarning ? o.AdvertiserEarning : null;
        return dto;
    }

    private AdminOrderDto ToAdminDto(Order o, BoostService? s, Dictionary<long, (string Name, string? DiscordId)> names)
    {
        var dto = Fill(new AdminOrderDto(), o, s);
        dto.CustomerName = o.CustomerName;
        dto.DiscordId = o.DiscordId;
        dto.Notes = o.Notes;
        dto.StripePaymentIntentId = o.StripePaymentIntentId;
        dto.PayPalCaptureId = o.PayPalCaptureId;
        dto.RemovedAt = o.RemovedAt;
        dto.DiscordChannelUrl = discord.ChannelUrl(o.DiscordChannelId);
        dto.CoachFinishedAt = o.CoachFinishedAt;
        // test-mode payments live under /test in the dashboard
        if (o.StripePaymentIntentId is { } pi)
            dto.StripePaymentUrl = (stripe.Value.SecretKey ?? "").StartsWith("sk_test_")
                ? $"https://dashboard.stripe.com/test/payments/{pi}"
                : $"https://dashboard.stripe.com/payments/{pi}";
        dto.BuyerName = o.BuyerId is { } b ? names.GetValueOrDefault(b).Name : null;
        dto.AdvertiserName = o.AdvertiserId is { } a ? names.GetValueOrDefault(a).Name : null;
        var coaches = o.CoachIds.Where(names.ContainsKey).Select(id => names[id]).ToList();
        if (coaches.Count > 0)
        {
            dto.BoosterName = string.Join(" & ", coaches.Select(c => c.Name));
            dto.BoosterDiscordId = coaches.All(c => c.DiscordId is null) ? null : string.Join(" & ", coaches.Select(c => c.DiscordId ?? c.Name));
        }
        dto.AdvertiserEarning = o.AdvertiserEarning;
        dto.BoosterEarning = o.BoosterEarning;
        dto.SiteEarning = o.SiteEarning;
        dto.DiscordGroupReadyAt = o.DiscordGroupReadyAt;
        dto.BillingName = o.BillingName;
        dto.BillingEmail = o.BillingEmail;
        dto.PaymentMethodType = o.PaymentMethodType;
        dto.CardBrand = o.CardBrand;
        dto.PaymentLast4 = o.PaymentLast4;
        dto.CardCountry = o.CardCountry;
        dto.ThreeDSecureResult = o.ThreeDSecureResult;
        dto.DisputeStatus = o.DisputeStatus;
        dto.DisputeReason = o.DisputeReason;
        dto.DisputeAmount = o.DisputeAmount;
        dto.DisputedAt = o.DisputedAt;
        dto.DisputeEvidenceDueBy = o.DisputeEvidenceDueBy;
        if (o.DisputeId is { } dispute)
            dto.DisputeUrl = o.PayPalCaptureId is not null ? "https://www.paypal.com/resolutioncenter" : (stripe.Value.SecretKey ?? "").StartsWith("sk_test_")
                ? $"https://dashboard.stripe.com/test/disputes/{dispute}"
                : $"https://dashboard.stripe.com/disputes/{dispute}";
        return dto;
    }

    private static T Fill<T>(T dto, Order o, BoostService? s) where T : OrderStatusDto
    {
        dto.TrackingCode = o.TrackingCode;
        dto.Reference = o.Reference;
        dto.ServiceName = NameOf(o, s);
        dto.Game = s?.Game ?? "";
        dto.ServiceKind = s?.Kind ?? ServiceKind.GuaranteedRating;
        dto.CurrentRating = o.CurrentRating;
        dto.TargetRating = o.TargetRating;
        dto.Hours = o.Hours;
        dto.IsPilot = o.IsPilot;
        dto.IsCustom = o.IsCustom;
        dto.CustomTitle = o.CustomTitle;
        dto.CustomDescription = o.CustomDescription;
        dto.GuaranteedHours = o.GuaranteedHours;
        dto.CharacterUrl = o.CharacterUrl;
        dto.QuotedPrice = o.QuotedPrice;
        dto.ListPrice = o.ListPrice;
        dto.DiscountPercent = o.DiscountPercent;
        dto.Status = o.Status;
        dto.PaidAt = o.PaidAt;
        dto.RefundedAmount = o.RefundedAmount;
        dto.RefundedAt = o.RefundedAt;
        dto.RefundRequestStatus = o.RefundRequestStatus;
        dto.RefundRequestReason = o.RefundRequestReason;
        dto.RefundRequestedAt = o.RefundRequestedAt;
        dto.RefundRequestDecidedAt = o.RefundRequestDecidedAt;
        dto.RefundRequestReply = o.RefundRequestReply;
        dto.PolicyVersion = o.PolicyVersion;
        dto.PolicyAcceptedAt = o.PolicyAcceptedAt;
        dto.RefundTermsAcceptedAt = o.RefundTermsAcceptedAt;
        dto.PaymentProcessing = o.PaymentProcessingAt is not null && o.Status == OrderStatus.AwaitingPayment;
        dto.PayPalPending = dto.PaymentProcessing && o.PayPalClaimedAt is not null;
        dto.CreatedAt = o.CreatedAt;
        dto.UpdatedAt = o.UpdatedAt;
        return dto;
    }

    private static T FillBoard<T>(T dto, Order o, BoostService? s, decimal? earning) where T : BoardTicketDto
    {
        dto.Reference = o.Reference;
        dto.ServiceName = NameOf(o, s);
        dto.Game = s?.Game ?? "";
        dto.ServiceKind = s?.Kind ?? ServiceKind.GuaranteedRating;
        dto.CurrentRating = o.CurrentRating;
        dto.TargetRating = o.TargetRating;
        dto.Hours = o.Hours;
        dto.IsPilot = o.IsPilot;
        dto.IsCustom = o.IsCustom;
        dto.CustomTitle = o.CustomTitle;
        dto.CustomDescription = o.CustomDescription;
        dto.GuaranteedHours = o.GuaranteedHours;
        dto.CharacterUrl = o.CharacterUrl;
        dto.Notes = o.Notes;
        dto.CoachCount = o.CoachCount;
        dto.Earning = earning;
        dto.PaidAt = o.PaidAt;
        return dto;
    }
}

// what Stripe recorded about a payment
public record PaymentDetails(string? BillingName, string? BillingEmail, string? MethodType, string? CardBrand,
    string? Last4, string? Country, string? ThreeDSecureResult);

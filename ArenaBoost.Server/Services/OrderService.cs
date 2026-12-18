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
        .Where(o => (o.BuyerId == userId || o.BoosterId == userId)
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
    public Task<Dictionary<string, long>> IdsByReference(IEnumerable<string> references)
    {
        var set = references.Distinct().ToList();
        return db.Orders.AsNoTracking().Where(o => set.Contains(o.Reference)).ToDictionaryAsync(o => o.Reference, o => o.Id);
    }

    public Task<Order?> FindByReference(string reference) =>
        db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Reference == reference.Trim().ToUpper());

    public async Task<List<OrderStatusDto>> ListMine(long buyerId)
    {
        var (list, services) = await Load(db.Orders.Where(o => o.BuyerId == buyerId));
        return list.Select(o => Fill(new OrderStatusDto(), o, services.GetValueOrDefault(o.ServiceId))).ToList();
    }

    public async Task<(List<AdvertisedTicketDto> Tickets, EarningsDto Earnings)> ListAdvertised(long advertiserId, bool includeEarnings)
    {
        var (list, services) = await Load(db.Orders.Where(o => o.AdvertiserId == advertiserId));
        var tickets = list.Select(o => ToAdvertised(o, services.GetValueOrDefault(o.ServiceId), includeEarnings)).ToList();
        return (tickets, Sum(list, o => o.AdvertiserEarning));
    }

    // paid tickets no booster has yet, oldest first
    public async Task<List<(Order Order, BoardTicketDto Dto)>> ListOpen(bool includeEarnings)
    {
        var (list, services) = await Load(
            db.Orders.Where(o => o.Status == OrderStatus.Open && o.BoosterId == null), newestFirst: false);
        return list.Select(o => (o, FillBoard(new BoardTicketDto(), o, services.GetValueOrDefault(o.ServiceId), includeEarnings))).ToList();
    }

    public async Task<(List<BoosterJobDto> Jobs, EarningsDto Earnings)> ListAssigned(long boosterId, bool includeEarnings)
    {
        var (list, services) = await Load(db.Orders.Where(o => o.BoosterId == boosterId));
        var jobs = list.Select(o =>
        {
            var dto = FillBoard(new BoosterJobDto(), o, services.GetValueOrDefault(o.ServiceId), includeEarnings);
            dto.Status = o.Status;
            dto.DiscordGroupReadyAt = o.DiscordGroupReadyAt;
            dto.CoachFinishedAt = o.CoachFinishedAt;
            return dto;
        }).ToList();
        return (jobs, Sum(list, o => o.BoosterEarning));
    }

    public const int MaxPageSize = 100;

    // one page of tickets for the admin area; requests are filled in by TicketRequestService
    public async Task<(List<(Order Order, AdminOrderDto Dto)> Items, int Total)> PageForAdmin(
        OrderStatus? status, ServiceKind? kind, TicketSort sort, int page, int pageSize, bool refundRequestsOnly = false)
    {
        var query = await AdminQuery(status, kind, refundRequestsOnly);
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
        var names = await accounts.Names(list.SelectMany(o => new[] { o.BuyerId, o.AdvertiserId, o.BoosterId }));
        return (list.Select(o => (o, ToAdminDto(o, services.GetValueOrDefault(o.ServiceId), names))).ToList(), total);
    }

    // ticket counts per status and money totals, over every ticket of that kind
    public async Task<AdminOrderSummaryDto> AdminSummary(ServiceKind? kind, bool refundRequestsOnly = false)
    {
        var query = await AdminQuery(null, kind, refundRequestsOnly);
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
            // over every kind and status, so the admin sees requests waiting whatever the filter
            PendingRefundRequests = await db.Orders.CountAsync(o => o.RefundRequestStatus == RefundRequestStatus.Pending),
        };
    }

    private async Task<IQueryable<Order>> AdminQuery(OrderStatus? status, ServiceKind? kind, bool refundRequestsOnly)
    {
        var query = db.Orders.AsNoTracking();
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
        var names = await accounts.Names([order.BuyerId, order.AdvertiserId, order.BoosterId]);
        return ToAdminDto(order, await catalog.Get(order.ServiceId), names);
    }

    // an admin moving a ticket along; moving an unpaid one forward records it as paid outside Stripe
    public async Task<Order?> SetStatus(Guid trackingCode, OrderStatus status)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.TrackingCode == trackingCode);
        if (order is null) return null;
        var now = DateTimeOffset.UtcNow;
        if (order.PaidAt is null && status is OrderStatus.Open or OrderStatus.InProgress or OrderStatus.Completed)
            order.PaidAt = now;
        order.Status = status;
        order.UpdatedAt = now;
        await db.SaveChangesAsync();
        return order;
    }

    // gives an open ticket to a booster; false when it's no longer open or already taken
    public async Task<bool> AssignBooster(long orderId, long boosterId)
    {
        var now = DateTimeOffset.UtcNow;
        var updated = await db.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.Open && o.BoosterId == null)
            .ExecuteUpdateAsync(u => u
                .SetProperty(o => o.BoosterId, boosterId)
                .SetProperty(o => o.Status, OrderStatus.InProgress)
                .SetProperty(o => o.UpdatedAt, now));
        return updated > 0;
    }

    // the assigned coach says the job is done; admins see it and confirm by completing the ticket
    public async Task<Order> MarkFinishedByCoach(string reference, long coachId)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Reference == reference.Trim().ToUpper() && o.BoosterId == coachId)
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
        if (order.BoosterId is null)
            throw new OrderValidationException("Approve a coach for this ticket first.");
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
        if (order.PaidAt is null || order.StripePaymentIntentId is null)
            throw new OrderValidationException("This ticket hasn't been paid online, so there's nothing to refund.");
        if (order.Status == OrderStatus.Cancelled)
            throw new OrderValidationException("This ticket is cancelled. Message us on the ticket if something's wrong with your refund.");
        if (order.RefundedAmount >= order.QuotedPrice)
            throw new OrderValidationException("This ticket is already fully refunded.");
        if (order.RefundRequestStatus == RefundRequestStatus.Pending)
            throw new OrderValidationException("You've already asked for a refund on this ticket. An admin will get back to you.");

        // a new request replaces the last one's answer (after a decline, or a partial refund)
        var now = DateTimeOffset.UtcNow;
        order.RefundRequestStatus = RefundRequestStatus.Pending;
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

    // the payer agreed to the current service policy; called before every checkout
    public async Task RecordPolicyAcceptance(long orderId)
    {
        var now = DateTimeOffset.UtcNow;
        await db.Orders.Where(o => o.Id == orderId).ExecuteUpdateAsync(u => u
            .SetProperty(o => o.PolicyVersion, ServicePolicy.Version)
            .SetProperty(o => o.PolicyAcceptedAt, now)
            .SetProperty(o => o.UpdatedAt, now));
    }

    // moves a ticket from AwaitingPayment to Open; safe to call more than once for the same payment
    public async Task<bool> MarkPaid(Guid trackingCode, string? sessionId, string? paymentIntentId)
    {
        var now = DateTimeOffset.UtcNow;
        var updated = await db.Orders
            .Where(o => o.TrackingCode == trackingCode && o.Status == OrderStatus.AwaitingPayment)
            .ExecuteUpdateAsync(u => u
                .SetProperty(o => o.Status, OrderStatus.Open)
                .SetProperty(o => o.PaidAt, now)
                .SetProperty(o => o.PaymentProcessingAt, (DateTimeOffset?)null)
                .SetProperty(o => o.StripeCheckoutSessionId, o => sessionId ?? o.StripeCheckoutSessionId)
                .SetProperty(o => o.StripePaymentIntentId, paymentIntentId)
                .SetProperty(o => o.UpdatedAt, now));
        return updated > 0;
    }

    // what Stripe recorded about the payment, kept for chargebacks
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

    // "Rating 1500 to 1800", "3 hours" or what a title ticket is, for receipts
    public static string Describe(Order o) =>
        o.IsPilot ? "Pilot (account sharing)"
        : o.IsTitle ? "Playing alongside our coaches until the title is earned"
        : o.Hours is { } h ? $"{h} hour{(h == 1 ? "" : "s")}"
        : $"Rating {o.CurrentRating} to {o.TargetRating}"
          + (o.GuaranteedHours is { } g ? $", within {g:0.#} hours of play or a full refund" : "");

    private async Task<(Order Order, BoostService Service)> Build(
        PlaceOrderRequest request, string customerName, long? buyerId, long? advertiserId)
    {
        var service = await catalog.Get(request.ServiceId);
        if (service is null || !service.IsActive)
            throw new OrderValidationException("That service isn't available.");

        if (!Uri.TryCreate(request.CharacterUrl.Trim(), UriKind.Absolute, out var characterUrl)
            || characterUrl.Scheme is not ("http" or "https"))
            throw new OrderValidationException("Character link must be a web address starting with https://.");

        int? hours = null;
        decimal? guaranteedHours = null;
        var target = 0;
        decimal price;
        var pilot = service.Kind == ServiceKind.Pilot;
        if (pilot)
        {
            if (service.FixedPrice <= 0) throw new OrderValidationException("That service isn't available.");
            if (!request.AcceptAccountSharing)
                throw new OrderValidationException("A pilot means a coach plays on the account. Please confirm you understand account sharing and its risks.");
            price = service.FixedPrice;
        }
        else if (service.Kind == ServiceKind.Title)
        {
            if (service.FixedPrice <= 0) throw new OrderValidationException("That service isn't available.");
            price = service.FixedPrice;
        }
        else if (service.Kind is ServiceKind.Hourly or ServiceKind.VodReview)
        {
            if (request.Hours is not { } h) throw new OrderValidationException("Choose how many hours.");
            hours = h;
            price = h * service.PricePerHour;
        }
        else
        {
            if (request.TargetRating is not { } t || t <= request.CurrentRating)
                throw new OrderValidationException("Target rating must be higher than current rating.");
            if (request.CurrentRating < service.MinRating || t > service.MaxRating)
                throw new OrderValidationException($"{service.Name} covers ratings {service.MinRating} to {service.MaxRating}.");
            // a climb starts and ends on the price brackets' edges, so it's always priced in whole brackets
            if (!RatingPricing.IsEdge(service.RatingBrackets, request.CurrentRating) || !RatingPricing.IsEdge(service.RatingBrackets, t))
                throw new OrderValidationException(
                    $"Choose a current and target rating from {string.Join(", ", service.RatingBrackets.Select(b => b.From).Append(service.MaxRating))}.");
            target = t;
            price = RatingPricing.Price(service.RatingBrackets, request.CurrentRating, t);
            guaranteedHours = RatingPricing.GuaranteedHours(service.RatingBrackets, request.CurrentRating, t);
        }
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
            CharacterUrl = characterUrl.ToString(),
            CurrentRating = request.CurrentRating,
            TargetRating = target,
            Hours = hours,
            IsPilot = pilot,
            GuaranteedHours = guaranteedHours,
            AccountSharingAcceptedAt = pilot ? now : null,
            ListPrice = listPrice,
            DiscountPercent = discountPercent,
            QuotedPrice = price,
            AdvertiserEarning = advertiserEarning,
            SiteEarning = siteEarning,
            BoosterEarning = coachEarning,
            Status = OrderStatus.AwaitingPayment,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            CreatedAt = now,
            UpdatedAt = now,
        };
        return (order, service);
    }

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
        dto.DiscordChannelUrl = discord.ChannelUrl(o.DiscordChannelId);
        dto.CoachFinishedAt = o.CoachFinishedAt;
        // test-mode payments live under /test in the dashboard
        if (o.StripePaymentIntentId is { } pi)
            dto.StripePaymentUrl = (stripe.Value.SecretKey ?? "").StartsWith("sk_test_")
                ? $"https://dashboard.stripe.com/test/payments/{pi}"
                : $"https://dashboard.stripe.com/payments/{pi}";
        dto.BuyerName = o.BuyerId is { } b ? names.GetValueOrDefault(b).Name : null;
        dto.AdvertiserName = o.AdvertiserId is { } a ? names.GetValueOrDefault(a).Name : null;
        if (o.BoosterId is { } booster && names.TryGetValue(booster, out var bn))
        {
            dto.BoosterName = bn.Name;
            dto.BoosterDiscordId = bn.DiscordId;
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
            dto.DisputeUrl = (stripe.Value.SecretKey ?? "").StartsWith("sk_test_")
                ? $"https://dashboard.stripe.com/test/disputes/{dispute}"
                : $"https://dashboard.stripe.com/disputes/{dispute}";
        return dto;
    }

    private static T Fill<T>(T dto, Order o, BoostService? s) where T : OrderStatusDto
    {
        dto.TrackingCode = o.TrackingCode;
        dto.Reference = o.Reference;
        dto.ServiceName = s?.Name ?? "";
        dto.Game = s?.Game ?? "";
        dto.ServiceKind = s?.Kind ?? ServiceKind.GuaranteedRating;
        dto.CurrentRating = o.CurrentRating;
        dto.TargetRating = o.TargetRating;
        dto.Hours = o.Hours;
        dto.IsPilot = o.IsPilot;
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
        dto.PaymentProcessing = o.PaymentProcessingAt is not null && o.Status == OrderStatus.AwaitingPayment;
        dto.CreatedAt = o.CreatedAt;
        dto.UpdatedAt = o.UpdatedAt;
        return dto;
    }

    private static T FillBoard<T>(T dto, Order o, BoostService? s, bool includeEarning) where T : BoardTicketDto
    {
        dto.Reference = o.Reference;
        dto.ServiceName = s?.Name ?? "";
        dto.Game = s?.Game ?? "";
        dto.ServiceKind = s?.Kind ?? ServiceKind.GuaranteedRating;
        dto.CurrentRating = o.CurrentRating;
        dto.TargetRating = o.TargetRating;
        dto.Hours = o.Hours;
        dto.IsPilot = o.IsPilot;
        dto.GuaranteedHours = o.GuaranteedHours;
        dto.CharacterUrl = o.CharacterUrl;
        dto.Notes = o.Notes;
        dto.Earning = includeEarning ? o.BoosterEarning : null;
        dto.PaidAt = o.PaidAt;
        return dto;
    }
}

// what Stripe recorded about a payment
public record PaymentDetails(string? BillingName, string? BillingEmail, string? MethodType, string? CardBrand,
    string? Last4, string? Country, string? ThreeDSecureResult);

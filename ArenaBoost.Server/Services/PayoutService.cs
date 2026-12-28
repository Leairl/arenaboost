using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;

namespace ArenaBoost.Server.Services;

// paying coaches and referrers for completed tickets; the only class that writes ticket_payouts, and the one that
// completes a ticket paid through Stripe, because the split has to be stored in the same step
public class PayoutService(AppDbContext db, IConnectGateway stripe, CatalogService catalog, AccountService accounts,
    TicketEvidenceService evidence, NotificationService notify, IOptions<EarningsOptions> earnings, IOptions<StripeOptions> options,
    ILogger<PayoutService> logger)
{
    // far longer than Stripe takes to answer, retries included
    private static readonly TimeSpan StaleClaim = TimeSpan.FromMinutes(10);

    // an admin confirms the coaching was delivered: fixes the split, completes the ticket, then sends the transfers
    public async Task<Order> Complete(Guid trackingCode, long adminId)
    {
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.TrackingCode == trackingCode) ?? throw new OrderNotFoundException();
        await RequireCompletable(order);

        ChargeMoney? charge;
        try
        {
            charge = await stripe.GetCharge(order.StripePaymentIntentId!);
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Couldn't read the payment of ticket {Reference}", order.Reference);
            throw new OrderValidationException("Stripe couldn't give us this payment's figures. Nothing was changed; try again in a few minutes.");
        }
        if (charge is null)
            throw new OrderValidationException("Stripe hasn't finished processing this payment yet. Nothing was changed; try again later.");
        if (!string.Equals(charge.Currency, options.Value.Currency, StringComparison.OrdinalIgnoreCase))
            throw new OrderValidationException($"Stripe settled this payment in {charge.Currency.ToUpperInvariant()}, so it can't be split automatically.");

        List<TicketPayout> rows;
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            // two admins, or a double click: the second waits here and then finds the ticket completed
            order = await db.Orders.FromSql($"SELECT * FROM orders WHERE id = {order.Id} FOR UPDATE").AsNoTracking().SingleAsync();
            // refunds made in the Stripe dashboard aren't on the ticket yet
            if (charge.RefundedCents > PayoutSplit.Cents(order.RefundedAmount)) order.RefundedAmount = charge.RefundedCents / 100m;
            await RequireCompletable(order);
            var former = await db.TicketCoachPayouts.AsNoTracking().Where(p => p.OrderId == order.Id).ToListAsync();
            var refunded = PayoutSplit.Cents(order.RefundedAmount);
            var group = charge.TransferGroup ?? $"ticket_{order.Reference}";
            var now = DateTimeOffset.UtcNow;
            await db.Orders.Where(o => o.Id == order.Id).ExecuteUpdateAsync(u => u
                .SetProperty(o => o.GrossCents, charge.GrossCents)
                .SetProperty(o => o.StripeFeeCents, charge.FeeCents)
                .SetProperty(o => o.NetCents, charge.NetCents)
                .SetProperty(o => o.PayoutRefundedCents, refunded)
                .SetProperty(o => o.RefundedAmount, order.RefundedAmount)
                .SetProperty(o => o.StripeChargeId, charge.ChargeId)
                .SetProperty(o => o.StripeTransferGroup, group)
                .SetProperty(o => o.Status, OrderStatus.Completed)
                .SetProperty(o => o.CompletedAt, now)
                .SetProperty(o => o.UpdatedAt, now));
            rows = PayoutSplit.Work(order, charge.NetCents, refunded, earnings.Value.AdvertiserCutPercent, earnings.Value.SiteCutPercent, former)
                .Select(p => new TicketPayout
                {
                    OrderId = order.Id, RecipientId = p.RecipientId, Role = p.Role, Slot = p.Slot, AmountCents = p.Cents,
                    Status = PayoutStatus.Pending, CreatedAt = now, UpdatedAt = now,
                }).ToList();
            db.TicketPayouts.AddRange(rows);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }

        logger.LogInformation("Admin {AdminId} completed ticket {Reference}: net {Net} cents, {Count} payouts", adminId, order.Reference, charge.NetCents, rows.Count);
        await evidence.Record(order.Id, TicketEventKinds.Completed, "Checked the session records and confirmed the coaching was delivered",
            TicketEvidenceService.AdminRole, adminId);
        // from here the ticket is completed whatever happens; what doesn't go out now is retried
        foreach (var row in rows) await Send(row.Id);
        await TellWaiting(order, rows);
        return await Fresh(order.Id);
    }

    // tries the ticket's unpaid payouts again
    public async Task<Order> Retry(Guid trackingCode, long adminId)
    {
        if (!stripe.Enabled) throw new PaymentUnavailableException();
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.TrackingCode == trackingCode) ?? throw new OrderNotFoundException();
        var ids = await Sendable().Where(p => p.OrderId == order.Id).Select(p => p.Id).ToListAsync();
        if (ids.Count == 0)
            throw new OrderValidationException(await db.TicketPayouts.AnyAsync(p => p.OrderId == order.Id && p.Status == PayoutStatus.Processing)
                ? "Stripe is still being asked about this payout. Try again in 10 minutes."
                : "There's nothing left to pay on this ticket.");
        logger.LogInformation("Admin {AdminId} retried the payouts of ticket {Reference}", adminId, order.Reference);
        foreach (var id in ids) await Send(id);
        return await Fresh(order.Id);
    }

    public async Task<Order> Settle(long payoutId, long adminId)
    {
        var payout = await db.TicketPayouts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == payoutId) ?? throw new OrderNotFoundException();
        var now = DateTimeOffset.UtcNow;
        // only from Pending: a claimed one may be on its way through Stripe
        var updated = await db.TicketPayouts.Where(p => p.Id == payoutId && p.Status == PayoutStatus.Pending).ExecuteUpdateAsync(u => u
            .SetProperty(p => p.Status, PayoutStatus.PaidOutside)
            .SetProperty(p => p.SettledById, adminId)
            .SetProperty(p => p.PaidAt, now)
            .SetProperty(p => p.LastError, (string?)null)
            .SetProperty(p => p.UpdatedAt, now));
        if (updated == 0)
            throw new OrderValidationException("This payout was already paid, or Stripe is being asked to send it right now. Refresh to see where it stands.");
        await evidence.Record(payout.OrderId, TicketEventKinds.PayoutSettled, "Marked a payout for this ticket as paid outside Stripe",
            TicketEvidenceService.AdminRole, adminId);
        return await Fresh(payout.OrderId);
    }

    // someone finished Stripe setup: sends what was waiting for them
    public async Task PayWaiting(long recipientId)
    {
        foreach (var id in await Sendable().Where(p => p.RecipientId == recipientId).Select(p => p.Id).ToListAsync()) await Send(id);
    }

    // the background pass: everything unpaid whose recipient is ready
    public async Task PayAllWaiting(CancellationToken ct)
    {
        if (!stripe.Enabled) return;
        // payouts on hold for a refund or chargeback are left alone, except ones cut off half way: those have to be looked up
        var ids = await (from p in Sendable()
                         join u in db.Users on p.RecipientId equals u.Id
                         join o in db.Orders on p.OrderId equals o.Id
                         where p.Status == PayoutStatus.Processing
                             || (u.StripeAccountId != null && u.StripePayoutsEnabled && u.StripeTransfersActive
                                 && o.Status == OrderStatus.Completed
                                 && (o.DisputeStatus == null || o.DisputeStatus == "won" || o.DisputeStatus == "warning_closed")
                                 && (o.RefundRequestStatus == null || o.RefundRequestStatus != RefundRequestStatus.Pending))
                         orderby p.Id
                         select p.Id).ToListAsync(ct);
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            await Send(id);
        }
    }

    // someone who's still owed money can't delete their account
    public Task<bool> HasUnpaid(long userId) => db.TicketPayouts.AnyAsync(p => p.RecipientId == userId
        && (p.Status == PayoutStatus.Pending || p.Status == PayoutStatus.Processing));

    // why an admin can't complete these tickets yet, and their payouts and money, for AdminOrderDto
    public async Task FillAdmin(List<(Order Order, AdminOrderDto Dto)> items)
    {
        var ids = items.Select(x => x.Order.Id).ToList();
        var rows = await db.TicketPayouts.AsNoTracking().Where(p => ids.Contains(p.OrderId)).OrderBy(p => p.Id).ToListAsync();
        var people = rows.Select(p => p.RecipientId).Distinct().ToList();
        var names = await accounts.Names(people.Select(id => (long?)id));
        var ready = await Ready(people);
        var delivered = await DeliveredAmong(items.Where(x => x.Order.Status == OrderStatus.InProgress).Select(x => x.Order.Id).ToList());
        foreach (var (order, dto) in items)
        {
            dto.PaysOut = order.StripePaymentIntentId is not null;
            if (dto.PaysOut && order.Status is OrderStatus.Open or OrderStatus.InProgress)
                dto.CompleteBlocker = Blocker(order, delivered.Contains(order.Id));
            if (order.NetCents is { } net)
                dto.Money = new TicketMoneyDto
                {
                    Gross = (order.GrossCents ?? 0) / 100m,
                    StripeFee = (order.StripeFeeCents ?? 0) / 100m,
                    Net = net / 100m,
                    Refunded = (order.PayoutRefundedCents ?? 0) / 100m,
                };
            dto.Payouts = rows.Where(p => p.OrderId == order.Id).Select(p => new AdminPayoutDto
            {
                Id = p.Id,
                RecipientName = names.GetValueOrDefault(p.RecipientId).Name ?? "Deleted account",
                Role = p.Role,
                Amount = p.AmountCents / 100m,
                Status = p.Status,
                RecipientReady = ready.Contains(p.RecipientId),
                Note = p.LastError,
                StripeTransferId = p.StripeTransferId,
                PaidAt = p.PaidAt,
            }).ToList();
        }
    }

    public async Task<List<MyPayoutDto>> ListFor(long recipientId)
    {
        var rows = await db.TicketPayouts.AsNoTracking().Where(p => p.RecipientId == recipientId)
            .Join(db.Orders, p => p.OrderId, o => o.Id, (p, o) => new { p, o }).OrderByDescending(x => x.p.Id).ToListAsync();
        var services = (await catalog.GetAll()).ToDictionary(s => s.Id);
        return rows.Select(x => new MyPayoutDto
        {
            Reference = x.o.Reference,
            ServiceName = OrderService.NameOf(x.o, services.GetValueOrDefault(x.o.ServiceId)),
            Role = x.p.Role,
            Amount = x.p.AmountCents / 100m,
            Status = x.p.Status,
            CreatedAt = x.p.CreatedAt,
            PaidAt = x.p.PaidAt,
        }).ToList();
    }

    // sends one payout, at most once however many times and places this is called from. Never throws.
    private async Task Send(long payoutId)
    {
        try
        {
            await TrySend(payoutId);
        }
        catch (Exception ex)
        {
            // it stays claimed; once the claim is old, the next pass looks it up in Stripe before trying again
            logger.LogError(ex, "Payout {PayoutId} was cut off", payoutId);
        }
    }

    private async Task TrySend(long payoutId)
    {
        if (!stripe.Enabled) return;
        // the lock: only one caller can move it to Processing
        var now = DateTimeOffset.UtcNow;
        var claimed = await Sendable().Where(p => p.Id == payoutId).ExecuteUpdateAsync(u => u
            .SetProperty(p => p.Status, PayoutStatus.Processing)
            .SetProperty(p => p.ClaimedAt, now)
            .SetProperty(p => p.Attempts, p => p.Attempts + 1)
            .SetProperty(p => p.UpdatedAt, now));
        if (claimed == 0) return;

        var payout = await db.TicketPayouts.AsNoTracking().SingleAsync(p => p.Id == payoutId);
        var order = await Fresh(payout.OrderId);
        var recipient = await db.Users.AsNoTracking().SingleAsync(u => u.Id == payout.RecipientId);

        // an earlier try may have gone through without us hearing back. This comes before anything that puts the payout
        // back to Pending, where an admin could mark it paid by hand
        if (payout.Attempts > 1 && await stripe.FindTransfer(order.StripeTransferGroup!, payout.Id) is { } existing)
        {
            await MarkPaid(payout, order, existing);
            return;
        }
        if (Hold(order, recipient) is { } reason)
        {
            await Release(payout, reason, payout.KeyVersion);
            return;
        }

        // paid some time after completion: the customer may have been refunded in the Stripe dashboard since
        if (order.CompletedAt < now.AddMinutes(-1) && await stripe.GetCharge(order.StripePaymentIntentId!) is { } charge
            && charge.RefundedCents > order.PayoutRefundedCents)
        {
            await Release(payout, RefundedSince, payout.KeyVersion);
            return;
        }

        var role = payout.Role == PayoutRole.Referrer ? "referrer" : "coach";
        string transferId;
        try
        {
            transferId = await stripe.Transfer(new TransferRequest(
                recipient.StripeAccountId!, payout.AmountCents, options.Value.Currency, order.StripeChargeId!, order.StripeTransferGroup!,
                $"transfer_{order.Reference}_{payout.RecipientId}_{payout.Id}_v{payout.KeyVersion}",
                $"ConquestCoaching ticket {order.Reference}, {role} payout",
                new Dictionary<string, string> { ["ticket"] = order.Reference, ["payout_id"] = payout.Id.ToString(), ["role"] = role }));
        }
        catch (StripeException ex) when (DefinitelyRefused(ex))
        {
            logger.LogWarning(ex, "Stripe refused payout {PayoutId} on ticket {Reference}", payout.Id, order.Reference);
            // Stripe repeats its answer to a key it has seen, so the next try needs a new one
            await Release(payout, $"Stripe refused it: {ex.StripeError?.Message ?? ex.Message}", payout.KeyVersion + 1);
            return;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No clear answer from Stripe for payout {PayoutId} on ticket {Reference}", payout.Id, order.Reference);
            // the money may have been sent: keep the claim and the key
            await Mine(payout).ExecuteUpdateAsync(u => u.SetProperty(p => p.LastError, "Stripe didn't give a clear answer. We'll check again within 20 minutes."));
            return;
        }
        await MarkPaid(payout, order, transferId);
    }

    // Pending, or claimed so long ago that whoever had it is gone
    private IQueryable<TicketPayout> Sendable()
    {
        var stale = DateTimeOffset.UtcNow - StaleClaim;
        return db.TicketPayouts.Where(p => p.Status == PayoutStatus.Pending || (p.Status == PayoutStatus.Processing && p.ClaimedAt < stale));
    }

    // the row while this try still has it; a later try has a higher count
    private IQueryable<TicketPayout> Mine(TicketPayout payout) =>
        db.TicketPayouts.Where(p => p.Id == payout.Id && p.Status == PayoutStatus.Processing && p.Attempts == payout.Attempts);

    private Task Release(TicketPayout payout, string reason, int keyVersion) => Mine(payout).ExecuteUpdateAsync(u => u
        .SetProperty(p => p.Status, PayoutStatus.Pending)
        .SetProperty(p => p.ClaimedAt, (DateTimeOffset?)null)
        .SetProperty(p => p.KeyVersion, keyVersion)
        .SetProperty(p => p.LastError, reason.Length <= 500 ? reason : reason[..500])
        .SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow));

    private async Task MarkPaid(TicketPayout payout, Order order, string transferId)
    {
        var now = DateTimeOffset.UtcNow;
        var updated = await db.TicketPayouts
            .Where(p => p.Id == payout.Id && p.Status != PayoutStatus.Paid && p.Status != PayoutStatus.PaidOutside)
            .ExecuteUpdateAsync(u => u
                .SetProperty(p => p.Status, PayoutStatus.Paid)
                .SetProperty(p => p.StripeTransferId, transferId)
                .SetProperty(p => p.PaidAt, now)
                .SetProperty(p => p.LastError, (string?)null)
                .SetProperty(p => p.UpdatedAt, now));
        if (updated == 0) return;
        logger.LogInformation("Paid {Cents} cents to user {UserId} for ticket {Reference} ({TransferId})", payout.AmountCents, payout.RecipientId, order.Reference, transferId);
        // no amount or name: chargeback evidence is written from the timeline
        await evidence.Record(order.Id, TicketEventKinds.PayoutSent, $"Sent a payout for the completed ticket (transfer {transferId})", TicketEvidenceService.SystemRole);
        await notify.PayoutSent(order, payout);
    }

    // coaches and referrers whose money waits only for them to finish Stripe setup
    private async Task TellWaiting(Order order, List<TicketPayout> rows)
    {
        var ready = await Ready(rows.Select(r => r.RecipientId).Distinct().ToList());
        foreach (var row in rows.Where(r => !ready.Contains(r.RecipientId))) await notify.PayoutWaiting(order, row);
    }

    private const string RefundedSince = "On hold: the customer was refunded after the amounts were set. Pay what's owed yourself, then mark it paid.";

    // why a payout can't go out right now
    private static string? Hold(Order order, AppUser recipient)
    {
        if (order.Status != OrderStatus.Completed) return "On hold: the ticket isn't completed any more.";
        if (DisputeOpen(order)) return "On hold: the customer's bank opened a chargeback on this ticket.";
        if (order.RefundRequestStatus == RefundRequestStatus.Pending) return "On hold: the customer asked for a refund. Answer that first.";
        if (PayoutSplit.Cents(order.RefundedAmount) != order.PayoutRefundedCents)
            return RefundedSince;
        if (!recipient.PayoutsReady) return "They haven't finished setting up Stripe. It's sent as soon as they do.";
        return null;
    }

    private async Task RequireCompletable(Order order)
    {
        if (order.StripePaymentIntentId is null)
            throw new OrderValidationException("This ticket wasn't paid through Stripe. Change its status to complete it.");
        if (order.Status == OrderStatus.Completed) throw new OrderValidationException("This ticket is already completed.");
        if (Blocker(order, (await DeliveredAmong([order.Id])).Count > 0) is { } reason) throw new OrderValidationException(reason);
        if (await db.TicketPayouts.AnyAsync(p => p.OrderId == order.Id))
            throw new OrderValidationException("This ticket's payouts were already set up.");
    }

    private string? Blocker(Order order, bool delivered)
    {
        if (!stripe.Enabled) return "Stripe isn't connected, so the coaches can't be paid.";
        if (!order.HasAllCoaches) return order.CoachCount > 1 ? "Approve both coaches first." : "Approve a coach first.";
        if (order.Status != OrderStatus.InProgress) return "Only a ticket in progress can be completed.";
        if (order.DisputeStatus == "lost") return "The customer won a chargeback on this ticket, so its payment is gone and can't be paid out.";
        if (DisputeOpen(order)) return "There's an open chargeback on this ticket. Wait until it's settled.";
        if (order.RefundRequestStatus == RefundRequestStatus.Pending) return "The customer asked for a refund. Answer that first.";
        if (order.RefundedAmount >= order.QuotedPrice) return "This ticket was fully refunded, so there's nothing to pay out.";
        if (!delivered) return "There's no session with proof yet. The coach logs it under My jobs.";
        return null;
    }

    private static bool DisputeOpen(Order order) => order.DisputeStatus is not (null or "won" or "warning_closed");

    // the tickets with a session on record that has proof and that the customer didn't question
    private async Task<HashSet<long>> DeliveredAmong(List<long> orderIds) =>
        (await db.TicketSessions.Where(s => orderIds.Contains(s.OrderId) && s.QuestionedAt == null
            && (s.CallScreenshotUrl != null || s.VodUrl != null || s.DiscordUrl != null || s.DiscordLog != null)).Select(s => s.OrderId).Distinct().ToListAsync()).ToHashSet();

    private async Task<HashSet<long>> Ready(List<long> userIds) =>
        (await db.Users.Where(u => userIds.Contains(u.Id) && u.StripeAccountId != null && u.StripePayoutsEnabled && u.StripeTransfersActive)
            .Select(u => u.Id).ToListAsync()).ToHashSet();

    private Task<Order> Fresh(long orderId) => db.Orders.AsNoTracking().SingleAsync(o => o.Id == orderId);

    // Stripe answered no, so nothing was sent. A conflict, a rate limit or a reused key says nothing about an earlier try
    private static bool DefinitelyRefused(StripeException ex) =>
        (int)ex.HttpStatusCode is >= 400 and < 500 and not 409 and not 429 && ex.StripeError?.Type != "idempotency_error";
}

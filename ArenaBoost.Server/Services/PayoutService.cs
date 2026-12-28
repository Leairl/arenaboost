using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;

namespace ArenaBoost.Server.Services;

// paying coaches and referrers for completed tickets; the only class that writes ticket_payouts, and the one that
// completes a ticket paid through Stripe or PayPal, because the split has to be stored in the same step.
// Money leaves the way it came in: Stripe tickets by Stripe transfer, PayPal and Venmo tickets by PayPal payout.
public class PayoutService(AppDbContext db, IConnectGateway stripe, IPayPalGateway payPal, CatalogService catalog, AccountService accounts,
    TicketEvidenceService evidence, NotificationService notify, IOptions<EarningsOptions> earnings, IOptions<StripeOptions> options,
    ILogger<PayoutService> logger)
{
    // far longer than Stripe takes to answer, retries included
    private static readonly TimeSpan StaleClaim = TimeSpan.FromMinutes(10);

    // PayPal recognises a repeated key for 30 days; past this, asking again could pay twice
    private static readonly TimeSpan PayPalKeyLife = TimeSpan.FromDays(25);

    private const string PayPalOff = "The site can't send PayPal payouts yet. Pay it yourself from your PayPal account, then mark it paid.";
    private const string PayPalSending = "PayPal has it and is sending it.";
    private const string PayPalTooLow = "Your PayPal balance is too low to send this. Add money or keep a minimum balance in PayPal; we'll try again.";

    private static bool ByPayPal(Order o) => o.PayPalCaptureId is not null;

    // an admin confirms the coaching was delivered: fixes the split, completes the ticket, then sends the transfers
    public async Task<Order> Complete(Guid trackingCode, long adminId)
    {
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.TrackingCode == trackingCode) ?? throw new OrderNotFoundException();
        await RequireCompletable(order);

        ChargeMoney? charge;
        try
        {
            charge = await Charge(order);
        }
        catch (PayPalException ex)
        {
            logger.LogWarning(ex, "Couldn't read the payment of ticket {Reference}", order.Reference);
            throw new OrderValidationException("PayPal couldn't give us this payment's figures. Nothing was changed; try again in a few minutes.");
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Couldn't read the payment of ticket {Reference}", order.Reference);
            throw new OrderValidationException("Stripe couldn't give us this payment's figures. Nothing was changed; try again in a few minutes.");
        }
        if (charge is null)
            throw new OrderValidationException($"{(ByPayPal(order) ? "PayPal" : "Stripe")} hasn't finished processing this payment yet. Nothing was changed; try again later.");
        if (!string.Equals(charge.Currency, options.Value.Currency, StringComparison.OrdinalIgnoreCase))
            throw new OrderValidationException($"{(ByPayPal(order) ? "PayPal" : "Stripe")} settled this payment in {charge.Currency.ToUpperInvariant()}, so it can't be split automatically.");

        // the owner's part of a PayPal ticket is already where it belongs
        var keepers = ByPayPal(order) ? (await db.KeepsInBusiness().Select(u => u.Id).ToListAsync()).ToHashSet() : [];
        List<TicketPayout> rows;
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            // two admins, or a double click: the second waits here and then finds the ticket completed
            order = await db.Orders.FromSql($"SELECT * FROM orders WHERE id = {order.Id} FOR UPDATE").AsNoTracking().SingleAsync();
            // refunds made in the Stripe dashboard or on PayPal's site aren't on the ticket yet
            if (charge.RefundedCents > PayoutSplit.Cents(order.RefundedAmount)) order.RefundedAmount = charge.RefundedCents / 100m;
            await RequireCompletable(order);
            var former = await db.TicketCoachPayouts.AsNoTracking().Where(p => p.OrderId == order.Id).ToListAsync();
            var refunded = PayoutSplit.Cents(order.RefundedAmount);
            var group = ByPayPal(order) ? null : charge.TransferGroup ?? $"ticket_{order.Reference}";
            var now = DateTimeOffset.UtcNow;
            await db.Orders.Where(o => o.Id == order.Id).ExecuteUpdateAsync(u => u
                .SetProperty(o => o.GrossCents, charge.GrossCents)
                .SetProperty(o => o.StripeFeeCents, charge.FeeCents)
                .SetProperty(o => o.NetCents, charge.NetCents)
                .SetProperty(o => o.PayoutRefundedCents, refunded)
                .SetProperty(o => o.RefundedAmount, order.RefundedAmount)
                .SetProperty(o => o.StripeChargeId, ByPayPal(order) ? null : charge.ChargeId)
                .SetProperty(o => o.StripeTransferGroup, group)
                .SetProperty(o => o.Status, OrderStatus.Completed)
                .SetProperty(o => o.CompletedAt, now)
                .SetProperty(o => o.UpdatedAt, now));
            rows = PayoutSplit.Work(order, charge.NetCents, refunded, earnings.Value.AdvertiserCutPercent, earnings.Value.SiteCutPercent, former)
                .Select(p => new TicketPayout
                {
                    OrderId = order.Id, RecipientId = p.RecipientId, Role = p.Role, Slot = p.Slot, AmountCents = p.Cents,
                    Status = keepers.Contains(p.RecipientId) ? PayoutStatus.KeptInBusiness : PayoutStatus.Pending,
                    PaidAt = keepers.Contains(p.RecipientId) ? now : null, CreatedAt = now, UpdatedAt = now,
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
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.TrackingCode == trackingCode) ?? throw new OrderNotFoundException();
        if (!(ByPayPal(order) ? payPal.Enabled : stripe.Enabled)) throw new PaymentUnavailableException();
        // the ones PayPal is already sending: ask how far they are
        var sent = await Sent().Where(p => p.OrderId == order.Id).Select(p => p.PayPalBatchId!).ToListAsync();
        foreach (var batch in sent) await CheckPayPal(batch);
        var ids = await Sendable().Where(p => p.OrderId == order.Id).Select(p => p.Id).ToListAsync();
        if (ids.Count == 0 && sent.Count > 0) return await Fresh(order.Id);
        if (ids.Count == 0)
            throw new OrderValidationException(await db.TicketPayouts.AnyAsync(p => p.OrderId == order.Id && p.Status == PayoutStatus.Processing)
                ? $"{(ByPayPal(order) ? "PayPal" : "Stripe")} is still being asked about this payout. Try again in 10 minutes."
                : "There's nothing left to pay on this ticket.");
        logger.LogInformation("Admin {AdminId} retried the payouts of ticket {Reference}", adminId, order.Reference);
        foreach (var id in ids) await Send(id);
        return await Fresh(order.Id);
    }

    public async Task<Order> Settle(long payoutId, long adminId)
    {
        var payout = await db.TicketPayouts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == payoutId) ?? throw new OrderNotFoundException();
        var now = DateTimeOffset.UtcNow;
        // only from Pending: a claimed one may be on its way. The exception is one PayPal never answered about, now too old to
        // ask again; its note tells the admin to look in PayPal first
        var tooOld = now - PayPalKeyLife;
        var updated = await db.TicketPayouts.Where(p => p.Id == payoutId && (p.Status == PayoutStatus.Pending
                || (p.Status == PayoutStatus.Processing && p.PayPalBatchId == null && p.PayPalTriedAt < tooOld))).ExecuteUpdateAsync(u => u
            .SetProperty(p => p.Status, PayoutStatus.PaidOutside)
            .SetProperty(p => p.SettledById, adminId)
            .SetProperty(p => p.PaidAt, now)
            .SetProperty(p => p.LastError, (string?)null)
            .SetProperty(p => p.UpdatedAt, now));
        if (updated == 0)
            throw new OrderValidationException("This payout was already paid, or it's being sent right now. Refresh to see where it stands.");
        await evidence.Record(payout.OrderId, TicketEventKinds.PayoutSettled, "Marked a payout for this ticket as paid another way",
            TicketEvidenceService.AdminRole, adminId);
        return await Fresh(payout.OrderId);
    }

    // they changed where their PayPal parts go, so ones PayPal couldn't deliver get another try
    public async Task PayAfterChange(long recipientId)
    {
        await db.TicketPayouts.Where(p => p.RecipientId == recipientId && p.Status == PayoutStatus.Pending)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.Stopped, false));
        await PayWaiting(recipientId);
    }

    // a deleted account's payout address goes too; the amounts and PayPal's numbers stay as payment records
    public async Task Forget(AppUser user)
    {
        await db.TicketPayouts.Where(p => p.RecipientId == user.Id).ExecuteUpdateAsync(u => u.SetProperty(p => p.PayPalSendTo, (string?)null));
        (user.PayPalWallet, user.PayPalSendTo, user.KeepInBusiness) = (null, null, false);
    }

    // someone finished setting up: sends what was waiting for them
    public async Task PayWaiting(long recipientId)
    {
        foreach (var id in await Sendable().Where(p => p.RecipientId == recipientId && !p.Stopped).Select(p => p.Id).ToListAsync()) await Send(id);
    }

    // the background pass: everything unpaid whose recipient is ready
    public async Task PayAllWaiting(CancellationToken ct)
    {
        if (payPal.Enabled)
            foreach (var batch in await Sent().OrderBy(p => p.Id).Select(p => p.PayPalBatchId!).ToListAsync(ct))
            {
                ct.ThrowIfCancellationRequested();
                await CheckPayPal(batch);
            }
        var (stripeOn, payPalOn) = (stripe.Enabled, payPal.PayoutsEnabled);
        var keepers = db.KeepsInBusiness().Select(u => u.Id);
        // payouts on hold for a refund or chargeback are left alone, except ones cut off half way: those have to be looked up
        var ids = await (from p in Sendable()
                         join u in db.Users on p.RecipientId equals u.Id
                         join o in db.Orders on p.OrderId equals o.Id
                         where p.Status == PayoutStatus.Processing
                             || (!p.Stopped
                                 && (o.PayPalCaptureId == null
                                     ? stripeOn && u.StripeAccountId != null && u.StripePayoutsEnabled && u.StripeTransfersActive
                                     : keepers.Contains(u.Id) || (payPalOn && u.PayPalSendTo != null))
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
        var payPalReady = (await db.PayPalPayable().Where(u => people.Contains(u.Id)).Select(u => u.Id).ToListAsync()).ToHashSet();
        var addresses = await db.Users.Where(u => people.Contains(u.Id) && u.PayPalSendTo != null)
            .ToDictionaryAsync(u => u.Id, u => (u.PayPalWallet, u.PayPalSendTo));
        var delivered = await DeliveredAmong(items.Where(x => x.Order.Status == OrderStatus.InProgress).Select(x => x.Order.Id).ToList());
        foreach (var (order, dto) in items)
        {
            dto.PaysOut = (order.StripePaymentIntentId ?? order.PayPalCaptureId) is not null;
            if (dto.PaysOut && order.Status is OrderStatus.Open or OrderStatus.InProgress)
                dto.CompleteBlocker = Blocker(order, delivered.Contains(order.Id));
            if (order.NetCents is { } net)
                dto.Money = new TicketMoneyDto
                {
                    Gross = (order.GrossCents ?? 0) / 100m,
                    Fee = (order.StripeFeeCents ?? 0) / 100m,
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
                RecipientReady = (ByPayPal(order) ? payPalReady : ready).Contains(p.RecipientId),
                Note = p.LastError,
                StripeTransferId = p.StripeTransferId,
                PayPalPayoutId = p.PayPalPayoutId,
                // one that was sent says where; the rest, where it would go now
                Wallet = Address(order, p).Wallet,
                SendTo = Address(order, p).SendTo,
                PaidAt = p.PaidAt,
            }).ToList();
        }

        (PayPalPayoutWallet? Wallet, string? SendTo) Address(Order order, TicketPayout p) =>
            !ByPayPal(order) || p.Status == PayoutStatus.KeptInBusiness ? (null, null)
            : p.PayPalSendTo is not null ? (p.PayPalWallet, p.PayPalSendTo)
            : addresses.GetValueOrDefault(p.RecipientId);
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
            // it stays claimed; once the claim is old, the next pass looks it up before trying again
            logger.LogError(ex, "Payout {PayoutId} was cut off", payoutId);
        }
    }

    private async Task TrySend(long payoutId)
    {
        var byPayPal = await db.TicketPayouts.Where(p => p.Id == payoutId)
            .Join(db.Orders, p => p.OrderId, o => o.Id, (p, o) => o.PayPalCaptureId != null).SingleAsync();
        if (!(byPayPal ? payPal.Enabled : stripe.Enabled)) return;
        // the lock: only one caller can move it to Processing
        var now = DateTimeOffset.UtcNow;
        var claimed = await Sendable().Where(p => p.Id == payoutId).ExecuteUpdateAsync(u => u
            .SetProperty(p => p.Status, PayoutStatus.Processing)
            .SetProperty(p => p.ClaimedAt, now)
            .SetProperty(p => p.Attempts, p => p.Attempts + 1)
            .SetProperty(p => p.Stopped, false)
            .SetProperty(p => p.UpdatedAt, now));
        if (claimed == 0) return;

        var payout = await db.TicketPayouts.AsNoTracking().SingleAsync(p => p.Id == payoutId);
        var order = await Fresh(payout.OrderId);
        var recipient = await db.Users.AsNoTracking().SingleAsync(u => u.Id == payout.RecipientId);
        if (byPayPal)
        {
            await SendByPayPal(payout, order, recipient);
            return;
        }

        // an earlier try may have gone through without us hearing back. This comes before anything that puts the payout
        // back to Pending, where an admin could mark it paid by hand
        if (payout.Attempts > 1 && await stripe.FindTransfer(order.StripeTransferGroup!, payout.Id) is { } existing)
        {
            await MarkPaid(payout, order, existing);
            return;
        }
        if (Hold(order) is { } reason || (reason = recipient.PayoutsReady ? null : "They haven't finished setting up Stripe. It's sent as soon as they do.") is not null)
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

    private async Task SendByPayPal(TicketPayout payout, Order order, AppUser recipient)
    {
        var now = DateTimeOffset.UtcNow;
        // PayPal was asked before and we never heard back. Only asking again with the same key can tell whether it's on its
        // way, so until then the payout can't go back to Pending, where an admin could pay it by hand too
        var unclear = payout.PayPalTriedAt is not null;
        if (payout.PayPalTriedAt < now - PayPalKeyLife)
        {
            await Note(payout, "We never heard from PayPal whether this was sent. Look for it in your PayPal activity; if it isn't there, pay it yourself and mark it paid.");
            return;
        }
        if (Hold(order) is { } reason)
        {
            if (unclear) await Note(payout, $"{reason} An earlier try may still have gone through, so look in your PayPal activity too.");
            else await Release(payout, reason, payout.KeyVersion);
            return;
        }
        if (!unclear)
        {
            if (await db.KeepsInBusiness().AnyAsync(u => u.Id == recipient.Id))
            {
                await Mine(payout).ExecuteUpdateAsync(u => u
                    .SetProperty(p => p.Status, PayoutStatus.KeptInBusiness).SetProperty(p => p.PaidAt, now)
                    .SetProperty(p => p.LastError, (string?)null).SetProperty(p => p.UpdatedAt, now));
                return;
            }
            if (!payPal.PayoutsEnabled || recipient.PayPalSendTo is null)
            {
                await Release(payout, !payPal.PayoutsEnabled ? PayPalOff : "They haven't added a PayPal or Venmo account yet. It's sent as soon as they do.", payout.KeyVersion);
                return;
            }
            // the customer may have been refunded on PayPal's site since the ticket was completed
            if (order.CompletedAt < now.AddMinutes(-1) && await Charge(order) is { } charge && charge.RefundedCents > order.PayoutRefundedCents)
            {
                await Release(payout, RefundedSince, payout.KeyVersion);
                return;
            }
            // written down before PayPal is asked, so a crash in between still counts as "maybe sent"
            (payout.PayPalWallet, payout.PayPalSendTo) = (recipient.PayPalWallet, recipient.PayPalSendTo);
            if (await Mine(payout).ExecuteUpdateAsync(u => u.SetProperty(p => p.PayPalTriedAt, now)
                    .SetProperty(p => p.PayPalWallet, payout.PayPalWallet).SetProperty(p => p.PayPalSendTo, payout.PayPalSendTo)) == 0) return;
        }

        var role = payout.Role == PayoutRole.Referrer ? "referral" : "coach";
        string batchId;
        try
        {
            batchId = await payPal.SendPayout(new PayPalPayoutRequest($"payout-{order.Reference}-{payout.Id}-v{payout.KeyVersion}", payout.Id,
                payout.AmountCents, payout.PayPalWallet!.Value, payout.PayPalSendTo!, $"ConquestCoaching ticket {order.Reference}, {role} payout"));
        }
        // a clear no. A conflict or a rate limit isn't one
        catch (PayPalException ex) when ((int?)ex.Status is >= 400 and < 500 and not 408 and not 409 and not 429)
        {
            var tooLow = PayPalException.IsLowBalance(ex.Name);
            // no to this try, but the one we never heard about may have gone through (and even emptied the balance).
            // Same key, so asking again can't pay twice
            if (unclear)
            {
                await Note(payout, $"{(tooLow ? PayPalTooLow : $"PayPal refused it: {ex.Message}")} An earlier try may still have gone through, so look in your PayPal activity too.");
                return;
            }
            logger.LogWarning("PayPal refused payout {PayoutId} on ticket {Reference}: {Name} {Message}", payout.Id, order.Reference, ex.Name, ex.Message);
            await Release(payout, tooLow ? PayPalTooLow : $"PayPal refused it: {ex.Message}", payout.KeyVersion + 1);
            return;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No clear answer from PayPal for payout {PayoutId} on ticket {Reference}", payout.Id, order.Reference);
            await Note(payout, "PayPal didn't give a clear answer. We'll check again within 20 minutes.");
            return;
        }
        await Mine(payout).ExecuteUpdateAsync(u => u.SetProperty(p => p.PayPalBatchId, batchId)
            .SetProperty(p => p.LastError, PayPalSending).SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow));
    }

    // asks PayPal how a payout it accepted is going: from its webhook, the background pass or an admin. Never throws.
    // Everything here holds only while the row still has this batch, so asking from several places at once is harmless
    public async Task CheckPayPal(string batchId)
    {
        try
        {
            var payout = await Sent().AsNoTracking().FirstOrDefaultAsync(p => p.PayPalBatchId == batchId);
            if (payout is null || !payPal.Enabled) return;
            var state = await payPal.GetPayout(batchId);
            switch (state.Progress)
            {
                case PayPalPayoutProgress.Arrived:
                    await MarkPaid(payout, await Fresh(payout.OrderId), state.Id ?? batchId);
                    break;
                case PayPalPayoutProgress.Failed:
                    logger.LogWarning("PayPal didn't deliver payout {PayoutId}: {Error} {Message}", payout.Id, state.Error, state.Message);
                    // a low balance fixes itself when money comes in; a wrong address doesn't, so that waits for a person
                    await Release(payout, state.NotEnoughMoney ? PayPalTooLow
                        : $"PayPal couldn't deliver it: {state.Message ?? state.Error}. Check where it goes, then press Retry.",
                        payout.KeyVersion + 1, stop: !state.NotEnoughMoney);
                    break;
                default:
                    await Mine(payout).ExecuteUpdateAsync(u => u.SetProperty(p => p.LastError, state.Progress == PayPalPayoutProgress.Unclaimed
                        ? $"Sent to {payout.PayPalSendTo}, but nobody has claimed it. They need a {payout.PayPalWallet} account with that address; after 30 days PayPal sends it back."
                        : PayPalSending));
                    break;
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't check PayPal payout batch {BatchId}", batchId);
        }
    }

    // accepted by PayPal and not settled yet
    private IQueryable<TicketPayout> Sent() => db.TicketPayouts.Where(p => p.Status == PayoutStatus.Processing && p.PayPalBatchId != null);

    private Task Note(TicketPayout payout, string note) => Mine(payout).ExecuteUpdateAsync(u => u.SetProperty(p => p.LastError, note));

    private Task<ChargeMoney?> Charge(Order o) =>
        ByPayPal(o) ? payPal.GetMoney(o.PayPalOrderId!, o.PayPalCaptureId!) : stripe.GetCharge(o.StripePaymentIntentId!);

    // Pending, or claimed so long ago that whoever had it is gone. One that PayPal accepted is only asked about (CheckPayPal)
    private IQueryable<TicketPayout> Sendable()
    {
        var stale = DateTimeOffset.UtcNow - StaleClaim;
        return db.TicketPayouts.Where(p => p.Status == PayoutStatus.Pending || (p.Status == PayoutStatus.Processing && p.ClaimedAt < stale && p.PayPalBatchId == null));
    }

    // the row while this try still has it; a later try has a higher count
    private IQueryable<TicketPayout> Mine(TicketPayout payout) =>
        db.TicketPayouts.Where(p => p.Id == payout.Id && p.Status == PayoutStatus.Processing && p.Attempts == payout.Attempts && p.PayPalBatchId == payout.PayPalBatchId);

    private Task Release(TicketPayout payout, string reason, int keyVersion, bool stop = false) => Mine(payout).ExecuteUpdateAsync(u => u
        .SetProperty(p => p.Status, PayoutStatus.Pending)
        .SetProperty(p => p.ClaimedAt, (DateTimeOffset?)null)
        .SetProperty(p => p.KeyVersion, keyVersion)
        .SetProperty(p => p.PayPalBatchId, (string?)null)
        .SetProperty(p => p.PayPalTriedAt, (DateTimeOffset?)null)
        .SetProperty(p => p.PayPalWallet, (PayPalPayoutWallet?)null)
        .SetProperty(p => p.PayPalSendTo, (string?)null)
        .SetProperty(p => p.Stopped, stop)
        .SetProperty(p => p.LastError, reason.Length <= 500 ? reason : reason[..500])
        .SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow));

    // the id is Stripe's transfer, or PayPal's payout
    private async Task MarkPaid(TicketPayout payout, Order order, string transferId)
    {
        var now = DateTimeOffset.UtcNow;
        var byPayPal = ByPayPal(order);
        var updated = await db.TicketPayouts
            .Where(p => p.Id == payout.Id && p.PayPalBatchId == payout.PayPalBatchId && (p.Status == PayoutStatus.Pending || p.Status == PayoutStatus.Processing))
            .ExecuteUpdateAsync(u => u
                .SetProperty(p => p.Status, PayoutStatus.Paid)
                .SetProperty(p => p.StripeTransferId, byPayPal ? null : transferId)
                .SetProperty(p => p.PayPalPayoutId, byPayPal ? transferId : null)
                .SetProperty(p => p.PaidAt, now)
                .SetProperty(p => p.LastError, (string?)null)
                .SetProperty(p => p.UpdatedAt, now));
        if (updated == 0) return;
        logger.LogInformation("Paid {Cents} cents to user {UserId} for ticket {Reference} ({TransferId})", payout.AmountCents, payout.RecipientId, order.Reference, transferId);
        // no amount or name: chargeback evidence is written from the timeline
        await evidence.Record(order.Id, TicketEventKinds.PayoutSent, $"Sent a payout for the completed ticket ({(byPayPal ? "PayPal payout" : "transfer")} {transferId})", TicketEvidenceService.SystemRole);
        await notify.PayoutSent(order, payout);
    }

    // coaches and referrers whose money waits only for them: to finish Stripe setup, or to say where their PayPal is
    private async Task TellWaiting(Order order, List<TicketPayout> rows)
    {
        var people = rows.Select(r => r.RecipientId).Distinct().ToList();
        if (ByPayPal(order))
        {
            var payable = await db.PayPalPayable().Where(u => people.Contains(u.Id)).Select(u => u.Id).ToListAsync();
            foreach (var row in rows.Where(r => !payable.Contains(r.RecipientId))) await notify.PayPalPayoutWaiting(order, row);
            return;
        }
        var ready = await Ready(people);
        foreach (var row in rows.Where(r => !ready.Contains(r.RecipientId))) await notify.PayoutWaiting(order, row);
    }

    private const string RefundedSince = "On hold: the customer was refunded after the amounts were set. Pay what's owed yourself, then mark it paid.";

    // why a payout can't go out right now
    private static string? Hold(Order order)
    {
        if (order.Status != OrderStatus.Completed) return "On hold: the ticket isn't completed any more.";
        if (DisputeOpen(order)) return ByPayPal(order) ? "On hold: the customer opened a PayPal dispute on this ticket." : "On hold: the customer's bank opened a chargeback on this ticket.";
        if (order.RefundRequestStatus == RefundRequestStatus.Pending) return "On hold: the customer asked for a refund. Answer that first.";
        if (PayoutSplit.Cents(order.RefundedAmount) != order.PayoutRefundedCents)
            return RefundedSince;
        return null;
    }

    private async Task RequireCompletable(Order order)
    {
        if ((order.StripePaymentIntentId ?? order.PayPalCaptureId) is null)
            throw new OrderValidationException("This ticket wasn't paid through Stripe or PayPal. Change its status to complete it.");
        if (order.Status == OrderStatus.Completed) throw new OrderValidationException("This ticket is already completed.");
        if (Blocker(order, (await DeliveredAmong([order.Id])).Count > 0) is { } reason) throw new OrderValidationException(reason);
        if (await db.TicketPayouts.AnyAsync(p => p.OrderId == order.Id))
            throw new OrderValidationException("This ticket's payouts were already set up.");
    }

    private string? Blocker(Order order, bool delivered)
    {
        var byPayPal = ByPayPal(order);
        if (byPayPal && !payPal.Enabled) return "PayPal isn't connected, so the site can't read this payment.";
        if (!byPayPal && !stripe.Enabled) return "Stripe isn't connected, so the coaches can't be paid.";
        if (!order.HasAllCoaches) return order.CoachCount > 1 ? "Approve both coaches first." : "Approve a coach first.";
        if (order.Status != OrderStatus.InProgress) return "Only a ticket in progress can be completed.";
        if (order.DisputeStatus == "lost") return $"The customer won a {(byPayPal ? "PayPal dispute" : "chargeback")} on this ticket, so its payment is gone and can't be paid out.";
        if (DisputeOpen(order)) return $"There's an open {(byPayPal ? "PayPal dispute" : "chargeback")} on this ticket. Wait until it's settled.";
        if (order.RefundRequestStatus == RefundRequestStatus.Pending) return "The customer asked for a refund. Answer that first.";
        if (order.RefundedAmount >= order.QuotedPrice) return "This ticket was fully refunded, so there's nothing to pay out.";
        if (!delivered) return "No session is logged yet. The coach logs it under My jobs.";
        return null;
    }

    private static bool DisputeOpen(Order order) => order.DisputeStatus is not (null or "won" or "warning_closed");

    // the tickets with a session on record. A problem the customer reported shows to the admin, who decides
    private async Task<HashSet<long>> DeliveredAmong(List<long> orderIds) =>
        (await db.TicketSessions.Where(s => orderIds.Contains(s.OrderId)).Select(s => s.OrderId).Distinct().ToListAsync()).ToHashSet();

    private async Task<HashSet<long>> Ready(List<long> userIds) =>
        (await db.Users.Where(u => userIds.Contains(u.Id) && u.StripeAccountId != null && u.StripePayoutsEnabled && u.StripeTransfersActive)
            .Select(u => u.Id).ToListAsync()).ToHashSet();

    private Task<Order> Fresh(long orderId) => db.Orders.AsNoTracking().SingleAsync(o => o.Id == orderId);

    // Stripe answered no, so nothing was sent. A conflict, a rate limit or a reused key says nothing about an earlier try
    private static bool DefinitelyRefused(StripeException ex) =>
        (int)ex.HttpStatusCode is >= 400 and < 500 and not 409 and not 429 && ex.StripeError?.Type != "idempotency_error";
}

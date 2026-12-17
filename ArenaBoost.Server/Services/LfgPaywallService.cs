using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes lfg_subscriptions and lfg_settings. The LFG queue is for members: a monthly
// Stripe subscription, bought through Stripe Checkout and kept in step by Stripe's webhooks. Browsing and posting
// stay free. Admins can always queue. With the paywall off (or a price of 0) everyone can queue.
public class LfgPaywallService(
    AppDbContext db,
    AccountService accounts,
    IConfiguration config,
    Microsoft.Extensions.Options.IOptions<StripeOptions> options,
    ILogger<LfgPaywallService> logger)
{
    private readonly StripeOptions opt = options.Value;
    private StripeClient Client => new(opt.SecretKey);
    private bool StripeEnabled => !string.IsNullOrWhiteSpace(opt.SecretKey);

    public async Task<LfgSettings> Settings() =>
        await db.LfgSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1) ?? new LfgSettings { Id = 1 };

    public async Task<bool> Required()
    {
        var s = await Settings();
        return s.PaywallEnabled && s.MonthlyPrice > 0;
    }

    public async Task<LfgSettingsDto> AdminSettings()
    {
        var s = await Settings();
        var now = DateTimeOffset.UtcNow;
        return new LfgSettingsDto
        {
            PaywallEnabled = s.PaywallEnabled,
            MonthlyPrice = s.MonthlyPrice,
            ActiveSubscribers = await db.LfgSubscriptions.CountAsync(x => (x.Status == "active" || x.Status == "trialing")
                && (x.CurrentPeriodEnd == null || x.CurrentPeriodEnd > now)),
        };
    }

    // a new price applies to new memberships; existing members keep the price they signed up at until they cancel
    public async Task<LfgSettingsDto> UpdateSettings(LfgSettingsDto input)
    {
        var price = Math.Round(input.MonthlyPrice, 2);
        if (input.PaywallEnabled && price is > 0 and < 0.5m)
            throw new LfgException("Card payments start at $0.50 a month.");
        var row = await db.LfgSettings.FirstOrDefaultAsync(s => s.Id == 1);
        if (row is null) db.LfgSettings.Add(row = new LfgSettings { Id = 1 });
        row.PaywallEnabled = input.PaywallEnabled;
        row.MonthlyPrice = price;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return await AdminSettings();
    }

    public async Task<LfgSubscriptionDto> Status(long userId, bool exempt)
    {
        var s = await Settings();
        var sub = await db.LfgSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
        return new LfgSubscriptionDto
        {
            PaywallEnabled = s.PaywallEnabled && s.MonthlyPrice > 0,
            MonthlyPrice = s.MonthlyPrice,
            Active = IsActive(sub),
            Status = sub?.Status,
            CurrentPeriodEnd = sub?.CurrentPeriodEnd,
            CancelAtPeriodEnd = sub?.CancelAtPeriodEnd ?? false,
            Exempt = exempt,
        };
    }

    public async Task EnsureCanQueue(long userId, bool exempt)
    {
        if (exempt || !await Required()) return;
        if (!IsActive(await db.LfgSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId)))
            throw new LfgPaymentRequiredException();
    }

    // of these players, the ones the queue may group right now: members and admins (everyone when the paywall is off).
    // A lapsed membership keeps its queue entry but isn't matched until it's renewed.
    public async Task<HashSet<long>> Eligible(IReadOnlyCollection<long> userIds)
    {
        if (!await Required()) return userIds.ToHashSet();
        var now = DateTimeOffset.UtcNow;
        var members = await db.LfgSubscriptions.AsNoTracking()
            .Where(x => userIds.Contains(x.UserId) && (x.Status == "active" || x.Status == "trialing")
                && (x.CurrentPeriodEnd == null || x.CurrentPeriodEnd > now))
            .Select(x => x.UserId).ToListAsync();
        var admins = await accounts.AdminsAmong(userIds);
        return members.Concat(admins).ToHashSet();
    }

    public static bool IsActive(LfgSubscription? s) =>
        s is { Status: "active" or "trialing" } && (s.CurrentPeriodEnd is null || s.CurrentPeriodEnd > DateTimeOffset.UtcNow);

    // the Stripe Checkout page that starts a monthly membership
    public async Task<string> StartCheckout(AppUser user, string requestOrigin)
    {
        if (!StripeEnabled) throw new PaymentUnavailableException();
        var settings = await Settings();
        if (!settings.PaywallEnabled || settings.MonthlyPrice <= 0) throw new LfgException("Matchmaking memberships aren't on sale right now.");

        var row = await db.LfgSubscriptions.FirstOrDefaultAsync(x => x.UserId == user.Id);
        if (IsActive(row)) throw new LfgException("Your membership is already active.");

        var origin = (config["App:PublicUrl"] ?? requestOrigin).TrimEnd('/');
        var userId = user.Id.ToString();
        var session = await new SessionService(Client).CreateAsync(new SessionCreateOptions
        {
            Mode = "subscription",
            ClientReferenceId = $"lfg:{userId}",
            Customer = row?.StripeCustomerId,
            CustomerEmail = row?.StripeCustomerId is null ? user.Email : null,
            Metadata = new Dictionary<string, string> { ["lfg_user_id"] = userId },
            SubscriptionData = new SessionSubscriptionDataOptions { Metadata = new Dictionary<string, string> { ["lfg_user_id"] = userId } },
            // the first payment authenticates the card with the bank; renewals then run as merchant-initiated
            PaymentMethodOptions = new SessionPaymentMethodOptionsOptions
            {
                Card = new SessionPaymentMethodOptionsCardOptions { RequestThreeDSecure = opt.RequestThreeDSecure },
            },
            LineItems =
            [
                new SessionLineItemOptions
                {
                    Quantity = 1,
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = opt.Currency,
                        UnitAmount = (long)Math.Round(settings.MonthlyPrice * 100m),
                        Recurring = new SessionLineItemPriceDataRecurringOptions { Interval = "month" },
                        ProductData = new SessionLineItemPriceDataProductDataOptions
                        {
                            Name = "Matchmaking membership",
                            Description = "Queue with our player directory, sessions set up for you, and one pro VOD review a month. Renews monthly; cancel any time.",
                        },
                    },
                },
            ],
            SuccessUrl = $"{origin}/lfg?subscribed=1",
            CancelUrl = $"{origin}/lfg",
        });

        if (row is null) db.LfgSubscriptions.Add(row = new LfgSubscription { UserId = user.Id });
        row.LastCheckoutSessionId = session.Id;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return session.Url;
    }

    // back from Stripe: ask Stripe about the session, so the membership starts even if the webhook is slow or missing
    public async Task Confirm(long userId)
    {
        if (!StripeEnabled) return;
        var row = await db.LfgSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
        if (row?.LastCheckoutSessionId is not { } sessionId) return;
        var session = await new SessionService(Client).GetAsync(sessionId);
        await ApplySession(session);
    }

    // Stripe webhook: a Checkout session in subscription mode finished
    public async Task ApplySession(Session session)
    {
        if (session.Mode != "subscription" || session.Status != "complete" || session.SubscriptionId is null) return;
        var subscription = await new SubscriptionService(Client).GetAsync(session.SubscriptionId);
        await ApplySubscription(subscription);
    }

    // Stripe webhook: a subscription was created, renewed, changed, or ended
    public async Task ApplySubscription(Subscription sub)
    {
        long? userId = sub.Metadata is not null && sub.Metadata.TryGetValue("lfg_user_id", out var raw) && long.TryParse(raw, out var id) ? id : null;
        var row = userId is { } uid
            ? await db.LfgSubscriptions.FirstOrDefaultAsync(x => x.UserId == uid)
            : await db.LfgSubscriptions.FirstOrDefaultAsync(x => x.StripeSubscriptionId == sub.Id);
        if (row is null && userId is null)
        {
            // not one of ours (another product on the same Stripe account)
            logger.LogDebug("Ignoring Stripe subscription {SubscriptionId}: no LFG member", sub.Id);
            return;
        }
        if (row is null) db.LfgSubscriptions.Add(row = new LfgSubscription { UserId = userId!.Value });

        // an old subscription ending must not overwrite a newer, active one
        if (row.StripeSubscriptionId is { } current && current != sub.Id && IsActive(row) && sub.Status is not ("active" or "trialing"))
        {
            logger.LogInformation("Ignoring update to old subscription {Old} for user {UserId}; {Current} is active", sub.Id, row.UserId, current);
            return;
        }

        row.StripeSubscriptionId = sub.Id;
        row.StripeCustomerId = sub.CustomerId ?? row.StripeCustomerId;
        row.Status = sub.Status ?? "";
        row.CancelAtPeriodEnd = sub.CancelAtPeriodEnd;
        var periodEnd = sub.Items?.Data?.Select(i => i.CurrentPeriodEnd).DefaultIfEmpty().Max();
        row.CurrentPeriodEnd = periodEnd is { } end && end != default ? new DateTimeOffset(DateTime.SpecifyKind(end, DateTimeKind.Utc)) : null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        logger.LogInformation("LFG membership of user {UserId} is {Status} until {End} (cancel at end: {Cancel})",
            row.UserId, row.Status, row.CurrentPeriodEnd, row.CancelAtPeriodEnd);
    }

    // cancelling keeps the membership until the end of the month already paid for; resuming undoes that
    public async Task SetCancelAtPeriodEnd(long userId, bool cancel)
    {
        if (!StripeEnabled) throw new PaymentUnavailableException();
        var row = await db.LfgSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
        if (row?.StripeSubscriptionId is not { } subscriptionId || !IsActive(row))
            throw new LfgException("You don't have an active membership.");
        try
        {
            var sub = await new SubscriptionService(Client).UpdateAsync(subscriptionId, new SubscriptionUpdateOptions { CancelAtPeriodEnd = cancel });
            await ApplySubscription(sub);
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Stripe refused to change subscription {SubscriptionId}", subscriptionId);
            throw new LfgException($"Stripe couldn't change your membership: {ex.StripeError?.Message ?? ex.Message}");
        }
    }

    // account deletion: stop billing straight away
    public async Task CancelNow(long userId)
    {
        var row = await db.LfgSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
        if (!StripeEnabled || row?.StripeSubscriptionId is not { } subscriptionId || row.Status is "canceled" or "incomplete_expired") return;
        try
        {
            await ApplySubscription(await new SubscriptionService(Client).CancelAsync(subscriptionId));
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Couldn't cancel subscription {SubscriptionId} of deleted user {UserId}; cancel it in Stripe", subscriptionId, userId);
        }
    }
}

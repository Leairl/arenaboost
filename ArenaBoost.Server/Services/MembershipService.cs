using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes matchmaking_subscriptions and matchmaking_settings. Matchmaking is a monthly
// Stripe subscription, bought through Stripe Checkout and kept in step by Stripe's webhooks. Admins don't need one.
public class MembershipService(
    AppDbContext db,
    IConfiguration config,
    IHttpContextAccessor http,
    Microsoft.Extensions.Options.IOptions<StripeOptions> options,
    ILogger<MembershipService> logger)
{
    private const string UserIdKey = "matchmaking_user_id";
    private readonly StripeOptions opt = options.Value;
    private StripeClient Client => new(opt.SecretKey);
    private bool StripeEnabled => !string.IsNullOrWhiteSpace(opt.SecretKey);

    public async Task<MatchmakingSettings> Settings() =>
        await db.MatchmakingSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1) ?? new MatchmakingSettings { Id = 1 };

    // what the services list shows: the monthly price, or 0 when it isn't on sale
    public async Task<MatchmakingOfferDto> Offer()
    {
        var s = await Settings();
        return new MatchmakingOfferDto { MonthlyPrice = OnSale(s) ? s.MonthlyPrice : 0 };
    }

    private static bool OnSale(MatchmakingSettings s) => s.OnSale && s.MonthlyPrice > 0;

    public async Task<MatchmakingSettingsDto> AdminSettings()
    {
        var s = await Settings();
        var now = DateTimeOffset.UtcNow;
        return new MatchmakingSettingsDto
        {
            OnSale = s.OnSale,
            MonthlyPrice = s.MonthlyPrice,
            ActiveSubscribers = await db.MatchmakingSubscriptions.CountAsync(x => (x.Status == "active" || x.Status == "trialing")
                && (x.CurrentPeriodEnd == null || x.CurrentPeriodEnd > now)),
        };
    }

    // a new price applies to new memberships; existing members keep the price they signed up at until they cancel
    public async Task<MatchmakingSettingsDto> UpdateSettings(MatchmakingSettingsDto input)
    {
        var price = Math.Round(input.MonthlyPrice, 2);
        if (input.OnSale && price < 0.5m)
            throw new MatchmakingException("Set a price of at least $0.50 a month to sell it.");
        var row = await db.MatchmakingSettings.FirstOrDefaultAsync(s => s.Id == 1);
        if (row is null) db.MatchmakingSettings.Add(row = new MatchmakingSettings { Id = 1 });
        row.OnSale = input.OnSale;
        row.MonthlyPrice = price;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return await AdminSettings();
    }

    public Task<MatchmakingSubscription?> Of(long userId) =>
        db.MatchmakingSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);

    public static bool IsActive(MatchmakingSubscription? s) =>
        s is { Status: "active" or "trialing" } && (s.CurrentPeriodEnd is null || s.CurrentPeriodEnd > DateTimeOffset.UtcNow);

    // a payment failed and Stripe may still try the card again
    private static bool IsUnpaid(MatchmakingSubscription? s) => s is { StripeSubscriptionId: not null, Status: "past_due" or "unpaid" or "incomplete" };

    // the Stripe Checkout page that starts the monthly subscription
    public async Task<string> StartCheckout(AppUser user, bool acceptPolicy, bool acceptRefunds, string requestOrigin)
    {
        if (!acceptPolicy)
            throw new MatchmakingException("Please read and accept the service policy before subscribing.");
        if (!acceptRefunds)
            throw new MatchmakingException("Please read and accept the cancellation and refund policy before subscribing.");
        var acceptedAt = DateTimeOffset.UtcNow;
        if (!StripeEnabled) throw new PaymentUnavailableException();
        var settings = await Settings();
        if (!OnSale(settings)) throw new MatchmakingException("Matchmaking isn't on sale right now.");

        var row = await db.MatchmakingSubscriptions.FirstOrDefaultAsync(x => x.UserId == user.Id);
        if (IsActive(row)) throw new MatchmakingException("Your subscription is already active.");
        // end the one whose payment failed first, or Stripe could collect for both
        if (IsUnpaid(row)) await EndNow(row!.StripeSubscriptionId!);

        var origin = (config["App:PublicUrl"] ?? requestOrigin).TrimEnd('/');
        var userId = user.Id.ToString();
        var session = await new SessionService(Client).CreateAsync(new SessionCreateOptions
        {
            Mode = "subscription",
            ClientReferenceId = $"matchmaking:{userId}",
            Customer = row?.StripeCustomerId,
            CustomerEmail = row?.StripeCustomerId is null ? user.Email : null,
            Metadata = new Dictionary<string, string> { [UserIdKey] = userId },
            SubscriptionData = new SessionSubscriptionDataOptions { Metadata = new Dictionary<string, string> { [UserIdKey] = userId } },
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
                            Name = "Matchmaking",
                            Description = "Partners from our player directory, sessions set up for you, and one live VOD review call with a pro each month. North American (NA) accounts only. Renews monthly; cancel any time.",
                        },
                    },
                },
            ],
            SuccessUrl = $"{origin}/matchmaking?subscribed=1",
            CancelUrl = $"{origin}/matchmaking",
        });

        if (row is null) db.MatchmakingSubscriptions.Add(row = new MatchmakingSubscription { UserId = user.Id });
        row.LastCheckoutSessionId = session.Id;
        // the row has no Status until Stripe reports the subscription, so it isn't active yet
        row.PolicyVersion = ServicePolicy.Version;
        row.PolicyAcceptedAt = acceptedAt;
        row.RefundTermsAcceptedAt = acceptedAt;
        row.PolicyAcceptedIp = TicketEvidenceService.ClientIp(http.HttpContext);
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return session.Url;
    }

    // back from Stripe: ask Stripe about the session, so the membership starts even if the webhook is slow or missing
    public async Task Confirm(long userId)
    {
        if (!StripeEnabled) return;
        var row = await db.MatchmakingSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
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
        // subscriptions started before the LFG tool was removed carry the old key
        string? raw = null;
        if (sub.Metadata is not null && !sub.Metadata.TryGetValue(UserIdKey, out raw)) sub.Metadata.TryGetValue("lfg_user_id", out raw);
        long? userId = long.TryParse(raw, out var id) ? id : null;
        var row = userId is { } uid
            ? await db.MatchmakingSubscriptions.FirstOrDefaultAsync(x => x.UserId == uid)
            : await db.MatchmakingSubscriptions.FirstOrDefaultAsync(x => x.StripeSubscriptionId == sub.Id);
        if (row is null && userId is null)
        {
            // not one of ours (another product on the same Stripe account)
            logger.LogDebug("Ignoring Stripe subscription {SubscriptionId}: not a Matchmaking subscription", sub.Id);
            return;
        }
        if (row is null) db.MatchmakingSubscriptions.Add(row = new MatchmakingSubscription { UserId = userId!.Value });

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
        logger.LogInformation("Matchmaking subscription of user {UserId} is {Status} until {End} (cancel at end: {Cancel})",
            row.UserId, row.Status, row.CurrentPeriodEnd, row.CancelAtPeriodEnd);
    }

    // cancelling keeps the subscription until the end of the month already paid for; resuming undoes that
    public async Task SetCancelAtPeriodEnd(long userId, bool cancel)
    {
        if (!StripeEnabled) throw new PaymentUnavailableException();
        var row = await db.MatchmakingSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
        // nothing is paid for, so there's no month to keep: end it now, which also stops Stripe retrying the card
        if (cancel && IsUnpaid(row))
        {
            await EndNow(row!.StripeSubscriptionId!);
            return;
        }
        if (row?.StripeSubscriptionId is not { } subscriptionId || !IsActive(row))
            throw new MatchmakingException("You don't have an active subscription.");
        try
        {
            var sub = await new SubscriptionService(Client).UpdateAsync(subscriptionId, new SubscriptionUpdateOptions { CancelAtPeriodEnd = cancel });
            await ApplySubscription(sub);
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Stripe refused to change subscription {SubscriptionId}", subscriptionId);
            throw new MatchmakingException($"Stripe couldn't change your subscription: {ex.StripeError?.Message ?? ex.Message}");
        }
    }

    private async Task EndNow(string subscriptionId)
    {
        try
        {
            await ApplySubscription(await new SubscriptionService(Client).CancelAsync(subscriptionId));
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Stripe refused to cancel unpaid subscription {SubscriptionId}", subscriptionId);
            throw new MatchmakingException($"Stripe couldn't cancel your subscription: {ex.StripeError?.Message ?? ex.Message}");
        }
    }

    // account deletion: stop billing straight away
    public async Task CancelNow(long userId)
    {
        var row = await db.MatchmakingSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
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

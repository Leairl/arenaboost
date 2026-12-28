using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;

namespace ArenaBoost.Server.Services;

// connecting coaches' and advertisers' Stripe accounts, and knowing who can be paid
public partial class ConnectService(AppDbContext db, IConnectGateway stripe, IPayPalGateway payPal, PayoutService payouts, AccountService accounts,
    NotificationService notify, IOptions<StripeOptions> options, IConfiguration config, ILogger<ConnectService> logger)
{
    private readonly StripeOptions opt = options.Value;

    public async Task<PayoutsDto> Mine(long userId)
    {
        var user = await Find(userId);
        var admin = await accounts.IsAdmin(user);
        return new PayoutsDto
        {
            Enabled = stripe.Enabled,
            Setup = user.PayoutsReady ? PayoutSetup.Ready : user.StripeAccountId is null ? PayoutSetup.NotStarted : PayoutSetup.Incomplete,
            InReview = user is { StripeAccountId: not null, StripeDetailsSubmitted: true, PayoutsReady: false },
            RequiredToClaim = stripe.Enabled && opt.RequireSetupToClaim,
            PayPal = new PayPalPayoutDto
            {
                Enabled = payPal.Enabled,
                Automatic = payPal.PayoutsEnabled,
                Wallet = user.PayPalWallet,
                SendTo = user.PayPalSendTo,
                KeepInBusiness = admin && user.KeepInBusiness,
                CanKeepInBusiness = admin,
            },
            Payouts = await payouts.ListFor(userId),
        };
    }

    // where their part of PayPal and Venmo tickets goes. Asked for with nothing in it, it's removed
    public async Task<PayoutsDto> SavePayPal(long userId, SavePayPalPayoutRequest request)
    {
        if (!payPal.Enabled) throw new PaymentUnavailableException();
        var user = await Find(userId);
        if (request.KeepInBusiness && !await accounts.IsAdmin(user))
            throw new OrderValidationException("Only admins can keep their part in the business account.");
        var wallet = request.KeepInBusiness ? null : request.Wallet;
        var sendTo = request.KeepInBusiness ? null : SendTo(request);
        if (sendTo is null) wallet = null;
        if ((user.PayPalWallet, user.PayPalSendTo, user.KeepInBusiness) != (wallet, sendTo, request.KeepInBusiness))
        {
            await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(u => u
                .SetProperty(x => x.PayPalWallet, wallet).SetProperty(x => x.PayPalSendTo, sendTo).SetProperty(x => x.KeepInBusiness, request.KeepInBusiness));
            logger.LogInformation("User {UserId} changed where their PayPal payouts go", userId);
            // in case someone else did it from their account
            await notify.PayPalPayoutChanged(userId, wallet, sendTo, request.KeepInBusiness);
            await payouts.PayAfterChange(userId);
        }
        return await Mine(userId);
    }

    private static string? SendTo(SavePayPalPayoutRequest request)
    {
        var text = request.SendTo?.Trim() ?? "";
        if (text.Length == 0)
            return request.Wallet is null ? null : throw new OrderValidationException(request.Wallet == PayPalPayoutWallet.Venmo
                ? "Enter your Venmo phone number, email or @username." : "Enter your PayPal email.");
        if (request.Wallet is null) throw new OrderValidationException("Choose PayPal or Venmo.");
        if (EmailShape().IsMatch(text) && new EmailAddressAttribute().IsValid(text)) return text.ToLowerInvariant();
        if (request.Wallet == PayPalPayoutWallet.PayPal) throw new OrderValidationException("Enter the email address of your PayPal account.");
        if (PhoneShape().IsMatch(text))
        {
            var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
            if (digits.Length == 11 && digits[0] == '1') digits = digits[1..];
            if (digits.Length == 10 && digits[0] >= '2') return $"{digits[..3]}-{digits[3..6]}-{digits[6..]}";
        }
        else if (HandleShape().IsMatch(text)) return $"@{text.TrimStart('@')}";
        throw new OrderValidationException("Enter a US phone number, the email of your Venmo account, or your @username.");
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s.]+$")]
    private static partial Regex EmailShape();
    [GeneratedRegex(@"^\+?[0-9()\s.\-]+$")]
    private static partial Regex PhoneShape();
    [GeneratedRegex(@"^@?[A-Za-z0-9_\-]{5,30}$")]
    private static partial Regex HandleShape();

    // asks Stripe for the account's current state, for when someone comes back from onboarding
    public async Task<PayoutsDto> Refresh(long userId)
    {
        var user = await Find(userId);
        if (stripe.Enabled && user.StripeAccountId is { } accountId)
        {
            try
            {
                await Sync(userId, accountId);
            }
            catch (StripeException ex)
            {
                // the page still shows what we knew; the webhook catches up later
                logger.LogWarning(ex, "Couldn't read Stripe account {AccountId}", accountId);
            }
        }
        return await Mine(userId);
    }

    public async Task<string> SetupLink(long userId, string requestOrigin)
    {
        if (!stripe.Enabled) throw new PaymentUnavailableException();
        var user = await Find(userId);
        try
        {
            if (user.StripeAccountId is not { } accountId)
            {
                accountId = await stripe.CreateAccount(userId, user.Email);
                // two clicks at once: the first one's account stays
                await db.Users.Where(u => u.Id == userId && u.StripeAccountId == null)
                    .ExecuteUpdateAsync(u => u.SetProperty(x => x.StripeAccountId, accountId));
                accountId = (await Find(userId)).StripeAccountId!;
            }
            var site = Site(requestOrigin);
            return await stripe.OnboardingLink(accountId, $"{site}/payouts?setup=refresh", $"{site}/payouts?setup=done");
        }
        catch (StripeException ex)
        {
            logger.LogError(ex, "Stripe couldn't open payout setup for user {UserId}", userId);
            throw new OrderValidationException("Stripe couldn't open the setup page. Try again in a few minutes, or message an admin if it keeps happening.");
        }
    }

    public async Task<string> DashboardLink(long userId, string requestOrigin)
    {
        if (!stripe.Enabled) throw new PaymentUnavailableException();
        var user = await Find(userId);
        // Stripe has no dashboard to open until its form is filled in
        if (user is not { StripeAccountId: { } accountId, StripeDetailsSubmitted: true })
            throw new OrderValidationException("Finish setting up your Stripe account first, then you can open its dashboard.");
        try
        {
            return await stripe.LoginLink(accountId, $"{Site(requestOrigin)}/payouts");
        }
        catch (StripeException ex)
        {
            logger.LogError(ex, "Stripe couldn't open the dashboard of {AccountId}", accountId);
            throw new OrderValidationException("Stripe couldn't open your dashboard. Try again in a few minutes.");
        }
    }

    private string Site(string requestOrigin) =>
        (config["App:PublicUrl"] is { } url && !string.IsNullOrWhiteSpace(url) ? url : requestOrigin).TrimEnd('/');

    // the account.updated webhook
    public async Task HandleWebhook(string json, string signature)
    {
        if (string.IsNullOrWhiteSpace(opt.ConnectWebhookSecret)) throw new PaymentUnavailableException();

        var evt = EventUtility.ConstructEvent(json, signature, opt.ConnectWebhookSecret, throwOnApiVersionMismatch: false);
        if (evt.Type is not (EventTypes.AccountUpdated or EventTypes.CapabilityUpdated or EventTypes.AccountApplicationDeauthorized)) return;
        var accountId = evt.Account ?? (evt.Data.Object as Account)?.Id;
        if (accountId is null) return;
        var userId = await db.Users.Where(u => u.StripeAccountId == accountId).Select(u => (long?)u.Id).FirstOrDefaultAsync();
        if (userId is null)
        {
            logger.LogWarning("Stripe event {Type} is for an account we don't know ({AccountId})", evt.Type, accountId);
            return;
        }
        // disconnected: Stripe no longer lets us read it
        if (evt.Type == EventTypes.AccountApplicationDeauthorized) await Save(userId.Value, accountId, new ConnectAccountState(false, false, false));
        // events can arrive out of order, so the account itself says how things are now
        else if (stripe.Enabled) await Sync(userId.Value, accountId);
    }

    // throws OrderValidationException when this coach has to finish Stripe setup before asking for tickets
    public async Task RequireReadyToClaim(AppUser coach)
    {
        if (!stripe.Enabled || !opt.RequireSetupToClaim) return;
        if (!(await Find(coach.Id)).PayoutsReady)
            throw new OrderValidationException("Finish setting up your payouts with Stripe before you request tickets, so we can pay you. You'll find it on your Payouts page.");
    }

    private async Task Sync(long userId, string accountId)
    {
        var state = await stripe.GetAccount(accountId);
        await Save(userId, accountId, state);
        if (state is { PayoutsEnabled: true, TransfersActive: true }) await payouts.PayWaiting(userId);
    }

    private Task Save(long userId, string accountId, ConnectAccountState state) =>
        db.Users.Where(u => u.Id == userId && u.StripeAccountId == accountId).ExecuteUpdateAsync(u => u
            .SetProperty(x => x.StripeDetailsSubmitted, state.DetailsSubmitted)
            .SetProperty(x => x.StripePayoutsEnabled, state.PayoutsEnabled)
            .SetProperty(x => x.StripeTransfersActive, state.TransfersActive));

    private async Task<AppUser> Find(long userId) =>
        await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId) ?? throw new AccountException("Please sign in again.");
}

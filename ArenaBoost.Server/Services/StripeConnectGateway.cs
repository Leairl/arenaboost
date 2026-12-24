using Microsoft.Extensions.Options;
using Stripe;

namespace ArenaBoost.Server.Services;

// the real Stripe behind IConnectGateway. Nothing here names customers, and referrals are called "referrer".
public class StripeConnectGateway(IOptions<StripeOptions> options) : IConnectGateway
{
    private StripeClient Client => new(options.Value.SecretKey);

    public bool Enabled => !string.IsNullOrWhiteSpace(options.Value.SecretKey);

    // Accounts v2: Stripe refuses new platforms the older type=express accounts. These have the same Express dashboard,
    // and the v1 account (GetAccount, account.updated) still reads them
    public async Task<string> CreateAccount(long userId, string? email)
    {
        var account = await Client.V2.Core.Accounts.CreateAsync(new Stripe.V2.Core.AccountCreateOptions
        {
            ContactEmail = email,
            Dashboard = "express",
            Identity = new Stripe.V2.Core.AccountCreateIdentityOptions { Country = "us" },
            Defaults = new Stripe.V2.Core.AccountCreateDefaultsOptions
            {
                Currency = "usd",
                Profile = new Stripe.V2.Core.AccountCreateDefaultsProfileOptions { ProductDescription = "Online coaching services through ConquestCoaching" },
                Responsibilities = new Stripe.V2.Core.AccountCreateDefaultsResponsibilitiesOptions { FeesCollector = "application", LossesCollector = "application" },
            },
            // they only receive transfers; asking for nothing else keeps Stripe's form short
            Configuration = new Stripe.V2.Core.AccountCreateConfigurationOptions
            {
                Recipient = new Stripe.V2.Core.AccountCreateConfigurationRecipientOptions
                {
                    Capabilities = new Stripe.V2.Core.AccountCreateConfigurationRecipientCapabilitiesOptions
                    {
                        StripeBalance = new Stripe.V2.Core.AccountCreateConfigurationRecipientCapabilitiesStripeBalanceOptions
                        {
                            StripeTransfers = new Stripe.V2.Core.AccountCreateConfigurationRecipientCapabilitiesStripeBalanceStripeTransfersOptions { Requested = true },
                        },
                    },
                },
            },
            Metadata = new Dictionary<string, string> { ["user_id"] = userId.ToString() },
        // a double click gets the same account back. Stripe repeats errors to a key as well, so it changes every 10 minutes
        }, new RequestOptions { IdempotencyKey = $"connect_account_v2_{userId}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 600}" });
        return account.Id;
    }

    public async Task<ConnectAccountState> GetAccount(string accountId)
    {
        var account = await new Stripe.AccountService(Client).GetAsync(accountId);
        return new ConnectAccountState(account.DetailsSubmitted, account.PayoutsEnabled, account.Capabilities?.Transfers == "active");
    }

    public Task<string> OnboardingLink(string accountId, string refreshUrl, string returnUrl) => Link(accountId, new Stripe.V2.Core.AccountLinkCreateUseCaseOptions
    {
        Type = "account_onboarding",
        AccountOnboarding = new Stripe.V2.Core.AccountLinkCreateUseCaseAccountOnboardingOptions { RefreshUrl = refreshUrl, ReturnUrl = returnUrl },
    });

    public Task<string> LoginLink(string accountId, string refreshUrl) => Link(accountId, new Stripe.V2.Core.AccountLinkCreateUseCaseOptions
    {
        Type = "account_dashboard",
        AccountDashboard = new Stripe.V2.Core.AccountLinkCreateUseCaseAccountDashboardOptions { RefreshUrl = refreshUrl },
    });

    private async Task<string> Link(string accountId, Stripe.V2.Core.AccountLinkCreateUseCaseOptions use) =>
        (await Client.V2.Core.AccountLinks.CreateAsync(new Stripe.V2.Core.AccountLinkCreateOptions { Account = accountId, UseCase = use })).Url;

    public async Task<ChargeMoney?> GetCharge(string paymentIntentId)
    {
        var intent = await new PaymentIntentService(Client).GetAsync(paymentIntentId,
            new PaymentIntentGetOptions { Expand = ["latest_charge.balance_transaction"] });
        if (intent.LatestCharge is not { Status: "succeeded", BalanceTransaction: { } money } charge) return null;
        return new ChargeMoney(charge.Id, charge.Amount, money.Fee, money.Net, money.Currency, charge.TransferGroup, charge.AmountRefunded);
    }

    public async Task<string> Transfer(TransferRequest request) =>
        (await new TransferService(Client).CreateAsync(new TransferCreateOptions
        {
            Destination = request.DestinationAccount,
            Amount = request.AmountCents,
            Currency = request.Currency,
            // draws on this payment, so it works before the payment has settled
            SourceTransaction = request.SourceCharge,
            TransferGroup = request.TransferGroup,
            Description = request.Description,
            Metadata = request.Metadata,
        }, new RequestOptions { IdempotencyKey = request.IdempotencyKey })).Id;

    public async Task<string?> FindTransfer(string transferGroup, long payoutId)
    {
        var id = payoutId.ToString();
        await foreach (var t in new TransferService(Client).ListAutoPagingAsync(new TransferListOptions { TransferGroup = transferGroup, Limit = 100 }))
            if (t.Metadata?.GetValueOrDefault("payout_id") == id) return t.Id;
        return null;
    }
}

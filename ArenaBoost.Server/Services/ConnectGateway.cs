using Stripe;

namespace ArenaBoost.Server.Services;

public record ConnectAccountState(bool DetailsSubmitted, bool PayoutsEnabled, bool TransfersActive);

// what Stripe says about a ticket's payment, in cents. RefundedCents counts refunds made in the Stripe dashboard too
public record ChargeMoney(string ChargeId, long GrossCents, long FeeCents, long NetCents, string Currency, string? TransferGroup,
    long RefundedCents = 0);

public record TransferRequest(
    string DestinationAccount, long AmountCents, string Currency, string SourceCharge, string TransferGroup,
    string IdempotencyKey, string Description, Dictionary<string, string> Metadata);

// the Stripe calls behind coach and referrer payouts, on their own so tests can stand in for Stripe.
// Every method lets StripeException through.
public interface IConnectGateway
{
    bool Enabled { get; }
    Task<string> CreateAccount(long userId, string? email);
    Task<ConnectAccountState> GetAccount(string accountId);
    // single use and short-lived: made when someone clicks, never stored
    Task<string> OnboardingLink(string accountId, string refreshUrl, string returnUrl);
    Task<string> LoginLink(string accountId, string refreshUrl);
    // null while Stripe has no settled figures for the payment yet
    Task<ChargeMoney?> GetCharge(string paymentIntentId);
    Task<string> Transfer(TransferRequest request);
    // the transfer already made for this payout, if there is one; looked up before a second try
    Task<string?> FindTransfer(string transferGroup, long payoutId);
}

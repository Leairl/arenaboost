using System.Net;
using ArenaBoost.Server.Services;
using Stripe;

namespace ArenaBoost.Server.Tests.Infrastructure;

public enum TransferFault
{
    None,
    // Stripe says no (400); it remembers that answer under the same idempotency key
    Refused,
    // the transfer is made, but the answer never arrives
    LostAnswer,
    // Stripe is down: nothing is made
    ServerError,
}

public record MadeTransfer(string Id, TransferRequest Request);

// Stripe Connect in memory: keeps idempotency keys the way Stripe does, so a test sees a second transfer whenever the
// site would really have sent one
public class FakeConnectGateway : IConnectGateway
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, (TransferRequest Request, string? Id)> keys = [];
    private readonly List<MadeTransfer> made = [];
    private readonly List<TransferRequest> calls = [];
    private readonly Dictionary<string, ConnectAccountState> accounts = [];
    private readonly Dictionary<long, string> accountOf = [];
    private readonly Dictionary<string, ChargeMoney?> charges = [];
    private int next;

    public bool Enabled { get; set; }
    // what happens to the next transfers, by the account they go to
    private readonly Dictionary<string, TransferFault> faults = [];
    public List<(string Refresh, string Return)> OnboardingLinks { get; } = [];
    public int AccountsCreated { get; private set; }

    public void Reset()
    {
        lock (gate)
        {
            Enabled = false;
            keys.Clear(); made.Clear(); calls.Clear(); accounts.Clear(); accountOf.Clear(); charges.Clear(); faults.Clear();
            OnboardingLinks.Clear();
            AccountsCreated = 0;
        }
    }

    public void SetFault(string account, TransferFault fault) { lock (gate) faults[account] = fault; }
    public void SetAccount(string id, bool details, bool payouts, bool transfers) { lock (gate) accounts[id] = new(details, payouts, transfers); }
    public void SetCharge(string paymentIntent, ChargeMoney? money) { lock (gate) charges[paymentIntent] = money; }
    public List<MadeTransfer> Made(string group) { lock (gate) return made.Where(m => m.Request.TransferGroup == group).ToList(); }
    // every request that reached Stripe, answered or not
    public List<TransferRequest> Calls(string group) { lock (gate) return calls.Where(c => c.TransferGroup == group).ToList(); }

    private static StripeException Error(HttpStatusCode code, string message) =>
        new(code, new StripeError { Message = message }, message);

    public Task<string> CreateAccount(long userId, string? email)
    {
        lock (gate)
        {
            // made with an idempotency key per user, so asking twice gives the same account
            if (accountOf.TryGetValue(userId, out var id)) return Task.FromResult(id);
            AccountsCreated++;
            id = $"acct_test_{userId}_{Interlocked.Increment(ref next)}";
            accountOf[userId] = id;
            accounts[id] = new(false, false, false);
            return Task.FromResult(id);
        }
    }

    public Task<ConnectAccountState> GetAccount(string accountId)
    {
        lock (gate) return accounts.TryGetValue(accountId, out var a) ? Task.FromResult(a) : throw Error(HttpStatusCode.NotFound, "No such account");
    }

    public Task<string> OnboardingLink(string accountId, string refreshUrl, string returnUrl)
    {
        lock (gate)
        {
            OnboardingLinks.Add((refreshUrl, returnUrl));
            return Task.FromResult($"https://connect.stripe.test/setup/{accountId}/{Interlocked.Increment(ref next)}");
        }
    }

    public Task<string> LoginLink(string accountId, string refreshUrl)
    {
        lock (gate)
        {
            if (!accounts.TryGetValue(accountId, out var a) || !a.DetailsSubmitted)
                throw Error(HttpStatusCode.BadRequest, "Cannot create a login link for an account that has not completed onboarding.");
            return Task.FromResult($"https://connect.stripe.test/express/{accountId}/{Interlocked.Increment(ref next)}");
        }
    }

    public Task<ChargeMoney?> GetCharge(string paymentIntentId)
    {
        lock (gate) return Task.FromResult(charges.GetValueOrDefault(paymentIntentId));
    }

    public async Task<string> Transfer(TransferRequest request)
    {
        // gives a racing request the chance to overlap
        await Task.Delay(20);
        lock (gate)
        {
            calls.Add(request);
            if (keys.TryGetValue(request.IdempotencyKey, out var before))
            {
                if (before.Request.AmountCents != request.AmountCents || before.Request.DestinationAccount != request.DestinationAccount)
                    throw Error(HttpStatusCode.BadRequest, "Keys for idempotent requests can only be used with the same parameters they were first used with.");
                return before.Id ?? throw Error(HttpStatusCode.BadRequest, "Refused (answer replayed for this idempotency key)");
            }
            var fault = faults.GetValueOrDefault(request.DestinationAccount);
            if (fault == TransferFault.ServerError) throw Error(HttpStatusCode.InternalServerError, "Stripe is down");
            if (fault == TransferFault.Refused)
            {
                keys[request.IdempotencyKey] = (request, null);
                throw Error(HttpStatusCode.BadRequest, "Refused");
            }
            var id = $"tr_test_{Interlocked.Increment(ref next)}";
            keys[request.IdempotencyKey] = (request, id);
            made.Add(new(id, request));
            return fault == TransferFault.LostAnswer ? throw new HttpRequestException("The connection was lost.") : id;
        }
    }

    // Stripe drops idempotency keys after a day or so; then only the lookup stops a second transfer
    public void ForgetKeys() { lock (gate) keys.Clear(); }

    public Task<string?> FindTransfer(string transferGroup, long payoutId)
    {
        lock (gate)
            return Task.FromResult(made.FirstOrDefault(m => m.Request.TransferGroup == transferGroup
                && m.Request.Metadata.GetValueOrDefault("payout_id") == payoutId.ToString())?.Id);
    }
}

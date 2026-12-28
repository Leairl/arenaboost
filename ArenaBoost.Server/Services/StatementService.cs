using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArenaBoost.Server.Services;

// the business's payments, refunds and payouts over a period, for the admin's two-week statement. Only what's on record:
// a figure we don't have is left empty and said in a note, never estimated
public partial class StatementService(AppDbContext db, CatalogService catalog, AccountService accounts, IConnectGateway stripe,
    IOptions<StripeOptions> options, ILogger<StatementService> logger)
{
    public const string Stripe = "Stripe";
    public const string PayPal = "PayPal";
    public const string Outside = "Outside the site";

    private const int MaxDays = 366;
    // fees are stored when a ticket is completed; for the others Stripe is asked, for this many at most
    private const int MaxFeeLookups = 40;
    private static readonly TimeSpan FeeLookupTime = TimeSpan.FromSeconds(15);

    // from is included, to isn't
    public async Task<StatementDto> Get(DateTimeOffset from, DateTimeOffset to)
    {
        (from, to) = (from.ToUniversalTime(), to.ToUniversalTime());
        if (to <= from) throw new OrderValidationException("The end date has to be after the start date.");
        if (to - from > TimeSpan.FromDays(MaxDays)) throw new OrderValidationException("Choose a period of a year or less.");

        var services = (await catalog.GetAll()).ToDictionary(s => s.Id);
        var notes = new List<string>();
        var lines = new List<StatementLineDto>();
        // removed tickets too: taking one off the list doesn't undo its payment
        var paid = await db.Orders.AsNoTracking().Where(o => o.PaidAt >= from && o.PaidAt < to).ToListAsync();
        var fees = await FeesFromStripe(paid);
        foreach (var o in paid) lines.Add(Payment(o));
        await AddRefunds();
        await AddPayouts();
        await AddNotes();

        lines = lines.OrderBy(l => l.At).ThenBy(l => l.Reference).ThenBy(l => l.Kind).ToList();
        return new StatementDto { From = from, To = to, Lines = lines, Totals = Totals(lines), Notes = notes };

        StatementLineDto Line(Order o, StatementLineKind kind, DateTimeOffset at, string person, decimal amount)
        {
            var service = services.GetValueOrDefault(o.ServiceId);
            return new StatementLineDto
            {
                At = at, Kind = kind, Reference = o.Reference, Service = OrderService.NameOf(o, service),
                // a custom ticket's title is already its service, so this says what was agreed
                Details = o.IsCustom ? o.CustomDescription ?? "" : OrderService.Describe(o, service?.Kind),
                Person = person, Method = MethodOf(o), Account = AccountOf(o), Amount = amount,
            };
        }

        StatementLineDto Payment(Order o)
        {
            var asked = fees.GetValueOrDefault(o.Id);
            var line = Line(o, StatementLineKind.Payment, o.PaidAt!.Value, o.CustomerName, (o.GrossCents ?? asked?.GrossCents) / 100m ?? o.QuotedPrice);
            line.ProviderId = o.StripePaymentIntentId ?? o.PayPalCaptureId;
            return WithFee(line, line.Account == Outside ? 0m : (o.StripeFeeCents ?? asked?.FeeCents) / 100m);
        }

        async Task AddRefunds()
        {
            // RefundedAt is the latest refund; it's missing when the only refund was made in the Stripe dashboard
            var refunded = await db.Orders.AsNoTracking().Where(o => o.RefundedAmount > 0 && o.PaidAt < to
                && (o.RefundedAt >= from || (o.RefundedAt == null && o.CompletedAt >= from))).ToListAsync();
            var ids = refunded.Select(o => o.Id).ToList();
            // the ticket only has the total; the timeline has each refund
            var events = (await db.TicketEvents.AsNoTracking().Where(e => ids.Contains(e.OrderId) && e.Kind == TicketEventKinds.Refunded)
                .OrderBy(e => e.Id).ToListAsync()).ToLookup(e => e.OrderId);
            foreach (var o in refunded)
            {
                var each = events[o.Id].Select(e => (e.At, Match: RefundDetail().Match(e.Detail))).Where(e => e.Match.Success)
                    .Select(e => (e.At, Amount: decimal.Parse(e.Match.Groups[1].Value, CultureInfo.InvariantCulture), Id: (string?)e.Match.Groups[2].Value))
                    .DistinctBy(e => e.Id).ToList();
                var rest = o.RefundedAmount - each.Sum(e => e.Amount);
                // the timeline doesn't add up to the ticket: the ticket's total is what counts
                if (rest < 0) (each, rest) = ([], o.RefundedAmount);
                if (rest > 0)
                {
                    each.Add((o.RefundedAt ?? o.CompletedAt!.Value, rest, each.Count == 0 ? o.StripeRefundId : null));
                    if (InPeriod(each[^1].At))
                        notes.Add($"Ticket {o.Reference} has {Usd(rest)} in refunds without a record of each one, so they're one line on the date we have. Check the exact dates in {AccountOf(o)}.");
                }
                foreach (var r in each.Where(r => InPeriod(r.At)))
                {
                    var line = Line(o, StatementLineKind.Refund, r.At, o.CustomerName, -r.Amount);
                    line.ProviderId = r.Id;
                    lines.Add(WithFee(line, 0m));
                }
            }
        }

        async Task AddPayouts()
        {
            // the owner's own part (KeptInBusiness) never leaves the business
            var rows = await db.TicketPayouts.AsNoTracking()
                .Where(p => (p.Status == PayoutStatus.Paid || p.Status == PayoutStatus.PaidOutside) && p.PaidAt >= from && p.PaidAt < to)
                .Join(db.Orders.AsNoTracking(), p => p.OrderId, o => o.Id, (p, o) => new { Payout = p, Order = o }).ToListAsync();
            var names = await accounts.Names(rows.Select(r => (long?)r.Payout.RecipientId));
            foreach (var r in rows)
            {
                var line = Line(r.Order, StatementLineKind.PaidOut, r.Payout.PaidAt!.Value,
                    names.GetValueOrDefault(r.Payout.RecipientId).Name ?? "Deleted account", -r.Payout.AmountCents / 100m);
                if (r.Payout.Status == PayoutStatus.PaidOutside) (line.Account, line.Method) = (Outside, "Paid by hand");
                else if (r.Payout.StripeTransferId is { } transfer) (line.Account, line.Method, line.ProviderId) = (Stripe, "Stripe transfer", transfer);
                else (line.Account, line.Method, line.ProviderId) = (PayPal, $"{r.Payout.PayPalWallet?.ToString() ?? "PayPal"} payout", r.Payout.PayPalPayoutId);
                // PayPal charges for each payout, and what it charged isn't on record
                lines.Add(WithFee(line, line.Account == PayPal ? null : 0m));
            }
        }

        async Task AddNotes()
        {
            var unknown = lines.Where(l => l is { Kind: StatementLineKind.Payment, Fee: null }).ToList();
            if (unknown.Count > 0)
                notes.Add($"The fee isn't known yet for {Count(unknown.Count, "payment")} ({References(unknown.Select(l => l.Reference!))}), so the totals are before {(unknown.Count == 1 ? "that fee" : "those fees")}. It's recorded when the ticket is completed.");
            if (lines.Any(l => l is { Kind: StatementLineKind.PaidOut, Account: PayPal }))
                notes.Add("PayPal's fee for sending payouts isn't included. It's in PayPal's own activity report.");
            if (lines.Any(l => l is { Kind: StatementLineKind.PaidOut, Account: Stripe }))
                notes.Add("Stripe's own charges for paying coaches (Connect fees) aren't included. They're in your Stripe balance report.");
            var disputed = await db.Orders.AsNoTracking().Where(o => o.DisputeId != null && o.DisputedAt >= from && o.DisputedAt < to
                && o.DisputeStatus != "won" && o.DisputeStatus != "warning_closed").OrderBy(o => o.DisputedAt).Select(o => o.Reference).ToListAsync();
            if (disputed.Count > 0)
                notes.Add($"Money taken back by payment disputes isn't included. Disputed in this period: {References(disputed)}.");
            if (await db.MatchmakingSubscriptions.AnyAsync(s => s.Status != ""))
                notes.Add("Matchmaking subscription payments aren't included. They're in Stripe under Payments.");
            if (lines.Count > 0)
                notes.Add("Refunds made on Stripe's or PayPal's own site, instead of here, may be missing.");
        }

        bool InPeriod(DateTimeOffset at) => at >= from && at < to;
    }

    // what Stripe says about payments whose figures aren't stored yet, by ticket; the newest first, and none when Stripe is slow
    private async Task<IReadOnlyDictionary<long, ChargeMoney>> FeesFromStripe(List<Order> paid)
    {
        var found = new ConcurrentDictionary<long, ChargeMoney>();
        if (!stripe.Enabled) return found;
        var ask = paid.Where(o => o is { StripePaymentIntentId: not null, StripeFeeCents: null })
            .OrderByDescending(o => o.PaidAt).Take(MaxFeeLookups).ToList();
        using var gate = new SemaphoreSlim(8);
        using var stop = new CancellationTokenSource(FeeLookupTime);
        await Task.WhenAll(ask.Select(async o =>
        {
            try
            {
                await gate.WaitAsync(stop.Token);
                try
                {
                    if (await stripe.GetCharge(o.StripePaymentIntentId!).WaitAsync(stop.Token) is { } money
                        && string.Equals(money.Currency, options.Value.Currency, StringComparison.OrdinalIgnoreCase)) found[o.Id] = money;
                }
                finally { gate.Release(); }
            }
            catch (Exception ex)
            {
                // the line then says the fee isn't known
                logger.LogWarning(ex, "Couldn't read the Stripe fee of ticket {Reference}", o.Reference);
            }
        }));
        return found;
    }

    private static List<StatementTotalDto> Totals(List<StatementLineDto> lines) => lines.GroupBy(l => l.Account)
        .Select(g =>
        {
            decimal Sum(StatementLineKind kind) => g.Where(l => l.Kind == kind).Sum(l => Math.Abs(l.Amount));
            var t = new StatementTotalDto
            {
                Account = g.Key, Payments = Sum(StatementLineKind.Payment), Refunds = Sum(StatementLineKind.Refund),
                PaidOut = Sum(StatementLineKind.PaidOut), Fees = g.Sum(l => l.Fee ?? 0m),
            };
            t.Net = t.Payments - t.Fees - t.Refunds - t.PaidOut;
            return t;
        })
        .OrderBy(t => t.Account == Stripe ? 0 : t.Account == PayPal ? 1 : 2).ToList();

    private static StatementLineDto WithFee(StatementLineDto line, decimal? fee)
    {
        line.Fee = fee;
        line.Net = line.Amount - fee;
        return line;
    }

    private static string AccountOf(Order o) => o.StripePaymentIntentId is not null ? Stripe : o.PayPalCaptureId is not null ? PayPal : Outside;

    private static string MethodOf(Order o) => AccountOf(o) switch
    {
        Outside => Outside,
        PayPal => o.PaymentMethodType == "venmo" ? "Venmo" : "PayPal",
        _ => o.PaymentMethodType switch
        {
            "card" => "Card",
            "us_bank_account" => "Bank (ACH)",
            "link" => "Link",
            "cashapp" => "Cash App",
            _ => "Stripe",
        },
    };

    private static string Usd(decimal amount) => "$" + amount.ToString("N2", CultureInfo.InvariantCulture);
    private static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";

    private static string References(IEnumerable<string> references)
    {
        var all = references.ToList();
        return string.Join(", ", all.Take(10)) + (all.Count > 10 ? $" and {all.Count - 10} more" : "");
    }

    // as PaymentService and PayPalService write it on the timeline: "Refunded 25.00 through Stripe (refund re_123)"
    [GeneratedRegex(@"^Refunded (\d+\.\d{2}) through (?:Stripe|PayPal) \(refund ([^)]+)\)")]
    private static partial Regex RefundDetail();
}

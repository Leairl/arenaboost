using ArenaBoost.Server.Data;

namespace ArenaBoost.Server.Models;

public enum PayoutSetup
{
    NotStarted,
    // started, but Stripe still needs something or is checking it
    Incomplete,
    // Stripe can pay them
    Ready,
}

// a coach's or advertiser's own payouts page
public class PayoutsDto
{
    // false when the site has no Stripe key
    public bool Enabled { get; set; }
    public PayoutSetup Setup { get; set; }
    // they've sent Stripe everything it asked for and it's checking (only when Incomplete)
    public bool InReview { get; set; }
    // coaches need this finished before they can ask for tickets
    public bool RequiredToClaim { get; set; }
    public List<MyPayoutDto> Payouts { get; set; } = [];
}

public class MyPayoutDto
{
    public string Reference { get; set; } = "";
    public string ServiceName { get; set; } = "";
    public PayoutRole Role { get; set; }
    public decimal Amount { get; set; }
    public PayoutStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
}

// a one-time Stripe page (onboarding or their dashboard); made on every click, never stored
public class StripeLinkDto
{
    public string Url { get; set; } = "";
}

// a payout as an admin sees it on the ticket
public class AdminPayoutDto
{
    public long Id { get; set; }
    public string RecipientName { get; set; } = "";
    public PayoutRole Role { get; set; }
    public decimal Amount { get; set; }
    public PayoutStatus Status { get; set; }
    // whether Stripe can pay them now
    public bool RecipientReady { get; set; }
    // why it's still waiting
    public string? Note { get; set; }
    public string? StripeTransferId { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
}

// the money of a completed ticket: what was charged, Stripe's fee, and what was left to split
public class TicketMoneyDto
{
    public decimal Gross { get; set; }
    public decimal StripeFee { get; set; }
    public decimal Net { get; set; }
    // already given back to the customer when the split was made; comes out of Net
    public decimal Refunded { get; set; }
}

public class SettlePayoutRequest
{
    public long PayoutId { get; set; }
}

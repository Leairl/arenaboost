using System.ComponentModel.DataAnnotations;

namespace ArenaBoost.Server.Models;

public enum StatementLineKind
{
    // a customer paid
    Payment,
    // money given back to a customer
    Refund,
    // a coach's or advertiser's part, sent out of the business
    PaidOut,
}

// the business's money over a period, line by line, to set beside the bank statement
public class StatementDto
{
    // From is included, To isn't
    public DateTimeOffset From { get; set; }
    public DateTimeOffset To { get; set; }
    // newest last
    public List<StatementLineDto> Lines { get; set; } = [];
    // one per place money came in or went out: Stripe, PayPal, outside the site
    public List<StatementTotalDto> Totals { get; set; } = [];
    // what the figures leave out, in plain sentences; empty when nothing
    public List<string> Notes { get; set; } = [];
}

public class StatementLineDto
{
    public DateTimeOffset At { get; set; }
    public StatementLineKind Kind { get; set; }
    // the ticket's number; null for a Matchmaking subscription
    public string? Reference { get; set; }
    // the service, such as "2v2 Hourly" or a custom ticket's title
    public string Service { get; set; } = "";
    // what was bought, such as "3 hours of live coaching, playing together"
    public string Details { get; set; } = "";
    // who paid, or who was paid
    public string Person { get; set; } = "";
    // how, such as "Card", "Bank (ACH)", "PayPal", "Venmo", "Outside the site"
    public string Method { get; set; } = "";
    // where the money is held: "Stripe", "PayPal" or "Outside the site"
    public string Account { get; set; } = "";
    // positive for money in, negative for money out
    public decimal Amount { get; set; }
    // the payment company's fee as a positive number; null when it isn't known yet
    public decimal? Fee { get; set; }
    // Amount less Fee; null when the fee isn't known yet
    public decimal? Net { get; set; }
    // Stripe's or PayPal's own number for it, to look it up there
    public string? ProviderId { get; set; }
}

public class StatementTotalDto
{
    public string Account { get; set; } = "";
    public decimal Payments { get; set; }
    public decimal Fees { get; set; }
    public decimal Refunds { get; set; }
    public decimal PaidOut { get; set; }
    // what the period added to that account: Payments - Fees - Refunds - PaidOut
    public decimal Net { get; set; }
}

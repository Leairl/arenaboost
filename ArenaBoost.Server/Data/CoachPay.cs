using System.ComponentModel.DataAnnotations.Schema;

namespace ArenaBoost.Server.Data;

// what a coach was paid for the hours they'd done when an admin took them off a ticket; fixed at that moment.
// Whoever takes their place earns the rest of the same share.
public class TicketCoachPayout
{
    public long OrderId { get; set; }
    public long CoachId { get; set; }
    // which of the ticket's coach places they had: 1 (Order.BoosterId) or 2 (Order.SecondCoachId)
    [Column("slot")]
    public int Slot { get; set; }
    // the logged minutes the amount is for
    [Column("minutes")]
    public int Minutes { get; set; }
    [Column("amount")]
    public decimal Amount { get; set; }
    public DateTimeOffset RemovedAt { get; set; }
}

// how a ticket's coach share (Order.BoosterEarning) is divided
public static class CoachPay
{
    // two coaches get half each: 50% of the price, or 45% when an advertiser takes 10%
    public static decimal Share(Order o, int slot)
    {
        if (o.CoachCount < 2) return o.BoosterEarning;
        var first = Math.Round(o.BoosterEarning / 2, 2);
        return slot == 1 ? first : o.BoosterEarning - first;
    }

    // what's left of a place's share for the coach who has it now, after anyone who had it before
    public static decimal Left(Order o, int slot, IEnumerable<TicketCoachPayout> payouts) =>
        Math.Max(0, Share(o, slot) - payouts.Where(p => p.OrderId == o.Id && p.Slot == slot).Sum(p => p.Amount));

    // the part of the share for the minutes a coach has done, out of the hours sold; null when the ticket isn't by the hour
    public static decimal? Completed(Order o, int slot, int minutes, IEnumerable<TicketCoachPayout> payouts) =>
        o.Hours is not > 0 ? null
            : Math.Min(Left(o, slot, payouts), Math.Round(Share(o, slot) * minutes / (o.Hours.Value * 60m), 2));
}

namespace ArenaBoost.Server.Data;

// who gets what from a completed ticket, in whole cents. Everything is rounded down, so the parts can never add up to
// more than the site received; the cent or two left over stays with the site.
public static class PayoutSplit
{
    public static List<(long RecipientId, PayoutRole Role, int Slot, long Cents)> Work(Order order, long netCents, long refundedCents,
        decimal referrerPercent, decimal sitePercent, IReadOnlyList<TicketCoachPayout> former)
    {
        var parts = new List<(long RecipientId, PayoutRole Role, int Slot, long Cents)>();
        netCents = Math.Max(0, netCents);
        // Stripe keeps its fee on a refund, so refunds come straight out of what's left
        var toSplit = Math.Max(0, netCents - Math.Max(0, refundedCents));

        // percentages in hundredths, so the sums stay whole numbers
        var referrer = order is { IsCustom: false, AdvertiserId: not null } ? BasisPoints(referrerPercent) : 0;
        var site = order.IsCustom ? 0 : BasisPoints(sitePercent);
        var places = Math.Max(1, order.CoachCount);
        var coaches = Math.Max(0, 10_000 - referrer - site);

        if (order.AdvertiserId is { } advertiserId) Add(advertiserId, PayoutRole.Referrer, 0, toSplit * referrer / 10_000);

        for (var slot = 1; slot <= places; slot++)
        {
            var left = toSplit * coaches / (10_000L * places);
            // a coach who was replaced did their hours before any refund, so a refund doesn't shrink their part
            var whole = netCents * coaches / (10_000L * places);
            var share = Cents(CoachPay.Share(order, slot));
            foreach (var f in former.Where(f => f.Slot == slot).OrderBy(f => f.RemovedAt))
            {
                var part = share <= 0 ? 0 : Math.Min(left, whole * Cents(f.Amount) / share);
                Add(f.CoachId, PayoutRole.FormerCoach, slot, part);
                left -= part;
            }
            if ((slot == 1 ? order.BoosterId : order.SecondCoachId) is { } coachId) Add(coachId, PayoutRole.Coach, slot, left);
        }
        return parts;

        void Add(long id, PayoutRole role, int slot, long cents)
        {
            if (cents > 0) parts.Add((id, role, slot, cents));
        }
    }

    public static long Cents(decimal amount) => (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

    private static long BasisPoints(decimal percent) => (long)Math.Round(Math.Clamp(percent, 0m, 100m) * 100m);
}

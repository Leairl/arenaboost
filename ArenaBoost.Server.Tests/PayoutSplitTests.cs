using ArenaBoost.Server.Data;

namespace ArenaBoost.Server.Tests;

// who gets which cents of a completed ticket
public class PayoutSplitTests
{
    private const long Coach1 = 11, Coach2 = 12, Referrer = 20, Former = 30;

    private static Order Ticket(int coaches = 1, bool referrer = false, decimal share = 100) => new()
    {
        Id = 1, CoachCount = coaches, BoosterId = Coach1, SecondCoachId = coaches == 2 ? Coach2 : null,
        AdvertiserId = referrer ? Referrer : null, QuotedPrice = 100, BoosterEarning = share, Hours = 2,
    };

    private static List<(long RecipientId, PayoutRole Role, int Slot, long Cents)> Work(Order o, long net, long refunded = 0,
        decimal site = 0, params TicketCoachPayout[] former) =>
        PayoutSplit.Work(o, net, refunded, 10m, site, former).OrderBy(x => x.Slot).ThenBy(x => x.Role).ToList();

    private static TicketCoachPayout Left(int slot, decimal amount) => new() { OrderId = 1, CoachId = Former, Slot = slot, Amount = amount };

    [Fact]
    public void One_coach_gets_everything_that_is_left_after_the_fee() =>
        Assert.Equal([(Coach1, PayoutRole.Coach, 1, 9680L)], Work(Ticket(), 9680));

    [Fact]
    public void Two_coaches_get_half_each() =>
        Assert.Equal([(Coach1, PayoutRole.Coach, 1, 4840L), (Coach2, PayoutRole.Coach, 2, 4840L)], Work(Ticket(2), 9680));

    [Fact]
    public void A_referrer_takes_ten_percent() =>
        Assert.Equal([(Referrer, PayoutRole.Referrer, 0, 968L), (Coach1, PayoutRole.Coach, 1, 8712L)], Work(Ticket(1, true), 9680));

    [Fact]
    public void With_a_referrer_two_coaches_get_45_percent_each() =>
        Assert.Equal([(Referrer, PayoutRole.Referrer, 0, 968L), (Coach1, PayoutRole.Coach, 1, 4356L), (Coach2, PayoutRole.Coach, 2, 4356L)],
            Work(Ticket(2, true), 9680));

    [Fact]
    public void Odd_cents_stay_with_the_site()
    {
        Assert.Equal([4840L, 4840L], Work(Ticket(2), 9681).Select(x => x.Cents));
        // 10% of 9999 is 999.9, 45% is 4499.55
        Assert.Equal([999L, 4499L, 4499L], Work(Ticket(2, true), 9999).Select(x => x.Cents));
    }

    [Fact]
    public void A_refund_comes_out_before_the_split() =>
        Assert.Equal([468L, 2106L, 2106L], Work(Ticket(2, true), 9680, 5000).Select(x => x.Cents));

    [Fact]
    public void Nobody_is_paid_out_of_nothing()
    {
        Assert.Empty(Work(Ticket(2, true), 9680, 9680));
        Assert.Empty(Work(Ticket(2, true), 9680, 10000));
        // a cent can't be split
        Assert.Empty(Work(Ticket(2, true), 1));
    }

    [Fact]
    public void A_former_coach_gets_their_part_of_the_place() =>
        // a quarter of the place, and the next coach the rest of it
        Assert.Equal([(Coach1, PayoutRole.Coach, 1, 7260L), (Former, PayoutRole.FormerCoach, 1, 2420L)], Work(Ticket(), 9680, former: Left(1, 25)));

    [Fact]
    public void A_former_coach_of_two_only_touches_their_own_place() =>
        Assert.Equal([(Coach1, PayoutRole.Coach, 1, 4840L), (Coach2, PayoutRole.Coach, 2, 2420L), (Former, PayoutRole.FormerCoach, 2, 2420L)],
            Work(Ticket(2), 9680, former: Left(2, 25)));

    [Fact]
    public void A_refund_doesnt_shrink_what_a_former_coach_had_done()
    {
        // half the work was done before they left; the refund for unused hours comes out of what follows
        Assert.Equal([(Coach1, PayoutRole.Coach, 1, 1840L), (Former, PayoutRole.FormerCoach, 1, 4840L)], Work(Ticket(), 9680, 3000, former: Left(1, 50)));
        // but never more than there is
        Assert.Equal([(Former, PayoutRole.FormerCoach, 1, 1680L)], Work(Ticket(), 9680, 8000, former: Left(1, 50)));
    }

    [Fact]
    public void A_custom_ticket_goes_to_its_coach_whole()
    {
        var o = Ticket();
        o.CustomTitle = "Five sessions";
        Assert.Equal([(Coach1, PayoutRole.Coach, 1, 9680L)], Work(o, 9680, site: 15));
    }

    [Fact]
    public void Never_adds_up_to_more_than_there_is()
    {
        var random = new Random(7);
        for (var i = 0; i < 20_000; i++)
        {
            var coaches = random.Next(1, 3);
            var share = random.Next(100, 90_000) / 100m;
            var o = Ticket(coaches, random.Next(2) == 0, share);
            var net = random.NextInt64(1, 200_000);
            var refunded = random.Next(3) == 0 ? random.NextInt64(0, net + 500) : 0;
            var former = random.Next(2) == 0 ? new[] { Left(random.Next(1, coaches + 1), Math.Round(share / coaches * random.Next(0, 101) / 100m, 2)) } : [];
            var rows = PayoutSplit.Work(o, net, refunded, 10m, random.Next(2) * 15m, former);
            Assert.All(rows, x => Assert.True(x.Cents > 0));
            Assert.True(rows.Sum(x => x.Cents) <= Math.Max(0, net - refunded), $"net {net}, refunded {refunded}: {string.Join(", ", rows)}");
        }
    }
}

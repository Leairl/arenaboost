namespace ArenaBoost.Server.Data;

public enum ServiceKind
{
    // the buyer pays for hours of play; the rating range is a recommendation, not a promise
    Hourly,
    // the buyer pays to reach a target rating, priced by rating brackets: higher brackets cost more per point
    GuaranteedRating,
    // a coach plays on the buyer's account (account sharing) until they earn a title such as Gladiator or Rank 1;
    // one fixed price
    Pilot,
    // the buyer plays on their own character alongside our coaches until they earn a title such as Gladiator;
    // one fixed price, no account sharing
    Title,
    // a one-on-one call with a pro, going through the buyer's recorded games; paid by the hour
    VodReview,
}

// a boost the site sells, such as "2v2 Hourly" for one game
public class BoostService
{
    public long Id { get; set; }
    public string Game { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public ServiceKind Kind { get; set; }
    // Hourly: recommended rating range; GuaranteedRating: the ratings the service covers; other kinds: not used
    public int MinRating { get; set; }
    public int MaxRating { get; set; }
    // used by GuaranteedRating services: price bands in order, from MinRating to MaxRating with no gaps
    public List<RatingBracket> RatingBrackets { get; set; } = [];
    // used by Hourly and VodReview services
    public decimal PricePerHour { get; set; }
    // used by Pilot and Title services: the whole price
    public decimal FixedPrice { get; set; }
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

namespace ArenaBoost.Server.Data;

public enum ServiceKind
{
    // the buyer pays for hours of play; the rating range is a recommendation, not a promise
    Hourly,
    // the buyer pays per rating point to reach a target rating
    GuaranteedRating,
}

// a boost the site sells, such as "2v2 Hourly" for one game
public class BoostService
{
    public long Id { get; set; }
    public string Game { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public ServiceKind Kind { get; set; }
    // Hourly: recommended rating range; GuaranteedRating: the ratings the service covers
    public int MinRating { get; set; }
    public int MaxRating { get; set; }
    // used by GuaranteedRating services
    public decimal PricePerPoint { get; set; }
    // used by Hourly services
    public decimal PricePerHour { get; set; }
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

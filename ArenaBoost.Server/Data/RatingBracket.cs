namespace ArenaBoost.Server.Data;

// one price band of a guaranteed-rating service: every point gained between From and To costs PricePerPoint.
// Higher ratings are harder to gain, so later bands cost more per point.
public class RatingBracket
{
    public int From { get; set; }
    public int To { get; set; }
    public decimal PricePerPoint { get; set; }
}

public static class RatingPricing
{
    // the price of climbing from one rating to another: each band charges for the points of the climb inside it
    public static decimal Price(IEnumerable<RatingBracket> brackets, int from, int to) =>
        brackets.Sum(b => Math.Max(0, Math.Min(to, b.To) - Math.Max(from, b.From)) * b.PricePerPoint);

    // where a climb can start and end: the edges of the brackets, such as 0, 1400, 1600 … 2300
    public static bool IsEdge(IReadOnlyList<RatingBracket> brackets, int rating) =>
        brackets.Any(b => b.From == rating) || (brackets.Count > 0 && brackets[^1].To == rating);

    // the bands must follow on from each other with no gaps, each with a price; returns what's wrong, or null
    public static string? Problem(IReadOnlyList<RatingBracket> brackets)
    {
        if (brackets.Count == 0) return "Guaranteed-rating services need at least one price bracket.";
        if (brackets.Count > 30) return "Use at most 30 price brackets.";
        for (var i = 0; i < brackets.Count; i++)
        {
            var b = brackets[i];
            if (b.From < 0 || b.To > 10000) return "Bracket ratings must be between 0 and 10000.";
            if (b.To <= b.From) return $"The bracket starting at {b.From} must end above {b.From}.";
            if (b.PricePerPoint <= 0 || b.PricePerPoint > 1000) return $"The {b.From}–{b.To} bracket needs a price per point.";
            if (i > 0 && b.From != brackets[i - 1].To)
                return $"The bracket after {brackets[i - 1].From}–{brackets[i - 1].To} must start at {brackets[i - 1].To}.";
        }
        return null;
    }
}

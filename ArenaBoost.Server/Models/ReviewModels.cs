using System.ComponentModel.DataAnnotations;
using ArenaBoost.Server.Data;

namespace ArenaBoost.Server.Models;

public class CreateReviewRequest
{
    // the ticket's tracking code; whoever holds it is the customer
    public Guid TrackingCode { get; set; }

    [Range(1, 5)]
    public int Rating { get; set; }

    [Required, StringLength(1000, MinimumLength = 10)]
    public string Body { get; set; } = "";
}

// a review as anyone on the site sees it
public class ReviewDto
{
    public int Rating { get; set; }
    public string Body { get; set; } = "";
    public string AuthorName { get; set; } = "";
    public string ServiceName { get; set; } = "";
    public string? CoachName { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

// the reviews shown on the home page, with the average over every visible review
public class ReviewSummaryDto
{
    public double Average { get; set; }
    public int Count { get; set; }
    public List<ReviewDto> Reviews { get; set; } = [];
}

public class AdminReviewDto : ReviewDto
{
    public long Id { get; set; }
    public string Reference { get; set; } = "";
    public Guid TrackingCode { get; set; }
    public bool IsHidden { get; set; }
}

public class SetReviewHiddenRequest
{
    public long Id { get; set; }
    public bool Hidden { get; set; }
}

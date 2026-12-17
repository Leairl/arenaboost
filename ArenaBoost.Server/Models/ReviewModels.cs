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
    // written through an invite link we sent a customer we served off the site, rather than from a ticket
    public bool Invited { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

// the reviews shown on the home page, with the average over every visible review
public class ReviewSummaryDto
{
    public double Average { get; set; }
    public int Count { get; set; }
    // how many visible reviews gave each rating: [0] is 1 star, [4] is 5 stars
    public List<int> StarCounts { get; set; } = [0, 0, 0, 0, 0];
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

// an admin makes an invite link for a customer we served off the site
public class CreateReviewInviteRequest
{
    [Required, StringLength(80, MinimumLength = 1)]
    public string CustomerName { get; set; } = "";

    [Required, StringLength(120, MinimumLength = 2)]
    public string ServiceName { get; set; } = "";

    [StringLength(80)]
    public string? CoachName { get; set; }
}

public enum ReviewInviteStatus
{
    Waiting,
    Reviewed,
    Expired,
}

public class ReviewInviteDto
{
    public long Id { get; set; }
    public string CustomerName { get; set; } = "";
    public string ServiceName { get; set; } = "";
    public string? CoachName { get; set; }
    public ReviewInviteStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    // only right after it's made: the secret part of the link (/review/{token}); never stored
    public string? Token { get; set; }
}

// what the customer sees when they open their invite link
public class ReviewInviteInfoDto
{
    public string CustomerName { get; set; } = "";
    public string ServiceName { get; set; } = "";
    public string? CoachName { get; set; }
    public ReviewInviteStatus Status { get; set; }
    // the review they wrote, once they have
    public ReviewDto? Review { get; set; }
}

public class CreateInvitedReviewRequest
{
    [Required, StringLength(100, MinimumLength = 20)]
    public string Token { get; set; } = "";

    // the name shown on the review; the invite's name when left empty
    [StringLength(80)]
    public string? AuthorName { get; set; }

    [Range(1, 5)]
    public int Rating { get; set; }

    [Required, StringLength(1000, MinimumLength = 10)]
    public string Body { get; set; } = "";
}

public class ReviewInviteIdRequest
{
    public long Id { get; set; }
}

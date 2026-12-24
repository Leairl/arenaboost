using System.ComponentModel.DataAnnotations;
using ArenaBoost.Server.Data;

namespace ArenaBoost.Server.Models;

// for the services list: the monthly price, 0 when Matchmaking isn't on sale
public class MatchmakingOfferDto
{
    public decimal MonthlyPrice { get; set; }
}

public class MatchmakingRequestDto
{
    public long Id { get; set; }
    public MatchmakingKind Kind { get; set; }
    public ArenaBracket? Bracket { get; set; }
    public string Character { get; set; } = "";
    public string Details { get; set; } = "";
    public string? VodUrl { get; set; }
    public MatchmakingStatus Status { get; set; }
    public string? StaffReply { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

// the signed-in user's Matchmaking page: the offer, their subscription, and their requests
public class MatchmakingDto
{
    // 0 when it isn't on sale
    public decimal MonthlyPrice { get; set; }
    // an active subscription, or an admin (who doesn't need one)
    public bool Member { get; set; }
    public bool Exempt { get; set; }
    // Stripe's status of their subscription, if they ever had one
    public string? Status { get; set; }
    public DateTimeOffset? CurrentPeriodEnd { get; set; }
    public bool CancelAtPeriodEnd { get; set; }
    public List<MatchmakingRequestDto> Requests { get; set; } = [];
    public int VodReviewsLeft { get; set; }
}

public class CreateMatchmakingRequest
{
    public MatchmakingKind Kind { get; set; }
    public ArenaBracket? Bracket { get; set; }

    [Required, StringLength(120, MinimumLength = 3, ErrorMessage = "Add your character: name and realm, class and spec, and current rating.")]
    public string Character { get; set; } = "";

    [Required, StringLength(1000, MinimumLength = 5, ErrorMessage = "Tell us a little more (5 to 1000 characters).")]
    public string Details { get; set; } = "";

    [StringLength(300)]
    public string? VodUrl { get; set; }
}

public class MatchmakingIdRequest
{
    public long Id { get; set; }
}

// a request as staff see it, with who asked
public class AdminMatchmakingRequestDto
{
    public MatchmakingRequestDto Request { get; set; } = new();
    public long UserId { get; set; }
    public string MemberName { get; set; } = "";
    public string? MemberDiscord { get; set; }
    public string? HandledBy { get; set; }
}

public class AdminUpdateMatchmakingRequest
{
    public long Id { get; set; }
    public MatchmakingStatus Status { get; set; }

    [StringLength(4000)]
    public string? StaffReply { get; set; }
}

public class MatchmakingSettingsDto
{
    public bool OnSale { get; set; }

    [Range(0, 1000)]
    public decimal MonthlyPrice { get; set; }

    // how many active subscribers there are right now (read only)
    public int ActiveSubscribers { get; set; }
}

// a rule broken, returned as 400 with a sentence for the user
public class MatchmakingException(string message) : Exception(message);

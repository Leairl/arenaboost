using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ArenaBoost.Server.Data;

// Matchmaking: a monthly subscription, listed with the other services. Subscribers ask staff to find them arena
// partners from our player directory and set up a session, and get one live VOD review call with a pro each billing month.
// Staff answer every request by hand on Admin → Matchmaking.

public enum ArenaBracket
{
    TwoVsTwo,
    ThreeVsThree,
}

public enum MatchmakingKind
{
    // the member wants partners: staff find them players from the directory and set up a session
    Session,
    // the member sends a game recording, and one of our pros goes through it with them on a live call; one per billing month
    VodReview,
}

public enum MatchmakingStatus
{
    Open,
    // staff are on it
    InProgress,
    Done,
    // the member withdrew it, or staff closed it without doing it
    Cancelled,
}

// what a member asks staff for: partners for a session, or a VOD review
public class MatchmakingRequest
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public MatchmakingKind Kind { get; set; }
    // only on older requests: members write it in the details now
    public ArenaBracket? Bracket { get; set; }
    // the character it's for, as the member wrote it: name and realm, class and spec, current rating
    public string Character { get; set; } = "";
    // when they can play and what they're after, or what to look at in the VOD
    public string Details { get; set; } = "";
    // the recording (VOD reviews only)
    public string? VodUrl { get; set; }
    public MatchmakingStatus Status { get; set; }
    // staff's answer, shown to the member: the session's time and players, or the review call's time and what it covered
    public string? StaffReply { get; set; }
    public long? HandledById { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

// a member's monthly subscription (see MembershipService)
public class MatchmakingSubscription
{
    public long UserId { get; set; }
    public string? StripeCustomerId { get; set; }
    public string? StripeSubscriptionId { get; set; }
    // Stripe's status: active, trialing, past_due, canceled, unpaid, incomplete, ...
    public string Status { get; set; } = "";
    public DateTimeOffset? CurrentPeriodEnd { get; set; }
    public bool CancelAtPeriodEnd { get; set; }
    // the latest Checkout session started, so the return from Stripe can be confirmed without the webhook
    public string? LastCheckoutSessionId { get; set; }
    // the service policy the member agreed to before the latest Checkout (ServicePolicy.Version), when, and from where
    [Column("policy_version"), MaxLength(20)]
    public string? PolicyVersion { get; set; }
    [Column("policy_accepted_at")]
    public DateTimeOffset? PolicyAcceptedAt { get; set; }
    // the separate box for cancellation and refunds, and the monthly charge
    [Column("refund_terms_accepted_at")]
    public DateTimeOffset? RefundTermsAcceptedAt { get; set; }
    [Column("policy_accepted_ip"), MaxLength(64)]
    public string? PolicyAcceptedIp { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

// one row: what the subscription costs and whether it's on sale
public class MatchmakingSettings
{
    public int Id { get; set; }
    public bool OnSale { get; set; }
    public decimal MonthlyPrice { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

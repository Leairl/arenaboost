using ArenaBoost.Server.Services;
namespace ArenaBoost.Server.Data;

// LFG: players find arena partners. Players add their own characters and enter their ratings: current rating
// this season (CR) and the highest they ever reached (experience, XP). Nothing is checked with Blizzard.

public enum LfgBracket
{
    TwoVsTwo,
    ThreeVsThree,
}

public enum LfgRole
{
    Healer,
    Melee,
    Ranged,
    Tank,
}

// a character the player added, with the ratings they entered
public class LfgCharacter
{
    public long Id { get; set; }
    public long UserId { get; set; }
    // us, eu, kr or tw
    public string Region { get; set; } = "us";
    public string Name { get; set; } = "";
    // the realm as the player typed it, and its armory form ("Mal'Ganis" → "malganis")
    public string RealmSlug { get; set; } = "";
    public string RealmName { get; set; } = "";
    public string ClassName { get; set; } = "";
    // optional, so group members can add each other in game
    public string? BattleTag { get; set; }
    // current rating this season (CR); 0 when unrated
    public int Rating2v2 { get; set; }
    public int Rating3v3 { get; set; }
    // the highest rating the character ever reached (experience, XP); never below the current rating
    public int Best2v2 { get; set; }
    public int Best3v3 { get; set; }
    public DateTimeOffset RatingsUpdatedAt { get; set; }
    // false once the player removed it; the row stays for the groups it was in
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}

public enum LfgPostingStatus
{
    Active,
    Closed,
}

// "I play this spec on this character and want to play this bracket with these compositions"
public class LfgPosting
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public long CharacterId { get; set; }
    public LfgBracket Bracket { get; set; }
    public string Spec { get; set; } = "";
    public LfgRole Role { get; set; }
    // the compositions the player will queue in: the players they want beside them, as "Class:Spec" keys or
    // any-healer / any-dps, joined with + within a composition and | between them (see LfgCatalog.CheckComps)
    public string Comps { get; set; } = "";
    public string? Note { get; set; }
    public LfgPostingStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum LfgQueueStatus
{
    Queued,
    // in a group that's waiting for everyone to accept, or formed
    Matched,
    Left,
}

// a posting waiting in the queue for a group
public class LfgQueueEntry
{
    public long Id { get; set; }
    public long PostingId { get; set; }
    public long UserId { get; set; }
    public LfgBracket Bracket { get; set; }
    public string Region { get; set; } = "us";
    public LfgRole Role { get; set; }
    // the queued character's spec ("Class:Spec"), which the other players' partner lists must include
    public string SpecKey { get; set; } = "";
    // the rating matched on, from the ratings the player entered for the character
    public int Rating { get; set; }
    // the posting's compositions when queued
    public string Comps { get; set; } = "";
    // how far apart the group's ratings may be, as the player chose it (LfgQueueService.Ranges); a group forms only
    // within every member's range
    public int RatingRange { get; set; } = LfgQueueService.DefaultRange;
    public LfgQueueStatus Status { get; set; }
    public long? GroupId { get; set; }
    public DateTimeOffset QueuedAt { get; set; }
}

public enum LfgGroupStatus
{
    // matched; waiting for every member to accept
    Proposed,
    // everyone accepted
    Formed,
    // someone declined, didn't answer in time, or an admin closed it
    Disbanded,
}

public class LfgGroup
{
    public long Id { get; set; }
    public LfgBracket Bracket { get; set; }
    public string Region { get; set; } = "us";
    public LfgGroupStatus Status { get; set; }
    // the composition the group was matched on (an LfgComps key)
    public string Comp { get; set; } = "";
    // a Discord invite a member or an admin shared, and when the Discord group was set up
    public string? DiscordInviteUrl { get; set; }
    public DateTimeOffset? DiscordReadyAt { get; set; }
    public string? DiscordReadyBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? FormedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
}

public class LfgGroupMember
{
    public long Id { get; set; }
    public long GroupId { get; set; }
    public long EntryId { get; set; }
    public long UserId { get; set; }
    // the character as it was when matched
    public string CharacterName { get; set; } = "";
    public string RealmName { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string Spec { get; set; } = "";
    public LfgRole Role { get; set; }
    public int Rating { get; set; }
    public bool? Accepted { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
}

public class LfgGroupMessage
{
    public long Id { get; set; }
    public long GroupId { get; set; }
    public long? AuthorId { get; set; }
    public string AuthorName { get; set; } = "";
    // Member or Admin
    public string AuthorRole { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

// the monthly membership that opens the queue (see LfgPaywallService)
public class LfgSubscription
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
    public DateTimeOffset UpdatedAt { get; set; }
}

// one row: what the LFG membership costs and whether the queue needs it
public class LfgSettings
{
    public int Id { get; set; }
    public bool PaywallEnabled { get; set; }
    public decimal MonthlyPrice { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum MatchmakingKind
{
    // the member wants partners: staff find them players from the directory and set up a session
    Session,
    // the member sends a game recording for one of our pros to review; one per billing month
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

// what a Matchmaking member asks staff for: partners for a session, or a VOD review
public class MatchmakingRequest
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public MatchmakingKind Kind { get; set; }
    public LfgBracket Bracket { get; set; }
    // the member's character it's for; optional
    public long? CharacterId { get; set; }
    // when they can play and what they're after, or what to look at in the VOD
    public string Details { get; set; } = "";
    // the recording (VOD reviews only)
    public string? VodUrl { get; set; }
    public MatchmakingStatus Status { get; set; }
    // staff's answer, shown to the member: the session's time and players, or the pro's review
    public string? StaffReply { get; set; }
    public long? HandledById { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

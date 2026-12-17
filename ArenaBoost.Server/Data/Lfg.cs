using ArenaBoost.Server.Services;
namespace ArenaBoost.Server.Data;

// LFG: players find arena partners. Everything a posting says about a character comes from Blizzard's API for a
// character on the player's own linked Battle.net account, so it can't be made up.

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

// a site account's link to one Battle.net account; proves which characters the player owns
public class BattleNetLink
{
    public long UserId { get; set; }
    // the Battle.net account id ("sub"); one Battle.net account can be linked to only one site account
    public string BattleNetId { get; set; } = "";
    public string BattleTag { get; set; } = "";
    // us, eu, kr or tw
    public string Region { get; set; } = "us";
    public DateTimeOffset LinkedAt { get; set; }
}

// a character on a linked Battle.net account, with its PvP record as Blizzard reports it
public class LfgCharacter
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string Region { get; set; } = "us";
    // Blizzard's character id
    public long BlizzardId { get; set; }
    public string Name { get; set; } = "";
    public string RealmSlug { get; set; } = "";
    public string RealmName { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string? ActiveSpec { get; set; }
    public int Level { get; set; }
    public string? Faction { get; set; }
    // current-season ratings; 0 when unrated
    public int Rating2v2 { get; set; }
    public int Rating3v3 { get; set; }
    // Solo Shuffle rating per spec this season, as "Frost=2350;Fire=2100"
    public string ShuffleRatings { get; set; } = "";
    // the highest rating ever reached, from the rating achievements ("Three's Company: 2400" and so on)
    public int Best2v2 { get; set; }
    public int Best3v3 { get; set; }
    // how many seasons the character earned Gladiator, and its Rank 1 titles (season-named Gladiator/Legend titles)
    public int GladiatorCount { get; set; }
    public string RankOneTitles { get; set; } = "";
    // when the PvP record was last read from Blizzard; null until the first read
    public DateTimeOffset? PvpCheckedAt { get; set; }
    // false once the character is no longer on the linked Battle.net account
    public bool OnAccount { get; set; } = true;
    public DateTimeOffset LinkedAt { get; set; }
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
    // the rating matched on, taken from Blizzard when queued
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

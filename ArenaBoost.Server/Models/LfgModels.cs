using System.ComponentModel.DataAnnotations;
using ArenaBoost.Server.Data;

namespace ArenaBoost.Server.Models;

public class LfgCatalogDto
{
    public List<LfgClassDto> Classes { get; set; } = [];
    public List<LfgCompDto> Comps { get; set; } = [];
    public List<string> Regions { get; set; } = [];
    // how far apart the ratings in one group may be
    // the rating range a queue entry starts with, and the ones a player can pick
    public int DefaultRatingRange { get; set; }
    public List<int> RatingRanges { get; set; } = [];
    // the Matchmaking membership's monthly price; 0 when it isn't on sale
    public decimal MatchmakingPrice { get; set; }
}

public class LfgClassDto
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "";
    public List<LfgSpecDto> Specs { get; set; } = [];
}

public class LfgSpecDto
{
    // "Class:Spec", as partner lists name it
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public LfgRole Role { get; set; }
}

public class LfgCompDto
{
    public string Key { get; set; } = "";
    public LfgBracket Bracket { get; set; }
    public string Label { get; set; } = "";
    public List<LfgSlot> Slots { get; set; } = [];
}

// a character the player added, with the ratings they entered
public class LfgCharacterDto
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string RealmName { get; set; } = "";
    public string Region { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string? BattleTag { get; set; }
    // current rating this season (CR)
    public int Rating2v2 { get; set; }
    public int Rating3v3 { get; set; }
    // highest rating ever (XP)
    public int Best2v2 { get; set; }
    public int Best3v3 { get; set; }
    public DateTimeOffset RatingsUpdatedAt { get; set; }
    // link to the character's public armory page
    public string ArmoryUrl { get; set; } = "";
}

// adds a character (no Id) or changes one of the player's own
public class SaveLfgCharacterRequest
{
    public long? Id { get; set; }
    [Required, StringLength(12)]
    public string Name { get; set; } = "";
    [Required, StringLength(40)]
    public string Realm { get; set; } = "";
    [Required, StringLength(4)]
    public string Region { get; set; } = "us";
    [Required, StringLength(40)]
    public string ClassName { get; set; } = "";
    [StringLength(64)]
    public string? BattleTag { get; set; }
    public int Rating2v2 { get; set; }
    public int Rating3v3 { get; set; }
    public int Best2v2 { get; set; }
    public int Best3v3 { get; set; }
}

public class LfgPostingDto
{
    public long Id { get; set; }
    public LfgBracket Bracket { get; set; }
    public string Spec { get; set; } = "";
    public LfgRole Role { get; set; }
    // the compositions this player queues in: the players wanted beside them ("Class:Spec", any-healer, any-dps)
    public List<List<string>> Comps { get; set; } = [];
    public string? Note { get; set; }
    public LfgPostingStatus Status { get; set; }
    // the poster's profile picture; null when they haven't uploaded one
    public string? PictureUrl { get; set; }
    public LfgCharacterDto Character { get; set; } = new();
    // the rating the queue matches this posting on
    public int MatchRating { get; set; }
    public bool Mine { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public enum LfgBoardSort
{
    Newest,
    Rating,
}

public class LfgBoardDto
{
    public List<LfgPostingDto> Items { get; set; } = [];
    public int Total { get; set; }
    // players waiting in the queue right now, per bracket
    public int Queued2v2 { get; set; }
    public int Queued3v3 { get; set; }
}

public class LfgQueueEntryDto
{
    public long Id { get; set; }
    public long PostingId { get; set; }
    public LfgBracket Bracket { get; set; }
    public int Rating { get; set; }
    public int RatingRange { get; set; }
    public LfgQueueStatus Status { get; set; }
    public long? GroupId { get; set; }
    public LfgGroupStatus? GroupStatus { get; set; }
    public DateTimeOffset QueuedAt { get; set; }
}

public class LfgSubscriptionDto
{
    // whether the queue needs a membership at all, and what it costs a month
    public bool PaywallEnabled { get; set; }
    public decimal MonthlyPrice { get; set; }
    public bool Active { get; set; }
    public string? Status { get; set; }
    public DateTimeOffset? CurrentPeriodEnd { get; set; }
    public bool CancelAtPeriodEnd { get; set; }
    // admins can always queue
    public bool Exempt { get; set; }
}

public class LfgMeDto
{
    public List<LfgCharacterDto> Characters { get; set; } = [];
    public List<LfgPostingDto> Postings { get; set; } = [];
    public List<LfgQueueEntryDto> Queue { get; set; } = [];
    public LfgSubscriptionDto Subscription { get; set; } = new();
}

public class CreateLfgPostingRequest
{
    public long CharacterId { get; set; }
    public LfgBracket Bracket { get; set; }

    [Required, StringLength(40)]
    public string Spec { get; set; } = "";

    // the compositions you'll queue in: the players you want beside you ("Class:Spec", any-healer or any-dps).
    // 2v2: a healer lists one DPS, a DPS one healer; 3v3: a healer lists two DPS, a DPS a healer and a DPS
    [MinLength(1, ErrorMessage = "Add at least one composition.")]
    public List<List<string>> Comps { get; set; } = [];

    [StringLength(500)]
    public string? Note { get; set; }
}

// queues a posting; the rating range is optional (the default range when left out)
public class LfgQueueRequest
{
    public long Id { get; set; }
    public int? RatingRange { get; set; }
}

public class LfgQueueRangeRequest
{
    public long Id { get; set; }
    public int RatingRange { get; set; }
}

public class LfgIdRequest
{
    public long Id { get; set; }
}

public class LfgRespondRequest
{
    public long GroupId { get; set; }
    public bool Accept { get; set; }
}

public class LfgGroupMemberDto
{
    public string CharacterName { get; set; } = "";
    public string RealmName { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string Spec { get; set; } = "";
    public LfgRole Role { get; set; }
    public int Rating { get; set; }
    public bool? Accepted { get; set; }
    public bool IsMe { get; set; }
    // contact details, shown to the group once everyone has accepted, and to admins
    public string? DisplayName { get; set; }
    public string? DiscordId { get; set; }
    public string? BattleTag { get; set; }
}

public class LfgGroupDto
{
    public long Id { get; set; }
    public LfgBracket Bracket { get; set; }
    public string Region { get; set; } = "";
    public LfgGroupStatus Status { get; set; }
    public string CompLabel { get; set; } = "";
    public List<LfgGroupMemberDto> Members { get; set; } = [];
    public string? DiscordInviteUrl { get; set; }
    public DateTimeOffset? DiscordReadyAt { get; set; }
    public string? DiscordReadyBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? FormedAt { get; set; }
    // until when the members can accept a proposed group
    public DateTimeOffset? RespondBy { get; set; }
    public bool ViewerIsMember { get; set; }
}

public class LfgDiscordRequest
{
    public long GroupId { get; set; }

    // an invite to the group's Discord, such as https://discord.gg/abc123; empty to remove it
    [StringLength(200)]
    public string? InviteUrl { get; set; }

    // the Discord group is set up
    public bool Ready { get; set; }
}

public class LfgGroupMessageRequest
{
    public long GroupId { get; set; }

    [Required, StringLength(2000, MinimumLength = 1)]
    public string Body { get; set; } = "";
}

public class LfgSettingsDto
{
    public bool PaywallEnabled { get; set; }

    [Range(0, 1000)]
    public decimal MonthlyPrice { get; set; }

    // how many active members there are right now (read only)
    public int ActiveSubscribers { get; set; }
}

public class LfgAdminGroupsDto
{
    public List<LfgGroupDto> Groups { get; set; } = [];
}

public class LfgException(string message) : Exception(message);
public class LfgPaymentRequiredException() : Exception("The LFG queue is for members. Start a membership to queue.");


// Matchmaking: what a member asked staff for, and staff's answer
public class MatchmakingRequestDto
{
    public long Id { get; set; }
    public MatchmakingKind Kind { get; set; }
    public LfgBracket Bracket { get; set; }
    public LfgCharacterDto? Character { get; set; }
    public string Details { get; set; } = "";
    public string? VodUrl { get; set; }
    public MatchmakingStatus Status { get; set; }
    public string? StaffReply { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

// the member's requests, and how many VOD reviews they have left this billing month
public class MatchmakingDto
{
    public List<MatchmakingRequestDto> Requests { get; set; } = [];
    public bool Member { get; set; }
    public int VodReviewsLeft { get; set; }
    // when the VOD review allowance starts again (the membership's renewal date)
    public DateTimeOffset? ResetsAt { get; set; }
}

public class CreateMatchmakingRequest
{
    public MatchmakingKind Kind { get; set; }
    public LfgBracket Bracket { get; set; }
    public long? CharacterId { get; set; }

    [Required, StringLength(1000, MinimumLength = 5, ErrorMessage = "Tell us a little more (5 to 1000 characters).")]
    public string Details { get; set; } = "";

    [StringLength(300)]
    public string? VodUrl { get; set; }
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

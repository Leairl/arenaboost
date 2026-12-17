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

// a character on the player's linked Battle.net account, with what Blizzard says about its PvP
public class LfgCharacterDto
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string RealmName { get; set; } = "";
    public string Region { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string? ActiveSpec { get; set; }
    public int Level { get; set; }
    public string? Faction { get; set; }
    public int Rating2v2 { get; set; }
    public int Rating3v3 { get; set; }
    public Dictionary<string, int> ShuffleRatings { get; set; } = [];
    public int Best2v2 { get; set; }
    public int Best3v3 { get; set; }
    public int GladiatorCount { get; set; }
    public List<string> RankOneTitles { get; set; } = [];
    public DateTimeOffset? PvpCheckedAt { get; set; }
    public bool OnAccount { get; set; }
    // link to the character's public armory page
    public string ArmoryUrl { get; set; } = "";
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
    public bool BlizzardEnabled { get; set; }
    public string? BattleTag { get; set; }
    public string? Region { get; set; }
    public DateTimeOffset? LinkedAt { get; set; }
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

// development only (Blizzard:Fake): the LFG test tools on the LFG page
public class LfgDevStatusDto
{
    // false everywhere but development with Blizzard:Fake=true; the page hides the tools then
    public bool Enabled { get; set; }
    // the rating bands the test players wait in
    public List<int> Bands { get; set; } = [];
    // the made-up characters every account gets when it links Battle.net
    public List<LfgDevPersonaDto> Personas { get; set; } = [];
    // test players on the board and in the queue
    public List<LfgDevPlayerDto> Players { get; set; } = [];
}

public class LfgDevPersonaDto
{
    public string Name { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string Spec { get; set; } = "";
    public string Experience { get; set; } = "";
    public int Rating2v2 { get; set; }
    public int Rating3v3 { get; set; }
    public int Shuffle { get; set; }
    public int Best2v2 { get; set; }
    public int Best3v3 { get; set; }
}

public class LfgDevPlayerDto
{
    public string Character { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string Spec { get; set; } = "";
    public LfgRole Role { get; set; }
    public LfgBracket Bracket { get; set; }
    public int Rating { get; set; }
    public string State { get; set; } = "";
    public long? GroupId { get; set; }
}

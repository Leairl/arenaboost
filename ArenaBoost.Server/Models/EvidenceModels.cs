using System.ComponentModel.DataAnnotations;

namespace ArenaBoost.Server.Models;

// the coaching agreement as the customer sees it on the payment page
public class AgreementDto
{
    public string Version { get; set; } = "";
    // the text they'd sign now, or the text they signed
    public string Text { get; set; } = "";
    public string? SignedName { get; set; }
    public DateTimeOffset? SignedAt { get; set; }
    public string? TextSha256 { get; set; }
}

// what someone is about to order, to show them the agreement they'd sign with the payment
public class AgreementPreviewRequest
{
    public long ServiceId { get; set; }

    [Range(1, 50)]
    public int Hours { get; set; }

    // sets the price the agreement states
    [Range(0, 10000)]
    public int? CurrentRating { get; set; }

    [StringLength(300)]
    public string? CharacterUrl { get; set; }
}

// the signed agreement with its audit details, for admins
public class TicketAgreementDto
{
    public string Version { get; set; } = "";
    public string Text { get; set; } = "";
    public string TextSha256 { get; set; } = "";
    public string SignedName { get; set; } = "";
    public string? BillingName { get; set; }
    public bool SignedInToAccount { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
    public DateTimeOffset SignedAt { get; set; }
}

public class TicketSessionDto
{
    public long Id { get; set; }
    public string CoachName { get; set; } = "";
    public DateTimeOffset HeldAt { get; set; }
    public int Minutes { get; set; }
    public string Summary { get; set; } = "";
    // proof that it took place: screenshots on Imgur
    public string? CallScreenshotUrl { get; set; }
    public string? GameScreenshotUrl { get; set; }
    // the proof on sessions logged before the screenshots
    public string? VodUrl { get; set; }
    public string? DiscordUrl { get; set; }
    public string? DiscordLog { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateTimeOffset? QuestionedAt { get; set; }
    public string? QuestionNote { get; set; }
}

public class LogSessionRequest
{
    [Required]
    public string Reference { get; set; } = "";

    public DateTimeOffset HeldAt { get; set; }

    [Range(5, 600)]
    public int Minutes { get; set; }

    [Required, StringLength(1000, MinimumLength = 10)]
    public string Summary { get; set; } = "";

    // proof that it took place, as Imgur links
    // the Discord call, showing how long it lasted; always needed
    [StringLength(500)]
    public string? CallScreenshotUrl { get; set; }

    // the last game's win or loss; needed on hourly tickets
    [StringLength(500)]
    public string? GameScreenshotUrl { get; set; }
}

// the customer confirms a logged session, or says it didn't happen as logged
public class AnswerSessionRequest
{
    public Guid TrackingCode { get; set; }
    public long SessionId { get; set; }
    public bool Confirm { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }
}

public class TicketEventDto
{
    public DateTimeOffset At { get; set; }
    public string Kind { get; set; } = "";
    public string Detail { get; set; } = "";
    public string ActorRole { get; set; } = "";
    public string? ActorName { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
}

// everything kept about one ticket, for answering a chargeback
public class TicketEvidenceDto
{
    public AdminOrderDto Order { get; set; } = new();
    public string? BuyerEmail { get; set; }
    public TicketAgreementDto? Agreement { get; set; }
    public List<TicketSessionDto> Sessions { get; set; } = [];
    public List<TicketEventDto> Events { get; set; } = [];
    public List<TicketMessageDto> Messages { get; set; } = [];
}

public class TicketSessionsDto
{
    public List<TicketSessionDto> Sessions { get; set; } = [];
}

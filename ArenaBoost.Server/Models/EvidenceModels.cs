using System.ComponentModel.DataAnnotations;

namespace ArenaBoost.Server.Models;

// the coaching agreement as the customer sees it on their ticket page
public class AgreementDto
{
    public string Version { get; set; } = "";
    // the text they'd sign now, or the text they signed
    public string Text { get; set; } = "";
    // the agreement can be signed: the ticket is paid and not cancelled
    public bool CanSign { get; set; }
    // the cardholder name as initials and stars ("J*** S****"), when Stripe recorded one
    public string? BillingNameHint { get; set; }
    public string? SignedName { get; set; }
    public DateTimeOffset? SignedAt { get; set; }
    public string? TextSha256 { get; set; }
}

public class SignAgreementRequest
{
    public Guid TrackingCode { get; set; }

    [Required, StringLength(200, MinimumLength = 2)]
    public string FullName { get; set; } = "";

    // the "I have read and agree" box
    public bool Agree { get; set; }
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

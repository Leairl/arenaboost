using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ArenaBoost.Server.Data;

// The paper trail kept for every ticket, so a chargeback can be answered with records rather than memory:
// the signed agreement, a log of everything that happened on the ticket (who, when, from which IP),
// and the sessions the coach delivered, each one confirmable by the client.

// the coaching agreement the payer signed for one ticket: normally on the payment page, before paying. It counts once
// the ticket is paid and the name matches the payment (ConfirmedAt), and never changes after that
public class TicketAgreement
{
    public long OrderId { get; set; }
    public string Version { get; set; } = "";
    // the exact text shown and signed, and its SHA-256
    public string Text { get; set; } = "";
    public string TextSha256 { get; set; } = "";
    // the name the signer typed, and the cardholder name Stripe had for the payment (null when paid outside Stripe)
    public string SignedName { get; set; } = "";
    public string? BillingName { get; set; }
    // signed in, or with the tracking code only
    public long? SignedByUserId { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
    public DateTimeOffset SignedAt { get; set; }
    // null while the ticket is unpaid
    [Column("confirmed_at")]
    public DateTimeOffset? ConfirmedAt { get; set; }
}

// one thing that happened on a ticket
public class TicketEvent
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    // see TicketEventKinds
    public string Kind { get; set; } = "";
    public string Detail { get; set; } = "";
    // Customer, Coach, Admin, Advertiser, Stripe, System
    public string ActorRole { get; set; } = "";
    public long? ActorUserId { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
    public DateTimeOffset At { get; set; }
}

public static class TicketEventKinds
{
    public const string Placed = "placed";
    public const string Viewed = "viewed";
    public const string CheckoutStarted = "checkout_started";
    public const string PaymentProcessing = "payment_processing";
    public const string PaymentFailed = "payment_failed";
    public const string Paid = "paid";
    public const string AgreementSigned = "agreement_signed";
    public const string AgreementConfirmed = "agreement_confirmed";
    public const string CoachApproved = "coach_approved";
    public const string CoachRemoved = "coach_removed";
    public const string DiscordReady = "discord_ready";
    public const string SessionLogged = "session_logged";
    public const string SessionConfirmed = "session_confirmed";
    public const string SessionQuestioned = "session_questioned";
    public const string CoachFinished = "coach_finished";
    public const string StatusChanged = "status_changed";
    public const string Completed = "completed";
    public const string PayoutSent = "payout_sent";
    public const string PayoutSettled = "payout_settled";
    public const string RefundRequested = "refund_requested";
    public const string Refunded = "refunded";
    public const string RefundDeclined = "refund_declined";
    public const string Dispute = "dispute";
    public const string EvidencePrepared = "dispute_evidence_prepared";
}

// a session the coach says took place; the client confirms it (or says it didn't happen) on their ticket page
public class TicketSession
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public long CoachId { get; set; }
    // the other coach on the ticket at the time: in 3v3 one log covers both
    [Column("other_coach_id")]
    public long? OtherCoachId { get; set; }
    // when the session took place, and how long it was
    public DateTimeOffset HeldAt { get; set; }
    public int Minutes { get; set; }
    // what was covered; also rating before/after when it applies
    public string Summary { get; set; } = "";
    // proof that it took place, as Imgur links: the Discord call with how long it lasted, and the last game's win or loss
    // (null when no game was played)
    [Column("call_screenshot_url"), MaxLength(500)]
    public string? CallScreenshotUrl { get; set; }
    [Column("game_screenshot_url"), MaxLength(500)]
    public string? GameScreenshotUrl { get; set; }
    // the proof on sessions logged before the screenshots: a recording, a Discord link, or a pasted chat or call log.
    // The oldest sessions may have none
    [Column("vod_url"), MaxLength(500)]
    public string? VodUrl { get; set; }
    [Column("discord_url"), MaxLength(500)]
    public string? DiscordUrl { get; set; }
    [Column("discord_log"), MaxLength(8000)]
    public string? DiscordLog { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    // the client said this session didn't happen as logged, with their note
    public DateTimeOffset? QuestionedAt { get; set; }
    public string? QuestionNote { get; set; }
}

namespace ArenaBoost.Server.Data;

// The paper trail kept for every ticket, so a chargeback can be answered with records rather than memory:
// the signed agreement, a log of everything that happened on the ticket (who, when, from which IP),
// and the sessions the coach delivered, each one confirmable by the client.

// the coaching agreement the payer signed for one ticket; written once, never changed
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
    public const string AgreementRefused = "agreement_name_mismatch";
    public const string CoachApproved = "coach_approved";
    public const string DiscordReady = "discord_ready";
    public const string SessionLogged = "session_logged";
    public const string SessionConfirmed = "session_confirmed";
    public const string SessionQuestioned = "session_questioned";
    public const string CoachFinished = "coach_finished";
    public const string StatusChanged = "status_changed";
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
    // when the session took place, and how long it was
    public DateTimeOffset HeldAt { get; set; }
    public int Minutes { get; set; }
    // what was covered; also rating before/after when it applies
    public string Summary { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    // the client said this session didn't happen as logged, with their note
    public DateTimeOffset? QuestionedAt { get; set; }
    public string? QuestionNote { get; set; }
}

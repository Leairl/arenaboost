namespace ArenaBoost.Server.Data;

public enum PayoutRole
{
    Coach,
    // was taken off the ticket; paid for the hours they'd done
    FormerCoach,
    // the advertiser. Anything sent to Stripe says "referrer"
    Referrer,
}

public enum PayoutStatus
{
    // to be sent: right after completion, or once the person finishes setting up Stripe
    Pending,
    // one worker has claimed it and is asking Stripe; the claim keeps anyone else from sending it too
    Processing,
    Paid,
    // an admin paid them some other way
    PaidOutside,
}

// one person's part of a completed ticket, sent to their Stripe account as one transfer. The amount is fixed when the
// admin completes the ticket, before any money moves.
public class TicketPayout
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public long RecipientId { get; set; }
    public PayoutRole Role { get; set; }
    // the coach place it's for (1 or 2); 0 for the referrer
    public int Slot { get; set; }
    public long AmountCents { get; set; }
    public PayoutStatus Status { get; set; }
    public string? StripeTransferId { get; set; }
    // part of the idempotency key; goes up only after Stripe definitely refused a transfer, never after a timeout
    public int KeyVersion { get; set; } = 1;
    public int Attempts { get; set; }
    // when it was claimed; a claim that's been open for long was cut off (restart, lost connection) and can be taken over
    public DateTimeOffset? ClaimedAt { get; set; }
    // why it hasn't been paid yet, in words for an admin
    public string? LastError { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    // the admin who marked it paid outside Stripe
    public long? SettledById { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

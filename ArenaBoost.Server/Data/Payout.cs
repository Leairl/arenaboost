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
    // to be sent: right after completion, or once the person can be paid
    Pending,
    // claimed by one worker, so nobody else sends it too; with PayPal, also while the money is on its way
    Processing,
    Paid,
    // an admin paid them some other way
    PaidOutside,
    // the owner's own part of a ticket paid with PayPal: it's already in the business account, so nothing is sent
    KeptInBusiness,
}

// where a person gets their part of a ticket the customer paid with PayPal or Venmo
public enum PayPalPayoutWallet
{
    PayPal,
    Venmo,
}

// one person's part of a completed ticket, sent the way the customer paid: a transfer to their Stripe account, or a
// payout to their PayPal or Venmo. The amount is fixed when the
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
    // PayPal answers later, so a payout it accepted stays Processing until the batch says the money arrived
    public string? PayPalBatchId { get; set; }
    // PayPal's id for the finished payout
    public string? PayPalPayoutId { get; set; }
    // where this one was sent, whatever the person changes afterwards
    public PayPalPayoutWallet? PayPalWallet { get; set; }
    public string? PayPalSendTo { get; set; }
    // when PayPal was first asked with the current key. It recognises a key for 30 days
    public DateTimeOffset? PayPalTriedAt { get; set; }
    // PayPal couldn't deliver it: no more tries until an admin presses Retry or the person changes where it goes
    public bool Stopped { get; set; }
    // part of the idempotency key; goes up only after a definite no, never after a timeout
    public int KeyVersion { get; set; } = 1;
    public int Attempts { get; set; }
    // when it was claimed; a claim that's been open for long was cut off (restart, lost connection) and can be taken over
    public DateTimeOffset? ClaimedAt { get; set; }
    // why it hasn't been paid yet, in words for an admin
    public string? LastError { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    // the admin who marked it paid another way
    public long? SettledById { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

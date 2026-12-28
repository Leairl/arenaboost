namespace ArenaBoost.Server.Data;

public enum OrderStatus
{
    // placed, waiting for the customer to pay through Stripe
    AwaitingPayment,
    // paid, waiting for a booster
    Open,
    InProgress,
    Completed,
    Cancelled,
}

// a ticket: a customer's request for a service
public class Order
{
    public long Id { get; set; }
    // secret code the customer uses to look up, pay for and message on the ticket; never expose the sequential Id
    public Guid TrackingCode { get; set; }
    // short public id shown to boosters and staff; it grants nothing by itself
    public string Reference { get; set; } = "";
    public long ServiceId { get; set; }
    // the buyer who filed it; null when an advertiser filed it for a customer who isn't on the site
    public long? BuyerId { get; set; }
    // the advertiser who filed it or referred the buyer; earns AdvertiserEarning
    public long? AdvertiserId { get; set; }
    // the booster an admin approved; earns BoosterEarning
    public long? BoosterId { get; set; }
    // how many coaches the ticket needs: 2 for 3v3 hourly coaching, otherwise 1. It stays Open until it has them all
    public int CoachCount { get; set; } = 1;
    // the other coach on a ticket for two; each earns half of BoosterEarning (see CoachPay)
    public long? SecondCoachId { get; set; }
    public bool HasAllCoaches => BoosterId is not null && (CoachCount < 2 || SecondCoachId is not null);
    public List<long> CoachIds => new[] { BoosterId, SecondCoachId }.OfType<long>().ToList();
    public bool HasCoach(long userId) => BoosterId == userId || SecondCoachId == userId;
    public string CustomerName { get; set; } = "";
    public string DiscordId { get; set; } = "";
    // link to the character to boost, such as an armory page
    public string CharacterUrl { get; set; } = "";
    public int CurrentRating { get; set; }
    // 0 unless it's a guaranteed-rating ticket
    public int TargetRating { get; set; }
    // hourly and VOD review tickets only
    public int? Hours { get; set; }
    // a pilot: a coach plays on the customer's account to earn a title; fixed price, no hours or target rating
    public bool IsPilot { get; set; }
    // the customer plays alongside our coaches until they earn a title; fixed price, no hours or target rating
    public bool IsTitle => !IsCustom && !IsPilot && Hours is null && TargetRating == 0;
    // custom tickets only: what was agreed, in the words the customer and Stripe see
    // sold on a target rating, a title or a pilot, which we no longer sell; judged by the ticket itself, whatever its service says now
    public bool IsRetiredSale => !IsCustom && (IsPilot || IsTitle || TargetRating > 0);
    public string? CustomTitle { get; set; }
    public string? CustomDescription { get; set; }
    // an admin opened it for a customer at a price they set; that admin is its coach (BoosterId) and earns all of it
    public bool IsCustom => CustomTitle is not null;
    // the time guarantee the ticket was sold with: the target within this many hours of play, or a full refund
    public decimal? GuaranteedHours { get; set; }
    // when whoever opened a pilot ticket accepted that it means account sharing, and its risks
    public DateTimeOffset? AccountSharingAcceptedAt { get; set; }
    // what the customer pays, after any discount
    public decimal QuotedPrice { get; set; }
    // the price before the discount, and the discount in percent (0 when none)
    public decimal ListPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    // the split of QuotedPrice, fixed when the ticket is placed
    public decimal AdvertiserEarning { get; set; }
    // the coaches' share, all of them together
    public decimal BoosterEarning { get; set; }
    // the site's share (Earnings:SiteCutPercent when placed)
    public decimal SiteEarning { get; set; }
    public OrderStatus Status { get; set; }
    public string? Notes { get; set; }
    // the latest Stripe Checkout session started for this order
    public string? StripeCheckoutSessionId { get; set; }
    public string? StripePaymentIntentId { get; set; }
    // the PayPal order the customer last approved, and the payment taken for it (PayPal or Venmo)
    public string? PayPalOrderId { get; set; }
    public string? PayPalCaptureId { get; set; }
    // PayPal is taking the money right now, or still reviewing it; set together with PaymentProcessingAt
    public DateTimeOffset? PayPalClaimedAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    // the payment's real figures from Stripe, in cents, stored when the ticket is completed and before anyone is paid;
    // the payouts (TicketPayout) split NetCents less PayoutRefundedCents
    public long? GrossCents { get; set; }
    public long? StripeFeeCents { get; set; }
    public long? NetCents { get; set; }
    // what the customer had been refunded when the split was made
    public long? PayoutRefundedCents { get; set; }
    public string? StripeChargeId { get; set; }
    public string? StripeTransferGroup { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    // what Stripe recorded about the payment, kept as chargeback evidence: cardholder, method, card, 3D Secure
    public string? BillingName { get; set; }
    public string? BillingEmail { get; set; }
    // card, us_bank_account, ...
    public string? PaymentMethodType { get; set; }
    public string? CardBrand { get; set; }
    // last 4 digits of the card or bank account
    public string? PaymentLast4 { get; set; }
    public string? CardCountry { get; set; }
    // Stripe's 3D Secure result: authenticated, attempt_acknowledged, ... (null when 3DS didn't run)
    public string? ThreeDSecureResult { get; set; }
    // a bank payment was made and is clearing (ACH takes a few business days); cleared when it succeeds or fails
    public DateTimeOffset? PaymentProcessingAt { get; set; }
    // the latest chargeback on this ticket's payment
    public string? DisputeId { get; set; }
    // warning_needs_response, needs_response, under_review, won, lost, ...
    public string? DisputeStatus { get; set; }
    public string? DisputeReason { get; set; }
    public decimal? DisputeAmount { get; set; }
    public DateTimeOffset? DisputedAt { get; set; }
    // the last day to send evidence to Stripe
    public DateTimeOffset? DisputeEvidenceDueBy { get; set; }
    // money given back through Stripe so far (several partial refunds add up), and the latest refund
    public decimal RefundedAmount { get; set; }
    public DateTimeOffset? RefundedAt { get; set; }
    public string? StripeRefundId { get; set; }
    // the customer's latest refund request: they give a reason, an admin refunds through Stripe or declines with a reply
    public RefundRequestStatus? RefundRequestStatus { get; set; }
    public string? RefundRequestReason { get; set; }
    public DateTimeOffset? RefundRequestedAt { get; set; }
    public DateTimeOffset? RefundRequestDecidedAt { get; set; }
    public string? RefundRequestReply { get; set; }
    // an admin removed it from the ticket list; its records stay, and it can be put back
    public DateTimeOffset? RemovedAt { get; set; }
    // when an admin set up the Discord group chat for the customer and booster
    public DateTimeOffset? DiscordGroupReadyAt { get; set; }
    // the coach says the work is done; an admin confirms it by moving the ticket to Completed
    public DateTimeOffset? CoachFinishedAt { get; set; }
    // the private channel the bot made for this ticket, if it made one
    public string? DiscordChannelId { get; set; }
    // the service policy the payer agreed to at checkout (ServicePolicy.Version) and when
    public string? PolicyVersion { get; set; }
    public DateTimeOffset? PolicyAcceptedAt { get; set; }
    // the separate box for cancellation and refunds; null on tickets paid when one box covered both
    public DateTimeOffset? RefundTermsAcceptedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

// a message on a ticket between the customer, the advertiser and admins
public class TicketMessage
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    // null when the customer wrote it with the tracking code, without an account
    public long? AuthorId { get; set; }
    public string AuthorName { get; set; } = "";
    // Customer, Advertiser, Admin, ...
    public string AuthorRole { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

// how far one user has read a ticket's messages; anything newer from the other side counts as new for them
public class TicketMessageRead
{
    public long OrderId { get; set; }
    public long UserId { get; set; }
    public DateTimeOffset LastReadAt { get; set; }
}

public enum RefundRequestStatus
{
    // waiting for an admin
    Pending,
    // an admin gave money back (all or part of what was asked)
    Refunded,
    // an admin said no, with a reply the customer sees
    Declined,
}

public enum TicketRequestStatus
{
    Pending,
    Approved,
    Declined,
}

// a booster asking to take an open ticket; an admin approves one
public class TicketRequest
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public long BoosterId { get; set; }
    public TicketRequestStatus Status { get; set; }
    public long? DecidedById { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

using System.ComponentModel.DataAnnotations;
using ArenaBoost.Server.Data;

namespace ArenaBoost.Server.Models;

public class PlaceOrderRequest
{
    public long ServiceId { get; set; }

    // hourly and VOD review services: how many hours
    [Range(1, 50)]
    public int? Hours { get; set; }

    // required for hourly services priced by rating; 0 for a player without one
    [Range(0, 10000)]
    public int? CurrentRating { get; set; }

    // so admins can add the customer to a Discord group with the coach
    [Required, StringLength(120, MinimumLength = 2)]
    public string DiscordId { get; set; } = "";

    // link to the customer's character, such as its armory page; account logins are never stored on the site
    [Required, StringLength(300)]
    public string CharacterUrl { get; set; } = "";

    // only for tickets an advertiser opens for a customer; buyers' tickets use their display name
    [StringLength(80)]
    public string? CustomerName { get; set; }

    [StringLength(1000)]
    public string? Notes { get; set; }
}

// an admin opening a ticket for work agreed with a customer, at a price they set
public class PlaceCustomOrderRequest
{
    [Required, StringLength(80, MinimumLength = 1)]
    public string CustomerName { get; set; } = "";

    [Required, StringLength(120, MinimumLength = 2)]
    public string DiscordId { get; set; } = "";

    [StringLength(300)]
    public string? CharacterUrl { get; set; }

    // what the customer is buying: shown on the ticket, in Stripe Checkout and on the receipt
    [Required, StringLength(100, MinimumLength = 3)]
    public string Title { get; set; } = "";

    [Required, StringLength(500, MinimumLength = 20)]
    public string Description { get; set; } = "";

    [Range(1, 10000)]
    public decimal Price { get; set; }

    [StringLength(1000)]
    public string? Notes { get; set; }
}

// what anyone with the tracking code sees; leaves out contact details and earnings
public class OrderStatusDto
{
    public Guid TrackingCode { get; set; }
    public string Reference { get; set; } = "";
    public string ServiceName { get; set; } = "";
    public string Game { get; set; } = "";
    public ServiceKind ServiceKind { get; set; }
    public int CurrentRating { get; set; }
    public int TargetRating { get; set; }
    public int? Hours { get; set; }
    public bool IsPilot { get; set; }
    // a custom ticket: ServiceName is its title, and this is what was agreed
    public bool IsCustom { get; set; }
    public string? CustomTitle { get; set; }
    public string? CustomDescription { get; set; }
    // the target within this many hours of play, or a full refund; null without a time guarantee
    public decimal? GuaranteedHours { get; set; }
    public string CharacterUrl { get; set; } = "";
    public decimal QuotedPrice { get; set; }
    // before the returning-customer discount; equal to QuotedPrice when there was none
    public decimal ListPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public OrderStatus Status { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    // given back through Stripe so far
    public decimal RefundedAmount { get; set; }
    public DateTimeOffset? RefundedAt { get; set; }
    // the customer's latest refund request, if any, and the admin's answer
    public RefundRequestStatus? RefundRequestStatus { get; set; }
    public string? RefundRequestReason { get; set; }
    public DateTimeOffset? RefundRequestedAt { get; set; }
    public DateTimeOffset? RefundRequestDecidedAt { get; set; }
    public string? RefundRequestReply { get; set; }
    // the service policy version agreed to at checkout, and when
    public string? PolicyVersion { get; set; }
    public DateTimeOffset? PolicyAcceptedAt { get; set; }
    public DateTimeOffset? RefundTermsAcceptedAt { get; set; }
    // a bank payment is clearing (it takes a few business days); don't offer to pay again meanwhile
    public bool PaymentProcessing { get; set; }
    // the payment under way is PayPal's
    public bool PayPalPending { get; set; }
    // the price is at or over Stripe:LargeOrderAmount, so it's paid by bank (non-card) rather than by card
    public bool PayByBank { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    // messages the viewer hasn't seen yet, from the people they're waiting on; only filled in ticket lists
    public int UnreadMessages { get; set; }
}

// a ticket in an advertiser's list
public class AdvertisedTicketDto : OrderStatusDto
{
    public string CustomerName { get; set; } = "";
    public string DiscordId { get; set; } = "";
    // true when the advertiser opened it; false when a buyer they referred did
    public bool OpenedByAdvertiser { get; set; }
    // null without the earnings.view permission
    public decimal? Earning { get; set; }
}

// an open ticket on the booster board; no tracking code or customer contact details
public class BoardTicketDto
{
    public string Reference { get; set; } = "";
    public string ServiceName { get; set; } = "";
    public string Game { get; set; } = "";
    public ServiceKind ServiceKind { get; set; }
    public int CurrentRating { get; set; }
    public int TargetRating { get; set; }
    public int? Hours { get; set; }
    public bool IsPilot { get; set; }
    // a custom ticket: ServiceName is its title, and this is what was agreed
    public bool IsCustom { get; set; }
    public string? CustomTitle { get; set; }
    public string? CustomDescription { get; set; }
    // the target within this many hours of play, or a full refund; null without a time guarantee
    public decimal? GuaranteedHours { get; set; }
    public string CharacterUrl { get; set; } = "";
    public string? Notes { get; set; }
    // null without the earnings.view permission
    public decimal? Earning { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    // 2 when it takes two coaches
    public int CoachCount { get; set; } = 1;
    // sessions already held with a coach who left it (open tickets only)
    public int MinutesHeld { get; set; }
    // this booster's request for it, if any
    public TicketRequestStatus? MyRequest { get; set; }
}

// a ticket a booster is assigned to
public class BoosterJobDto : BoardTicketDto
{
    public OrderStatus Status { get; set; }
    public DateTimeOffset? DiscordGroupReadyAt { get; set; }
    // when this coach marked the job finished; an admin still has to confirm it
    public DateTimeOffset? CoachFinishedAt { get; set; }
    // messages from the customer or admins this coach hasn't seen yet
    public int UnreadMessages { get; set; }
}

public class EarningsDto
{
    // completed tickets
    public decimal Earned { get; set; }
    // paid tickets that aren't completed yet
    public decimal Pending { get; set; }
}

public class AdvertiserDashboardDto
{
    // share /signup?ref=<code>; buyers who sign up through it are credited to you
    public string ReferralCode { get; set; } = "";
    public List<AdvertisedTicketDto> Tickets { get; set; } = [];
    public EarningsDto? Earnings { get; set; }
}

public class PastJobDto
{
    public string Reference { get; set; } = "";
    public string ServiceName { get; set; } = "";
    public int Minutes { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset RemovedAt { get; set; }
}

public class BoosterJobsDto
{
    public List<BoosterJobDto> Jobs { get; set; } = [];
    // tickets they were taken off partway, paid for the hours they did; null without the earnings.view permission
    public List<PastJobDto>? PastJobs { get; set; }
    public EarningsDto? Earnings { get; set; }
}

public class TicketMessageDto
{
    public string AuthorName { get; set; } = "";
    public string AuthorRole { get; set; } = "";
    public string Body { get; set; } = "";
    public bool Mine { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class PostMessageRequest
{
    public Guid TrackingCode { get; set; }

    [Required, StringLength(2000, MinimumLength = 1)]
    public string Body { get; set; } = "";
}

// a coach writing on a ticket they're assigned to; coaches know the reference, not the tracking code
public class PostJobMessageRequest
{
    [Required, StringLength(12)]
    public string Reference { get; set; } = "";

    [Required, StringLength(2000, MinimumLength = 1)]
    public string Body { get; set; } = "";
}

// the customer asking for their money back, from the ticket page
public class RequestRefundRequest
{
    public Guid TrackingCode { get; set; }

    [Required, StringLength(1000, MinimumLength = 10, ErrorMessage = "Tell us in a sentence or two why you'd like a refund.")]
    public string Reason { get; set; } = "";
}

public class RequestTicketRequest
{
    [Required, StringLength(12)]
    public string Reference { get; set; } = "";
}

public class StartCheckoutRequest
{
    public Guid TrackingCode { get; set; }

    // the two ticked boxes: the service policy, and the cancellation and refund policy
    public bool AcceptPolicy { get; set; }
    public bool AcceptRefunds { get; set; }

    // the coaching agreement: the full name typed to sign it, and the SHA-256 of the text that was shown
    [StringLength(200)]
    public string? SignedName { get; set; }
    [StringLength(64)]
    public string? AgreementSha256 { get; set; }
}

// ClientId is null while PayPal is off
public class PayPalConfigDto
{
    public string? ClientId { get; set; }
    public bool Sandbox { get; set; }
    // tickets at or over this price are paid by bank instead; null when there's no limit
    public decimal? PriceLimit { get; set; }
}

public class PayPalOrderDto
{
    public string OrderId { get; set; } = "";
}

public class CapturePayPalRequest
{
    public Guid TrackingCode { get; set; }
    [Required, StringLength(64)]
    public string OrderId { get; set; } = "";
}

public class PayPalResultDto
{
    // PayPal refused the card or account they picked; they can pick another in the same window
    public bool TryAnotherMethod { get; set; }
}

public class CheckoutDto
{
    public string Url { get; set; } = "";
}

// a request that is well-formed but breaks a business rule, returned as 400
public class OrderValidationException(string message) : Exception(message);

public class OrderNotFoundException() : Exception("Order not found.");

// the signed-in user may not do this to this ticket, returned as 403
public class TicketForbiddenException() : Exception("You can't do that on this ticket.");

// Stripe keys aren't configured, returned as 503
public class PaymentUnavailableException() : Exception("Online payment isn't available right now. Please try again later.");

// the returning-customer discount the signed-in buyer would get on a new ticket
public class DiscountDto
{
    public decimal Percent { get; set; }
}

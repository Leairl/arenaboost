using System.ComponentModel.DataAnnotations;
using ArenaBoost.Server.Data;

namespace ArenaBoost.Server.Models;

// the fields an admin edits on a service
public class ServiceInput
{
    [Required, StringLength(80, MinimumLength = 1)]
    public string Game { get; set; } = "";

    [Required, StringLength(120, MinimumLength = 1)]
    public string Name { get; set; } = "";

    [StringLength(2000)]
    public string Description { get; set; } = "";

    public ServiceKind Kind { get; set; }

    [Range(0, 10000)]
    public int MinRating { get; set; }

    [Range(0, 10000)]
    public int MaxRating { get; set; }

    // GuaranteedRating: the price bands, lowest first; they set the service's min and max rating
    public List<RatingBracket> RatingBrackets { get; set; } = [];

    [Range(0, 10000)]
    public decimal PricePerHour { get; set; }

    // hourly services: the price from this rating up; leave both empty for one price
    [Range(1, 10000)]
    public int? HighRating { get; set; }

    [Range(0.01, 10000)]
    public decimal? HighRatingPricePerHour { get; set; }

    // pilot and title services: the whole price
    [Range(0, 100000)]
    public decimal FixedPrice { get; set; }

    public bool IsActive { get; set; }
}

// everything an admin sees about a ticket
public class AdminOrderDto : OrderStatusDto
{
    public string CustomerName { get; set; } = "";
    public string DiscordId { get; set; } = "";
    public string? Notes { get; set; }
    public string? StripePaymentIntentId { get; set; }
    // set when it was paid with PayPal or Venmo: Stripe can't pay its coaches
    public string? PayPalCaptureId { get; set; }
    // set while it's removed from the ticket list
    public DateTimeOffset? RemovedAt { get; set; }
    // the payment in the Stripe dashboard
    public string? StripePaymentUrl { get; set; }
    public string? BuyerName { get; set; }
    public string? AdvertiserName { get; set; }
    // both names on a ticket with two coaches ("A & B")
    public string? BoosterName { get; set; }
    public string? BoosterDiscordId { get; set; }
    public decimal AdvertiserEarning { get; set; }
    public decimal BoosterEarning { get; set; }
    public decimal SiteEarning { get; set; }
    public DateTimeOffset? DiscordGroupReadyAt { get; set; }
    // the bot's channel for this ticket in Discord
    public string? DiscordChannelUrl { get; set; }
    // the coach marked the job finished and it's waiting for an admin to complete it
    public DateTimeOffset? CoachFinishedAt { get; set; }
    public List<TicketRequestDto> Requests { get; set; } = [];
    // how many coaches it needs, who's on it, and who was taken off it
    public int CoachCount { get; set; } = 1;
    public List<TicketCoachDto> Coaches { get; set; } = [];
    public List<FormerCoachDto> FormerCoaches { get; set; } = [];
    // the coaching agreement: a coach can only be approved once it's signed
    public DateTimeOffset? AgreementSignedAt { get; set; }
    public string? AgreementSignedName { get; set; }
    // what Stripe recorded about the payment
    public string? BillingName { get; set; }
    public string? BillingEmail { get; set; }
    public string? PaymentMethodType { get; set; }
    public string? CardBrand { get; set; }
    public string? PaymentLast4 { get; set; }
    public string? CardCountry { get; set; }
    public string? ThreeDSecureResult { get; set; }
    // a chargeback on the payment
    public string? DisputeStatus { get; set; }
    public string? DisputeReason { get; set; }
    public decimal? DisputeAmount { get; set; }
    public DateTimeOffset? DisputedAt { get; set; }
    public DateTimeOffset? DisputeEvidenceDueBy { get; set; }
    public string? DisputeUrl { get; set; }
    // paid through Stripe, so completing it pays the coaches (CompleteOrder); otherwise it's completed by its status
    public bool PaysOut { get; set; }
    // what has to happen before it can be completed; null when it's ready (or nothing to complete)
    public string? CompleteBlocker { get; set; }
    // the split, once completed
    public TicketMoneyDto? Money { get; set; }
    public List<AdminPayoutDto> Payouts { get; set; } = [];
}

// a coach on a ticket, and what they earn from it
public class TicketCoachDto
{
    public long CoachId { get; set; }
    public string Name { get; set; } = "";
    public string? DiscordId { get; set; }
    // when they finish the ticket
    public decimal Share { get; set; }
    // logged so far, without sessions the customer said didn't happen
    public int MinutesHeld { get; set; }
    // what those minutes are worth, which is what they get if they're taken off now; null when it isn't sold by the hour
    public decimal? CompletedPay { get; set; }
    // whether Stripe can pay them
    public bool PayoutsReady { get; set; }
}

public class FormerCoachDto
{
    public string Name { get; set; } = "";
    public int Minutes { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset RemovedAt { get; set; }
}

public class TicketRequestDto
{
    public long Id { get; set; }
    public string BoosterName { get; set; } = "";
    public string? BoosterDiscordId { get; set; }
    public TicketRequestStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class SetOrderStatusRequest
{
    public Guid TrackingCode { get; set; }
    public OrderStatus Status { get; set; }
}

public class TicketActionRequest
{
    public Guid TrackingCode { get; set; }
}

public class RemoveCoachRequest
{
    public Guid TrackingCode { get; set; }
    public long CoachId { get; set; }
    // what they get for the work they did; only for tickets that aren't sold by the hour, where it can't be worked out
    [Range(0, 100000)]
    public decimal? Amount { get; set; }
    // kept on the ticket's record; the customer and the coach aren't shown it
    [Required, StringLength(300, MinimumLength = 3)]
    public string Reason { get; set; } = "";
}

public class DecideRequestRequest
{
    public long RequestId { get; set; }
    public bool Approve { get; set; }
}

public class UserDto
{
    public long Id { get; set; }
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? DiscordId { get; set; }
    public string Role { get; set; } = "";
    public string? ReferredBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class SetUserRoleRequest
{
    public long UserId { get; set; }

    [Required]
    public string Role { get; set; } = "";
}

public class PermissionDto
{
    public string Name { get; set; } = "";
    public string Group { get; set; } = "";
    public string Description { get; set; } = "";
}

public class RoleDto
{
    public string Name { get; set; } = "";
    // Admin can't be edited; it always has every permission
    public bool Editable { get; set; }
    public List<string> Permissions { get; set; } = [];
}

public class RolesDto
{
    public List<PermissionDto> Permissions { get; set; } = [];
    public List<RoleDto> Roles { get; set; } = [];
}

public class SetRolePermissionsRequest
{
    [Required]
    public string Role { get; set; } = "";
    public List<string> Permissions { get; set; } = [];
}

public class RefundOrderRequest
{
    public Guid TrackingCode { get; set; }
    // in dollars; at most what's left after earlier refunds
    [System.ComponentModel.DataAnnotations.Range(0.01, 100000)]
    public decimal Amount { get; set; }
    // also move the ticket to Cancelled
    public bool Cancel { get; set; }
}

// an admin saying no to a refund request; the reply is shown to the customer
public class DeclineRefundRequest
{
    public Guid TrackingCode { get; set; }

    [Required, StringLength(1000, MinimumLength = 1)]
    public string Reply { get; set; } = "";
}

public enum TicketSort
{
    // newest first
    Newest,
    PriceHighest,
    PriceLowest,
}

// one page of tickets; Total counts every ticket that matches, not just this page
public class AdminOrderPageDto
{
    public List<AdminOrderDto> Items { get; set; } = [];
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

// counts per status and money totals over every ticket that matches the filter
public class AdminOrderSummaryDto
{
    public Dictionary<OrderStatus, int> Counts { get; set; } = [];
    // over paid tickets that aren't cancelled
    public decimal PaidRevenue { get; set; }
    public decimal CoachEarnings { get; set; }
    public decimal AdvertiserEarnings { get; set; }
    public decimal SiteEarnings { get; set; }
    public decimal Refunded { get; set; }
    // tickets of this kind an admin removed from the list; not in the figures above
    public int Removed { get; set; }
    // refund requests waiting for an admin
    public int PendingRefundRequests { get; set; }
}

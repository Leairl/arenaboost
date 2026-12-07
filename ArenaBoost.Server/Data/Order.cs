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

// a ticket: a customer's request for a boost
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
    public string CustomerName { get; set; } = "";
    public string DiscordId { get; set; } = "";
    // link to the character to boost, such as an armory page
    public string CharacterUrl { get; set; } = "";
    public int CurrentRating { get; set; }
    // 0 for hourly tickets
    public int TargetRating { get; set; }
    // null for guaranteed-rating tickets
    public int? Hours { get; set; }
    // what the customer pays, after any discount
    public decimal QuotedPrice { get; set; }
    // the price before the discount, and the discount in percent (0 when none)
    public decimal ListPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    // the split of QuotedPrice, fixed when the ticket is placed
    public decimal AdvertiserEarning { get; set; }
    public decimal BoosterEarning { get; set; }
    public OrderStatus Status { get; set; }
    public string? Notes { get; set; }
    // the latest Stripe Checkout session started for this order
    public string? StripeCheckoutSessionId { get; set; }
    public string? StripePaymentIntentId { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    // when an admin set up the Discord group chat for the customer and booster
    public DateTimeOffset? DiscordGroupReadyAt { get; set; }
    // the service policy the payer agreed to at checkout (ServicePolicy.Version) and when
    public string? PolicyVersion { get; set; }
    public DateTimeOffset? PolicyAcceptedAt { get; set; }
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

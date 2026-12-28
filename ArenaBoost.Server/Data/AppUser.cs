using Microsoft.AspNetCore.Identity;

namespace ArenaBoost.Server.Data;

// a person with an account; Identity keeps the email, password hash, lockout and security stamp
public class AppUser : IdentityUser<long>
{
    public string DisplayName { get; set; } = "";
    // coaches need it so admins can add them to the customer's Discord group
    public string? DiscordId { get; set; }
    // advertisers share /signup?ref=<code>; buyers who sign up through it are credited to them
    public string? ReferralCode { get; set; }
    public long? ReferredById { get; set; }
    // their Stripe Express account, for payouts, and what Stripe last said about it (account.updated)
    public string? StripeAccountId { get; set; }
    public bool StripeDetailsSubmitted { get; set; }
    public bool StripePayoutsEnabled { get; set; }
    public bool StripeTransfersActive { get; set; }
    public bool PayoutsReady => StripeAccountId is not null && StripePayoutsEnabled && StripeTransfersActive;
    // where their part of a ticket paid with PayPal or Venmo goes: a PayPal email, or a Venmo phone, email or @username
    public PayPalPayoutWallet? PayPalWallet { get; set; }
    public string? PayPalSendTo { get; set; }
    // the owner's part of those tickets stays in the site's PayPal account. Only counts while they're an admin
    public bool KeepInBusiness { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    // set when the person deleted their account: their details are wiped and they can't sign in,
    // but the row stays because tickets and payments still point at it
    public DateTimeOffset? DeletedAt { get; set; }
}

public class AppRole : IdentityRole<long>
{
    public AppRole() { }
    public AppRole(string name) : base(name) { }
}

// every user has exactly one of these; what each can do comes from its permissions (see Permissions)
public static class RoleNames
{
    public const string Admin = "Admin";
    public const string Buyer = "Buyer";
    public const string Coach = "Coach";
    public const string Advertiser = "Advertiser";

    public static readonly string[] All = [Admin, Buyer, Coach, Advertiser];
    // roles someone can ask for at sign-up; an admin has to approve them
    public static readonly string[] Requestable = [Coach, Advertiser];
}

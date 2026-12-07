using Microsoft.AspNetCore.Identity;

namespace ArenaBoost.Server.Data;

// a person with an account; Identity keeps the email, password hash, lockout and security stamp
public class AppUser : IdentityUser<long>
{
    public string DisplayName { get; set; } = "";
    // boosters need it so admins can add them to the customer's Discord group
    public string? DiscordId { get; set; }
    // Booster or Advertiser when the user asked for that role at sign-up and an admin hasn't decided yet
    public string? RequestedRole { get; set; }
    // advertisers share /signup?ref=<code>; buyers who sign up through it are credited to them
    public string? ReferralCode { get; set; }
    public long? ReferredById { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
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
    public const string Booster = "Booster";
    public const string Advertiser = "Advertiser";

    public static readonly string[] All = [Admin, Buyer, Booster, Advertiser];
    // roles someone can ask for at sign-up; an admin has to approve them
    public static readonly string[] Requestable = [Booster, Advertiser];
}

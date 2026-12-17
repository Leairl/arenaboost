using System.ComponentModel.DataAnnotations;

namespace ArenaBoost.Server.Models;

public class RegisterRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    [Required, StringLength(128, MinimumLength = 8)]
    public string Password { get; set; } = "";

    [Required, StringLength(80, MinimumLength = 1)]
    public string DisplayName { get; set; } = "";

    [StringLength(64)]
    public string? DiscordId { get; set; }

    // Booster or Advertiser to ask an admin for that role; everyone starts as a Buyer
    [StringLength(32)]
    public string? RequestedRole { get; set; }

    // an advertiser's code from /signup?ref=<code>
    [StringLength(16)]
    public string? ReferralCode { get; set; }
}

public class LoginRequest
{
    [Required, StringLength(256)]
    public string Email { get; set; } = "";

    [Required, StringLength(128)]
    public string Password { get; set; } = "";

    public bool RememberMe { get; set; }
}

public class UpdateProfileRequest
{
    [Required, StringLength(80, MinimumLength = 1)]
    public string DisplayName { get; set; } = "";

    [StringLength(64)]
    public string? DiscordId { get; set; }
}

public class AddReferralRequest
{
    [Required, StringLength(16, MinimumLength = 1)]
    public string Code { get; set; } = "";
}

// who is signed in; SignedIn is false and the rest empty for visitors
public class CurrentUserDto
{
    public bool SignedIn { get; set; }
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? DiscordId { get; set; }
    public string Role { get; set; } = "";
    // a role asked for at sign-up that an admin hasn't decided yet
    public string? RequestedRole { get; set; }
    public bool EmailConfirmed { get; set; }
    // display name of the advertiser who referred this user, if any
    public string? ReferredBy { get; set; }
    public List<string> Permissions { get; set; } = [];
    // the profile picture; null when there's none
    public string? PictureUrl { get; set; }
}

// a sign-up or sign-in that was refused, returned as 400 with a sentence for the user
public class AccountException(string message) : Exception(message);

public class ConfirmEmailRequest
{
    public long UserId { get; set; }
    [Required]
    public string Token { get; set; } = "";
}

// the link in the account-deletion email: /delete-account?user=...&token=...
public class DeleteAccountRequest
{
    public long UserId { get; set; }
    [Required]
    public string Token { get; set; } = "";
}

public class ForgotPasswordRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";
}

public class ResetPasswordRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";
    [Required]
    public string Token { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 8)]
    public string NewPassword { get; set; } = "";
}

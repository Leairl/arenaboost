using System.Security.Claims;
using System.Security.Cryptography;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes users and their roles (through Identity's managers)
public class AccountService(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    PermissionService permissions,
    IConfiguration config,
    EmailQueue email,
    IMemoryCache cache,
    ILogger<AccountService> logger)
{
    public async Task<CurrentUserDto> Register(RegisterRequest request)
    {
        long? referredBy = string.IsNullOrWhiteSpace(request.ReferralCode)
            ? null
            : await AdvertiserByCode(request.ReferralCode);

        var user = new AppUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            DisplayName = request.DisplayName.Trim(),
            DiscordId = Clean(request.DiscordId),
            ReferredById = referredBy,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
            throw new AccountException(string.Join(" ", result.Errors.Select(e => e.Description)));

        // everyone starts as a Buyer; coaches and advertisers apply afterwards (RoleApplicationService)
        Check(await users.AddToRoleAsync(user, RoleNames.Buyer));
        await SendConfirmation(user);
        await signIn.SignInAsync(user, isPersistent: false);
        return await Describe(user);
    }

    public async Task<CurrentUserDto> Login(LoginRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        // the same message whether the email or the password is wrong
        if (user is null) throw new AccountException("Wrong email or password.");

        var result = await signIn.PasswordSignInAsync(user, request.Password, request.RememberMe, lockoutOnFailure: true);
        if (result.IsLockedOut)
            throw new AccountException("Too many failed attempts. Try again in 15 minutes.");
        if (!result.Succeeded) throw new AccountException("Wrong email or password.");

        if (await GrantAdminIfConfigured(user)) await signIn.RefreshSignInAsync(user);
        return await Describe(user);
    }

    public Task Logout() => signIn.SignOutAsync();

    public async Task<CurrentUserDto> Current(ClaimsPrincipal principal)
    {
        var user = await users.GetUserAsync(principal);
        if (user is null) return new CurrentUserDto();

        // an admin changed this user's role: reissue the cookie now instead of within the minute
        var roles = await users.GetRolesAsync(user);
        var cookieRoles = principal.FindAll(ClaimTypes.Role).Select(c => c.Value);
        if (!roles.Order().SequenceEqual(cookieRoles.Order())) await signIn.RefreshSignInAsync(user);
        return await Describe(user, roles);
    }

    public async Task<CurrentUserDto> UpdateProfile(ClaimsPrincipal principal, UpdateProfileRequest request)
    {
        var user = await users.GetUserAsync(principal) ?? throw new AccountException("Please sign in again.");
        user.DisplayName = request.DisplayName.Trim();
        user.DiscordId = Clean(request.DiscordId);
        Check(await users.UpdateAsync(user));
        return await Describe(user);
    }

    // email confirmation: the link in the sign-up email lands on /confirm-email, which calls this
    public async Task<bool> ConfirmEmail(long userId, string token)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || Decode(token) is not { } raw) return false;
        if (user.EmailConfirmed) return true;
        if (!(await users.ConfirmEmailAsync(user, raw)).Succeeded) return false;
        logger.LogInformation("User {UserId} confirmed their email", user.Id);
        await GrantAdminIfConfigured(user);
        return true;
    }

    public async Task ResendConfirmation(ClaimsPrincipal principal)
    {
        var user = await users.GetUserAsync(principal) ?? throw new AccountException("Please sign in again.");
        if (user.EmailConfirmed) throw new AccountException("Your email is already confirmed.");
        if (!Throttle($"confirm:{user.Id}"))
            throw new AccountException("We just sent one. Check your inbox (and spam), or try again in a couple of minutes.");
        await SendConfirmation(user);
    }

    // always looks the same from outside, so it can't be used to find out who has an account
    public async Task ForgotPassword(string emailAddress)
    {
        var address = emailAddress.Trim();
        if (!Throttle($"reset:{address.ToLowerInvariant()}")) return;
        var user = await users.FindByEmailAsync(address);
        if (user is null) return;
        var token = Encode(await users.GeneratePasswordResetTokenAsync(user));
        var link = $"{SiteLinks.Base(config)}/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={token}";
        email.Enqueue(new EmailContent
        {
            Greeting = $"Hi {user.DisplayName},",
            Heading = "Reset your password",
            Paragraphs = ["Someone (hopefully you) asked to reset your ConquestCoaching password. Choose a new one here:"],
            ButtonLabel = "Choose a new password",
            ButtonUrl = link,
            Footnote = "The link works once and expires in a day. If you didn't ask for this, ignore this email; your password stays the same.",
        }.To(user.Email!, "Reset your ConquestCoaching password", SiteLinks.Base(config)));
        logger.LogInformation("Password reset requested for user {UserId}", user.Id);
    }

    public async Task ResetPassword(string emailAddress, string token, string newPassword)
    {
        var user = await users.FindByEmailAsync(emailAddress.Trim());
        var raw = Decode(token);
        if (user is null || raw is null) throw new AccountException("This reset link is invalid or has expired. Ask for a new one.");
        var result = await users.ResetPasswordAsync(user, raw, newPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "InvalidToken"))
                throw new AccountException("This reset link is invalid or has expired. Ask for a new one.");
            throw new AccountException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }
        // the reset link went to their inbox, so the email is theirs; and let them in straight away
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            Check(await users.UpdateAsync(user));
            await GrantAdminIfConfigured(user);
        }
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        logger.LogInformation("User {UserId} reset their password", user.Id);
    }

    private async Task SendConfirmation(AppUser user)
    {
        var token = Encode(await users.GenerateEmailConfirmationTokenAsync(user));
        var link = $"{SiteLinks.Base(config)}/confirm-email?user={user.Id}&token={token}";
        email.Enqueue(new EmailContent
        {
            Greeting = $"Hi {user.DisplayName},",
            Heading = "Welcome to ConquestCoaching",
            Paragraphs = ["Confirm your email address so we can reach you about your tickets."],
            ButtonLabel = "Confirm my email",
            ButtonUrl = link,
            Footnote = "If you didn't sign up, ignore this email.",
        }.To(user.Email!, "Confirm your ConquestCoaching email", SiteLinks.Base(config)));
    }

    // ---- account deletion (AccountDeletionService decides when it's allowed) ----

    public const string DeletedName = "Deleted user";
    private const string DeletePurpose = "DeleteAccount";

    public Task<bool> IsAdmin(AppUser user) => users.IsInRoleAsync(user, RoleNames.Admin);

    // emails a link that deletes the account: clicking it proves the person controls the email.
    // The link works for a day, and stops working if the password or role changes in the meantime.
    public async Task SendDeletionLink(AppUser user)
    {
        if (!Throttle($"delete:{user.Id}"))
            throw new AccountException("We just sent you a link. Check your inbox (and spam), or try again in a couple of minutes.");
        var token = Encode(await users.GenerateUserTokenAsync(user, TokenOptions.DefaultProvider, DeletePurpose));
        var link = $"{SiteLinks.Base(config)}/delete-account?user={user.Id}&token={token}";
        email.Enqueue(new EmailContent
        {
            Greeting = $"Hi {user.DisplayName},",
            Heading = "Delete your account",
            Paragraphs =
            [
                "You asked to delete your ConquestCoaching account. Open the link below to confirm.",
                "Deleting it removes your email, name and Discord ID and signs you out everywhere. You can't undo it. "
                + "Records of your past tickets and payments are kept, without your details, because we have to keep them for accounting.",
            ],
            ButtonLabel = "Delete my account",
            ButtonUrl = link,
            Footnote = "The link works for a day. If you didn't ask for this, ignore this email; your account stays as it is, "
                + "and you may want to change your password.",
        }.To(user.Email!, "Confirm deleting your ConquestCoaching account", SiteLinks.Base(config)));
        logger.LogInformation("User {UserId} asked to delete their account", user.Id);
    }

    // the user the deletion link is for, or null when the link is wrong, expired or already used
    public async Task<AppUser?> UserForDeletion(long userId, string token)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || user.DeletedAt is not null || Decode(token) is not { } raw) return null;
        return await users.VerifyUserTokenAsync(user, TokenOptions.DefaultProvider, DeletePurpose, raw) ? user : null;
    }

    // wipes everything personal on the account and makes it impossible to sign in to.
    // The row stays (tickets, payments and referrals point at it), so the email is freed for a new sign-up.
    public async Task Anonymize(AppUser user)
    {
        var placeholder = $"deleted-{user.Id}@deleted.invalid";
        user.Email = placeholder;
        user.UserName = placeholder;
        user.EmailConfirmed = false;
        user.DisplayName = DeletedName;
        user.DiscordId = null;
        user.PhoneNumber = null;
        user.ReferralCode = null;
        user.PasswordHash = null;
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;
        user.DeletedAt = DateTimeOffset.UtcNow;
        Check(await users.UpdateAsync(user));
        // signs the account out on every device at the next cookie check, and voids any link still out there
        Check(await users.UpdateSecurityStampAsync(user));
        logger.LogInformation("User {UserId} deleted their account", user.Id);
    }

    // one email of each kind per address every two minutes, so nobody can flood an inbox through the site
    private bool Throttle(string key)
    {
        if (cache.TryGetValue(key, out _)) return false;
        cache.Set(key, true, TimeSpan.FromMinutes(2));
        return true;
    }

    // Identity tokens contain + and /, so they travel in links as base64url
    private static string Encode(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private static string? Decode(string token)
    {
        try { return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token)); }
        catch (FormatException) { return null; }
    }

    // credits a buyer who signed up without an advertiser's link to that advertiser; it can be set only once.
    // Returns the advertiser's id so the caller can credit the buyer's unpaid tickets too.
    public async Task<(CurrentUserDto User, long AdvertiserId)> AddReferral(ClaimsPrincipal principal, string code)
    {
        var user = await users.GetUserAsync(principal) ?? throw new AccountException("Please sign in again.");
        if (user.ReferredById is not null)
            throw new AccountException("Your account already has a referral.");
        if (!await users.IsInRoleAsync(user, RoleNames.Buyer))
            throw new AccountException("Only buyers can add a referral code.");
        var advertiserId = await AdvertiserByCode(code);
        if (advertiserId == user.Id) throw new AccountException("You can't refer yourself.");
        user.ReferredById = advertiserId;
        Check(await users.UpdateAsync(user));
        logger.LogInformation("User {UserId} added a referral from advertiser {AdvertiserId}", user.Id, advertiserId);
        return (await Describe(user), advertiserId);
    }

    private async Task<long> AdvertiserByCode(string code)
    {
        var normalized = code.Trim().ToUpperInvariant();
        var advertiser = await users.Users.AsNoTracking().FirstOrDefaultAsync(u => u.ReferralCode == normalized);
        if (advertiser is null || !await users.IsInRoleAsync(advertiser, RoleNames.Advertiser))
            throw new AccountException("That referral code doesn't match any advertiser. Check it, or leave it empty.");
        return advertiser.Id;
    }

    public async Task<AppUser?> Get(ClaimsPrincipal principal) =>
        principal.Identity?.IsAuthenticated == true ? await users.GetUserAsync(principal) : null;

    public static long? Id(ClaimsPrincipal principal) =>
        long.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    // email addresses and names to notify; users without a confirmed-or-not email are left out
    public async Task<Dictionary<long, (string Email, string Name)>> Contacts(IEnumerable<long> ids)
    {
        var set = ids.Distinct().ToList();
        if (set.Count == 0) return [];
        return await users.Users.AsNoTracking()
            .Where(u => set.Contains(u.Id) && u.Email != null && u.DeletedAt == null)
            .ToDictionaryAsync(u => u.Id, u => (u.Email!, u.DisplayName));
    }

    // every admin's email, for things an admin has to act on
    public async Task<List<(string Email, string Name)>> AdminContacts() =>
        (await users.GetUsersInRoleAsync(RoleNames.Admin))
            .Where(u => u.Email is not null && u.DeletedAt is null)
            .Select(u => (u.Email!, u.DisplayName))
            .ToList();

    // display names and Discord ids for a set of users, for lists that show who is on a ticket
    public async Task<Dictionary<long, (string Name, string? DiscordId)>> Names(IEnumerable<long?> ids)
    {
        var set = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        if (set.Count == 0) return [];
        return await users.Users.AsNoTracking()
            .Where(u => set.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => (u.DisplayName, u.DiscordId));
    }

    // the advertiser who referred this buyer, if they are still an advertiser
    public async Task<long?> ReferringAdvertiser(AppUser buyer)
    {
        if (buyer.ReferredById is not { } id) return null;
        var advertiser = await users.FindByIdAsync(id.ToString());
        return advertiser is not null && await users.IsInRoleAsync(advertiser, RoleNames.Advertiser) ? id : null;
    }

    public async Task<string> ReferralCode(ClaimsPrincipal principal)
    {
        var user = await users.GetUserAsync(principal) ?? throw new AccountException("Please sign in again.");
        return await EnsureReferralCode(user);
    }

    public async Task<List<UserDto>> List()
    {
        var all = await users.Users.AsNoTracking().Where(u => u.DeletedAt == null).OrderByDescending(u => u.CreatedAt).Take(1000).ToListAsync();
        var names = all.ToDictionary(u => u.Id, u => u.DisplayName);
        var result = new List<UserDto>();
        foreach (var u in all)
        {
            result.Add(new UserDto
            {
                Id = u.Id,
                Email = u.Email ?? "",
                DisplayName = u.DisplayName,
                DiscordId = u.DiscordId,
                Role = (await users.GetRolesAsync(u)).FirstOrDefault() ?? "",
                ReferredBy = u.ReferredById is { } r ? names.GetValueOrDefault(r) : null,
                CreatedAt = u.CreatedAt,
            });
        }
        return result;
    }

    // gives a user exactly one role; their sessions pick it up within a minute
    public async Task<UserDto> SetRole(long actingUserId, long userId, string role)
    {
        if (!RoleNames.All.Contains(role)) throw new AccountException("There's no such role.");
        if (actingUserId == userId) throw new AccountException("You can't change your own role.");
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new AccountException("There's no such user.");

        await SetSingleRole(user, role);
        if (role == RoleNames.Advertiser) await EnsureReferralCode(user);
        logger.LogInformation("User {ActingUserId} set user {UserId}'s role to {Role}", actingUserId, userId, role);
        return (await List()).First(u => u.Id == userId);
    }

    // the role an application earned; an admin is never demoted this way
    public async Task GrantRole(long userId, string role)
    {
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new AccountException("There's no such user.");
        if (await users.IsInRoleAsync(user, RoleNames.Admin)) return;
        await SetSingleRole(user, role);
        if (role == RoleNames.Advertiser) await EnsureReferralCode(user);
        logger.LogInformation("User {UserId} finished onboarding and is now {Role}", userId, role);
    }

    // a user's one role (Admin wins if they somehow have several)
    public async Task<string> RoleOf(long userId) =>
        (await RolesOf([userId])).GetValueOrDefault(userId, "");

    public async Task<Dictionary<long, string>> RolesOf(IEnumerable<long> userIds)
    {
        var set = userIds.Distinct().ToList();
        var result = new Dictionary<long, string>();
        foreach (var id in set)
        {
            if (await users.FindByIdAsync(id.ToString()) is not { } user) continue;
            var roles = await users.GetRolesAsync(user);
            result[id] = roles.Contains(RoleNames.Admin) ? RoleNames.Admin : roles.FirstOrDefault() ?? "";
        }
        return result;
    }

    public async Task SetDiscordId(long userId, string discordId)
    {
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new AccountException("There's no such user.");
        if (user.DiscordId == discordId) return;
        user.DiscordId = discordId;
        Check(await users.UpdateAsync(user));
    }

    private async Task<CurrentUserDto> Describe(AppUser user, IList<string>? roles = null)
    {
        roles ??= await users.GetRolesAsync(user);
        return new CurrentUserDto
        {
            SignedIn = true,
            Email = user.Email ?? "",
            DisplayName = user.DisplayName,
            DiscordId = user.DiscordId,
            Role = roles.Contains(RoleNames.Admin) ? RoleNames.Admin : roles.FirstOrDefault() ?? "",
            EmailConfirmed = user.EmailConfirmed,
            ReferredBy = user.ReferredById is { } r ? (await users.FindByIdAsync(r.ToString()))?.DisplayName : null,
            Permissions = await permissions.For(roles),
        };
    }

    private async Task SetSingleRole(AppUser user, string role)
    {
        var current = await users.GetRolesAsync(user);
        var remove = current.Where(r => r != role).ToList();
        if (remove.Count > 0) Check(await users.RemoveFromRolesAsync(user, remove));
        if (!current.Contains(role)) Check(await users.AddToRoleAsync(user, role));
        // ends the old role in every session at the next cookie check
        Check(await users.UpdateSecurityStampAsync(user));
    }

    private async Task<string> EnsureReferralCode(AppUser user)
    {
        if (user.ReferralCode is not null) return user.ReferralCode;
        // 32^8 codes; the unique index catches the near-impossible collision
        user.ReferralCode = RandomCode(8);
        Check(await users.UpdateAsync(user));
        return user.ReferralCode;
    }

    // the account whose email matches Admin:Email becomes an admin; that is how the first admin is made
    private async Task<bool> GrantAdminIfConfigured(AppUser user)
    {
        var adminEmail = config["Admin:Email"];
        // only once the email is confirmed: otherwise anyone could sign up with the admin's address first
        if (string.IsNullOrWhiteSpace(adminEmail)
            || !user.EmailConfirmed
            || !string.Equals(user.Email, adminEmail.Trim(), StringComparison.OrdinalIgnoreCase)
            || await users.IsInRoleAsync(user, RoleNames.Admin))
            return false;

        await SetSingleRole(user, RoleNames.Admin);
        logger.LogInformation("Made {UserId} an admin (matches Admin:Email)", user.Id);
        return true;
    }

    // no 0/O or 1/I, so codes read back without mistakes
    public static string RandomCode(int length)
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        return string.Create(length, alphabet, (span, a) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = a[RandomNumberGenerator.GetInt32(a.Length)];
        });
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new AccountException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}

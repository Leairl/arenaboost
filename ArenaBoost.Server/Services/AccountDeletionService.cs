using System.Security.Claims;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;

namespace ArenaBoost.Server.Services;

// deleting an account: asked for from the profile, confirmed through a link emailed to the account's address.
// The account row is anonymised rather than removed, because tickets and payments have to keep pointing at it.
public class AccountDeletionService(
    AccountService accounts,
    OrderService orders,
    TicketRequestService requests,
    TicketMessageService messages,
    ReviewService reviews,
    LfgPostingService lfgPostings,
    ProfilePictureService pictures,
    LfgQueueService lfgQueue,
    LfgPaywallService lfgPaywall,
    LfgCharacterService lfgCharacters,
    MatchmakingService matchmaking)
{
    // step 1, signed in: checks it's allowed, then emails the confirmation link
    public async Task Request(ClaimsPrincipal principal)
    {
        var user = await accounts.Get(principal) ?? throw new AccountException("Please sign in again.");
        if (await Blocker(user) is { } reason) throw new AccountException(reason);
        await accounts.SendDeletionLink(user);
    }

    // step 2, from the emailed link (signed in or not): checks again, then wipes the account
    public async Task Delete(long userId, string token)
    {
        var user = await accounts.UserForDeletion(userId, token)
            ?? throw new AccountException("This link is invalid, has expired or was already used. Sign in and ask for a new one from your profile.");
        if (await Blocker(user) is { } reason) throw new AccountException(reason);

        // each step can safely run again, and the account itself goes last, so a failure part-way can be retried with the same link
        await requests.WithdrawPending(user.Id);
        await messages.AnonymizeAuthor(user.Id);
        await reviews.AnonymizeAuthor(await orders.BoughtBy(user.Id));
        await lfgPaywall.CancelNow(user.Id);
        await lfgQueue.LeaveAll(user.Id);
        await lfgPostings.CloseAll(user.Id);
        await lfgCharacters.Forget(user.Id);
        await matchmaking.Forget(user.Id);
        await pictures.Remove(user.Id);
        user.PictureUpdatedAt = null;
        await accounts.Anonymize(user);
    }

    private async Task<string?> Blocker(AppUser user)
    {
        // so the site can't end up with no admin, and an admin isn't removed by someone who got into their email
        if (await accounts.IsAdmin(user))
            return "Admin accounts can't be deleted here. Ask another admin to change your role first.";
        var active = await orders.ActiveTicketsOf(user.Id);
        if (active.Count > 0)
            return active.Count == 1
                ? $"You still have a ticket in progress ({active[0]}). You can delete your account once it's completed or cancelled."
                : $"You still have tickets in progress ({string.Join(", ", active)}). You can delete your account once they're completed or cancelled.";
        return null;
    }
}

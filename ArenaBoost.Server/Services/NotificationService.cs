using ArenaBoost.Server.Data;

namespace ArenaBoost.Server.Services;

// tells people when something happens on their tickets or account, by email.
// Customers without an account (tickets an advertiser opened) have no email, so they aren't notified.
public class NotificationService(AccountService accounts, EmailQueue email, IConfiguration config)
{
    private string Site => SiteLinks.Base(config);
    private string TicketLink(Order o) => $"{Site}/track/{o.TrackingCode}";

    // a new message on a ticket: everyone on it with an account, except whoever wrote it
    public async Task TicketMessagePosted(Order order, long? authorId, string authorRole, string authorName, string body)
    {
        // the customer can write from the tracking link while signed out; don't tell them about their own message
        var buyer = authorRole == "Customer" ? null : order.BuyerId;
        var to = new[] { buyer, order.AdvertiserId }.Where(id => id is not null && id != authorId).Select(id => id!.Value);
        var contacts = await accounts.Contacts(to);
        var preview = body.Length > 500 ? body[..500] + "…" : body;
        foreach (var c in contacts.Values)
            Send(c.Email, $"New message on ticket {order.Reference}",
                $"Hi {c.Name},\n\n{authorName} wrote on ticket {order.Reference}:\n\n{preview}\n\nReply on the ticket page: {TicketLink(order)}");
    }

    // an admin gave the ticket to a coach
    public async Task CoachApproved(Order order, long coachId)
    {
        var contacts = await accounts.Contacts(new[] { coachId, order.BuyerId ?? 0 }.Where(id => id != 0));
        if (contacts.TryGetValue(coachId, out var coach))
            Send(coach.Email, $"You've got ticket {order.Reference}",
                $"Hi {coach.Name},\n\nAn admin approved you for ticket {order.Reference} ({OrderService.Describe(order)}). "
                + $"You'll be in a Discord group with the customer shortly.\n\nSee your jobs: {Site}/coach");
        if (order.BuyerId is { } buyerId && contacts.TryGetValue(buyerId, out var buyer))
            Send(buyer.Email, $"A coach is on ticket {order.Reference}",
                $"Hi {buyer.Name},\n\nGood news: a coach has been approved for your ticket {order.Reference}. "
                + $"We'll add you both to a private Discord group so you can plan your sessions.\n\nYour ticket: {TicketLink(order)}");
    }

    // an admin decided a Coach/Advertiser request from sign-up
    public void RoleRequestDecided(string userEmail, string name, string requestedRole, bool approved) =>
        Send(userEmail, approved ? $"You're now {A(requestedRole)}" : $"About your {requestedRole} request",
            approved
                ? $"Hi {name},\n\nAn admin approved your request: your account is now {A(requestedRole)}. Sign in to get started: {Site}/signin"
                : $"Hi {name},\n\nAn admin reviewed your request to be {A(requestedRole)} and didn't approve it this time. "
                  + $"Your account stays a buyer. Questions? Reply on any ticket or contact us.\n\n{Site}");

    private static string A(string word) => ("aeiou".Contains(char.ToLowerInvariant(word[0])) ? "an " : "a ") + word;

    public void Send(string to, string subject, string text) =>
        email.Enqueue(new EmailMessage(to, subject, text + "\n\n— ConquestCoaching"));
}

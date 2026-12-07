using ArenaBoost.Server.Data;

namespace ArenaBoost.Server.Services;

// tells people when something happens on their tickets or account, by email.
// Customers without an account (tickets an advertiser opened) have no email, so they aren't notified.
public class NotificationService(AccountService accounts, EmailQueue email, IConfiguration config)
{
    private string Site => SiteLinks.Base(config);
    private string TicketLink(Order o) => $"{Site}/track/{o.TrackingCode}";

    // an admin gave the ticket to a coach
    public async Task CoachApproved(Order order, long coachId)
    {
        var contacts = await accounts.Contacts(new[] { coachId, order.BuyerId ?? 0 }.Where(id => id != 0));
        if (contacts.TryGetValue(coachId, out var coach))
            Send(coach.Email, $"You've got ticket {order.Reference}", new EmailContent
            {
                Greeting = $"Hi {coach.Name},",
                Heading = $"You've got ticket {order.Reference}",
                Paragraphs =
                [
                    $"An admin approved you for ticket {order.Reference}: {OrderService.Describe(order)}.",
                    "You'll be in a private Discord group with the customer shortly, so you can plan your sessions.",
                ],
                ButtonLabel = "See your jobs",
                ButtonUrl = $"{Site}/coach",
            });
        if (order.BuyerId is { } buyerId && contacts.TryGetValue(buyerId, out var buyer))
            Send(buyer.Email, $"A coach is on ticket {order.Reference}", new EmailContent
            {
                Greeting = $"Hi {buyer.Name},",
                Heading = "Your coach is ready",
                Paragraphs =
                [
                    $"Good news: a coach has been approved for your ticket {order.Reference} ({OrderService.Describe(order)}).",
                    "We'll add you both to a private Discord group so you can plan your sessions.",
                ],
                ButtonLabel = "View your ticket",
                ButtonUrl = TicketLink(order),
            });
    }

    // a customer asked for a refund: every admin hears about it
    public async Task RefundRequested(Order order)
    {
        foreach (var (address, name) in await accounts.AdminContacts())
            Send(address, $"Refund requested on ticket {order.Reference}", new EmailContent
            {
                Greeting = $"Hi {name},",
                Heading = $"Refund requested on ticket {order.Reference}",
                Paragraphs = [$"The customer on ticket {order.Reference} ({OrderService.Describe(order)}, paid {order.QuotedPrice:0.00}) asked for a refund."],
                Quote = order.RefundRequestReason,
                QuoteBy = "Their reason",
                ButtonLabel = "Review it in Admin",
                ButtonUrl = $"{Site}/admin",
            });
    }

    // an admin refunded money on a ticket (answering a request or not): the buyer hears how much
    public async Task Refunded(Order order, decimal amount)
    {
        if (order.BuyerId is not { } buyerId || !(await accounts.Contacts([buyerId])).TryGetValue(buyerId, out var buyer)) return;
        Send(buyer.Email, $"Refund of {amount:0.00} on ticket {order.Reference}", new EmailContent
        {
            Greeting = $"Hi {buyer.Name},",
            Heading = "Your refund is on its way",
            Paragraphs =
            [
                $"We've refunded {amount:0.00} on ticket {order.Reference} to the card you paid with.",
                "Card refunds usually show within 5–10 business days, depending on your bank.",
            ],
            ButtonLabel = "View your ticket",
            ButtonUrl = TicketLink(order),
        });
    }

    // an admin declined a refund request: the buyer gets the admin's reply
    public async Task RefundDeclined(Order order)
    {
        if (order.BuyerId is not { } buyerId || !(await accounts.Contacts([buyerId])).TryGetValue(buyerId, out var buyer)) return;
        Send(buyer.Email, $"About your refund request on ticket {order.Reference}", new EmailContent
        {
            Greeting = $"Hi {buyer.Name},",
            Heading = "About your refund request",
            Paragraphs = [$"An admin looked at your refund request on ticket {order.Reference} and didn't approve it."],
            Quote = order.RefundRequestReply,
            QuoteBy = "Their reply",
            ButtonLabel = "View your ticket",
            ButtonUrl = TicketLink(order),
            Footnote = "Questions? Message us on the ticket.",
        });
    }

    // an admin decided a Coach/Advertiser request from sign-up
    public void RoleRequestDecided(string userEmail, string name, string requestedRole, bool approved) =>
        Send(userEmail, approved ? $"You're now {A(requestedRole)}" : $"About your {requestedRole} request",
            approved
                ? new EmailContent
                {
                    Greeting = $"Hi {name},",
                    Heading = $"You're now {A(requestedRole)}",
                    Paragraphs = [$"An admin approved your request: your account is now {A(requestedRole)}."],
                    ButtonLabel = "Sign in to get started",
                    ButtonUrl = $"{Site}/signin",
                }
                : new EmailContent
                {
                    Greeting = $"Hi {name},",
                    Heading = $"About your {requestedRole} request",
                    Paragraphs =
                    [
                        $"An admin reviewed your request to be {A(requestedRole)} and didn't approve it this time.",
                        "Your account stays a buyer. Questions? Reply on any ticket or contact us.",
                    ],
                    ButtonLabel = "Go to ConquestCoaching",
                    ButtonUrl = Site,
                });

    private static string A(string word) => ("aeiou".Contains(char.ToLowerInvariant(word[0])) ? "an " : "a ") + word;

    public void Send(string to, string subject, EmailContent content) => email.Enqueue(content.To(to, subject));
}

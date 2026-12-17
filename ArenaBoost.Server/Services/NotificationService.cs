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

    // someone applied to coach or advertise: every admin hears about it
    public async Task ApplicationSubmitted(RoleApplication application)
    {
        var who = (await accounts.Contacts([application.UserId])).GetValueOrDefault(application.UserId).Name ?? "Someone";
        var role = application.Role.ToLowerInvariant();
        foreach (var (address, name) in await accounts.AdminContacts())
            Send(address, $"New {role} application from {who}", new EmailContent
            {
                Greeting = $"Hi {name},",
                Heading = $"{who} applied to be {A(role)}",
                Paragraphs =
                [
                    application.Role == RoleNames.Coach
                        ? $"They claim {application.Rank1Titles} Rank 1 titles{(application.PeakRating is { } r ? $" and a peak rating of {r}" : "")}. Check their characters before you decide."
                        : "Review their application and decide. We tell applicants to expect an answer within 1 to 3 business days.",
                ],
                Quote = application.Experience,
                QuoteBy = "Their experience",
                ButtonLabel = "Review it in Admin",
                ButtonUrl = $"{Site}/admin?tab=applications",
            });
    }

    // staff accepted or declined an application
    public async Task ApplicationDecided(RoleApplication application)
    {
        if (!(await accounts.Contacts([application.UserId])).TryGetValue(application.UserId, out var applicant)) return;
        var role = application.Role.ToLowerInvariant();
        var accepted = application.Status == RoleApplicationStatus.Accepted;
        Send(applicant.Email, accepted ? $"You're accepted as {A(role)}: next steps" : $"About your {role} application", accepted
            ? new EmailContent
            {
                Greeting = $"Hi {applicant.Name},",
                Heading = "Your application is accepted",
                Paragraphs =
                [
                    $"Welcome aboard. Three steps finish your onboarding as {A(role)}:",
                    "1. Discord: our staff will reach out on Discord with the study guide (internal systems, communication standards and order-handling rules).",
                    "2. Contract: read and sign the Freelance Services contract on the site.",
                    "3. Identity: verify your identity with a government-issued ID and a selfie. Staff will send you the link.",
                    "Your role is switched on as soon as all three are done.",
                ],
                Quote = application.DecisionNote,
                QuoteBy = "A note from staff",
                ButtonLabel = "Sign the contract",
                ButtonUrl = $"{Site}/apply/{role}",
            }
            : new EmailContent
            {
                Greeting = $"Hi {applicant.Name},",
                Heading = $"About your {role} application",
                Paragraphs =
                [
                    $"Thanks for applying. We reviewed your application to be {A(role)} and didn't accept it this time.",
                    "Your account stays as it is, and you're welcome to apply again later.",
                ],
                Quote = application.DecisionNote,
                QuoteBy = "A note from staff",
                ButtonLabel = "Go to ConquestCoaching",
                ButtonUrl = Site,
            });
    }

    // every onboarding step is done and the role is on
    public async Task ApplicationOnboarded(RoleApplication application)
    {
        if (!(await accounts.Contacts([application.UserId])).TryGetValue(application.UserId, out var person)) return;
        var role = application.Role.ToLowerInvariant();
        var coach = application.Role == RoleNames.Coach;
        Send(person.Email, $"You're now {A(role)}", new EmailContent
        {
            Greeting = $"Hi {person.Name},",
            Heading = $"You're now {A(role)}",
            Paragraphs =
            [
                "Onboarding is done and your account is switched on.",
                coach
                    ? "Open tickets are waiting on your coach page. Remember: customers pay through the site only, and we run skill tests from time to time."
                    : "Your referral link is on your advertiser page. Remember: customers pay through the site only.",
            ],
            ButtonLabel = coach ? "See open tickets" : "Get your referral link",
            ButtonUrl = coach ? $"{Site}/coach" : $"{Site}/advertiser",
        });
    }

    // a Matchmaking subscriber asked for partners or a VOD review: every admin hears about it
    public async Task MatchmakingRequested(MatchmakingRequest request)
    {
        var what = request.Kind == MatchmakingKind.VodReview ? "a VOD review" : $"{BracketLabel(request.Bracket)} partners";
        foreach (var (address, name) in await accounts.AdminContacts())
            Send(address, $"Matchmaking: {what} requested (#{request.Id})", new EmailContent
            {
                Greeting = $"Hi {name},",
                Heading = $"A member asked for {what}",
                Paragraphs = [$"Matchmaking request #{request.Id} is waiting. Set it up and reply to the member from Admin → Matchmaking."],
                Quote = request.Details,
                QuoteBy = "The member",
                ButtonLabel = "Open Admin → Matchmaking",
                ButtonUrl = $"{Site}/admin?tab=matchmaking",
            });
    }

    // staff answered a member's request or changed its status: the member hears it
    public async Task MatchmakingUpdated(MatchmakingRequest request)
    {
        if (request.Status == MatchmakingStatus.Open) return;
        if (!(await accounts.Contacts([request.UserId])).TryGetValue(request.UserId, out var member)) return;
        var what = request.Kind == MatchmakingKind.VodReview ? "VOD review" : "session request";
        var heading = request.Status switch
        {
            MatchmakingStatus.InProgress => $"We're on your {what}",
            MatchmakingStatus.Done => request.Kind == MatchmakingKind.VodReview ? "Your VOD review is ready" : "Your session is set up",
            _ => $"Your {what} was closed",
        };
        Send(member.Email, heading, new EmailContent
        {
            Greeting = $"Hi {member.Name},",
            Heading = heading,
            Paragraphs = [$"Here's the latest on your Matchmaking {what} (#{request.Id})."],
            Quote = request.StaffReply,
            QuoteBy = "Our team",
            ButtonLabel = "Open Matchmaking",
            ButtonUrl = $"{Site}/matchmaking",
        });
    }

    private static string BracketLabel(ArenaBracket bracket) => bracket == ArenaBracket.TwoVsTwo ? "2v2" : "3v3";

    // the ticket is paid: the payer signs the coaching agreement before the first session
    public async Task SignAgreement(Order order)
    {
        if (order.BuyerId is not { } buyerId || !(await accounts.Contacts([buyerId])).TryGetValue(buyerId, out var buyer)) return;
        Send(buyer.Email, $"Sign your coaching agreement for ticket {order.Reference}", new EmailContent
        {
            Greeting = $"Hi {buyer.Name},",
            Heading = "Payment received. One last step",
            Paragraphs =
            [
                $"Thanks for paying for ticket {order.Reference} ({OrderService.Describe(order)}).",
                "Before your first session, please sign the short coaching agreement on your ticket page. Type the name on the card or bank account you paid with. A coach is assigned once it's signed.",
            ],
            ButtonLabel = "Sign the agreement",
            ButtonUrl = TicketLink(order),
        });
    }

    // the coach logged a session: the customer confirms it on their ticket page
    public async Task SessionLogged(Order order, DateTimeOffset heldAt, int minutes)
    {
        if (order.BuyerId is not { } buyerId || !(await accounts.Contacts([buyerId])).TryGetValue(buyerId, out var buyer)) return;
        Send(buyer.Email, $"Confirm your session on ticket {order.Reference}", new EmailContent
        {
            Greeting = $"Hi {buyer.Name},",
            Heading = "How was your session?",
            Paragraphs =
            [
                $"Your coach logged a {minutes}-minute session on {heldAt.UtcDateTime:MMMM d} (UTC) for ticket {order.Reference}.",
                "Please confirm it on your ticket page, or tell us if it didn't happen as logged.",
            ],
            ButtonLabel = "Confirm the session",
            ButtonUrl = TicketLink(order),
        });
    }

    // the customer says a logged session didn't happen: admins look into it
    public async Task SessionQuestioned(Order order, string note)
    {
        foreach (var (address, name) in await accounts.AdminContacts())
            Send(address, $"Session questioned on ticket {order.Reference}", new EmailContent
            {
                Greeting = $"Hi {name},",
                Heading = $"A customer questioned a session on {order.Reference}",
                Paragraphs = ["The customer says a session their coach logged didn't happen as logged. Check with both before it turns into a chargeback."],
                Quote = note,
                QuoteBy = "The customer",
                ButtonLabel = "Open Admin → Tickets",
                ButtonUrl = $"{Site}/admin",
            });
    }

    // a chargeback was opened on a ticket's payment
    public async Task DisputeOpened(Order order, string reason, decimal amount, DateTimeOffset? dueBy)
    {
        foreach (var (address, name) in await accounts.AdminContacts())
            Send(address, $"Chargeback on ticket {order.Reference}", new EmailContent
            {
                Greeting = $"Hi {name},",
                Heading = $"Chargeback on ticket {order.Reference}",
                Paragraphs =
                [
                    $"The customer's bank opened a chargeback for {amount:0.00} (reason: {reason.Replace('_', ' ')}).",
                    dueBy is { } d ? $"Evidence is due by {d.UtcDateTime:MMMM d, yyyy}." : "Answer it soon: Stripe gives a deadline for evidence.",
                    "Open the ticket in Admin → Tickets → Evidence: it fills in the evidence in Stripe from the ticket's records for you to check and submit.",
                ],
                ButtonLabel = "Open Admin → Tickets",
                ButtonUrl = $"{Site}/admin",
            });
    }

    private static string A(string word) => ("aeiou".Contains(char.ToLowerInvariant(word[0])) ? "an " : "a ") + word;

    public void Send(string to, string subject, EmailContent content) => email.Enqueue(content.To(to, subject));
}

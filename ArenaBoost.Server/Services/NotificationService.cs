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
                    order.HasAllCoaches
                        ? "You'll be in a private Discord group with the customer shortly, so you can plan your sessions."
                        : "This ticket takes two coaches. Once the second one is approved, you'll all be in a private Discord group to plan the sessions.",
                ],
                ButtonLabel = "See your jobs",
                ButtonUrl = $"{Site}/coach",
            });
        // with two coaches, the customer hears once both are there
        var two = order.CoachCount > 1;
        if (order.HasAllCoaches && order.BuyerId is { } buyerId && contacts.TryGetValue(buyerId, out var buyer))
            Send(buyer.Email, two ? $"Your coaches are on ticket {order.Reference}" : $"A coach is on ticket {order.Reference}", new EmailContent
            {
                Greeting = $"Hi {buyer.Name},",
                Heading = two ? "Your coaches are ready" : "Your coach is ready",
                Paragraphs =
                [
                    $"Good news: {(two ? "both coaches have" : "a coach has")} been approved for your ticket {order.Reference} ({OrderService.Describe(order)}).",
                    "We'll add you all to a private Discord group so you can plan your sessions.",
                ],
                ButtonLabel = "View your ticket",
                ButtonUrl = TicketLink(order),
            });
    }

    // a completed ticket's money reached a coach's or referrer's Stripe, PayPal or Venmo account
    public async Task PayoutSent(Order order, TicketPayout payout)
    {
        if (!(await accounts.Contacts([payout.RecipientId])).TryGetValue(payout.RecipientId, out var to)) return;
        // null for Stripe
        var wallet = payout.PayPalWallet;
        var account = $"{wallet?.ToString() ?? "Stripe"} account";
        Send(to.Email, $"You've been paid for ticket {order.Reference}", new EmailContent
        {
            Greeting = $"Hi {to.Name},",
            Heading = $"{payout.AmountCents / 100m:0.00} USD for ticket {order.Reference}",
            Paragraphs =
            [
                $"Ticket {order.Reference} is completed, and we sent {payout.AmountCents / 100m:0.00} USD to your {account}. That's your share after {(wallet is null ? "Stripe" : "PayPal")}'s processing fee.",
                wallet is null ? "Stripe moves it on to your bank account. Your Stripe dashboard shows when it arrives." : $"It's in your {wallet} balance now.",
            ],
            ButtonLabel = "See your payouts",
            ButtonUrl = $"{Site}/payouts",
        });
    }

    // the ticket is completed, but Stripe can't pay this person until they finish setting up
    public async Task PayoutWaiting(Order order, TicketPayout payout)
    {
        if (!(await accounts.Contacts([payout.RecipientId])).TryGetValue(payout.RecipientId, out var to)) return;
        Send(to.Email, $"Set up Stripe to get paid for ticket {order.Reference}", new EmailContent
        {
            Greeting = $"Hi {to.Name},",
            Heading = $"{payout.AmountCents / 100m:0.00} USD is waiting for you",
            Paragraphs =
            [
                $"Ticket {order.Reference} is completed. We can't send your {payout.AmountCents / 100m:0.00} USD yet, because your Stripe account isn't ready to receive it.",
                "Open your Payouts page and finish what Stripe asks for. The money is sent automatically once Stripe approves your account.",
            ],
            ButtonLabel = "Finish setting up",
            ButtonUrl = $"{Site}/payouts",
        });
    }

    // the same for a ticket paid with PayPal: they haven't said where to send it
    public async Task PayPalPayoutWaiting(Order order, TicketPayout payout)
    {
        if (!(await accounts.Contacts([payout.RecipientId])).TryGetValue(payout.RecipientId, out var to)) return;
        Send(to.Email, $"Tell us where to send your pay for ticket {order.Reference}", new EmailContent
        {
            Greeting = $"Hi {to.Name},",
            Heading = $"{payout.AmountCents / 100m:0.00} USD is waiting for you",
            Paragraphs =
            [
                $"Ticket {order.Reference} is completed. The customer paid with PayPal or Venmo, so your {payout.AmountCents / 100m:0.00} USD goes to your PayPal or Venmo too, and we don't have yours yet.",
                "Add your PayPal email or your Venmo on your Payouts page.",
            ],
            ButtonLabel = "Add PayPal or Venmo",
            ButtonUrl = $"{Site}/payouts",
        });
    }

    // someone's payouts go somewhere else from now on
    public async Task PayPalPayoutChanged(long userId, PayPalPayoutWallet? wallet, string? sendTo, bool keep)
    {
        if (!(await accounts.Contacts([userId])).TryGetValue(userId, out var to)) return;
        Send(to.Email, "Your payout details were changed", new EmailContent
        {
            Greeting = $"Hi {to.Name},",
            Heading = "Your payout details were changed",
            Paragraphs =
            [
                keep ? "Your part of tickets paid with PayPal or Venmo now stays in the business account."
                    : sendTo is null ? "Your PayPal or Venmo details were removed, so your part of tickets paid that way waits until you add new ones."
                    : $"Your part of tickets paid with PayPal or Venmo now goes to {wallet}: {sendTo}.",
                "If this wasn't you, change your password right away and message an admin.",
            ],
            ButtonLabel = "Check your payouts",
            ButtonUrl = $"{Site}/payouts",
        });
    }

    // an admin took the coach off a ticket: the coach hears it's no longer theirs, the buyer that we're finding another
    public async Task CoachRemoved(Order order, long coachId, TicketCoachPayout payout)
    {
        var contacts = await accounts.Contacts(new[] { coachId, order.BuyerId ?? 0 }.Where(id => id != 0));
        if (contacts.TryGetValue(coachId, out var coach))
            Send(coach.Email, $"You're no longer on ticket {order.Reference}", new EmailContent
            {
                Greeting = $"Hi {coach.Name},",
                Heading = $"Ticket {order.Reference} is moving to another coach",
                Paragraphs =
                [
                    $"An admin took you off ticket {order.Reference} ({OrderService.Describe(order)}). Please don't arrange any more sessions for it.",
                    payout.Amount > 0
                        ? $"You've earned {payout.Amount:0.00} USD for the work you completed on it. It's on your earnings page."
                        : "You had no completed sessions on it, so nothing was added to your earnings.",
                    "Message an admin if something doesn't look right.",
                ],
                ButtonLabel = "See your jobs",
                ButtonUrl = $"{Site}/coach",
            });
        if (order.BuyerId is { } buyerId && contacts.TryGetValue(buyerId, out var buyer))
            Send(buyer.Email, $"We're finding you another coach for ticket {order.Reference}", new EmailContent
            {
                Greeting = $"Hi {buyer.Name},",
                Heading = "We're finding you another coach",
                Paragraphs =
                [
                    $"Your ticket {order.Reference} ({OrderService.Describe(order)}) is moving to another coach. We'll email you as soon as they're approved.",
                    "Sessions you've already had stay on your ticket, and the time you haven't used is still yours.",
                ],
                ButtonLabel = "View your ticket",
                ButtonUrl = TicketLink(order),
            });
    }

    // the customer paid for a custom ticket: whoever opened it hears it, since they do the work
    public async Task CustomTicketPaid(Order order)
    {
        if (order.BoosterId is not { } coachId || !(await accounts.Contacts([coachId])).TryGetValue(coachId, out var coach)) return;
        Send(coach.Email, $"Ticket {order.Reference} is paid", new EmailContent
        {
            Greeting = $"Hi {coach.Name},",
            Heading = $"{order.CustomerName} paid for ticket {order.Reference}",
            Paragraphs =
            [
                $"Your custom ticket {order.Reference} ({OrderService.Describe(order)}) was paid: {order.QuotedPrice:0.00}.",
                "Before the first session, check on your ticket that the coaching agreement is signed. Log each session on the ticket when it's done. We suggest adding an Imgur screenshot of the completed service: it helps you if the payment is ever disputed.",
            ],
            ButtonLabel = "See your jobs",
            ButtonUrl = $"{Site}/coach",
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
        Send(buyer.Email, $"Refund of {amount:0.00} USD on ticket {order.Reference}", new EmailContent
        {
            Greeting = $"Hi {buyer.Name},",
            Heading = "Your refund is on its way",
            Paragraphs =
            [
                $"We've refunded {amount:0.00} USD on ticket {order.Reference} to your original payment method.",
                "Refunds usually show within 5–10 business days, depending on your bank.",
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
            Footnote = order.IsCustom ? "Questions? Email support@conquestcoaching.io." : "Questions? Message us on the ticket.",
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
        var what = request.Kind == MatchmakingKind.VodReview ? "a VOD review call" : request.Bracket is { } bracket ? $"{BracketLabel(bracket)} partners" : "partners";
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
        var what = request.Kind == MatchmakingKind.VodReview ? "VOD review call" : "session request";
        var heading = request.Status switch
        {
            MatchmakingStatus.InProgress => $"We're on your {what}",
            MatchmakingStatus.Done => request.Kind == MatchmakingKind.VodReview ? "Your VOD review call is done" : "Your session is set up",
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

    // the ticket is paid
    public async Task PaymentReceived(Order order)
    {
        if (order.BuyerId is not { } buyerId || !(await accounts.Contacts([buyerId])).TryGetValue(buyerId, out var buyer)) return;
        Send(buyer.Email, $"Payment received for ticket {order.Reference}", new EmailContent
        {
            Greeting = $"Hi {buyer.Name},",
            Heading = "Payment received",
            Paragraphs =
            [
                $"Thanks for paying for ticket {order.Reference} ({OrderService.Describe(order)}).",
                order.IsCustom ? "We'll be in touch to plan your first session." : "Next, we'll assign your coach. We'll email you as soon as that's done.",
            ],
            ButtonLabel = "View your ticket",
            ButtonUrl = TicketLink(order),
        });
    }

    // the coach logged a session: the customer hears about it, with nothing to do unless something is wrong
    public async Task SessionLogged(Order order, DateTimeOffset heldAt, int minutes)
    {
        if (order.BuyerId is not { } buyerId || !(await accounts.Contacts([buyerId])).TryGetValue(buyerId, out var buyer)) return;
        Send(buyer.Email, $"Your session on ticket {order.Reference}", new EmailContent
        {
            Greeting = $"Hi {buyer.Name},",
            Heading = "How was your session?",
            Paragraphs =
            [
                $"Your coach logged a {minutes}-minute session on {heldAt.UtcDateTime:MMMM d} (UTC) for ticket {order.Reference}.",
                "There's nothing you need to do. If something isn't right, report it on your ticket page and our team will look into it.",
            ],
            ButtonLabel = "See the session",
            ButtonUrl = TicketLink(order),
        });
    }

    // the customer reported a problem with a logged session: admins look into it
    public async Task SessionQuestioned(Order order, string note)
    {
        foreach (var (address, name) in await accounts.AdminContacts())
            Send(address, $"Problem reported on ticket {order.Reference}", new EmailContent
            {
                Greeting = $"Hi {name},",
                Heading = $"A customer reported a problem on {order.Reference}",
                Paragraphs = ["The customer reported a problem with a session their coach logged. It doesn't stop you from completing the ticket and paying the coach, so check with both of them first."],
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
                    (order.PayPalCaptureId is null ? "The customer's bank opened a chargeback" : "The customer opened a PayPal dispute") + $" for {amount:0.00} (reason: {reason.Replace('_', ' ')}).",
                    dueBy is { } d ? $"Evidence is due by {d.UtcDateTime:MMMM d, yyyy}." : "Answer it soon: there's a deadline for evidence.",
                    order.PayPalCaptureId is not null
                        ? "Answer it in PayPal's Resolution Center. The ticket's Evidence page has the records: save it as a PDF and attach it."
                        : "Open the ticket in Admin → Tickets → Evidence: it fills in the evidence in Stripe from the ticket's records for you to check and submit.",
                ],
                ButtonLabel = "Open Admin → Tickets",
                ButtonUrl = $"{Site}/admin",
            });
    }

    // a chargeback on a payment that isn't a ticket, such as a Matchmaking subscription: answered in Stripe
    public async Task OtherDisputeOpened(string disputeId, string reason, decimal amount, DateTimeOffset? dueBy)
    {
        foreach (var (address, name) in await accounts.AdminContacts())
            Send(address, "Chargeback on a payment that isn't a ticket", new EmailContent
            {
                Greeting = $"Hi {name},",
                Heading = "Chargeback on a payment that isn't a ticket",
                Paragraphs =
                [
                    $"A customer's bank opened a chargeback for {amount:0.00} USD (reason: {reason.Replace('_', ' ')}). It's most likely a Matchmaking subscription.",
                    dueBy is { } d ? $"Evidence is due by {d.UtcDateTime:MMMM d, yyyy}." : "Answer it soon: Stripe gives a deadline for evidence.",
                    $"Answer it in the Stripe dashboard under Disputes ({disputeId}). The member's requests and our replies are in Admin → Matchmaking.",
                ],
                ButtonLabel = "Open Admin → Matchmaking",
                ButtonUrl = $"{Site}/admin?tab=matchmaking",
            });
    }

    private static string A(string word) => ("aeiou".Contains(char.ToLowerInvariant(word[0])) ? "an " : "a ") + word;

    public void Send(string to, string subject, EmailContent content) => email.Enqueue(content.To(to, subject, Site));
}

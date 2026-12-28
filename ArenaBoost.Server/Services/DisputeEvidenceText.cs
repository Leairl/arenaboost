using System.Text;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;

namespace ArenaBoost.Server.Services;

// turns a ticket's paper trail into the text fields of a Stripe dispute's evidence. Stripe takes up to 20,000
// characters per field, so each is cut a little below that.
public static class DisputeEvidenceText
{
    private const int Max = 19000;
    // all Discord log excerpts together, so long logs leave room for the timeline and messages
    private const int LogBudget = 4000;

    public record Fields(string? PurchaseIp, string Product, string ServiceDate, string ActivityLog, string RefundPolicy, string Summary);

    public static Fields Build(TicketEvidenceDto ev)
    {
        var o = ev.Order;
        var hours = o.Hours is { } n ? $"{n} hour{(n == 1 ? "" : "s")}" : null;
        var name = o.IsCustom && !string.IsNullOrWhiteSpace(o.CustomTitle) ? o.CustomTitle : o.ServiceName;
        var what = o.IsCustom ? string.Join(", ", new[] { hours, o.CustomDescription?.Trim().TrimEnd('.') }.Where(x => !string.IsNullOrWhiteSpace(x)))
            : o.ServiceKind == ServiceKind.VodReview ? $"{hours ?? "a session"} of one-on-one review of the customer's recorded games"
            : o.IsPilot ? "pilot (account sharing)"
            : hours is not null ? $"{hours} of live coaching{(CoachingAgreement.IsThrees(o.ServiceName) ? " with two coaches" : "")}"
            : o.TargetRating == 0 ? "playing alongside our coaches on the customer's own character until the title is earned"
            : $"coaching from rating {o.CurrentRating} to {o.TargetRating}";

        var purchaseIp = ev.Events.FirstOrDefault(e => e.Kind == "checkout_started" && e.Ip is not null)?.Ip ?? ev.Agreement?.Ip;
        var firstSession = ev.Sessions.OrderBy(s => s.HeldAt).FirstOrDefault();
        var serviceDate = (firstSession?.HeldAt ?? o.PaidAt ?? o.CreatedAt).UtcDateTime.ToString("yyyy-MM-dd");

        var product = $"{name}: {what}. Ticket {o.Reference}, {o.QuotedPrice:0.00} USD. " +
            "An online coaching service, arranged over Discord and tracked on the customer's ticket page at ConquestCoaching.io" +
            (ev.Sessions.Count > 0 ? $", where the coach logged {ev.Sessions.Count} session{(ev.Sessions.Count == 1 ? "" : "s")}." : ".");

        var activity = new StringBuilder("Customer activity on the ticket (times UTC):\n");
        foreach (var e in ev.Events.Where(e => e.ActorRole == "Customer"))
            activity.Append($"{Time(e.At)}  {e.Detail}  [IP {e.Ip ?? "unknown"}; {e.UserAgent ?? "browser unknown"}]\n");
        foreach (var m in ev.Messages.Where(m => m.AuthorRole == "Customer"))
            activity.Append($"{Time(m.CreatedAt)}  Sent a message on the ticket\n");

        var refund = o.PolicyAcceptedAt is { } accepted
            ? (o.RefundTermsAcceptedAt is { } refundTerms
                  ? $"Before paying, the customer ticked two separate boxes: one accepting the cancellation and refund policy ({Time(refundTerms)} UTC) " +
                    $"and one accepting the service policy ({Time(accepted)} UTC), both version {o.PolicyVersion}. They were "
                  : $"Before paying, the customer ticked a box accepting the service policy (version {o.PolicyVersion}) on {Time(accepted)} UTC, ") +
              "shown next to the Pay button and published at https://conquestcoaching.io/policy. " +
              // the summary of the terms holds only for tickets that accepted the version that has them
              (string.CompareOrdinal(o.PolicyVersion, "2026-12-24") >= 0
                  ? "It gives a full refund when cancelled before the first session and a refund of " +
                    (o.IsCustom ? "the part not yet delivered" : "unused time") + " after that; sessions already delivered " +
                    "aren't refundable unless one wasn't delivered as described. " +
                    (o.ServiceKind == ServiceKind.Hourly ? "The service policy box also confirmed that the game account is a North American (NA) one. " : "")
                  : "") +
              (ev.Agreement is not null ? "The signed coaching agreement (clause 5) refers to it. " : "") +
              "Customers can ask for a refund on their ticket page."
            : "The refund policy is published at https://conquestcoaching.io/policy.";

        var sb = new StringBuilder();
        sb.Append($"Ticket {o.Reference}: {name}, {what}. Paid {o.QuotedPrice:0.00} USD on {Time(o.PaidAt)} UTC");
        if (o.PaymentMethodType == "card")
            sb.Append($" with a {o.CardBrand} card ending {o.PaymentLast4} (issued in {o.CardCountry}), 3D Secure: {o.ThreeDSecureResult ?? "not used"}");
        sb.Append($". Cardholder: {o.BillingName ?? "not recorded"}.\n\n");

        if (ev.Agreement is { } a)
        {
            sb.Append($"SIGNED COACHING AGREEMENT: signed electronically{(o.PaidAt is { } paidAt && a.SignedAt < paidAt ? " on the payment page, before paying," : "")} on {Time(a.SignedAt)} UTC as \"{a.SignedName}\" " +
                $"(billing name on the payment: {a.BillingName ?? "not recorded"}), from IP {a.Ip ?? "unknown"}, browser {a.UserAgent ?? "unknown"}" +
                $"{(a.SignedInToAccount ? ", signed in to the customer's account" : "")}. SHA-256 of the signed text: {a.TextSha256}. Full text:\n");
            sb.Append(a.Text).Append("\n\n");
        }
        else sb.Append("The customer hasn't signed the coaching agreement.\n\n");

        if (ev.Sessions.Count > 0)
        {
            sb.Append($"SESSIONS LOGGED BY THE COACH ({ev.Sessions.Count}, {ev.Sessions.Sum(s => s.Minutes)} minutes in all):\n");
            foreach (var s in ev.Sessions)
                sb.Append($"{Time(s.HeldAt)} UTC, {s.Minutes} min with {s.CoachName}: {s.Summary}" +
                    (s.ConfirmedAt is { } c ? $" [confirmed by the customer on {Time(c)}]"
                        : s.QuestionedAt is { } q ? $" [questioned by the customer on {Time(q)}: {s.QuestionNote}]" : "")
                    + (s.CallScreenshotUrl is null ? "" : $"\n    Screenshot of the Discord call and its length: {s.CallScreenshotUrl}")
                    + (s.GameScreenshotUrl is null ? "" : $"\n    Screenshot of the last game's result: {s.GameScreenshotUrl}")
                    + (s.VodUrl is null ? "" : $"\n    VOD: {s.VodUrl}")
                    + (s.DiscordUrl is null ? "" : $"\n    Discord: {s.DiscordUrl}")
                    + (s.DiscordLog is null ? "" : $"\n    Discord log on file, {s.DiscordLog.Length} characters (excerpt below)") + "\n");
            sb.Append('\n');
        }

        sb.Append("TICKET TIMELINE:\n");
        foreach (var e in ev.Events.Where(e => e.Kind != "viewed"))
            sb.Append($"{Time(e.At)}  {e.ActorRole}{(e.ActorName is null ? "" : $" ({e.ActorName})")}: {e.Detail}\n");

        // after the timeline, and short: the full logs are on the ticket's evidence page
        var logs = ev.Sessions.Where(s => s.DiscordLog is not null).ToList();
        if (logs.Count > 0)
        {
            var each = Math.Max(LogBudget / logs.Count, 200);
            sb.Append("\nDISCORD LOGS, pasted by the coach when logging the session:\n");
            foreach (var s in logs.Take(LogBudget / each))
                sb.Append($"Session on {Time(s.HeldAt)} UTC:\n{(s.DiscordLog!.Length <= each ? s.DiscordLog : s.DiscordLog[..each] + "… (cut)")}\n");
        }

        if (ev.Messages.Count > 0)
        {
            sb.Append("\nMESSAGES ON THE TICKET:\n");
            foreach (var m in ev.Messages)
                sb.Append($"{Time(m.CreatedAt)}  {m.AuthorRole} ({m.AuthorName}): {m.Body}\n");
        }

        return new Fields(purchaseIp, Cut(product), serviceDate, Cut(activity.ToString()), Cut(refund), Cut(sb.ToString()));
    }

    private static string Time(DateTimeOffset? t) => t?.UtcDateTime.ToString("yyyy-MM-dd HH:mm") ?? "unknown";

    private static string Cut(string s) => s.Length <= Max ? s : s[..(Max - 30)] + "\n… (cut; full record on file)";
}

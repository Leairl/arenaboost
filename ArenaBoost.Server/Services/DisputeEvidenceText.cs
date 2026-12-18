using System.Text;
using ArenaBoost.Server.Models;

namespace ArenaBoost.Server.Services;

// turns a ticket's paper trail into the text fields of a Stripe dispute's evidence. Stripe takes up to 20,000
// characters per field, so each is cut a little below that.
public static class DisputeEvidenceText
{
    private const int Max = 19000;

    public record Fields(string? PurchaseIp, string Product, string ServiceDate, string ActivityLog, string RefundPolicy, string Summary);

    public static Fields Build(TicketEvidenceDto ev)
    {
        var o = ev.Order;
        var what = o.IsPilot ? "pilot (account sharing)"
            : o.Hours is { } h ? $"{h} hour{(h == 1 ? "" : "s")} of live coaching"
            : o.TargetRating == 0 ? "playing alongside our coaches on the customer's own character until the title is earned"
            : $"coaching from rating {o.CurrentRating} to {o.TargetRating}";

        var purchaseIp = ev.Events.FirstOrDefault(e => e.Kind == "checkout_started" && e.Ip is not null)?.Ip ?? ev.Agreement?.Ip;
        var firstSession = ev.Sessions.OrderBy(s => s.HeldAt).FirstOrDefault();
        var serviceDate = (firstSession?.HeldAt ?? o.PaidAt ?? o.CreatedAt).UtcDateTime.ToString("yyyy-MM-dd");

        var product = $"{o.ServiceName}: {what}. Ticket {o.Reference}, {o.QuotedPrice:0.00} USD. " +
            "Online video-game coaching: live sessions over Discord between the customer and an assigned coach, " +
            "arranged and logged on the customer's ticket page at ConquestCoaching.io.";

        var activity = new StringBuilder("Customer activity on the ticket (times UTC):\n");
        foreach (var e in ev.Events.Where(e => e.ActorRole == "Customer"))
            activity.Append($"{Time(e.At)}  {e.Detail}  [IP {e.Ip ?? "unknown"}; {e.UserAgent ?? "browser unknown"}]\n");
        foreach (var m in ev.Messages.Where(m => m.AuthorRole == "Customer"))
            activity.Append($"{Time(m.CreatedAt)}  Sent a message on the ticket\n");

        var refund = o.PolicyAcceptedAt is { } accepted
            ? $"Before paying, the customer ticked a box accepting the service policy (version {o.PolicyVersion}) on {Time(accepted)} UTC, " +
              "shown next to the Pay button and published at https://conquestcoaching.io/policy. " +
              "The signed coaching agreement (clause 5) refers to it, and refunds for unused time are offered on request through the ticket page."
            : "The refund policy is published at https://conquestcoaching.io/policy.";

        var sb = new StringBuilder();
        sb.Append($"Ticket {o.Reference}: {o.ServiceName}, {what}. Paid {o.QuotedPrice:0.00} USD on {Time(o.PaidAt)} UTC");
        if (o.PaymentMethodType == "card")
            sb.Append($" with a {o.CardBrand} card ending {o.PaymentLast4} (issued in {o.CardCountry}), 3D Secure: {o.ThreeDSecureResult ?? "not used"}");
        sb.Append($". Cardholder: {o.BillingName ?? "not recorded"}.\n\n");

        if (ev.Agreement is { } a)
        {
            sb.Append($"SIGNED COACHING AGREEMENT: signed electronically on {Time(a.SignedAt)} UTC as \"{a.SignedName}\" " +
                $"(billing name on the payment: {a.BillingName ?? "not recorded"}), from IP {a.Ip ?? "unknown"}, browser {a.UserAgent ?? "unknown"}" +
                $"{(a.SignedInToAccount ? ", signed in to the customer's account" : "")}. SHA-256 of the signed text: {a.TextSha256}. Full text:\n");
            sb.Append(a.Text).Append("\n\n");
        }
        else sb.Append("The customer hasn't signed the coaching agreement.\n\n");

        if (ev.Sessions.Count > 0)
        {
            sb.Append($"SESSIONS DELIVERED ({ev.Sessions.Count}, {ev.Sessions.Sum(s => s.Minutes)} minutes in all):\n");
            foreach (var s in ev.Sessions)
                sb.Append($"{Time(s.HeldAt)} UTC, {s.Minutes} min with {s.CoachName}: {s.Summary}" +
                    (s.ConfirmedAt is { } c ? $" [confirmed by the customer on {Time(c)}]"
                        : s.QuestionedAt is { } q ? $" [questioned by the customer on {Time(q)}: {s.QuestionNote}]" : "") + "\n");
            sb.Append('\n');
        }

        sb.Append("TICKET TIMELINE:\n");
        foreach (var e in ev.Events.Where(e => e.Kind != "viewed"))
            sb.Append($"{Time(e.At)}  {e.ActorRole}{(e.ActorName is null ? "" : $" ({e.ActorName})")}: {e.Detail}\n");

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

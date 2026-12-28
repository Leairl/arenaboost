using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ArenaBoost.Server.Data;

// The coaching agreement the payer signs on the payment page. It's rendered for one ticket (who, what, how much),
// and the exact text signed is stored with the signature and its SHA-256, so it can be shown in a dispute unchanged.
// Change Version whenever the wording changes.
public static class CoachingAgreement
{
    public const string Version = "2026-12-28";

    // signerName is empty until it is signed; the stored text has the name that was typed
    public static string Render(Order order, string serviceName, ServiceKind? kind, string signerName)
    {
        // services sold until 2026-12-24 with a target or title; a ticket still open for one keeps the terms it was sold on
        var outcome = order.IsRetiredSale;
        var vod = !order.IsCustom && kind == ServiceKind.VodReview;
        var currentPolicy = string.CompareOrdinal(order.PolicyVersion ?? ServicePolicy.Version, "2026-12-24") >= 0;
        var price = order.QuotedPrice.ToString("0.00", CultureInfo.InvariantCulture);
        var hours = order.Hours is { } n ? $"{n} hour{(n == 1 ? "" : "s")} of " : "";
        var what = order.IsCustom ? $"{hours}{order.CustomDescription?.Trim().TrimEnd('.')}"
            : vod ? $"{hours}one-on-one review of the Client's recorded games with a coach"
            : order.IsPilot ? "a pilot: a coach plays on the Client's account to earn the title described below"
            : order.Hours is not null ? $"{hours}live coaching. The Client plays their own character and "
                + (IsThrees(serviceName) ? "two coaches play in the group with them" : "the coach plays in the group with them")
            : order.IsTitle ? "the Client plays on their own character alongside our coaches until they earn the title named above"
            : $"coaching from a rating of {order.CurrentRating} to {order.TargetRating}"
              + (order.GuaranteedHours is { } g ? $", reached within {g.ToString("0.#", CultureInfo.InvariantCulture)} hours of play or refunded in full" : "");
        var paid = order.PaidAt is { } p ? $" on {p.UtcDateTime:yyyy-MM-dd} (UTC)" : "";
        List<string> lines =
        [
            $"COACHING AGREEMENT (version {Version})",
            "",
            // signed before the ticket is paid, and often before it has a number
            .. (order.PaidAt is null ? Array.Empty<string>() : new[] { $"Ticket: {order.Reference}" }),
            $"Service: {(order.IsCustom && !string.IsNullOrWhiteSpace(order.CustomTitle) ? order.CustomTitle.Trim() : serviceName)}: {what}.",
            .. (string.IsNullOrWhiteSpace(order.CharacterUrl) ? Array.Empty<string>() : new[] { $"Character: {order.CharacterUrl}" }),
            order.PaidAt is null ? $"Price: {price} USD, charged once when the Client completes checkout."
                : $"Price: {price} USD, paid{paid}{(order.StripePaymentIntentId is not null ? " through Stripe" : order.PayPalCaptureId is not null ? " through PayPal" : "")}.",
            $"Client (the person who {(order.PaidAt is null ? "pays" : "paid")}): {(string.IsNullOrWhiteSpace(signerName) ? "the person signing below" : signerName)}",
            "",
            (order.PaidAt is null
                ? "1. The Client asks ConquestCoaching for the service above, agrees to pay the price above for it, and authorizes that payment. This agreement takes effect when the payment goes through."
                : "1. The Client asked ConquestCoaching for the service above, paid for it, and authorized that payment.")
                + (outcome || vod || !currentPolicy ? ""
                    : order.IsCustom ? " Sessions where a coach plays with the Client are only available for World of Warcraft accounts in the North American (NA) region."
                    : " The service is only available for World of Warcraft accounts in the North American (NA) region, and the Client confirms that the account it is for is one."),
            "2. The service is delivered online: sessions over Discord, arranged between the Client and the assigned coach. Each session is logged on the ticket with its date and length, and the Client can report any problem with it there.",
            !outcome
                ? "3. The Client pays for the coach's time and teaching. No rating, title or other result is promised."
                : "3. Results in rated play depend on the Client's own play and on matchmaking, so a rating or title is a goal of the sessions, not a promise, except where the service is sold as a guaranteed rating.",
            order.IsPilot
                ? "4. A pilot means account sharing. The Client accepted its risks when opening the ticket and gives the coach permission to log in for the purpose of this ticket only."
                : "4. No one logs in to the Client's account for a coaching service.",
            !outcome && currentPolicy
                ? "5. Cancellations and refunds follow the service policy (ConquestCoaching.io/policy): a full refund if the Client cancels before the first session, and a refund of " + (order.IsCustom ? "the part not yet delivered" : "unused time") + " after that. Sessions already delivered are not refundable, except a session that wasn't delivered as described. The Client asks for a refund on the ticket page."
                : "5. Refunds follow the service policy the Client accepted at checkout (ConquestCoaching.io/policy). Unused hours or unreached rating points can be refunded on request through the ticket page.",
            // custom tickets have no messages, so they name the support address too
            $"6. The Client agrees to raise any problem {(order.IsCustom ? "on the ticket page or at support@conquestcoaching.io" : "on the ticket")} first, so it can be fixed or refunded, before disputing the payment with their bank.",
            "7. Typing the Client's full name to sign is the Client's electronic signature (US ESIGN Act / UETA). The date, time, IP address and browser of the signature are recorded with it.",
        ];
        return string.Join("\n", lines);
    }

    // two coaches play with the customer in 3v3
    public static bool IsThrees(string? serviceName) => serviceName?.Contains("3v3", StringComparison.OrdinalIgnoreCase) == true;

    public static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    // "José  O'Neil-Smith" → "jose o neil smith": accents, case and punctuation don't count
    public static string Normalize(string name)
    {
        var decomposed = name.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetter(c) ? char.ToLowerInvariant(c) : ' ');
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}

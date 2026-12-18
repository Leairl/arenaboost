using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ArenaBoost.Server.Data;

// The coaching agreement the payer signs before the first session. It's rendered for one ticket (who, what, how much),
// and the exact text signed is stored with the signature and its SHA-256, so it can be shown in a dispute unchanged.
// Change Version whenever the wording changes.
public static class CoachingAgreement
{
    public const string Version = "2026-12-17";

    // signerName is empty until it is signed; the stored text has the name that was typed
    public static string Render(Order order, string serviceName, string signerName)
    {
        var price = order.QuotedPrice.ToString("0.00", CultureInfo.InvariantCulture);
        var what = order.IsPilot ? "a pilot: a coach plays on the Client's account to earn the title described below"
            : order.Hours is { } h ? $"{h} hour{(h == 1 ? "" : "s")} of live coaching"
            : order.IsTitle ? "the Client plays on their own character alongside our coaches until they earn the title named above"
            : $"coaching from a rating of {order.CurrentRating} to {order.TargetRating}"
              + (order.GuaranteedHours is { } g ? $", reached within {g.ToString("0.#", CultureInfo.InvariantCulture)} hours of play or refunded in full" : "");
        var paid = order.PaidAt is { } p ? $" on {p.UtcDateTime:yyyy-MM-dd} (UTC)" : "";
        var lines = new List<string>
        {
            $"COACHING AGREEMENT (version {Version})",
            "",
            $"Ticket: {order.Reference}",
            $"Service: {serviceName}: {what}.",
            $"Character: {order.CharacterUrl}",
            $"Price: {price} USD, paid{paid} through Stripe.",
            $"Client (the cardholder who paid): {(string.IsNullOrWhiteSpace(signerName) ? "the person signing below" : signerName)}",
            "",
            "1. The Client asked ConquestCoaching for the service above, paid for it, and authorized that payment.",
            "2. The service is delivered online: sessions over Discord, arranged between the Client and the assigned coach. Each session is logged on the ticket with its date and length, and the Client can confirm it there.",
            "3. Results in rated play depend on the Client's own play and on matchmaking, so a rating or title is a goal of the sessions, not a promise, except where the service is sold as a guaranteed rating.",
            order.IsPilot
                ? "4. A pilot means account sharing. The Client accepted its risks when opening the ticket and gives the coach permission to log in for the purpose of this ticket only."
                : "4. No one logs in to the Client's account for a coaching service.",
            "5. Refunds follow the service policy the Client accepted at checkout (ConquestCoaching.io/policy). Unused hours or unreached rating points can be refunded on request through the ticket page.",
            "6. The Client agrees to raise any problem on the ticket first, so it can be fixed or refunded, before disputing the payment with their bank.",
            "7. Signing below with the cardholder's name is the Client's electronic signature (US ESIGN Act / UETA). The date, time, IP address and browser of the signature are recorded with it.",
        };
        return string.Join("\n", lines);
    }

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

    // the typed name counts as the billing name when it's the same, the same words in another order
    // ("Smith John"), or the same first and last name with or without middle names
    public static bool NamesMatch(string typed, string billing)
    {
        var a = Normalize(typed).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var b = Normalize(billing).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (a.Length == 0 || b.Length == 0) return false;
        if (a.SequenceEqual(b)) return true;
        if (a.Order().SequenceEqual(b.Order())) return true;
        return a.Length >= 2 && b.Length >= 2 && a[0] == b[0] && a[^1] == b[^1];
    }

    // "John Smith" → "J*** S****", so the signer knows whose name to type without the page revealing it
    public static string Hint(string billing) => string.Join(' ',
        billing.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w[..1].ToUpperInvariant() + new string('*', Math.Max(w.Length - 1, 2))));
}

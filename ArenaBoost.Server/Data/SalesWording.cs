using System.Text.RegularExpressions;

namespace ArenaBoost.Server.Data;

// what staff write on a ticket or service is what the customer buys, and it goes to Stripe as the product. We only sell
// coaching, so text that offers something else is refused. Saying what isn't included ("no rating is guaranteed") is fine.
public static partial class SalesWording
{
    [GeneratedRegex(@"(?<!\b(?:no|not|never|without|don't|doesn't|isn't|aren't|won't)\s(?:[\w']+\s){0,4})" +
        @"\b(?<word>pilot(?:s|ed|ing)?|boost(?:s|ed|er|ers|ing)?|carry\s(?:runs?|services?)|vpns?|rmt|account[\s-]shar\w*|guarantee[sd]?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotCoaching();

    // the problem to show the person who wrote it, or null when the text is fine
    public static string? Problem(params string[] texts)
    {
        foreach (var text in texts)
            if (NotCoaching().Match(text.Replace('’', '\'')) is { Success: true } m)
                return $"\"{m.Groups["word"].Value}\" can't be part of what we sell. We only sell coaching time: no guaranteed results, no boosting and no playing on a customer's account.";
        return null;
    }
}

namespace ArenaBoost.Server.Data;

public record ComplianceRule(string Text, bool CoachesOnly);

// what coach and advertiser applicants agree to. Change a text → bump its version, so the site knows
// who agreed to which wording (applications and contracts store the version they accepted).
public static class ApplicationTerms
{
    // coaches need several Rank 1 titles; staff check the claim during review
    public const int MinimumRank1Titles = 2;

    public const string RulesVersion = "2026-12-17";

    public static readonly IReadOnlyList<ComplianceRule> Rules =
    [
        new("No cheating, hacking, bots or third-party programs, on any account, ever.", false),
        new("Customers pay through ConquestCoaching only. Never ask for or accept a direct or private payment, tip or side deal, and never take a customer off the site.", false),
        new("Keep customers' accounts, characters and personal details private, and use any account access only for the service they ordered.", false),
        new("Follow the communication standards and order-handling rules in the study guide staff give you on Discord.", false),
        new("Take the skill tests staff run from time to time, and keep your play at the level you applied with.", true),
        new("Finish onboarding before you start: sign the Freelance Services contract and verify your identity with a government-issued ID and a selfie.", false),
        new("Breaking these rules can end your role and your access to the site.", false),
    ];

    // NOTE for the owner: plain-language draft. Have it reviewed by a lawyer before launch, then bump the version.
    public const string ContractVersion = "2026-12-17";

    public static readonly IReadOnlyList<string> Contract =
    [
        "This Freelance Services Agreement is between ConquestCoaching (\"we\") and you, the person signing below.",
        "1. Independent contractor. You work for us as an independent contractor, not an employee. You choose which tickets to take, use your own equipment, and are responsible for your own taxes.",
        "2. Services. You provide the coaching or advertising services on the tickets we give you, to the standard in the service listing and the study guide we provide.",
        "3. Payment. We collect every customer payment and pay you your share as shown on your earnings page. You do not accept payment from customers in any other way.",
        "4. Conduct. You follow the compliance rules you accepted when you applied. We can end this agreement and your role if you break them.",
        "5. Confidentiality. You keep customer details, account access and our internal documents private, during this agreement and after it ends.",
        "6. Identity and age. The identity you verify with us is your own, and you are at least 18 years old.",
        "7. Ending. Either of us can end this agreement at any time. Work you already completed is paid as normal.",
    ];

    public static IEnumerable<ComplianceRule> RulesFor(string role) =>
        Rules.Where(r => !r.CoachesOnly || role == RoleNames.Coach);
}

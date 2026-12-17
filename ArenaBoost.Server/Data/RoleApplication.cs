namespace ArenaBoost.Server.Data;

// where an application to coach or advertise is. Submitted → staff review → Accepted (onboarding) → Onboarded,
// or Declined. The role is granted only on Onboarded, once every onboarding step is done.
public enum RoleApplicationStatus
{
    Submitted,
    Accepted,
    Declined,
    Onboarded,
}

// the steps staff confirm during onboarding; the contract is signed by the applicant themselves
public enum OnboardingStep
{
    // staff reached out on Discord and gave them the study guide
    Discord,
    // they passed an ID check (government ID plus a selfie) done outside the site; only the result is kept here
    Identity,
}

// someone asking to be a coach or an advertiser, with the experience they claim and their onboarding progress
public class RoleApplication
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string Role { get; set; } = "";
    public RoleApplicationStatus Status { get; set; }

    // what they claim; staff check it during review
    public int Rank1Titles { get; set; }
    public int? PeakRating { get; set; }
    public string? Characters { get; set; }
    public string? Experience { get; set; }

    // the compliance rules they accepted (ApplicationTerms.RulesVersion at the time)
    public string RulesVersion { get; set; } = "";
    public DateTimeOffset RulesAcceptedAt { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }
    public long? DecidedById { get; set; }
    public string? DecisionNote { get; set; }

    public DateTimeOffset? DiscordOnboardedAt { get; set; }
    public long? DiscordOnboardedById { get; set; }

    // the Freelance Services contract, signed by typing their full legal name
    public string? ContractVersion { get; set; }
    public string? ContractSignedName { get; set; }
    public DateTimeOffset? ContractSignedAt { get; set; }

    // no ID images are stored: staff record that the check passed and where (e.g. the verification service's reference)
    public DateTimeOffset? IdentityVerifiedAt { get; set; }
    public long? IdentityVerifiedById { get; set; }
    public string? IdentityNote { get; set; }

    public DateTimeOffset? OnboardedAt { get; set; }
}

// coaches are tested from time to time to keep quality up; staff log each test here
public class SkillTest
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public DateTimeOffset TestedAt { get; set; }
    public bool Passed { get; set; }
    public string Note { get; set; } = "";
    public long? TestedById { get; set; }
}

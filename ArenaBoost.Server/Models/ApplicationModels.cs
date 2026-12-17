using System.ComponentModel.DataAnnotations;
using ArenaBoost.Server.Data;

namespace ArenaBoost.Server.Models;

public class ComplianceRuleDto
{
    public string Text { get; set; } = "";
    public bool CoachesOnly { get; set; }
}

// the rules and contract applicants see, with their versions so the site can tell if they changed meanwhile
public class ApplicationTermsDto
{
    public int MinimumRank1Titles { get; set; }
    public string RulesVersion { get; set; } = "";
    public List<ComplianceRuleDto> Rules { get; set; } = [];
    public string ContractVersion { get; set; } = "";
    public List<string> Contract { get; set; } = [];
}

public class SubmitApplicationRequest
{
    // Coach or Advertiser
    [Required, StringLength(32)]
    public string Role { get; set; } = "";

    [Range(0, 100)]
    public int Rank1Titles { get; set; }

    [Range(0, 5000)]
    public int? PeakRating { get; set; }

    // characters and armory links, one per line
    [StringLength(1000)]
    public string? Characters { get; set; }

    [StringLength(2000)]
    public string? Experience { get; set; }

    // onboarding happens on Discord, so everyone who applies gives one
    [Required, StringLength(64, MinimumLength = 2)]
    public string DiscordId { get; set; } = "";

    public bool AcceptRules { get; set; }

    [Required, StringLength(32)]
    public string RulesVersion { get; set; } = "";
}

public class SignContractRequest
{
    [Required, StringLength(120, MinimumLength = 3)]
    public string FullName { get; set; } = "";

    public bool Agree { get; set; }

    [Required, StringLength(32)]
    public string ContractVersion { get; set; } = "";
}

// an application as its applicant sees it
public class ApplicationDto
{
    public long Id { get; set; }
    public string Role { get; set; } = "";
    public RoleApplicationStatus Status { get; set; }
    public int Rank1Titles { get; set; }
    public int? PeakRating { get; set; }
    public string? Characters { get; set; }
    public string? Experience { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public DateTimeOffset? DiscordOnboardedAt { get; set; }
    public DateTimeOffset? ContractSignedAt { get; set; }
    public string? ContractSignedName { get; set; }
    public DateTimeOffset? IdentityVerifiedAt { get; set; }
    public DateTimeOffset? OnboardedAt { get; set; }
}

public class SkillTestDto
{
    public long Id { get; set; }
    public DateTimeOffset TestedAt { get; set; }
    public bool Passed { get; set; }
    public string Note { get; set; } = "";
    public string? TestedBy { get; set; }
}

// an application as staff see it: who applied, who decided, and (for coaches) their skill tests
public class ApplicationAdminDto
{
    public ApplicationDto Application { get; set; } = new();
    public long UserId { get; set; }
    public string DisplayName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? DiscordId { get; set; }
    public string CurrentRole { get; set; } = "";
    public string? DecidedBy { get; set; }
    public string? IdentityNote { get; set; }
    public List<SkillTestDto> Tests { get; set; } = [];
}

public class DecideApplicationRequest
{
    public long Id { get; set; }
    public bool Accept { get; set; }

    // sent to the applicant in the email
    [StringLength(500)]
    public string? Note { get; set; }
}

public class CompleteOnboardingStepRequest
{
    public long Id { get; set; }
    public OnboardingStep Step { get; set; }

    // for Identity: how it was checked, e.g. the verification service and its reference
    [StringLength(200)]
    public string? Note { get; set; }
}

public class RecordSkillTestRequest
{
    public long UserId { get; set; }
    public bool Passed { get; set; }

    [Required, StringLength(500, MinimumLength = 3)]
    public string Note { get; set; } = "";
}

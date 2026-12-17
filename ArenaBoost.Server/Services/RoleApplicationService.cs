using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// applying to coach or advertise, staff review, and onboarding. Becoming a coach or advertiser:
//   1. apply with your experience and accept the compliance rules
//   2. staff review it (we aim for 1 to 3 business days) and email the answer
//   3. once accepted: staff onboard you on Discord with the study guide, you sign the Freelance Services contract,
//      and you pass an ID check (government ID plus a selfie, done outside the site)
//   4. when all three are done the role is granted
// Coaches are then tested from time to time (RecordTest).
public class RoleApplicationService(AppDbContext db, AccountService accounts, NotificationService notify)
{
    public static ApplicationTermsDto Terms() => new()
    {
        MinimumRank1Titles = ApplicationTerms.MinimumRank1Titles,
        RulesVersion = ApplicationTerms.RulesVersion,
        Rules = ApplicationTerms.Rules.Select(r => new ComplianceRuleDto { Text = r.Text, CoachesOnly = r.CoachesOnly }).ToList(),
        ContractVersion = ApplicationTerms.ContractVersion,
        Contract = [.. ApplicationTerms.Contract],
    };

    // the applicant's latest application, or null
    public async Task<ApplicationDto?> Mine(long userId) =>
        await Latest(userId) is { } a ? ToDto(a) : null;

    public async Task<ApplicationDto> Submit(long userId, SubmitApplicationRequest request)
    {
        var role = request.Role.Trim();
        if (!RoleNames.Requestable.Contains(role)) throw new AccountException("You can apply to be a Coach or an Advertiser.");

        var current = await accounts.RoleOf(userId);
        if (current == RoleNames.Admin) throw new AccountException("Admins already have every permission.");
        if (current == role) throw new AccountException($"You're already {A(role)}.");
        if (await Latest(userId) is { Status: RoleApplicationStatus.Submitted or RoleApplicationStatus.Accepted })
            throw new AccountException("You already have an application in progress.");

        if (!request.AcceptRules) throw new AccountException("Accept the rules to apply.");
        if (request.RulesVersion != ApplicationTerms.RulesVersion)
            throw new AccountException("The rules changed while you were applying. Read them again, then accept.");

        var characters = Clean(request.Characters);
        var experience = Clean(request.Experience);
        if (role == RoleNames.Coach)
        {
            if (request.Rank1Titles < ApplicationTerms.MinimumRank1Titles)
                throw new AccountException($"Coaches need at least {ApplicationTerms.MinimumRank1Titles} Rank 1 titles.");
            if (characters is null) throw new AccountException("List the characters you earned your titles on.");
            if (experience is null || experience.Length < 20) throw new AccountException("Tell us about your experience (at least 20 characters).");
        }

        await accounts.SetDiscordId(userId, request.DiscordId.Trim());
        var now = DateTimeOffset.UtcNow;
        var application = new RoleApplication
        {
            UserId = userId,
            Role = role,
            Status = RoleApplicationStatus.Submitted,
            Rank1Titles = request.Rank1Titles,
            PeakRating = request.PeakRating,
            Characters = characters,
            Experience = experience,
            RulesVersion = ApplicationTerms.RulesVersion,
            RulesAcceptedAt = now,
            SubmittedAt = now,
        };
        db.RoleApplications.Add(application);
        await db.SaveChangesAsync();
        await notify.ApplicationSubmitted(application);
        return ToDto(application);
    }

    public async Task<ApplicationDto> SignContract(long userId, SignContractRequest request)
    {
        var application = await Latest(userId);
        if (application is not { Status: RoleApplicationStatus.Accepted })
            throw new AccountException("You can sign the contract once your application is accepted.");
        if (application.ContractSignedAt is not null) throw new AccountException("You've already signed the contract.");
        if (!request.Agree) throw new AccountException("Tick the box to agree to the contract.");
        if (request.ContractVersion != ApplicationTerms.ContractVersion)
            throw new AccountException("The contract changed while you were reading it. Read it again, then sign.");

        application.ContractVersion = ApplicationTerms.ContractVersion;
        application.ContractSignedName = request.FullName.Trim();
        application.ContractSignedAt = DateTimeOffset.UtcNow;
        await FinishIfReady(application);
        await db.SaveChangesAsync();
        return ToDto(application);
    }

    // staff

    public async Task<List<ApplicationAdminDto>> List()
    {
        var applications = await db.RoleApplications.AsNoTracking().OrderByDescending(a => a.SubmittedAt).Take(300).ToListAsync();
        var userIds = applications.Select(a => a.UserId).Distinct().ToList();
        var tests = await db.SkillTests.AsNoTracking().Where(t => userIds.Contains(t.UserId))
            .OrderByDescending(t => t.TestedAt).ToListAsync();
        var people = await accounts.Names(applications.Select(a => (long?)a.UserId)
            .Concat(applications.Select(a => a.DecidedById))
            .Concat(tests.Select(t => t.TestedById)));
        var contacts = await accounts.Contacts(userIds);
        var roles = await accounts.RolesOf(userIds);

        return applications.Select(a => new ApplicationAdminDto
        {
            Application = ToDto(a),
            UserId = a.UserId,
            DisplayName = people.GetValueOrDefault(a.UserId).Name ?? "",
            Email = contacts.TryGetValue(a.UserId, out var c) ? c.Email : "",
            DiscordId = people.GetValueOrDefault(a.UserId).DiscordId,
            CurrentRole = roles.GetValueOrDefault(a.UserId, ""),
            DecidedBy = a.DecidedById is { } d ? people.GetValueOrDefault(d).Name : null,
            IdentityNote = a.IdentityNote,
            Tests = a.Role != RoleNames.Coach ? [] : tests.Where(t => t.UserId == a.UserId).Take(10).Select(t => new SkillTestDto
            {
                Id = t.Id,
                TestedAt = t.TestedAt,
                Passed = t.Passed,
                Note = t.Note,
                TestedBy = t.TestedById is { } by ? people.GetValueOrDefault(by).Name : null,
            }).ToList(),
        }).ToList();
    }

    public async Task Decide(long staffId, DecideApplicationRequest request)
    {
        var application = await Find(request.Id);
        if (application.Status != RoleApplicationStatus.Submitted) throw new AccountException("This application was already decided.");
        if (application.UserId == staffId) throw new AccountException("You can't decide your own application.");

        application.Status = request.Accept ? RoleApplicationStatus.Accepted : RoleApplicationStatus.Declined;
        application.DecidedAt = DateTimeOffset.UtcNow;
        application.DecidedById = staffId;
        application.DecisionNote = Clean(request.Note);
        await db.SaveChangesAsync();
        await notify.ApplicationDecided(application);
    }

    public async Task CompleteStep(long staffId, CompleteOnboardingStepRequest request)
    {
        var application = await Find(request.Id);
        if (application.Status != RoleApplicationStatus.Accepted) throw new AccountException("Only accepted applications are onboarded.");
        if (application.UserId == staffId) throw new AccountException("You can't onboard yourself.");
        var now = DateTimeOffset.UtcNow;
        switch (request.Step)
        {
            case OnboardingStep.Discord:
                if (application.DiscordOnboardedAt is not null) throw new AccountException("Discord onboarding is already done.");
                application.DiscordOnboardedAt = now;
                application.DiscordOnboardedById = staffId;
                break;
            case OnboardingStep.Identity:
                if (application.IdentityVerifiedAt is not null) throw new AccountException("Their identity is already verified.");
                var note = Clean(request.Note);
                if (note is null || note.Length < 3) throw new AccountException("Say how their ID was checked (for example the verification service and its reference).");
                application.IdentityVerifiedAt = now;
                application.IdentityVerifiedById = staffId;
                application.IdentityNote = note;
                break;
            default:
                throw new AccountException("There's no such step.");
        }
        await FinishIfReady(application);
        await db.SaveChangesAsync();
    }

    public async Task RecordTest(long staffId, RecordSkillTestRequest request)
    {
        if (await accounts.RoleOf(request.UserId) != RoleNames.Coach) throw new AccountException("Only coaches are skill-tested.");
        if (request.UserId == staffId) throw new AccountException("You can't record your own test.");
        db.SkillTests.Add(new SkillTest
        {
            UserId = request.UserId,
            TestedAt = DateTimeOffset.UtcNow,
            Passed = request.Passed,
            Note = request.Note.Trim(),
            TestedById = staffId,
        });
        await db.SaveChangesAsync();
    }

    // account deletion: what they wrote about themselves goes, the decision trail stays
    public Task Forget(long userId) => db.RoleApplications.Where(a => a.UserId == userId)
        .ExecuteUpdateAsync(s => s
            .SetProperty(a => a.Characters, (string?)null)
            .SetProperty(a => a.Experience, (string?)null)
            .SetProperty(a => a.ContractSignedName, a => a.ContractSignedName == null ? null : "(deleted)"));

    // when Discord onboarding, the contract and the ID check are all done, they get the role
    private async Task FinishIfReady(RoleApplication application)
    {
        if (application.DiscordOnboardedAt is null || application.ContractSignedAt is null || application.IdentityVerifiedAt is null) return;
        application.Status = RoleApplicationStatus.Onboarded;
        application.OnboardedAt = DateTimeOffset.UtcNow;
        await accounts.GrantRole(application.UserId, application.Role);
        await notify.ApplicationOnboarded(application);
    }

    private Task<RoleApplication?> Latest(long userId) =>
        db.RoleApplications.Where(a => a.UserId == userId).OrderByDescending(a => a.SubmittedAt).ThenByDescending(a => a.Id).FirstOrDefaultAsync();

    private async Task<RoleApplication> Find(long id) =>
        await db.RoleApplications.FirstOrDefaultAsync(a => a.Id == id) ?? throw new OrderNotFoundException();

    private static ApplicationDto ToDto(RoleApplication a) => new()
    {
        Id = a.Id,
        Role = a.Role,
        Status = a.Status,
        Rank1Titles = a.Rank1Titles,
        PeakRating = a.PeakRating,
        Characters = a.Characters,
        Experience = a.Experience,
        SubmittedAt = a.SubmittedAt,
        DecidedAt = a.DecidedAt,
        DecisionNote = a.DecisionNote,
        DiscordOnboardedAt = a.DiscordOnboardedAt,
        ContractSignedAt = a.ContractSignedAt,
        ContractSignedName = a.ContractSignedName,
        IdentityVerifiedAt = a.IdentityVerifiedAt,
        OnboardedAt = a.OnboardedAt,
    };

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    public static string A(string role) => role == RoleNames.Advertiser ? "an advertiser" : "a coach";
}

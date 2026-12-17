using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Tests.Infrastructure;

namespace ArenaBoost.Server.Tests;

// becoming a coach or an advertiser: apply with experience and the rules, staff review, then onboarding
[Collection(AppCollection.Name)]
public class ApplicationTests(AppFactory app)
{
    private async Task<TestPlayer> Admin()
    {
        var admin = await TestPlayer.Create(app);
        await app.MakeAdmin(admin);
        await admin.SignInAgain();
        return admin;
    }

    private static SubmitApplicationRequest Coach(int titles = 3, bool accept = true, string? version = null) => new()
    {
        Role = RoleNames.Coach,
        Rank1Titles = titles,
        PeakRating = 3300,
        Characters = "Frostmage - Tichondrius\nhttps://worldofwarcraft.blizzard.com/character/us/tichondrius/frostmage",
        Experience = "Rank 1 mage for three seasons, coached friends to 2400 in 3v3.",
        DiscordId = "frostmage",
        AcceptRules = accept,
        RulesVersion = version ?? ApplicationTerms.RulesVersion,
    };

    private static Task<HttpResponseMessage> Submit(TestPlayer p, SubmitApplicationRequest r) =>
        p.Http.PostAsJsonAsync("/api/Application/Submit", r, TestPlayer.Json);

    private static async Task<string> Error(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<ApplicationDto> Mine(TestPlayer p) =>
        await TestPlayer.Read<ApplicationDto>(await p.Http.GetAsync("/api/Application/Mine"));

    private static async Task<string> Role(TestPlayer p) =>
        (await TestPlayer.Read<CurrentUserDto>(await p.Http.GetAsync("/api/Account/Me"))).Role;

    private static Task<HttpResponseMessage> Decide(TestPlayer admin, long id, bool accept, string? note = null) =>
        admin.Http.PostAsJsonAsync("/api/Admin/DecideApplication", new DecideApplicationRequest { Id = id, Accept = accept, Note = note }, TestPlayer.Json);

    private static Task<HttpResponseMessage> Step(TestPlayer admin, long id, OnboardingStep step, string? note = null) =>
        admin.Http.PostAsJsonAsync("/api/Admin/CompleteOnboardingStep", new CompleteOnboardingStepRequest { Id = id, Step = step, Note = note }, TestPlayer.Json);

    private static Task<HttpResponseMessage> Sign(TestPlayer p, bool agree = true) =>
        p.Http.PostAsJsonAsync("/api/Application/SignContract",
            new SignContractRequest { FullName = "Alex Frost", Agree = agree, ContractVersion = ApplicationTerms.ContractVersion }, TestPlayer.Json);

    [Fact]
    public async Task A_coach_needs_titles_and_the_rules_and_gets_the_role_only_after_onboarding()
    {
        var admin = await Admin();
        var applicant = await TestPlayer.Create(app);
        Assert.Equal(HttpStatusCode.NoContent, (await applicant.Http.GetAsync("/api/Application/Mine")).StatusCode);

        Assert.Contains("at least 2 Rank 1", await Error(await Submit(applicant, Coach(titles: 1))));
        Assert.Contains("Accept the rules", await Error(await Submit(applicant, Coach(accept: false))));
        Assert.Contains("rules changed", await Error(await Submit(applicant, Coach(version: "1999-01-01"))));
        var thin = Coach();
        thin.Experience = "trust me";
        Assert.Contains("Tell us about your experience", await Error(await Submit(applicant, thin)));
        var noCharacters = Coach();
        noCharacters.Characters = " ";
        Assert.Contains("List the characters", await Error(await Submit(applicant, noCharacters)));

        var submitted = await TestPlayer.Read<ApplicationDto>(await Submit(applicant, Coach()));
        Assert.Equal(RoleApplicationStatus.Submitted, submitted.Status);
        Assert.Contains("already have an application", await Error(await Submit(applicant, Coach())));

        // nothing to sign before staff accept them
        Assert.Contains("once your application is accepted", await Error(await Sign(applicant)));

        var listed = (await TestPlayer.Read<List<ApplicationAdminDto>>(await admin.Http.GetAsync("/api/Admin/GetApplications")))
            .Single(a => a.Application.Id == submitted.Id);
        Assert.Equal("frostmage", listed.DiscordId);
        Assert.Equal(3, listed.Application.Rank1Titles);

        await TestPlayer.Read<bool>(await Decide(admin, submitted.Id, accept: true, note: "Welcome! Check Discord."));
        Assert.Equal(RoleApplicationStatus.Accepted, (await Mine(applicant)).Status);
        Assert.Contains("already decided", await Error(await Decide(admin, submitted.Id, accept: false)));

        // each onboarding step on its own isn't enough
        await TestPlayer.Read<bool>(await Step(admin, submitted.Id, OnboardingStep.Discord));
        Assert.Contains("Tick the box", await Error(await Sign(applicant, agree: false)));
        await TestPlayer.Read<ApplicationDto>(await Sign(applicant));
        Assert.Contains("already signed", await Error(await Sign(applicant)));
        Assert.Equal(RoleNames.Buyer, await Role(applicant));

        Assert.Contains("how their ID was checked", await Error(await Step(admin, submitted.Id, OnboardingStep.Identity)));
        await TestPlayer.Read<bool>(await Step(admin, submitted.Id, OnboardingStep.Identity, "Stripe Identity vs_test_123"));

        var done = await Mine(applicant);
        Assert.Equal(RoleApplicationStatus.Onboarded, done.Status);
        Assert.Equal("Alex Frost", done.ContractSignedName);
        Assert.Equal(RoleNames.Coach, await Role(applicant));
        Assert.Contains("already a coach", await Error(await Submit(applicant, Coach())));

        // coaches are tested from time to time
        var userId = await app.UserId(applicant);
        await TestPlayer.Read<bool>(await admin.Http.PostAsJsonAsync("/api/Admin/RecordSkillTest",
            new RecordSkillTestRequest { UserId = userId, Passed = true, Note = "3v3 review, solid" }, TestPlayer.Json));
        var tested = (await TestPlayer.Read<List<ApplicationAdminDto>>(await admin.Http.GetAsync("/api/Admin/GetApplications")))
            .Single(a => a.Application.Id == submitted.Id);
        Assert.True(Assert.Single(tested.Tests).Passed);
    }

    [Fact]
    public async Task An_advertiser_applies_without_titles_but_must_accept_the_rules_and_can_reapply_when_declined()
    {
        var admin = await Admin();
        var applicant = await TestPlayer.Create(app);
        var advertiser = new SubmitApplicationRequest
        {
            Role = RoleNames.Advertiser,
            DiscordId = "streamer",
            RulesVersion = ApplicationTerms.RulesVersion,
        };
        Assert.Contains("Accept the rules", await Error(await Submit(applicant, advertiser)));

        advertiser.AcceptRules = true;
        var first = await TestPlayer.Read<ApplicationDto>(await Submit(applicant, advertiser));
        Assert.Null(first.Characters);
        await TestPlayer.Read<bool>(await Decide(admin, first.Id, accept: false, note: "Come back with an audience."));
        var declined = await Mine(applicant);
        Assert.Equal(RoleApplicationStatus.Declined, declined.Status);
        Assert.Equal("Come back with an audience.", declined.DecisionNote);

        // optional character experience is kept when given
        advertiser.Characters = "Healbot - Area 52";
        var second = await TestPlayer.Read<ApplicationDto>(await Submit(applicant, advertiser));
        Assert.Equal("Healbot - Area 52", second.Characters);

        await TestPlayer.Read<bool>(await Decide(admin, second.Id, accept: true));
        await TestPlayer.Read<bool>(await Step(admin, second.Id, OnboardingStep.Identity, "Checked by video call"));
        await TestPlayer.Read<ApplicationDto>(await Sign(applicant));
        await TestPlayer.Read<bool>(await Step(admin, second.Id, OnboardingStep.Discord));
        Assert.Equal(RoleNames.Advertiser, await Role(applicant));

        // skill tests are for coaches
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/Admin/RecordSkillTest",
            new RecordSkillTestRequest { UserId = await app.UserId(applicant), Passed = true, Note = "n/a" }, TestPlayer.Json)).StatusCode);
    }

    [Fact]
    public async Task Applicants_cannot_review_or_onboard_themselves()
    {
        var applicant = await TestPlayer.Create(app);
        var mine = await TestPlayer.Read<ApplicationDto>(await Submit(applicant, Coach()));

        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(applicant, mine.Id, accept: true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Step(applicant, mine.Id, OnboardingStep.Identity, "trust me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await applicant.Http.GetAsync("/api/Admin/GetApplications")).StatusCode);

        // signed out: the rules are readable, applying isn't
        var visitor = app.CreateClient();
        var terms = await TestPlayer.Read<ApplicationTermsDto>(await visitor.GetAsync("/api/Application/Terms"));
        Assert.Equal(2, terms.MinimumRank1Titles);
        Assert.Contains(terms.Rules, r => r.CoachesOnly);
        Assert.NotEmpty(terms.Contract);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostAsJsonAsync("/api/Application/Submit", Coach(), TestPlayer.Json)).StatusCode);
    }
}

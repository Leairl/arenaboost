using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// customers we served off the site review us through a one-time link an admin makes
[Collection(AppCollection.Name)]
public class ReviewInviteTests(AppFactory app)
{
    private async Task<TestPlayer> Admin()
    {
        var admin = await TestPlayer.Create(app);
        await app.MakeAdmin(admin);
        await admin.SignInAgain();
        return admin;
    }

    private static async Task<ReviewInviteDto> Invite(TestPlayer admin, string customer = "Kaz", string service = "3v3 coaching", string? coach = "Awaken") =>
        await TestPlayer.Read<ReviewInviteDto>(await admin.Http.PostAsJsonAsync("/api/Admin/CreateReviewInvite",
            new CreateReviewInviteRequest { CustomerName = customer, ServiceName = service, CoachName = coach }, TestPlayer.Json));

    private Task<HttpResponseMessage> Write(string token, int rating = 5, string body = "Hit 2100 in three evenings, great coach.", string? name = null) =>
        app.CreateClient().PostAsJsonAsync("/api/Review/CreateFromInvite",
            new CreateInvitedReviewRequest { Token = token, Rating = rating, Body = body, AuthorName = name }, TestPlayer.Json);

    private async Task<ReviewSummaryDto> Public() =>
        await TestPlayer.Read<ReviewSummaryDto>(await app.CreateClient().GetAsync("/api/Review/Public"));

    [Fact]
    public async Task An_invited_customer_reviews_once_and_it_shows_on_the_site()
    {
        var admin = await Admin();
        var invite = await Invite(admin, customer: "Mira Invite", service: "2v2 coaching before launch");
        Assert.False(string.IsNullOrEmpty(invite.Token));
        Assert.Equal(ReviewInviteStatus.Waiting, invite.Status);

        var info = await TestPlayer.Read<ReviewInviteInfoDto>(await app.CreateClient().GetAsync($"/api/Review/Invite?token={invite.Token}"));
        Assert.Equal("Mira Invite", info.CustomerName);
        Assert.Null(info.Review);

        var review = await TestPlayer.Read<ReviewDto>(await Write(invite.Token!, rating: 4, name: "Mira K."));
        Assert.True(review.Invited);
        Assert.Equal("Mira K.", review.AuthorName);
        Assert.Equal("Awaken", review.CoachName);

        var shown = (await Public()).Reviews.Single(r => r.AuthorName == "Mira K.");
        Assert.Equal("2v2 coaching before launch", shown.ServiceName);
        Assert.True(shown.Invited);

        // the link works once
        Assert.Equal(HttpStatusCode.BadRequest, (await Write(invite.Token!)).StatusCode);
        var after = await TestPlayer.Read<ReviewInviteInfoDto>(await app.CreateClient().GetAsync($"/api/Review/Invite?token={invite.Token}"));
        Assert.Equal(ReviewInviteStatus.Reviewed, after.Status);
        Assert.NotNull(after.Review);

        // a used invite stays with its review
        var list = await TestPlayer.Read<List<ReviewInviteDto>>(await admin.Http.GetAsync("/api/Admin/GetReviewInvites"));
        var listed = list.Single(i => i.Id == invite.Id);
        Assert.Equal(ReviewInviteStatus.Reviewed, listed.Status);
        Assert.Null(listed.Token);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/Admin/DeleteReviewInvite", new ReviewInviteIdRequest { Id = invite.Id }, TestPlayer.Json)).StatusCode);
    }

    [Fact]
    public async Task Without_the_right_token_or_after_it_expires_there_is_no_review()
    {
        var admin = await Admin();
        Assert.Equal(HttpStatusCode.NotFound, (await Write("not-a-real-token-at-all-0000000")).StatusCode);

        var invite = await Invite(admin, customer: "Expired Customer");
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.ReviewInvites.Where(i => i.Id == invite.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }
        var response = await Write(invite.Token!);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("expired", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Only_staff_make_invites_and_an_unused_one_can_be_taken_back()
    {
        var player = await TestPlayer.Create(app);
        Assert.Equal(HttpStatusCode.Forbidden, (await player.Http.PostAsJsonAsync("/api/Admin/CreateReviewInvite",
            new CreateReviewInviteRequest { CustomerName = "Me", ServiceName = "Anything" }, TestPlayer.Json)).StatusCode);

        var admin = await Admin();
        var invite = await Invite(admin, customer: "Taken Back");
        await TestPlayer.Read<bool>(await admin.Http.PostAsJsonAsync("/api/Admin/DeleteReviewInvite", new ReviewInviteIdRequest { Id = invite.Id }, TestPlayer.Json));
        Assert.Equal(HttpStatusCode.NotFound, (await Write(invite.Token!)).StatusCode);
    }
}

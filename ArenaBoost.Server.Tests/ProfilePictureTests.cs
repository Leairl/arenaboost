using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;
using static ArenaBoost.Server.Tests.Infrastructure.TestCharacter;

namespace ArenaBoost.Server.Tests;

// a profile picture, set on the profile page, shown beside the user's LFG postings
[Collection(LfgCollection.Name)]
public class ProfilePictureTests(LfgAppFactory app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetLfg();
    public Task DisposeAsync() => Task.CompletedTask;

    private static Task<HttpResponseMessage> Upload(TestPlayer p, byte[] data, string type = "image/png")
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(data);
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        form.Add(file, "file", "me.png");
        return p.Http.PostAsync("/api/Account/UploadPicture", form);
    }

    [Fact]
    public async Task The_profile_picture_shows_on_the_board_and_is_served_safely()
    {
        var rogue = Of("Rogue", "Subtlety", rating3v3: 2100);
        var mage = Of("Mage", "Frost", rating2v2: 2000);
        var p = await TestPlayer.Create(app, rogue, mage);
        await p.Post(rogue, LfgBracket.ThreeVsThree);
        await p.Post(mage, LfgBracket.TwoVsTwo);
        var viewer = await TestPlayer.Create(app, Of("Mage", "Fire"));
        Assert.All((await viewer.Board()).Items, i => Assert.Null(i.PictureUrl));

        var png = ImageFilesTests.Png(("tEXt", "Author\0me"));
        var me = await TestPlayer.Read<CurrentUserDto>(await Upload(p, png));
        Assert.StartsWith("/api/Account/Picture/", me.PictureUrl);

        // one picture for every posting of the account
        var board = await viewer.Board();
        Assert.Equal(2, board.Items.Count);
        Assert.All(board.Items, i => Assert.Equal(me.PictureUrl, i.PictureUrl));
        var image = await viewer.Http.GetAsync(me.PictureUrl);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType!.MediaType);
        Assert.Equal("nosniff", image.Headers.GetValues("X-Content-Type-Options").Single());
        var bytes = await image.Content.ReadAsByteArrayAsync();
        Assert.Equal(ImageFiles.Clean(png)!.Value.Data, bytes);
        Assert.DoesNotContain("Author", System.Text.Encoding.ASCII.GetString(bytes));

        var removed = await TestPlayer.Read<CurrentUserDto>(await p.Http.PostAsync("/api/Account/RemovePicture", null));
        Assert.Null(removed.PictureUrl);
        Assert.All((await viewer.Board()).Items, i => Assert.Null(i.PictureUrl));
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.Http.GetAsync(me.PictureUrl!.Split('?')[0])).StatusCode);
    }

    [Fact]
    public async Task Only_real_pictures_are_taken()
    {
        var p = await TestPlayer.Create(app, Of("Rogue", "Subtlety"));
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray();
        var refused = await Upload(p, svg);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("isn't a PNG, JPEG or WebP", await refused.Content.ReadAsStringAsync());

        var big = ImageFilesTests.Png(("tEXt", new string('x', 2 * 1024 * 1024)));
        Assert.NotEqual(HttpStatusCode.OK, (await Upload(p, big)).StatusCode);
        Assert.Null((await TestPlayer.Read<CurrentUserDto>(await p.Http.GetAsync("/api/Account/Me"))).PictureUrl);

        // signed out: no upload
        var anonymous = app.CreateClient();
        var form = new MultipartFormDataContent { { new ByteArrayContent(ImageFilesTests.Png()), "file", "me.png" } };
        Assert.NotEqual(HttpStatusCode.OK, (await anonymous.PostAsync("/api/Account/UploadPicture", form)).StatusCode);
    }
}

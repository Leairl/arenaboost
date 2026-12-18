using System.Net;
using ArenaBoost.Server.Tests.Infrastructure;

namespace ArenaBoost.Server.Tests;

// the 3D preview's pass-through only reaches files in Wowhead's model viewer folder
[Collection(AppCollection.Name)]
public class WowModelsTests(AppFactory app)
{
    [Theory]
    [InlineData("..%2F..%2Fjs%2Ftooltips.js")]
    [InlineData("%2Fevil.example%2Fa.js")]
    [InlineData("https:%2F%2Fevil.example%2Fa.js")]
    [InlineData("meta%5C..%5C..%5Ca.js")]
    [InlineData("a.js%3Fx=1")]
    [InlineData("meta/")]
    public async Task Other_addresses_are_refused(string path) =>
        Assert.Equal(HttpStatusCode.NotFound, (await app.CreateClient().GetAsync("/api/WowModels/" + path)).StatusCode);
}

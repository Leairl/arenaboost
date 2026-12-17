using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ArenaBoost.Server.Tests.Infrastructure;

// one signed-in buyer, through the same API the site calls
public class TestPlayer
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static int next;

    public HttpClient Http { get; }
    public string Name { get; }
    private string email = "";
    private const string Password = "correct horse battery";

    private TestPlayer(HttpClient http, string name)
    {
        Http = http;
        Name = name;
    }

    // a new buyer account, signed in
    public static async Task<TestPlayer> Create(AppFactory app)
    {
        var n = Interlocked.Increment(ref next);
        var http = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        var player = new TestPlayer(http, $"Player {n}");
        player.email = $"player-{n}-{Guid.NewGuid():N}@example.test";
        await Ok(await http.PostAsJsonAsync("/api/Account/Register", new
        {
            Email = player.email,
            Password,
            DisplayName = player.Name,
            DiscordId = $"player{n}",
        }, Json));
        return player;
    }

    // signs in again, so a role given since (such as admin) is in the cookie
    public async Task SignInAgain() =>
        await Ok(await Http.PostAsJsonAsync("/api/Account/Login", new { Email = email, Password }, Json));

    public static async Task<T> Read<T>(HttpResponseMessage response)
    {
        await Ok(response);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private static async Task Ok(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            Assert.Fail($"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.PathAndQuery} → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    public override string ToString() => Name;
}

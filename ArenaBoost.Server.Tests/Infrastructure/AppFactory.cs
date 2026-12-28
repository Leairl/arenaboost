using ArenaBoost.Server.Data;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArenaBoost.Server.Tests.Infrastructure;

// the real app over HTTP, on a database of its own (created on the local Postgres, dropped afterwards), with
// emails only logged and Stripe and Discord off
public class AppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ConnectWebhookSecret = "whsec_test_connect";

    // stands in for Stripe Connect; off until a test turns it on
    public FakeConnectGateway Stripe { get; } = new();
    // stands in for PayPal; off until a test turns it on
    public FakePayPalGateway PayPal { get; } = new();

    private readonly string connectionString;
    private readonly string database = $"arenaboost_test_{Guid.NewGuid():N}";

    public AppFactory()
    {
        var builder = new NpgsqlConnectionStringBuilder(BaseConnectionString()) { Database = database };
        connectionString = builder.ConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Postgres", connectionString);
        // nothing leaves the machine: emails go to the log, no payments, no Discord, no admin by email
        builder.UseSetting("Email:Host", "");
        builder.UseSetting("Stripe:SecretKey", "");
        builder.UseSetting("Stripe:ConnectWebhookSecret", ConnectWebhookSecret);
        builder.ConfigureTestServices(s =>
        {
            s.RemoveAll<IConnectGateway>();
            s.AddSingleton<IConnectGateway>(Stripe);
            s.RemoveAll<IPayPalGateway>();
            s.AddSingleton<IPayPalGateway>(PayPal);
        });
        builder.UseSetting("PayPal:ClientId", "test-client");
        builder.UseSetting("Discord:BotToken", "");
        builder.UseSetting("Admin:Email", "");
        builder.UseSetting("App:PublicUrl", "");
        // the site takes a cut of normal tickets, so tests can tell when one is exempt
        builder.UseSetting("Earnings:SiteCutPercent", "15");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
    }

    // starting the server runs the migrations, which create the database
    public Task InitializeAsync()
    {
        _ = Server;
        return Task.CompletedTask;
    }

    // puts Matchmaking on sale or takes it off, at this monthly price
    public async Task SetOnSale(bool onSale, decimal price = 10m)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.MatchmakingSettings.Where(s => s.Id == 1)
            .ExecuteUpdateAsync(x => x.SetProperty(s => s.OnSale, onSale).SetProperty(s => s.MonthlyPrice, price));
    }

    public async Task<long> UserId(TestPlayer player)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.Where(u => u.DisplayName == player.Name).Select(u => u.Id).SingleAsync();
    }

    // what Stripe's webhook would record: an active subscription that renews on this date
    public async Task Subscribe(TestPlayer player, DateTimeOffset renewsAt)
    {
        var userId = await UserId(player);
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.MatchmakingSubscriptions.FirstOrDefaultAsync(s => s.UserId == userId);
        if (row is null) db.MatchmakingSubscriptions.Add(row = new MatchmakingSubscription { UserId = userId });
        row.Status = "active";
        row.CurrentPeriodEnd = renewsAt;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task MakeAdmin(TestPlayer player)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<AppUser>>();
        var user = await users.FindByIdAsync((await UserId(player)).ToString());
        await users.AddToRoleAsync(user!, RoleNames.Admin);
    }

    // swaps a buyer's role for this one and signs them in again
    public async Task GiveRole(TestPlayer player, string role)
    {
        using (var scope = Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<AppUser>>();
            var user = (await users.FindByIdAsync((await UserId(player)).ToString()))!;
            await users.RemoveFromRolesAsync(user, await users.GetRolesAsync(user));
            await users.AddToRoleAsync(user, role);
        }
        await player.SignInAgain();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        var admin = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres" };
        await using var conn = new NpgsqlConnection(admin.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", conn);
        await cmd.ExecuteNonQueryAsync();
    }

    // the local Postgres: ConnectionStrings__Postgres from the environment, else from the repository's .env
    private static string BaseConnectionString()
    {
        var fromEnv = Environment.GetEnvironmentVariable("ConnectionStrings__Postgres");
        if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var env = Path.Combine(dir.FullName, ".env");
            if (!File.Exists(env)) continue;
            var line = File.ReadLines(env).FirstOrDefault(l => l.TrimStart().StartsWith("ConnectionStrings__Postgres="));
            if (line is not null) return line[(line.IndexOf('=') + 1)..].Trim().Trim('\'', '"');
        }
        throw new InvalidOperationException("Set ConnectionStrings__Postgres (or put it in .env) so the tests can reach Postgres.");
    }
}

[CollectionDefinition(Name)]
public class AppCollection : ICollectionFixture<AppFactory>
{
    public const string Name = "App";
}

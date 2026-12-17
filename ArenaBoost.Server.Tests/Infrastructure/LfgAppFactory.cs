using ArenaBoost.Server.Data;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace ArenaBoost.Server.Tests.Infrastructure;

// the real app over HTTP, on a database of its own (created on the local Postgres, dropped afterwards), with
// emails only logged, Stripe and Discord off, and no background jobs
public class LfgAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string connectionString;
    private readonly string database = $"arenaboost_test_{Guid.NewGuid():N}";

    public LfgAppFactory()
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
        builder.UseSetting("Discord:BotToken", "");
        builder.UseSetting("Admin:Email", "");
        builder.UseSetting("App:PublicUrl", "");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");

        builder.ConfigureTestServices(services =>
        {
            // tests decide when matching runs; the minute timer stays off
            foreach (var d in services.Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(LfgMaintenance)).ToList())
                services.Remove(d);
        });
    }

    public async Task InitializeAsync()
    {
        // starting the server runs the migrations, which create the database
        _ = Server;
        // the matching tests are about the queue, not the membership: the queue is open to everyone
        await SetMembership(enabled: false);
    }

    // turns the Matchmaking membership (the queue's paywall) on or off, at this monthly price
    public async Task SetMembership(bool enabled, decimal price = 10m)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.LfgSettings.Where(s => s.Id == 1)
            .ExecuteUpdateAsync(x => x.SetProperty(s => s.PaywallEnabled, enabled).SetProperty(s => s.MonthlyPrice, price));
    }

    public async Task<long> UserId(TestPlayer player)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.Where(u => u.DisplayName == player.Name).Select(u => u.Id).SingleAsync();
    }

    // what Stripe's webhook would record: an active membership that renews on this date
    public async Task GiveMembership(TestPlayer player, DateTimeOffset renewsAt)
    {
        var userId = await UserId(player);
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.LfgSubscriptions.FirstOrDefaultAsync(s => s.UserId == userId);
        if (row is null) db.LfgSubscriptions.Add(row = new LfgSubscription { UserId = userId });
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

    // every test starts with an empty board and queue; accounts from earlier tests stay but no longer matter
    public async Task ResetLfg()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tables = new[] { typeof(LfgGroupMessage), typeof(LfgGroupMember), typeof(LfgGroup), typeof(LfgQueueEntry), typeof(LfgPosting) }
            .Select(t => $"\"{db.Model.FindEntityType(t)!.GetTableName()}\"");
#pragma warning disable EF1002 // table names come from the model, not from input
        await db.Database.ExecuteSqlRawAsync($"TRUNCATE {string.Join(", ", tables)} RESTART IDENTITY CASCADE");
#pragma warning restore EF1002
    }

    // runs what the minute timer runs: expire old proposals, match the queue again
    public async Task RunMaintenance()
    {
        using var scope = Services.CreateScope();
        var queue = scope.ServiceProvider.GetRequiredService<LfgQueueService>();
        await queue.ExpireProposals();
        await queue.MatchAll();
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
public class LfgCollection : ICollectionFixture<LfgAppFactory>
{
    public const string Name = "LFG app";
}

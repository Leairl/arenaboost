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
// Battle.net scripted, emails only logged, Stripe and Discord off, and no background jobs
public class LfgAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string connectionString;
    private readonly string database = $"arenaboost_test_{Guid.NewGuid():N}";

    public ScriptedBlizzardApi Blizzard { get; } = new();

    // true: the development fake (Blizzard:Fake) and its LFG test tools, as a developer sees them locally
    protected virtual bool FakeBattleNet => false;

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
        builder.UseSetting("Blizzard:Fake", FakeBattleNet ? "true" : "false");
        builder.UseSetting("App:PublicUrl", "");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");

        builder.ConfigureTestServices(services =>
        {
            if (!FakeBattleNet)
            {
                services.RemoveAll<IBlizzardApi>();
                services.AddSingleton<IBlizzardApi>(Blizzard);
            }
            // tests decide when matching runs; the minute timer and the test players' auto-accept stay off
            foreach (var d in services.Where(d => d.ServiceType == typeof(IHostedService)
                         && (d.ImplementationType == typeof(LfgMaintenance) || d.ImplementationType == typeof(LfgDevBots))).ToList())
                services.Remove(d);
        });
    }

    public Task InitializeAsync()
    {
        // starting the server runs the migrations, which create the database
        _ = Server;
        return Task.CompletedTask;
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

// the app as it runs locally with Blizzard__Fake=true: every account gets the eight made-up characters
public class FakeModeAppFactory : LfgAppFactory
{
    protected override bool FakeBattleNet => true;
}

[CollectionDefinition(Name)]
public class FakeModeCollection : ICollectionFixture<FakeModeAppFactory>
{
    public const string Name = "LFG test mode";
}

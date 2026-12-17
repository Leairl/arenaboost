using System.Text.Json.Serialization;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.HttpOverrides;
using ArenaBoost.Server.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
var isNswag = builder.Environment.IsEnvironment("NSWAG");

builder.Services.AddSerilog((services, lc) => lc
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console());

// enums go over the wire as strings, so the generated TypeScript client gets string enums
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApiDocument(d => d.Title = "ConquestCoaching API");   // NSwag
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Postgres")));

// accounts: Identity with a cookie session; the SPA and API share one origin
builder.Services.AddIdentity<AppUser, AppRole>(o =>
    {
        o.User.RequireUniqueEmail = true;
        // length over complexity rules
        o.Password.RequiredLength = 8;
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "arenaboost_auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.SlidingExpiration = true;
    // an API answers with status codes instead of redirecting to a login page
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});
// role changes and sign-outs elsewhere reach existing sessions within a minute
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

// roles hold permissions; [HasPermission] checks them (see Authorization/Permissions.cs)
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionHandler>();
builder.Services.AddScoped<PermissionService>();

builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddOptions<EarningsOptions>().Bind(builder.Configuration.GetSection("Earnings"))
    .Validate(o => o.AdvertiserCutPercent >= 0 && o.SiteCutPercent >= 0 && o.AdvertiserCutPercent + o.SiteCutPercent <= 100,
        "Earnings:AdvertiserCutPercent and SiteCutPercent must be 0 or more and add up to at most 100.")
    .ValidateOnStart();
builder.Services.Configure<DiscountOptions>(builder.Configuration.GetSection("Discounts"));
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<TicketRequestService>();
builder.Services.AddScoped<TicketMessageService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<TicketEvidenceService>();
builder.Services.AddScoped<TicketAgreementService>();
builder.Services.AddScoped<TicketEvidenceReport>();
builder.Services.AddScoped<ReviewService>();
builder.Services.AddScoped<AccountDeletionService>();
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.AddSingleton<EmailQueue>();
builder.Services.AddHostedService<EmailSender>();
builder.Services.AddScoped<NotificationService>();
builder.Services.Configure<StripeOptions>(builder.Configuration.GetSection("Stripe"));
builder.Services.AddScoped<PaymentService>();
builder.Services.Configure<DiscordOptions>(builder.Configuration.GetSection("Discord"));
builder.Services.AddHttpClient<DiscordService>(c => c.Timeout = TimeSpan.FromSeconds(15));

// LFG: Battle.net verification, postings, the queue and its monthly membership
builder.Services.Configure<BlizzardOptions>(builder.Configuration.GetSection("Blizzard"));
if (builder.Configuration.GetValue<bool>("Blizzard:Fake"))
{
    // made-up Battle.net accounts must never verify anyone on a real site
    if (!builder.Environment.IsDevelopment())
        throw new InvalidOperationException("Blizzard:Fake is for local development only. Remove it and set Blizzard:ClientId and ClientSecret.");
    builder.Services.AddSingleton<IBlizzardApi, FakeBlizzardApi>();
}
else
{
    builder.Services.AddHttpClient<IBlizzardApi, BlizzardApi>(c => c.Timeout = TimeSpan.FromSeconds(15));
}
builder.Services.AddScoped<BattleNetService>();
builder.Services.AddScoped<LfgPostingService>();
builder.Services.AddScoped<ProfilePictureService>();
builder.Services.AddScoped<LfgPaywallService>();
builder.Services.AddScoped<LfgQueueService>();
if (!isNswag) builder.Services.AddHostedService<LfgMaintenance>();
// development only (Blizzard:Fake): test players to queue against, who accept every group they're offered
builder.Services.AddScoped<LfgDevService>();
if (!isNswag && builder.Configuration.GetValue<bool>("Blizzard:Fake")) builder.Services.AddHostedService<LfgDevBots>();

var app = builder.Build();

// bring the database up to the latest migration; NSwag only needs the controllers, not a database
if (!isNswag)
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
}

// Nginx terminates TLS, so trust its X-Forwarded-* headers (loopback is trusted by default)
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});
app.UseDefaultFiles();
app.UseStaticFiles();
if (app.Environment.IsDevelopment())
{
    app.UseOpenApi();
    app.UseSwaggerUi();
}
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/healthz", async (AppDbContext db) =>
    await db.Database.CanConnectAsync() ? Results.Ok() : Results.StatusCode(503))
    .ExcludeFromDescription();
app.MapFallbackToFile("/index.html");
app.Run();

// lets the test project start the app (WebApplicationFactory<Program>)
public partial class Program;

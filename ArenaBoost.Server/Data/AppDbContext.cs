using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, AppRole, long>(options)
{
    public DbSet<BoostService> Services => Set<BoostService>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<TicketMessage> TicketMessages => Set<TicketMessage>();
    public DbSet<TicketMessageRead> TicketMessageReads => Set<TicketMessageRead>();
    public DbSet<TicketRequest> TicketRequests => Set<TicketRequest>();
    public DbSet<Review> Reviews => Set<Review>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // Identity's tables, renamed to match the rest of the schema
        b.Entity<AppUser>(e =>
        {
            e.ToTable("users");
            e.Property(x => x.DisplayName).HasMaxLength(80);
            e.Property(x => x.DiscordId).HasMaxLength(64);
            e.Property(x => x.RequestedRole).HasMaxLength(32);
            e.Property(x => x.ReferralCode).HasMaxLength(16);
            e.HasIndex(x => x.ReferralCode).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ReferredById).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<AppRole>(e =>
        {
            e.ToTable("roles");
            // fixed ids and stamps so the seed data doesn't change on every migration
            e.HasData(
                new AppRole(RoleNames.Admin) { Id = 1, NormalizedName = "ADMIN", ConcurrencyStamp = "seed-admin" },
                new AppRole(RoleNames.Buyer) { Id = 2, NormalizedName = "BUYER", ConcurrencyStamp = "seed-buyer" },
                new AppRole(RoleNames.Coach) { Id = 3, NormalizedName = "COACH", ConcurrencyStamp = "seed-coach" },
                new AppRole(RoleNames.Advertiser) { Id = 4, NormalizedName = "ADVERTISER", ConcurrencyStamp = "seed-advertiser" });
        });
        b.Entity<IdentityRoleClaim<long>>(e =>
        {
            e.ToTable("role_claims");
            // each role's starting permissions; ids stay below 1000 so admin-added ones don't collide
            var roleIds = new Dictionary<string, long>
            {
                [RoleNames.Buyer] = 2, [RoleNames.Coach] = 3, [RoleNames.Advertiser] = 4,
            };
            var id = 0;
            e.HasData(Permissions.Defaults.SelectMany(kv => kv.Value.Select(p => new IdentityRoleClaim<long>
            {
                Id = ++id,
                RoleId = roleIds[kv.Key],
                ClaimType = Permissions.ClaimType,
                ClaimValue = p,
            })).ToArray());
            e.Property(x => x.Id).HasIdentityOptions(startValue: 1000);
        });
        b.Entity<IdentityUserRole<long>>().ToTable("user_roles");
        b.Entity<IdentityUserClaim<long>>().ToTable("user_claims");
        b.Entity<IdentityUserLogin<long>>().ToTable("user_logins");
        b.Entity<IdentityUserToken<long>>().ToTable("user_tokens");
        foreach (var type in new[] { typeof(AppUser), typeof(AppRole), typeof(IdentityUserRole<long>),
                     typeof(IdentityUserClaim<long>), typeof(IdentityUserLogin<long>),
                     typeof(IdentityUserToken<long>), typeof(IdentityRoleClaim<long>) })
        {
            foreach (var p in b.Entity(type).Metadata.GetProperties())
                p.SetColumnName(SnakeCase(p.Name));
        }

        b.Entity<BoostService>(e =>
        {
            e.ToTable("services");
            // seeded rows use ids below 1000, so new rows start above them
            e.Property(x => x.Id).HasColumnName("id").HasIdentityOptions(startValue: 1000);
            e.Property(x => x.Game).HasColumnName("game").HasMaxLength(80);
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(120);
            e.Property(x => x.Description).HasColumnName("description").HasMaxLength(2000);
            e.Property(x => x.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.MinRating).HasColumnName("min_rating");
            e.Property(x => x.MaxRating).HasColumnName("max_rating");
            e.Property(x => x.PricePerPoint).HasColumnName("price_per_point").HasPrecision(10, 4);
            e.Property(x => x.PricePerHour).HasColumnName("price_per_hour").HasPrecision(10, 2);
            e.Property(x => x.FixedPrice).HasColumnName("fixed_price").HasPrecision(10, 2);
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasIndex(x => new { x.IsActive, x.Game });

            // sample catalog; replace with your real services. No Blitz for now.
            var seeded = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
            e.HasData(
                new BoostService { Id = 1, Game = "World of Warcraft", Name = "2v2 Guaranteed rating", Description = "We get you to the target rating in the 2v2 bracket.", Kind = ServiceKind.GuaranteedRating, MinRating = 0, MaxRating = 2100, PricePerPoint = 0.10m, IsActive = true, CreatedAt = seeded },
                new BoostService { Id = 2, Game = "World of Warcraft", Name = "3v3 Guaranteed rating", Description = "We get you to the target rating in the 3v3 bracket.", Kind = ServiceKind.GuaranteedRating, MinRating = 0, MaxRating = 2100, PricePerPoint = 0.12m, IsActive = true, CreatedAt = seeded },
                new BoostService { Id = 3, Game = "World of Warcraft", Name = "Solo Shuffle", Description = "Rating coaching in Solo Shuffle.", Kind = ServiceKind.GuaranteedRating, MinRating = 0, MaxRating = 2100, PricePerPoint = 0.15m, IsActive = false, CreatedAt = seeded },
                new BoostService { Id = 4, Game = "World of Warcraft", Name = "2v2 Hourly", Description = "Play 2v2 with a coach, paid by the hour.", Kind = ServiceKind.Hourly, MinRating = 1400, MaxRating = 2400, PricePerHour = 20m, IsActive = true, CreatedAt = seeded },
                new BoostService { Id = 5, Game = "World of Warcraft", Name = "3v3 Hourly", Description = "Play 3v3 with coaches, paid by the hour.", Kind = ServiceKind.Hourly, MinRating = 1400, MaxRating = 2700, PricePerHour = 25m, IsActive = true, CreatedAt = seeded },
                // pilots start hidden with no price: set the price in Admin → Services, then put them on sale
                new BoostService { Id = 6, Game = "World of Warcraft", Name = "Gladiator pilot", Description = "A coach plays on your account until you earn the Gladiator title this season. This is account sharing: our coaches connect through VPN services to keep your account as safe as possible.", Kind = ServiceKind.Pilot, FixedPrice = 0m, IsActive = false, CreatedAt = seeded },
                new BoostService { Id = 7, Game = "World of Warcraft", Name = "Rank 1 pilot", Description = "A coach plays on your account until you earn a Rank 1 title, the top of the season's ladder. This is account sharing: our coaches connect through VPN services to keep your account as safe as possible.", Kind = ServiceKind.Pilot, FixedPrice = 0m, IsActive = false, CreatedAt = seeded });
        });

        b.Entity<Order>(e =>
        {
            e.ToTable("orders");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.TrackingCode).HasColumnName("tracking_code");
            e.Property(x => x.Reference).HasColumnName("reference").HasMaxLength(12);
            e.Property(x => x.ServiceId).HasColumnName("service_id");
            e.Property(x => x.BuyerId).HasColumnName("buyer_id");
            e.Property(x => x.AdvertiserId).HasColumnName("advertiser_id");
            e.Property(x => x.BoosterId).HasColumnName("booster_id");
            e.Property(x => x.CustomerName).HasColumnName("customer_name").HasMaxLength(80);
            e.Property(x => x.DiscordId).HasColumnName("discord_id").HasMaxLength(120);
            e.Property(x => x.CharacterUrl).HasColumnName("character_url").HasMaxLength(300);
            e.Property(x => x.CurrentRating).HasColumnName("current_rating");
            e.Property(x => x.TargetRating).HasColumnName("target_rating");
            e.Property(x => x.Hours).HasColumnName("hours");
            e.Property(x => x.IsPilot).HasColumnName("is_pilot");
            e.Property(x => x.AccountSharingAcceptedAt).HasColumnName("account_sharing_accepted_at");
            e.Property(x => x.QuotedPrice).HasColumnName("quoted_price").HasPrecision(10, 2);
            e.Property(x => x.ListPrice).HasColumnName("list_price").HasPrecision(10, 2);
            e.Property(x => x.DiscountPercent).HasColumnName("discount_percent").HasPrecision(5, 2);
            e.Property(x => x.AdvertiserEarning).HasColumnName("advertiser_earning").HasPrecision(10, 2);
            e.Property(x => x.BoosterEarning).HasColumnName("booster_earning").HasPrecision(10, 2);
            e.Property(x => x.SiteEarning).HasColumnName("site_earning").HasPrecision(10, 2);
            e.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(1000);
            e.Property(x => x.StripeCheckoutSessionId).HasColumnName("stripe_checkout_session_id").HasMaxLength(255);
            e.Property(x => x.StripePaymentIntentId).HasColumnName("stripe_payment_intent_id").HasMaxLength(255);
            e.Property(x => x.PaidAt).HasColumnName("paid_at");
            e.Property(x => x.RefundedAmount).HasColumnName("refunded_amount").HasPrecision(10, 2);
            e.Property(x => x.RefundedAt).HasColumnName("refunded_at");
            e.Property(x => x.StripeRefundId).HasColumnName("stripe_refund_id").HasMaxLength(255);
            e.Property(x => x.RefundRequestStatus).HasColumnName("refund_request_status").HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.RefundRequestReason).HasColumnName("refund_request_reason").HasMaxLength(1000);
            e.Property(x => x.RefundRequestedAt).HasColumnName("refund_requested_at");
            e.Property(x => x.RefundRequestDecidedAt).HasColumnName("refund_request_decided_at");
            e.Property(x => x.RefundRequestReply).HasColumnName("refund_request_reply").HasMaxLength(1000);
            e.Property(x => x.DiscordGroupReadyAt).HasColumnName("discord_group_ready_at");
            e.Property(x => x.DiscordChannelId).HasColumnName("discord_channel_id").HasMaxLength(32);
            e.Property(x => x.CoachFinishedAt).HasColumnName("coach_finished_at");
            e.Property(x => x.PolicyVersion).HasColumnName("policy_version").HasMaxLength(20);
            e.Property(x => x.PolicyAcceptedAt).HasColumnName("policy_accepted_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            e.HasIndex(x => x.TrackingCode).IsUnique();
            e.HasIndex(x => x.Reference).IsUnique();
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => x.BuyerId);
            e.HasIndex(x => x.AdvertiserId);
            e.HasIndex(x => x.BoosterId);
            e.HasIndex(x => x.RefundRequestStatus);
            e.HasOne<BoostService>().WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.BuyerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AdvertiserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.BoosterId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<TicketMessage>(e =>
        {
            e.ToTable("ticket_messages");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrderId).HasColumnName("order_id");
            e.Property(x => x.AuthorId).HasColumnName("author_id");
            e.Property(x => x.AuthorName).HasColumnName("author_name").HasMaxLength(80);
            e.Property(x => x.AuthorRole).HasColumnName("author_role").HasMaxLength(32);
            e.Property(x => x.Body).HasColumnName("body").HasMaxLength(2000);
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasIndex(x => new { x.OrderId, x.CreatedAt });
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<TicketMessageRead>(e =>
        {
            e.ToTable("ticket_message_reads");
            e.HasKey(x => new { x.OrderId, x.UserId });
            e.Property(x => x.OrderId).HasColumnName("order_id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.LastReadAt).HasColumnName("last_read_at");
            e.HasIndex(x => x.UserId);
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<TicketRequest>(e =>
        {
            e.ToTable("ticket_requests");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrderId).HasColumnName("order_id");
            e.Property(x => x.BoosterId).HasColumnName("booster_id");
            e.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.DecidedById).HasColumnName("decided_by_id");
            e.Property(x => x.DecidedAt).HasColumnName("decided_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            // one request per booster per ticket
            e.HasIndex(x => new { x.OrderId, x.BoosterId }).IsUnique();
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.BoosterId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.DecidedById).OnDelete(DeleteBehavior.SetNull);
        });

        ConfigureReviews(b);
    }

    private static void ConfigureReviews(ModelBuilder b) => b.Entity<Review>(e =>
    {
        e.ToTable("reviews");
        e.Property(x => x.Id).HasColumnName("id");
        e.Property(x => x.OrderId).HasColumnName("order_id");
        e.Property(x => x.AuthorName).HasColumnName("author_name").HasMaxLength(80);
        e.Property(x => x.Rating).HasColumnName("rating");
        e.Property(x => x.Body).HasColumnName("body").HasMaxLength(1000);
        e.Property(x => x.CoachId).HasColumnName("coach_id");
        e.Property(x => x.IsHidden).HasColumnName("is_hidden");
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.ToTable(t => t.HasCheckConstraint("ck_reviews_rating", "rating BETWEEN 1 AND 5"));
        // one review per ticket
        e.HasIndex(x => x.OrderId).IsUnique();
        e.HasIndex(x => new { x.IsHidden, x.CreatedAt });
        e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CoachId).OnDelete(DeleteBehavior.SetNull);
    });

    private static string SnakeCase(string name) =>
        Regex.Replace(name, "(?<=[a-z0-9])([A-Z])", "_$1").ToLowerInvariant();
}

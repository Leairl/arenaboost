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
    public DbSet<TicketAgreement> TicketAgreements => Set<TicketAgreement>();
    public DbSet<TicketEvent> TicketEvents => Set<TicketEvent>();
    public DbSet<TicketSession> TicketSessions => Set<TicketSession>();
    public DbSet<LfgCharacter> LfgCharacters => Set<LfgCharacter>();
    public DbSet<ProfilePicture> ProfilePictures => Set<ProfilePicture>();
    public DbSet<LfgPosting> LfgPostings => Set<LfgPosting>();
    public DbSet<LfgQueueEntry> LfgQueueEntries => Set<LfgQueueEntry>();
    public DbSet<LfgGroup> LfgGroups => Set<LfgGroup>();
    public DbSet<LfgGroupMember> LfgGroupMembers => Set<LfgGroupMember>();
    public DbSet<LfgGroupMessage> LfgGroupMessages => Set<LfgGroupMessage>();
    public DbSet<LfgSubscription> LfgSubscriptions => Set<LfgSubscription>();
    public DbSet<LfgSettings> LfgSettings => Set<LfgSettings>();
    public DbSet<MatchmakingRequest> MatchmakingRequests => Set<MatchmakingRequest>();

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
            e.HasData(Permissions.AddedLater.Select(x => new IdentityRoleClaim<long>
            {
                Id = (int)x.Id,
                RoleId = roleIds[x.Role],
                ClaimType = Permissions.ClaimType,
                ClaimValue = x.Permission,
            }).ToArray());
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
            e.Property(x => x.BillingName).HasColumnName("billing_name").HasMaxLength(200);
            e.Property(x => x.BillingEmail).HasColumnName("billing_email").HasMaxLength(256);
            e.Property(x => x.PaymentMethodType).HasColumnName("payment_method_type").HasMaxLength(40);
            e.Property(x => x.CardBrand).HasColumnName("card_brand").HasMaxLength(40);
            e.Property(x => x.PaymentLast4).HasColumnName("payment_last4").HasMaxLength(4);
            e.Property(x => x.CardCountry).HasColumnName("card_country").HasMaxLength(2);
            e.Property(x => x.ThreeDSecureResult).HasColumnName("three_d_secure_result").HasMaxLength(40);
            e.Property(x => x.PaymentProcessingAt).HasColumnName("payment_processing_at");
            e.Property(x => x.DisputeId).HasColumnName("dispute_id").HasMaxLength(255);
            e.Property(x => x.DisputeStatus).HasColumnName("dispute_status").HasMaxLength(40);
            e.Property(x => x.DisputeReason).HasColumnName("dispute_reason").HasMaxLength(60);
            e.Property(x => x.DisputeAmount).HasColumnName("dispute_amount").HasPrecision(10, 2);
            e.Property(x => x.DisputedAt).HasColumnName("disputed_at");
            e.Property(x => x.DisputeEvidenceDueBy).HasColumnName("dispute_evidence_due_by");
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
            e.HasIndex(x => x.StripePaymentIntentId);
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
        ConfigureLfg(b);
        ConfigureEvidence(b);
    }

    // the chargeback paper trail: signed agreements, the ticket event log, and logged sessions
    private static void ConfigureEvidence(ModelBuilder b)
    {
        b.Entity<TicketAgreement>(e =>
        {
            e.ToTable("ticket_agreements");
            e.HasKey(x => x.OrderId);
            e.Property(x => x.OrderId).HasColumnName("order_id");
            e.Property(x => x.Version).HasColumnName("version").HasMaxLength(20);
            e.Property(x => x.Text).HasColumnName("text").HasMaxLength(10000);
            e.Property(x => x.TextSha256).HasColumnName("text_sha256").HasMaxLength(64);
            e.Property(x => x.SignedName).HasColumnName("signed_name").HasMaxLength(200);
            e.Property(x => x.BillingName).HasColumnName("billing_name").HasMaxLength(200);
            e.Property(x => x.SignedByUserId).HasColumnName("signed_by_user_id");
            e.Property(x => x.Ip).HasColumnName("ip").HasMaxLength(64);
            e.Property(x => x.UserAgent).HasColumnName("user_agent").HasMaxLength(500);
            e.Property(x => x.SignedAt).HasColumnName("signed_at");
            e.HasOne<Order>().WithOne().HasForeignKey<TicketAgreement>(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.SignedByUserId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<TicketEvent>(e =>
        {
            e.ToTable("ticket_events");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrderId).HasColumnName("order_id");
            e.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(40);
            e.Property(x => x.Detail).HasColumnName("detail").HasMaxLength(2000);
            e.Property(x => x.ActorRole).HasColumnName("actor_role").HasMaxLength(32);
            e.Property(x => x.ActorUserId).HasColumnName("actor_user_id");
            e.Property(x => x.Ip).HasColumnName("ip").HasMaxLength(64);
            e.Property(x => x.UserAgent).HasColumnName("user_agent").HasMaxLength(500);
            e.Property(x => x.At).HasColumnName("at");
            e.HasIndex(x => new { x.OrderId, x.At });
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<TicketSession>(e =>
        {
            e.ToTable("ticket_sessions");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrderId).HasColumnName("order_id");
            e.Property(x => x.CoachId).HasColumnName("coach_id");
            e.Property(x => x.HeldAt).HasColumnName("held_at");
            e.Property(x => x.Minutes).HasColumnName("minutes");
            e.Property(x => x.Summary).HasColumnName("summary").HasMaxLength(1000);
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.ConfirmedAt).HasColumnName("confirmed_at");
            e.Property(x => x.QuestionedAt).HasColumnName("questioned_at");
            e.Property(x => x.QuestionNote).HasColumnName("question_note").HasMaxLength(1000);
            e.HasIndex(x => new { x.OrderId, x.HeldAt });
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CoachId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    // LFG tables: snake_case columns and enums as text, like the rest of the schema
    private static void ConfigureLfg(ModelBuilder b)
    {
        b.Entity<LfgCharacter>(e =>
        {
            e.ToTable("lfg_characters");
            e.Property(x => x.Region).HasMaxLength(4);
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.RealmSlug).HasMaxLength(80);
            e.Property(x => x.RealmName).HasMaxLength(80);
            e.Property(x => x.ClassName).HasMaxLength(40);
            e.Property(x => x.BattleTag).HasMaxLength(64);
            // a player adds a character once; removing and adding it again brings the same row back
            e.HasIndex(x => new { x.UserId, x.Region, x.RealmSlug, x.Name }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ProfilePicture>(e =>
        {
            e.ToTable("profile_pictures");
            e.HasKey(x => x.UserId);
            e.Property(x => x.UserId).ValueGeneratedNever();
            e.Property(x => x.ContentType).HasMaxLength(20);
            e.HasOne<AppUser>().WithOne().HasForeignKey<ProfilePicture>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<LfgPosting>(e =>
        {
            e.ToTable("lfg_postings");
            e.Property(x => x.Spec).HasMaxLength(40);
            e.Property(x => x.Comps).HasMaxLength(4000);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => x.UserId);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LfgCharacter>().WithMany().HasForeignKey(x => x.CharacterId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<LfgQueueEntry>(e =>
        {
            e.ToTable("lfg_queue_entries");
            e.Property(x => x.Region).HasMaxLength(4);
            e.Property(x => x.SpecKey).HasMaxLength(80);
            e.Property(x => x.Comps).HasMaxLength(4000);
            e.HasIndex(x => new { x.Status, x.Bracket, x.Region, x.QueuedAt });
            e.HasIndex(x => x.UserId);
            e.HasOne<LfgPosting>().WithMany().HasForeignKey(x => x.PostingId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LfgGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<LfgGroup>(e =>
        {
            e.ToTable("lfg_groups");
            e.Property(x => x.Region).HasMaxLength(4);
            e.Property(x => x.Comp).HasMaxLength(40);
            e.Property(x => x.DiscordInviteUrl).HasMaxLength(200);
            e.Property(x => x.DiscordReadyBy).HasMaxLength(80);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
        });
        b.Entity<LfgGroupMember>(e =>
        {
            e.ToTable("lfg_group_members");
            e.Property(x => x.CharacterName).HasMaxLength(40);
            e.Property(x => x.RealmName).HasMaxLength(80);
            e.Property(x => x.ClassName).HasMaxLength(40);
            e.Property(x => x.Spec).HasMaxLength(40);
            e.HasIndex(x => x.GroupId);
            e.HasIndex(x => x.UserId);
            e.HasOne<LfgGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<LfgQueueEntry>().WithMany().HasForeignKey(x => x.EntryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<LfgGroupMessage>(e =>
        {
            e.ToTable("lfg_group_messages");
            e.Property(x => x.AuthorName).HasMaxLength(80);
            e.Property(x => x.AuthorRole).HasMaxLength(20);
            e.Property(x => x.Body).HasMaxLength(2000);
            e.HasIndex(x => new { x.GroupId, x.CreatedAt });
            e.HasOne<LfgGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<LfgSubscription>(e =>
        {
            e.ToTable("lfg_subscriptions");
            e.HasKey(x => x.UserId);
            e.Property(x => x.StripeCustomerId).HasMaxLength(64);
            e.Property(x => x.StripeSubscriptionId).HasMaxLength(64);
            e.Property(x => x.Status).HasMaxLength(32);
            e.Property(x => x.LastCheckoutSessionId).HasMaxLength(100);
            e.HasIndex(x => x.StripeSubscriptionId).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<LfgSettings>(e =>
        {
            e.ToTable("lfg_settings");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.MonthlyPrice).HasPrecision(10, 2);
            // the Matchmaking membership: $10 a month for the directory, the queue, sessions set up by staff and a VOD
            // review each month; admins can change the price or turn it off on Admin → LFG
            e.HasData(new LfgSettings { Id = 1, PaywallEnabled = true, MonthlyPrice = 10m, UpdatedAt = new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero) });
        });
        b.Entity<MatchmakingRequest>(e =>
        {
            e.ToTable("matchmaking_requests");
            e.Property(x => x.Details).HasMaxLength(1000);
            e.Property(x => x.VodUrl).HasMaxLength(300);
            e.Property(x => x.StaffReply).HasMaxLength(4000);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
        });

        foreach (var type in new[] { typeof(LfgCharacter), typeof(ProfilePicture), typeof(LfgPosting), typeof(LfgQueueEntry),
                     typeof(LfgGroup), typeof(LfgGroupMember), typeof(LfgGroupMessage), typeof(LfgSubscription), typeof(LfgSettings),
                     typeof(MatchmakingRequest) })
        {
            foreach (var p in b.Entity(type).Metadata.GetProperties())
            {
                p.SetColumnName(SnakeCase(p.Name));
                if (p.ClrType.IsEnum)
                {
                    p.SetProviderClrType(typeof(string));
                    p.SetMaxLength(20);
                }
            }
        }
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

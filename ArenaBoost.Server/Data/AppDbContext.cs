using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace ArenaBoost.Server.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, AppRole, long>(options)
{
    public DbSet<BoostService> Services => Set<BoostService>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<TicketMessage> TicketMessages => Set<TicketMessage>();
    public DbSet<TicketMessageRead> TicketMessageReads => Set<TicketMessageRead>();
    public DbSet<TicketRequest> TicketRequests => Set<TicketRequest>();
    public DbSet<MatchmakingRequest> MatchmakingRequests => Set<MatchmakingRequest>();
    public DbSet<MatchmakingSubscription> MatchmakingSubscriptions => Set<MatchmakingSubscription>();
    public DbSet<MatchmakingSettings> MatchmakingSettings => Set<MatchmakingSettings>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<ReviewInvite> ReviewInvites => Set<ReviewInvite>();
    public DbSet<RoleApplication> RoleApplications => Set<RoleApplication>();
    public DbSet<SkillTest> SkillTests => Set<SkillTest>();
    public DbSet<TicketAgreement> TicketAgreements => Set<TicketAgreement>();
    public DbSet<TicketEvent> TicketEvents => Set<TicketEvent>();
    public DbSet<TicketSession> TicketSessions => Set<TicketSession>();
    public DbSet<TicketCoachPayout> TicketCoachPayouts => Set<TicketCoachPayout>();
    public DbSet<TicketPayout> TicketPayouts => Set<TicketPayout>();

    // admins who keep their part of PayPal tickets in the business account; the choice counts only while they're an admin
    public IQueryable<AppUser> KeepsInBusiness() => Users.Where(u => u.KeepInBusiness
        && UserRoles.Any(ur => ur.UserId == u.Id && Roles.Any(r => r.Id == ur.RoleId && r.Name == RoleNames.Admin)));
    // whose part of a PayPal ticket has somewhere to go
    public IQueryable<AppUser> PayPalPayable() => Users.Where(u => u.PayPalSendTo != null || KeepsInBusiness().Any(k => k.Id == u.Id));

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // Identity's tables, renamed to match the rest of the schema
        b.Entity<AppUser>(e =>
        {
            e.ToTable("users");
            e.Property(x => x.DisplayName).HasMaxLength(80);
            e.Property(x => x.DiscordId).HasMaxLength(64);
            e.Property(x => x.ReferralCode).HasMaxLength(16);
            e.HasIndex(x => x.ReferralCode).IsUnique();
            e.Property(x => x.StripeAccountId).HasMaxLength(64);
            e.HasIndex(x => x.StripeAccountId).IsUnique();
            e.Ignore(x => x.PayoutsReady);
            e.Property(x => x.PayPalWallet).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PayPalSendTo).HasMaxLength(254);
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
            // a small list read with the service, so it lives in the row as JSON
            e.Property(x => x.RatingBrackets).HasColumnName("rating_brackets").HasColumnType("jsonb")
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<List<RatingBracket>>(v, (JsonSerializerOptions?)null) ?? new List<RatingBracket>(),
                    new ValueComparer<List<RatingBracket>>(
                        (a, b) => JsonSerializer.Serialize(a, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(b, (JsonSerializerOptions?)null),
                        v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null).GetHashCode(),
                        v => JsonSerializer.Deserialize<List<RatingBracket>>(JsonSerializer.Serialize(v, (JsonSerializerOptions?)null), (JsonSerializerOptions?)null)!));
            e.Property(x => x.PricePerHour).HasColumnName("price_per_hour").HasPrecision(10, 2);
            e.Property(x => x.HighRating).HasColumnName("high_rating");
            e.Property(x => x.HighRatingPricePerHour).HasColumnName("high_rating_price_per_hour").HasPrecision(10, 2);
            e.Property(x => x.FixedPrice).HasColumnName("fixed_price").HasPrecision(10, 2);
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasIndex(x => new { x.IsActive, x.Game });

            // the starting catalog. Guaranteed-rating, pilot and title services (1-3, 6-8) are retired: they stay for old tickets.
            var seeded = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
            e.HasData(
                new BoostService { Id = 1, Game = "World of Warcraft", Name = "2v2 Guaranteed rating", Description = "We get you to the target rating in the 2v2 bracket.", Kind = ServiceKind.GuaranteedRating, MinRating = 0, MaxRating = 2300, RatingBrackets = [new() { From = 0, To = 1400, PricePerPoint = 0.016m }, new() { From = 1400, To = 1600, PricePerPoint = 0.09m }, new() { From = 1600, To = 1800, PricePerPoint = 0.12m }, new() { From = 1800, To = 2000, PricePerPoint = 0.19m }, new() { From = 2000, To = 2100, PricePerPoint = 0.28m }, new() { From = 2100, To = 2200, PricePerPoint = 0.38m }, new() { From = 2200, To = 2300, PricePerPoint = 0.52m }], IsActive = false, CreatedAt = seeded },
                new BoostService { Id = 2, Game = "World of Warcraft", Name = "3v3 Guaranteed rating", Description = "We get you to the target rating in the 3v3 bracket.", Kind = ServiceKind.GuaranteedRating, MinRating = 0, MaxRating = 2300, RatingBrackets = [new() { From = 0, To = 1400, PricePerPoint = 0.02m }, new() { From = 1400, To = 1600, PricePerPoint = 0.10m, GuaranteedHours = 3 }, new() { From = 1600, To = 1800, PricePerPoint = 0.19m, GuaranteedHours = 5 }, new() { From = 1800, To = 2000, PricePerPoint = 0.33m, GuaranteedHours = 6 }, new() { From = 2000, To = 2100, PricePerPoint = 0.37m, GuaranteedHours = 7 }, new() { From = 2100, To = 2200, PricePerPoint = 0.55m, GuaranteedHours = 8 }, new() { From = 2200, To = 2300, PricePerPoint = 0.75m, GuaranteedHours = 9 }], IsActive = false, CreatedAt = seeded },
                new BoostService { Id = 3, Game = "World of Warcraft", Name = "Solo Shuffle", Description = "Rating coaching in Solo Shuffle.", Kind = ServiceKind.GuaranteedRating, MinRating = 0, MaxRating = 2100, RatingBrackets = [new() { From = 0, To = 2100, PricePerPoint = 0.15m }], IsActive = false, CreatedAt = seeded },
                new BoostService { Id = 4, Game = "World of Warcraft", Name = "2v2 Hourly", Description = "Live 2v2 coaching by the hour. You play your own character with your coach in the group, and get instruction as you play. You pay for coaching time; no rating is promised.", Kind = ServiceKind.Hourly, MinRating = 0, MaxRating = 2700, PricePerHour = 25m, HighRating = 2300, HighRatingPricePerHour = 30m, IsActive = true, CreatedAt = seeded },
                new BoostService { Id = 5, Game = "World of Warcraft", Name = "3v3 Hourly", Description = "Live 3v3 coaching by the hour. You play your own character with your coaches in the group, and get instruction as you play. You pay for coaching time; no rating is promised.", Kind = ServiceKind.Hourly, MinRating = 0, MaxRating = 2700, PricePerHour = 50m, HighRating = 2300, HighRatingPricePerHour = 60m, IsActive = true, CreatedAt = seeded },
                new BoostService { Id = 6, Game = "World of Warcraft", Name = "Gladiator pilot", Description = "A coach plays on your account until you earn the Gladiator title this season. This is account sharing: our coaches connect through VPN services to keep your account as safe as possible.", Kind = ServiceKind.Pilot, FixedPrice = 0m, IsActive = false, CreatedAt = seeded },
                new BoostService { Id = 7, Game = "World of Warcraft", Name = "Rank 1 pilot", Description = "A coach plays on your account until you earn a Rank 1 title, the top of the season's ladder. This is account sharing: our coaches connect through VPN services to keep your account as safe as possible.", Kind = ServiceKind.Pilot, FixedPrice = 0m, IsActive = false, CreatedAt = seeded },
                new BoostService { Id = 8, Game = "World of Warcraft", Name = "Road to Gladiator", Description = "Earn Gladiator on your own account. You play 3v3 alongside our coaches: first to 2300 rating, then the 50 wins that finish it.", Kind = ServiceKind.Title, FixedPrice = 575.73m, IsActive = false, CreatedAt = seeded },
                new BoostService { Id = 9, Game = "World of Warcraft", Name = "VOD review", Description = "A one-on-one call where a coach goes through recordings of your games with you and explains what to work on. Paid by the hour; no rating is promised.", Kind = ServiceKind.VodReview, PricePerHour = 30m, IsActive = true, CreatedAt = seeded },
                // what custom tickets point at; title, description and price are on the ticket
                new BoostService { Id = BoostService.CustomId, Game = "World of Warcraft", Name = "Custom service", Description = "", Kind = ServiceKind.Custom, IsActive = true, CreatedAt = seeded });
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
            e.Property(x => x.CoachCount).HasColumnName("coach_count").HasDefaultValue(1);
            e.Property(x => x.SecondCoachId).HasColumnName("second_coach_id");
            e.Property(x => x.CustomerName).HasColumnName("customer_name").HasMaxLength(80);
            e.Property(x => x.DiscordId).HasColumnName("discord_id").HasMaxLength(120);
            e.Property(x => x.CharacterUrl).HasColumnName("character_url").HasMaxLength(300);
            e.Property(x => x.CurrentRating).HasColumnName("current_rating");
            e.Property(x => x.TargetRating).HasColumnName("target_rating");
            e.Property(x => x.Hours).HasColumnName("hours");
            e.Property(x => x.IsPilot).HasColumnName("is_pilot");
            e.Property(x => x.CustomTitle).HasColumnName("custom_title").HasMaxLength(100);
            e.Property(x => x.CustomDescription).HasColumnName("custom_description").HasMaxLength(500);
            e.Property(x => x.GuaranteedHours).HasColumnName("guaranteed_hours").HasPrecision(5, 1);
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
            e.Property(x => x.PayPalOrderId).HasColumnName("paypal_order_id").HasMaxLength(64);
            e.Property(x => x.PayPalCaptureId).HasColumnName("paypal_capture_id").HasMaxLength(64);
            e.Property(x => x.PayPalClaimedAt).HasColumnName("paypal_claimed_at");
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
            e.Property(x => x.RemovedAt).HasColumnName("removed_at");
            e.Property(x => x.DisputeEvidenceDueBy).HasColumnName("dispute_evidence_due_by");
            e.Property(x => x.RefundedAmount).HasColumnName("refunded_amount").HasPrecision(10, 2);
            e.Property(x => x.GrossCents).HasColumnName("gross_cents");
            e.Property(x => x.StripeFeeCents).HasColumnName("stripe_fee_cents");
            e.Property(x => x.NetCents).HasColumnName("net_cents");
            e.Property(x => x.PayoutRefundedCents).HasColumnName("payout_refunded_cents");
            e.Property(x => x.StripeChargeId).HasColumnName("stripe_charge_id").HasMaxLength(255);
            e.Property(x => x.StripeTransferGroup).HasColumnName("stripe_transfer_group").HasMaxLength(255);
            e.Property(x => x.CompletedAt).HasColumnName("completed_at");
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
            e.Property(x => x.RefundTermsAcceptedAt).HasColumnName("refund_terms_accepted_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            e.HasIndex(x => x.TrackingCode).IsUnique();
            e.HasIndex(x => x.Reference).IsUnique();
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => x.BuyerId);
            e.HasIndex(x => x.AdvertiserId);
            e.HasIndex(x => x.BoosterId);
            e.HasIndex(x => x.SecondCoachId);
            e.HasIndex(x => x.RefundRequestStatus);
            e.HasIndex(x => x.StripePaymentIntentId);
            e.HasIndex(x => x.PayPalCaptureId).IsUnique();
            e.HasOne<BoostService>().WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.BuyerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AdvertiserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.BoosterId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.SecondCoachId).OnDelete(DeleteBehavior.Restrict);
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
        ConfigureMatchmaking(b);
        ConfigureApplications(b);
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
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OtherCoachId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<TicketCoachPayout>(e =>
        {
            e.ToTable("ticket_coach_payouts");
            e.HasKey(x => new { x.OrderId, x.CoachId });
            e.Property(x => x.OrderId).HasColumnName("order_id");
            e.Property(x => x.CoachId).HasColumnName("coach_id");
            e.Property(x => x.Amount).HasPrecision(10, 2);
            e.Property(x => x.RemovedAt).HasColumnName("removed_at");
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CoachId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<TicketPayout>(e =>
        {
            e.ToTable("ticket_payouts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrderId).HasColumnName("order_id");
            e.Property(x => x.RecipientId).HasColumnName("recipient_id");
            e.Property(x => x.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Slot).HasColumnName("slot");
            e.Property(x => x.AmountCents).HasColumnName("transfer_amount_cents");
            e.Property(x => x.Status).HasColumnName("payout_status").HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.StripeTransferId).HasColumnName("stripe_transfer_id").HasMaxLength(255);
            e.Property(x => x.PayPalBatchId).HasColumnName("paypal_batch_id").HasMaxLength(64);
            e.Property(x => x.PayPalPayoutId).HasColumnName("paypal_payout_id").HasMaxLength(64);
            e.Property(x => x.PayPalWallet).HasColumnName("paypal_wallet").HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PayPalSendTo).HasColumnName("paypal_send_to").HasMaxLength(254);
            e.Property(x => x.PayPalTriedAt).HasColumnName("paypal_tried_at");
            e.Property(x => x.Stopped).HasColumnName("stopped");
            e.Property(x => x.KeyVersion).HasColumnName("key_version");
            e.Property(x => x.Attempts).HasColumnName("attempts");
            e.Property(x => x.ClaimedAt).HasColumnName("claimed_at");
            e.Property(x => x.LastError).HasColumnName("last_error").HasMaxLength(500);
            e.Property(x => x.PaidAt).HasColumnName("paid_at");
            e.Property(x => x.SettledById).HasColumnName("settled_by_id");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            // nobody can have two payouts for the same place on a ticket
            e.HasIndex(x => new { x.OrderId, x.RecipientId, x.Role, x.Slot }).IsUnique();
            e.HasIndex(x => x.StripeTransferId).IsUnique();
            e.HasIndex(x => x.PayPalBatchId).IsUnique();
            e.HasIndex(x => new { x.Status, x.RecipientId });
            // payment records: a ticket with payouts can't be deleted
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    // Matchmaking tables: snake_case columns and enums as text, like the rest of the schema
    private static void ConfigureMatchmaking(ModelBuilder b)
    {
        b.Entity<MatchmakingRequest>(e =>
        {
            e.ToTable("matchmaking_requests");
            e.Property(x => x.Character).HasMaxLength(120);
            e.Property(x => x.Details).HasMaxLength(1000);
            e.Property(x => x.VodUrl).HasMaxLength(300);
            e.Property(x => x.StaffReply).HasMaxLength(4000);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
        });
        b.Entity<MatchmakingSubscription>(e =>
        {
            e.ToTable("matchmaking_subscriptions");
            e.HasKey(x => x.UserId);
            e.Property(x => x.StripeCustomerId).HasMaxLength(64);
            e.Property(x => x.StripeSubscriptionId).HasMaxLength(64);
            e.Property(x => x.Status).HasMaxLength(32);
            e.Property(x => x.LastCheckoutSessionId).HasMaxLength(100);
            e.HasIndex(x => x.StripeSubscriptionId).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<MatchmakingSettings>(e =>
        {
            e.ToTable("matchmaking_settings");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.MonthlyPrice).HasPrecision(10, 2);
            // $10 a month, on sale; admins can change the price or take it off sale on Admin → Matchmaking
            e.HasData(new MatchmakingSettings { Id = 1, OnSale = true, MonthlyPrice = 10m, UpdatedAt = new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero) });
        });

        foreach (var type in new[] { typeof(MatchmakingRequest), typeof(MatchmakingSubscription), typeof(MatchmakingSettings) })
        {
            foreach (var p in b.Entity(type).Metadata.GetProperties())
            {
                p.SetColumnName(SnakeCase(p.Name));
                if ((Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType).IsEnum)
                {
                    p.SetProviderClrType(typeof(string));
                    p.SetMaxLength(20);
                }
            }
        }
    }

    // coach and advertiser applications and coaches' skill tests: snake_case columns, enums as text
    private static void ConfigureApplications(ModelBuilder b)
    {
        b.Entity<RoleApplication>(e =>
        {
            e.ToTable("role_applications");
            e.Property(x => x.Role).HasMaxLength(32);
            e.Property(x => x.Characters).HasMaxLength(1000);
            e.Property(x => x.Experience).HasMaxLength(2000);
            e.Property(x => x.RulesVersion).HasMaxLength(32);
            e.Property(x => x.DecisionNote).HasMaxLength(500);
            e.Property(x => x.ContractVersion).HasMaxLength(32);
            e.Property(x => x.ContractSignedName).HasMaxLength(120);
            e.Property(x => x.IdentityNote).HasMaxLength(200);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.DecidedById).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.DiscordOnboardedById).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.IdentityVerifiedById).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.UserId, x.SubmittedAt });
            e.HasIndex(x => new { x.Status, x.SubmittedAt });
        });
        b.Entity<SkillTest>(e =>
        {
            e.ToTable("skill_tests");
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.TestedById).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.UserId, x.TestedAt });
        });

        foreach (var type in new[] { typeof(RoleApplication), typeof(SkillTest) })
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

    private static void ConfigureReviews(ModelBuilder b)
    {
        b.Entity<Review>(e =>
        {
            e.ToTable("reviews");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrderId).HasColumnName("order_id");
            e.Property(x => x.InviteId).HasColumnName("invite_id");
            e.Property(x => x.AuthorName).HasColumnName("author_name").HasMaxLength(80);
            e.Property(x => x.Rating).HasColumnName("rating");
            e.Property(x => x.Body).HasColumnName("body").HasMaxLength(1000);
            e.Property(x => x.CoachId).HasColumnName("coach_id");
            e.Property(x => x.IsHidden).HasColumnName("is_hidden");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_reviews_rating", "rating BETWEEN 1 AND 5");
                // every review comes from a ticket or an invite
                t.HasCheckConstraint("ck_reviews_source", "order_id IS NOT NULL OR invite_id IS NOT NULL");
            });
            // one review per ticket, one per invite
            e.HasIndex(x => x.OrderId).IsUnique();
            e.HasIndex(x => x.InviteId).IsUnique();
            e.HasIndex(x => new { x.IsHidden, x.CreatedAt });
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CoachId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<ReviewInvite>().WithMany().HasForeignKey(x => x.InviteId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ReviewInvite>(e =>
        {
            e.ToTable("review_invites");
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.CustomerName).HasMaxLength(80);
            e.Property(x => x.ServiceName).HasMaxLength(120);
            e.Property(x => x.CoachName).HasMaxLength(80);
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.CreatedAt);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.SetNull);
            foreach (var p in e.Metadata.GetProperties()) p.SetColumnName(SnakeCase(p.Name));
        });
    }

    private static string SnakeCase(string name) =>
        Regex.Replace(name, "(?<=[a-z0-9])([A-Z])", "_$1").ToLowerInvariant();
}

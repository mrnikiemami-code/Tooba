using Microsoft.EntityFrameworkCore;

namespace Tooba.Promotion.Infrastructure.Persistence;

internal static class PromotionCouponMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PromotionCouponRotationRow>(b =>
        {
            b.Property(x => x.ScopeFingerprint).HasColumnType("text").HasColumnName("scope_fingerprint").IsRequired().ValueGeneratedNever();
            b.Property(x => x.Generation).HasColumnType("bigint").HasColumnName("generation").IsConcurrencyToken();
            b.Property(x => x.CurrentKeyVersion).HasColumnType("integer").HasColumnName("current_key_version");
            b.Property(x => x.PreviousKeyVersion).HasColumnType("integer").HasColumnName("previous_key_version");
            b.Property(x => x.PreviousUntil).HasColumnType("timestamp with time zone").HasColumnName("previous_until");
            b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").HasColumnName("updated_at");
            b.HasKey(x => x.ScopeFingerprint).HasName("pk_coupon_rotation");
            b.ToTable("promotion_coupon_rotation", "promotion", t =>
            {
                t.HasCheckConstraint("ck_coupon_rotation_identity", "scope_fingerprint ~ '^[0-9a-f]{64}$' AND generation > 0 AND current_key_version > 0");
                t.HasCheckConstraint("ck_coupon_rotation_previous", "(previous_key_version IS NULL AND previous_until IS NULL) OR (previous_key_version IS NOT NULL AND previous_until IS NOT NULL AND previous_key_version > 0 AND previous_key_version < current_key_version)");
            });
        });
        modelBuilder.Entity<PromotionCouponTokenRow>(b =>
        {
            b.Property(x => x.TokenId).HasColumnType("uuid").HasColumnName("token_id").ValueGeneratedNever();
            b.Property(x => x.ScopeFingerprint).HasColumnType("text").HasColumnName("scope_fingerprint").IsRequired();
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id");
            b.Property(x => x.RevisionId).HasColumnType("uuid").HasColumnName("revision_id");
            b.Property(x => x.CommercialRevision).HasColumnType("bigint").HasColumnName("commercial_revision");
            b.Property(x => x.PolicyVersion).HasColumnType("bigint").HasColumnName("policy_version");
            b.Property(x => x.PolicyFingerprint).HasColumnType("text").HasColumnName("policy_fingerprint").IsRequired();
            b.Property(x => x.Access).HasColumnType("integer").HasColumnName("access_mode");
            b.Property(x => x.ActorUserId).HasColumnType("uuid").HasColumnName("actor_user_id");
            b.Property(x => x.CustomerId).HasColumnType("uuid").HasColumnName("customer_id");
            b.Property(x => x.GuestBinding).HasColumnType("uuid").HasColumnName("guest_binding");
            b.Property(x => x.Quota).HasColumnType("integer").HasColumnName("quota_mode");
            b.Property(x => x.UseLimit).HasColumnType("bigint").HasColumnName("use_limit");
            b.Property(x => x.Reuse).HasColumnType("integer").HasColumnName("reuse_mode");
            b.Property(x => x.IssuedAt).HasColumnType("timestamp with time zone").HasColumnName("issued_at");
            b.Property(x => x.ValidFrom).HasColumnType("timestamp with time zone").HasColumnName("valid_from");
            b.Property(x => x.ValidUntil).HasColumnType("timestamp with time zone").HasColumnName("valid_until");
            b.Property(x => x.RevokedAt).HasColumnType("timestamp with time zone").HasColumnName("revoked_at");
            b.Property(x => x.Reserved).HasColumnType("bigint").HasColumnName("reserved_uses");
            b.Property(x => x.Spent).HasColumnType("bigint").HasColumnName("spent_uses");
            b.Property(x => x.Version).HasColumnType("bigint").HasColumnName("version").IsConcurrencyToken();
            b.HasKey(x => x.TokenId).HasName("pk_coupon_tokens");
            b.HasIndex(x => new { x.ScopeFingerprint, x.TokenId }).HasDatabaseName("ix_coupon_token_scope_id");
            b.HasIndex(x => new { x.ScopeFingerprint, x.CampaignId, x.RevisionId }).HasDatabaseName("ix_coupon_token_scope_publication");
            b.HasIndex(x => new { x.CampaignId, x.RevisionId }).HasDatabaseName("ix_coupon_token_publication");
            b.ToTable("promotion_coupon_tokens", "promotion", t =>
            {
                t.HasCheckConstraint("ck_coupon_token_identity", "token_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND revision_id <> '00000000-0000-0000-0000-000000000000'::uuid AND scope_fingerprint ~ '^[0-9a-f]{64}$' AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND commercial_revision > 0 AND policy_version > 0 AND version > 0");
                t.HasCheckConstraint("ck_coupon_token_access", "(access_mode = 1 AND actor_user_id IS NULL AND customer_id IS NULL AND guest_binding IS NULL) OR (access_mode = 2 AND ((actor_user_id IS NULL) <> (guest_binding IS NULL) AND (actor_user_id IS NULL OR actor_user_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (customer_id IS NULL OR customer_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (guest_binding IS NULL OR guest_binding <> '00000000-0000-0000-0000-000000000000'::uuid)))");
                t.HasCheckConstraint("ck_coupon_token_quota", "reserved_uses >= 0 AND spent_uses >= 0 AND reserved_uses::numeric + spent_uses::numeric <= 9223372036854775807 AND ((quota_mode = 1 AND use_limit IS NOT NULL AND use_limit = 1 AND reserved_uses::numeric + spent_uses::numeric <= 1) OR (quota_mode = 2 AND use_limit IS NOT NULL AND use_limit > 0 AND reserved_uses::numeric + spent_uses::numeric <= use_limit) OR (quota_mode = 3 AND use_limit IS NULL))");
                t.HasCheckConstraint("ck_coupon_token_reuse", "reuse_mode IN (1,2)");
                t.HasCheckConstraint("ck_coupon_token_window", "valid_from < valid_until AND issued_at < valid_until AND (revoked_at IS NULL OR revoked_at >= issued_at)");
            });
            b.HasOne<CampaignEconomicPublicationRow>().WithMany().HasForeignKey(x => new { x.CampaignId, x.RevisionId }).HasPrincipalKey(x => new { x.CampaignId, x.RevisionId }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_coupon_token_publication");
        });
        modelBuilder.Entity<PromotionCouponLookupRow>(b =>
        {
            b.Property(x => x.KeyVersion).HasColumnType("integer").HasColumnName("key_version").ValueGeneratedNever();
            b.Property(x => x.Digest).HasColumnType("bytea").HasColumnName("digest").IsRequired().ValueGeneratedNever();
            b.Property(x => x.TokenId).HasColumnType("uuid").HasColumnName("token_id");
            b.Property(x => x.RotationGeneration).HasColumnType("bigint").HasColumnName("rotation_generation");
            b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").HasColumnName("created_at");
            b.HasKey(x => new { x.KeyVersion, x.Digest }).HasName("pk_coupon_lookup");
            b.HasIndex(x => new { x.TokenId, x.KeyVersion }).IsUnique().HasDatabaseName("ux_coupon_lookup_token_version");
            b.ToTable("promotion_coupon_lookup", "promotion", t =>
            {
                t.HasCheckConstraint("ck_coupon_lookup_identity", "key_version > 0 AND octet_length(digest) = 32 AND token_id <> '00000000-0000-0000-0000-000000000000'::uuid AND rotation_generation > 0");
            });
            b.HasOne<PromotionCouponTokenRow>().WithMany().HasForeignKey(x => x.TokenId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_coupon_lookup_token");
        });
        modelBuilder.Entity<PromotionCouponBindingRow>(b =>
        {
            b.Property(x => x.ReferenceId).HasColumnType("uuid").HasColumnName("reference_id").ValueGeneratedNever();
            b.Property(x => x.TokenId).HasColumnType("uuid").HasColumnName("token_id");
            b.Property(x => x.ActorUserId).HasColumnType("uuid").HasColumnName("actor_user_id");
            b.Property(x => x.CustomerId).HasColumnType("uuid").HasColumnName("customer_id");
            b.Property(x => x.GuestBinding).HasColumnType("uuid").HasColumnName("guest_binding");
            b.Property(x => x.CartId).HasColumnType("uuid").HasColumnName("cart_id");
            b.Property(x => x.CartVersion).HasColumnType("integer").HasColumnName("cart_version");
            b.Property(x => x.ValidFrom).HasColumnType("timestamp with time zone").HasColumnName("valid_from");
            b.Property(x => x.ValidUntil).HasColumnType("timestamp with time zone").HasColumnName("valid_until");
            b.HasKey(x => x.ReferenceId).HasName("pk_coupon_bindings");
            b.HasIndex(x => x.TokenId).HasDatabaseName("ix_coupon_binding_token");
            b.HasIndex(x => new { x.ValidUntil, x.ReferenceId }).HasDatabaseName("ix_coupon_binding_expiry");
            b.ToTable("promotion_coupon_bindings", "promotion", t =>
            {
                t.HasCheckConstraint("ck_coupon_binding_identity", "reference_id <> '00000000-0000-0000-0000-000000000000'::uuid AND token_id <> '00000000-0000-0000-0000-000000000000'::uuid AND cart_id <> '00000000-0000-0000-0000-000000000000'::uuid AND cart_version > 0 AND ((actor_user_id IS NULL) <> (guest_binding IS NULL) AND (actor_user_id IS NULL OR actor_user_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (customer_id IS NULL OR customer_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (guest_binding IS NULL OR guest_binding <> '00000000-0000-0000-0000-000000000000'::uuid))");
                t.HasCheckConstraint("ck_coupon_binding_window", "valid_from < valid_until");
            });
            b.HasOne<PromotionCouponTokenRow>().WithMany().HasForeignKey(x => x.TokenId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_coupon_binding_token");
        });
        modelBuilder.Entity<PromotionCouponRedemptionRow>(b =>
        {
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id").ValueGeneratedNever();
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id");
            b.Property(x => x.TokenId).HasColumnType("uuid").HasColumnName("token_id");
            b.Property(x => x.ReferenceId).HasColumnType("uuid").HasColumnName("reference_id");
            b.Property(x => x.FrozenReuse).HasColumnType("integer").HasColumnName("frozen_reuse");
            b.Property(x => x.Status).HasColumnType("text").HasColumnName("status").IsRequired();
            b.Property(x => x.ClaimVersion).HasColumnType("bigint").HasColumnName("claim_version").IsConcurrencyToken();
            b.Property(x => x.ReserveOperationId).HasColumnType("uuid").HasColumnName("reserve_operation_id");
            b.Property(x => x.ReservedAt).HasColumnType("timestamp with time zone").HasColumnName("reserved_at");
            b.Property(x => x.TerminalOperationId).HasColumnType("uuid").HasColumnName("terminal_operation_id");
            b.Property(x => x.TerminalAt).HasColumnType("timestamp with time zone").HasColumnName("terminal_at");
            b.Property(x => x.SpentUse).HasColumnType("boolean").HasColumnName("spent_use");
            b.HasKey(x => x.ClaimId).HasName("pk_coupon_redemptions");
            b.HasIndex(x => new { x.ClaimId, x.CampaignId }).HasDatabaseName("ix_coupon_redemption_member");
            b.HasIndex(x => new { x.TokenId, x.Status }).HasDatabaseName("ix_coupon_redemption_token");
            b.HasIndex(x => x.ReferenceId).HasDatabaseName("ix_coupon_redemption_binding");
            b.ToTable("promotion_coupon_redemptions", "promotion", t =>
            {
                t.HasCheckConstraint("ck_coupon_redemption_identity", "claim_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND token_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reference_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reserve_operation_id <> '00000000-0000-0000-0000-000000000000'::uuid AND (terminal_operation_id IS NULL OR terminal_operation_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND frozen_reuse IN (1,2)");
                t.HasCheckConstraint("ck_coupon_redemption_state", "(status = 'reserved' AND claim_version = 1 AND terminal_operation_id IS NULL AND terminal_at IS NULL AND NOT spent_use) OR (status IN ('committed','released','expired') AND claim_version = 2 AND terminal_operation_id IS NOT NULL AND terminal_operation_id <> reserve_operation_id AND terminal_at IS NOT NULL AND terminal_at >= reserved_at AND spent_use = (status = 'committed' OR frozen_reuse = 2))");
            });
            b.HasOne<PromotionClaimCampaignRow>().WithMany().HasForeignKey(x => new { x.ClaimId, x.CampaignId }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_coupon_redemption_member");
            b.HasOne<PromotionCouponTokenRow>().WithMany().HasForeignKey(x => x.TokenId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_coupon_redemption_token");
            b.HasOne<PromotionCouponBindingRow>().WithMany().HasForeignKey(x => x.ReferenceId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_coupon_redemption_binding");
        });
        modelBuilder.Entity<PromotionCouponMovementRow>(b =>
        {
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id").ValueGeneratedNever();
            b.Property(x => x.TransitionVersion).HasColumnType("bigint").HasColumnName("transition_version").ValueGeneratedNever();
            b.Property(x => x.TokenId).HasColumnType("uuid").HasColumnName("token_id");
            b.Property(x => x.TokenVersion).HasColumnType("bigint").HasColumnName("token_version");
            b.Property(x => x.OperationId).HasColumnType("uuid").HasColumnName("operation_id");
            b.Property(x => x.Kind).HasColumnType("text").HasColumnName("kind").IsRequired();
            b.Property(x => x.ReservedDelta).HasColumnType("bigint").HasColumnName("reserved_delta");
            b.Property(x => x.SpentDelta).HasColumnType("bigint").HasColumnName("spent_delta");
            b.Property(x => x.OccurredAt).HasColumnType("timestamp with time zone").HasColumnName("occurred_at");
            b.HasKey(x => new { x.ClaimId, x.TransitionVersion }).HasName("pk_coupon_movements");
            b.HasIndex(x => new { x.TokenId, x.TokenVersion }).IsUnique().HasDatabaseName("ux_coupon_movement_token_version");
            b.ToTable("promotion_coupon_movements", "promotion", t =>
            {
                t.HasCheckConstraint("ck_coupon_movement_identity", "claim_id <> '00000000-0000-0000-0000-000000000000'::uuid AND operation_id <> '00000000-0000-0000-0000-000000000000'::uuid AND token_id <> '00000000-0000-0000-0000-000000000000'::uuid AND token_version > 1");
                t.HasCheckConstraint("ck_coupon_movement_delta", "(transition_version = 1 AND kind = 'reserve' AND reserved_delta = 1 AND spent_delta = 0) OR (transition_version = 2 AND kind IN ('commit','release','expire') AND reserved_delta = -1 AND ((kind = 'commit' AND spent_delta = 1) OR (kind IN ('release','expire') AND spent_delta IN (0,1))))");
            });
            b.HasOne<PromotionCouponRedemptionRow>().WithMany().HasForeignKey(x => x.ClaimId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_coupon_movement_redemption");
            b.HasOne<PromotionCouponTokenRow>().WithMany().HasForeignKey(x => x.TokenId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_coupon_movement_token");
        });
        modelBuilder.Entity<PromotionCouponRateScopeRow>(b =>
            {
                b.Property(x => x.ScopeFingerprint).HasColumnType("text").HasColumnName("scope_fingerprint").IsRequired().ValueGeneratedNever();
                b.Property(x => x.PolicyVersion).HasColumnType("bigint").HasColumnName("policy_version");
                b.Property(x => x.PolicyFingerprint).HasColumnType("text").HasColumnName("policy_fingerprint").IsRequired();
                b.Property(x => x.NetworkKeyFingerprint).HasColumnType("text").HasColumnName("network_key_fingerprint");
                b.Property(x => x.WindowSeconds).HasColumnType("integer").HasColumnName("window_seconds");
                b.Property(x => x.WindowStartSeconds).HasColumnType("bigint").HasColumnName("window_start_seconds");
                b.Property(x => x.ScopeLimit).HasColumnType("integer").HasColumnName("scope_limit");
                b.Property(x => x.SubjectLimit).HasColumnType("integer").HasColumnName("subject_limit");
                b.Property(x => x.NetworkLimit).HasColumnType("integer").HasColumnName("network_limit");
                b.Property(x => x.Admitted).HasColumnType("integer").HasColumnName("admitted");
                b.HasKey(x => x.ScopeFingerprint).HasName("pk_coupon_rate_scopes");
                b.ToTable("promotion_coupon_rate_scopes", "promotion", t =>
                {
                    t.HasCheckConstraint("ck_coupon_rate_scope_shape", "scope_fingerprint ~ '^[0-9a-f]{64}$' AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND policy_version > 0 AND window_seconds BETWEEN 1 AND 604800 AND window_start_seconds >= 0 AND window_start_seconds % window_seconds = 0");
                    t.HasCheckConstraint("ck_coupon_rate_scope_network_key", "network_key_fingerprint IS NULL OR network_key_fingerprint ~ '^[0-9a-f]{64}$'");
                    t.HasCheckConstraint("ck_coupon_rate_scope_limits", "scope_limit BETWEEN 1 AND 10000 AND subject_limit BETWEEN 1 AND scope_limit AND network_limit BETWEEN 1 AND scope_limit AND admitted BETWEEN 0 AND 10000");
                });
            });
        modelBuilder.Entity<PromotionCouponRatePartitionRow>(b =>
            {
                b.Property(x => x.ScopeFingerprint).HasColumnType("text").HasColumnName("scope_fingerprint").IsRequired().ValueGeneratedNever();
                b.Property(x => x.Dimension).HasColumnType("integer").HasColumnName("dimension").ValueGeneratedNever();
                b.Property(x => x.PartitionFingerprint).HasColumnType("text").HasColumnName("partition_fingerprint").IsRequired().ValueGeneratedNever();
                b.Property(x => x.Admitted).HasColumnType("integer").HasColumnName("admitted");
                b.HasKey(x => new { x.ScopeFingerprint, x.Dimension, x.PartitionFingerprint }).HasName("pk_coupon_rate_partitions");
                b.ToTable("promotion_coupon_rate_partitions", "promotion", t =>
                {
                    t.HasCheckConstraint("ck_coupon_rate_partition_shape", "scope_fingerprint ~ '^[0-9a-f]{64}$' AND partition_fingerprint ~ '^[0-9a-f]{64}$' AND dimension IN (1,2) AND admitted BETWEEN 1 AND 10000");
                });
                b.HasOne<PromotionCouponRateScopeRow>().WithMany().HasForeignKey(x => x.ScopeFingerprint).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_coupon_rate_partition_scope");
            });
    }
}

using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

internal static class PromotionClaimMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PromotionClaimRow>(b =>
        {
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id").ValueGeneratedNever();
            b.Property(x => x.ScopeFingerprint).HasColumnType("text").HasColumnName("scope_fingerprint").IsRequired();
            b.Property(x => x.ActorUserId).HasColumnType("uuid").HasColumnName("actor_user_id");
            b.Property(x => x.CustomerId).HasColumnType("uuid").HasColumnName("customer_id");
            b.Property(x => x.GuestBinding).HasColumnType("uuid").HasColumnName("guest_binding");
            b.Property(x => x.CartId).HasColumnType("uuid").HasColumnName("cart_id");
            b.Property(x => x.CartVersion).HasColumnType("integer").HasColumnName("cart_version");
            b.Property(x => x.CheckoutId).HasColumnType("uuid").HasColumnName("checkout_id");
            b.Property(x => x.OrderIntentId).HasColumnType("uuid").HasColumnName("order_intent_id");
            b.Property(x => x.PlanId).HasColumnType("text").HasColumnName("plan_id").IsRequired();
            b.Property(x => x.AcceptedFingerprint).HasColumnType("text").HasColumnName("accepted_fingerprint").IsRequired();
            b.Property(x => x.PolicyVersion).HasColumnType("bigint").HasColumnName("policy_version");
            b.Property(x => x.PolicyFingerprint).HasColumnType("text").HasColumnName("policy_fingerprint").IsRequired();
            b.Property(x => x.Generation).HasColumnType("bigint").HasColumnName("generation");
            b.Property(x => x.Currency).HasColumnType("text").HasColumnName("currency").IsRequired();
            b.Property(x => x.CurrencyScale).HasColumnType("integer").HasColumnName("currency_scale");
            b.Property(x => x.Status).HasColumnType("text").HasColumnName("status").IsRequired();
            b.Property(x => x.Version).HasColumnType("bigint").HasColumnName("version").IsConcurrencyToken();
            b.Property(x => x.AcceptedFrom).HasColumnType("timestamp with time zone").HasColumnName("accepted_from");
            b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").HasColumnName("created_at");
            b.Property(x => x.ExpiresAt).HasColumnType("timestamp with time zone").HasColumnName("expires_at");
            b.Property(x => x.ConsumedOrderId).HasColumnType("uuid").HasColumnName("consumed_order_id");
            b.Property(x => x.TerminalAt).HasColumnType("timestamp with time zone").HasColumnName("terminal_at");
            b.Property(x => x.TerminalReason).HasColumnType("text").HasColumnName("terminal_reason");
            b.HasKey(x => x.ClaimId).HasName("pk_promotion_claims");
            b.HasIndex(x => x.CheckoutId).IsUnique().HasFilter("status IN ('reserved','consumed')").HasDatabaseName("ux_pclaim_checkout");
            b.HasIndex(x => x.OrderIntentId).IsUnique().HasFilter("status IN ('reserved','consumed')").HasDatabaseName("ux_pclaim_intent");
            b.HasIndex(x => x.ConsumedOrderId).IsUnique().HasFilter("consumed_order_id IS NOT NULL").HasDatabaseName("ux_pclaim_order");
            b.HasIndex(x => new { x.ExpiresAt, x.ClaimId }).HasFilter("status = 'reserved'").HasDatabaseName("ix_pclaim_expiry");
            b.HasIndex(x => new { x.ScopeFingerprint, x.ClaimId }).HasDatabaseName("ix_pclaim_scope_claim");
            b.HasIndex(x => new { x.ScopeFingerprint, x.ExpiresAt, x.ClaimId }).HasFilter("status = 'reserved' AND version = 1 AND guest_binding IS NULL AND actor_user_id IS NOT NULL AND customer_id IS NOT NULL").HasDatabaseName("ix_pclaim_scope_expiry");
            b.ToTable("promotion_claims", "promotion", t =>
            {
                t.HasCheckConstraint("ck_pclaim_identity", "scope_fingerprint ~ '^[0-9a-f]{64}$' AND plan_id ~ '^[0-9a-f]{64}$' AND accepted_fingerprint ~ '^[0-9a-f]{64}$' AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND cart_version > 0 AND policy_version > 0 AND generation > 0 AND (claim_id <> '00000000-0000-0000-0000-000000000000'::uuid AND cart_id <> '00000000-0000-0000-0000-000000000000'::uuid AND checkout_id <> '00000000-0000-0000-0000-000000000000'::uuid AND order_intent_id <> '00000000-0000-0000-0000-000000000000'::uuid)");
                t.HasCheckConstraint("ck_pclaim_subject", "(actor_user_id IS NULL) <> (guest_binding IS NULL) AND (actor_user_id IS NULL OR actor_user_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (guest_binding IS NULL OR guest_binding <> '00000000-0000-0000-0000-000000000000'::uuid) AND (customer_id IS NULL OR customer_id <> '00000000-0000-0000-0000-000000000000'::uuid)");
                t.HasCheckConstraint("ck_pclaim_currency", "currency ~ '^[A-Z]{3}$' AND currency_scale BETWEEN 0 AND 4");
                t.HasCheckConstraint("ck_pclaim_time", "accepted_from <= created_at AND created_at < expires_at AND (terminal_at IS NULL OR terminal_at >= created_at)");
                t.HasCheckConstraint("ck_pclaim_state", "(status = 'reserved' AND version = 1 AND consumed_order_id IS NULL AND terminal_at IS NULL AND terminal_reason IS NULL) OR (status = 'consumed' AND version = 2 AND consumed_order_id IS NOT NULL AND consumed_order_id <> '00000000-0000-0000-0000-000000000000'::uuid AND terminal_at IS NOT NULL AND terminal_at < expires_at AND terminal_reason IS NULL) OR (status IN ('released','expired') AND version = 2 AND consumed_order_id IS NULL AND terminal_at IS NOT NULL AND terminal_reason IS NOT NULL AND char_length(terminal_reason)>0 AND (status <> 'expired' OR terminal_at >= expires_at))");
            });
        });
        modelBuilder.Entity<PromotionClaimCampaignRow>(b =>
        {
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id").ValueGeneratedNever();
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id").ValueGeneratedNever();
            b.Property(x => x.RevisionId).HasColumnType("uuid").HasColumnName("revision_id");
            b.Property(x => x.CommercialRevision).HasColumnType("bigint").HasColumnName("commercial_revision");
            b.Property(x => x.PublicationVersion).HasColumnType("bigint").HasColumnName("publication_version");
            b.Property(x => x.Epoch).HasColumnType("bigint").HasColumnName("epoch");
            b.Property(x => x.TermsFingerprint).HasColumnType("text").HasColumnName("terms_fingerprint").IsRequired();
            b.Property(x => x.PayloadHash).HasColumnType("text").HasColumnName("payload_hash").IsRequired();
            b.Property(x => x.PolicyVersion).HasColumnType("bigint").HasColumnName("policy_version");
            b.Property(x => x.PolicyFingerprint).HasColumnType("text").HasColumnName("policy_fingerprint").IsRequired();
            b.Property(x => x.EvidenceHash).HasColumnType("text").HasColumnName("evidence_hash").IsRequired();
            b.Property(x => x.WindowFrom).HasColumnType("timestamp with time zone").HasColumnName("window_from");
            b.Property(x => x.WindowUntil).HasColumnType("timestamp with time zone").HasColumnName("window_until");
            b.Property(x => x.OrderId).HasColumnType("uuid").HasColumnName("order_id");
            b.HasKey(x => new { x.ClaimId, x.CampaignId }).HasName("pk_promotion_claim_campaigns");
            b.HasIndex(x => x.ClaimId).IsUnique().HasDatabaseName("ux_pcc_single_campaign");
            b.HasIndex(x => new { x.CampaignId, x.RevisionId }).HasDatabaseName("ix_pcc_publication");
            b.HasIndex(x => new { x.CampaignId, x.OrderId }).IsUnique().HasFilter("order_id IS NOT NULL").HasDatabaseName("ux_pcc_order");
            b.ToTable("promotion_claim_campaigns", "promotion", t =>
            {
                t.HasCheckConstraint("ck_pcc_version", "commercial_revision > 0 AND publication_version > 0 AND epoch > 0 AND policy_version > 0");
                t.HasCheckConstraint("ck_pcc_hashes", "terms_fingerprint ~ '^[0-9a-f]{64}$' AND payload_hash ~ '^[0-9a-f]{64}$' AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND evidence_hash ~ '^[0-9a-f]{64}$'");
                t.HasCheckConstraint("ck_pcc_window", "window_until IS NULL OR window_until > window_from");
                t.HasCheckConstraint("ck_pcc_order", "order_id IS NULL OR order_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            });
            b.HasOne<PromotionClaimRow>().WithMany().HasForeignKey(x => x.ClaimId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pcc_claim");
            b.HasOne<CampaignEconomicPublicationRow>().WithMany().HasForeignKey(x => new { x.CampaignId, x.RevisionId }).HasPrincipalKey(x => new { x.CampaignId, x.RevisionId }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pcc_publication");
        });
        modelBuilder.Entity<PromotionClaimAllocationRow>(b =>
        {
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id").ValueGeneratedNever();
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id").ValueGeneratedNever();
            b.Property(x => x.Ordinal).HasColumnType("integer").HasColumnName("ordinal").ValueGeneratedNever();
            b.Property(x => x.RowKind).HasColumnType("text").HasColumnName("row_kind").IsRequired();
            b.Property(x => x.ParentOrdinal).HasColumnType("integer").HasColumnName("parent_ordinal");
            b.Property(x => x.BenefitId).HasColumnType("uuid").HasColumnName("benefit_id");
            b.Property(x => x.ComponentId).HasColumnType("uuid").HasColumnName("component_id");
            b.Property(x => x.LineId).HasColumnType("uuid").HasColumnName("line_id");
            b.Property(x => x.ShipmentGroupId).HasColumnType("uuid").HasColumnName("shipment_group_id");
            b.Property(x => x.CommitmentId).HasColumnType("uuid").HasColumnName("commitment_id");
            b.Property(x => x.Dimension).HasColumnType("integer").HasColumnName("dimension");
            b.Property(x => x.AmountMinor).HasColumnType("bigint").HasColumnName("amount_minor");
            b.Property(x => x.QuantityScaled).HasColumnType("bigint").HasColumnName("quantity_scaled");
            b.Property(x => x.QuantityScale).HasColumnType("integer").HasColumnName("quantity_scale");
            b.Property(x => x.OriginalMinor).HasColumnType("bigint").HasColumnName("original_minor");
            b.Property(x => x.RemainingMinor).HasColumnType("bigint").HasColumnName("remaining_minor");
            b.Property(x => x.FunderRole).HasColumnType("text").HasColumnName("funder_role");
            b.Property(x => x.ProviderId).HasColumnType("uuid").HasColumnName("provider_id");
            b.Property(x => x.FundingAllocationId).HasColumnType("uuid").HasColumnName("funding_allocation_id");
            b.Property(x => x.ResidualMinor).HasColumnType("bigint").HasColumnName("residual_minor");
            b.Property(x => x.SnapshotVersion).HasColumnType("integer").HasColumnName("snapshot_version");
            b.Property(x => x.Snapshot).HasColumnType("text").HasColumnName("snapshot").IsRequired();
            b.Property(x => x.SnapshotHash).HasColumnType("text").HasColumnName("snapshot_hash").IsRequired();
            b.HasKey(x => new { x.ClaimId, x.CampaignId, x.Ordinal }).HasName("pk_promotion_claim_allocations");
            b.HasIndex(x => new { x.ClaimId, x.CampaignId, x.ParentOrdinal }).HasDatabaseName("ix_pca_parent");
            b.ToTable("promotion_claim_allocations", "promotion", t =>
            {
                t.HasCheckConstraint("ck_pca_shape", "ordinal >= 0 AND dimension > 0 AND benefit_id <> '00000000-0000-0000-0000-000000000000'::uuid AND ((row_kind = 'award' AND parent_ordinal IS NULL AND funder_role IS NULL AND provider_id IS NULL AND funding_allocation_id IS NULL AND residual_minor IS NULL) OR (row_kind = 'share' AND parent_ordinal IS NOT NULL AND parent_ordinal >= 0 AND parent_ordinal < ordinal AND amount_minor IS NOT NULL AND quantity_scaled IS NULL AND original_minor IS NULL AND remaining_minor IS NULL AND funder_role IS NOT NULL AND ((funder_role = 'platform' AND provider_id IS NULL) OR (funder_role IN ('seller','partner') AND provider_id IS NOT NULL)) AND funding_allocation_id IS NOT NULL))");
                t.HasCheckConstraint("ck_pca_amount", "(amount_minor IS NULL OR amount_minor >= 0) AND ((quantity_scaled IS NULL AND quantity_scale IS NULL) OR (quantity_scaled IS NOT NULL AND quantity_scaled > 0 AND quantity_scale IS NOT NULL AND quantity_scale BETWEEN 0 AND 9)) AND ((original_minor IS NULL AND remaining_minor IS NULL) OR (original_minor IS NOT NULL AND remaining_minor IS NOT NULL AND original_minor >= remaining_minor AND remaining_minor >= 0)) AND (residual_minor IS NULL OR residual_minor >= 0) AND (amount_minor IS NOT NULL OR quantity_scaled IS NOT NULL)");
                t.HasCheckConstraint("ck_pca_snapshot", "snapshot_version > 0 AND char_length(snapshot) > 0 AND snapshot_hash ~ '^[0-9a-f]{64}$'");
            });
            b.HasOne<PromotionClaimCampaignRow>().WithMany().HasForeignKey(x => new { x.ClaimId, x.CampaignId }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pca_campaign");
            b.HasOne<PromotionClaimAllocationRow>().WithMany().HasForeignKey(x => new { x.ClaimId, x.CampaignId, x.ParentOrdinal }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pca_parent");
        });
        modelBuilder.Entity<PromotionCapacityRow>(b =>
        {
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id").ValueGeneratedNever();
            b.Property(x => x.BucketKey).HasColumnType("text").HasColumnName("bucket_key").IsRequired().ValueGeneratedNever().UseCollation("C");
            b.Property(x => x.Kind).HasColumnType("integer").HasColumnName("kind");
            b.Property(x => x.Scale).HasColumnType("integer").HasColumnName("scale");
            b.Property(x => x.Currency).HasColumnType("text").HasColumnName("currency");
            b.Property(x => x.FunderRole).HasColumnType("text").HasColumnName("funder_role");
            b.Property(x => x.ProviderId).HasColumnType("uuid").HasColumnName("provider_id");
            b.Property(x => x.CustomerId).HasColumnType("uuid").HasColumnName("customer_id");
            b.Property(x => x.Period).HasColumnType("text").HasColumnName("period");
            b.Property(x => x.WindowStart).HasColumnType("timestamp with time zone").HasColumnName("window_start");
            b.Property(x => x.WindowEnd).HasColumnType("timestamp with time zone").HasColumnName("window_end");
            b.Property(x => x.DefinitionVersion).HasColumnType("bigint").HasColumnName("definition_version");
            b.Property(x => x.LimitMode).HasColumnType("text").HasColumnName("limit_mode").IsRequired();
            b.Property(x => x.EffectiveLimitUnits).HasColumnType("bigint").HasColumnName("effective_limit_units");
            b.Property(x => x.Reserved).HasColumnType("numeric(38,0)").HasColumnName("reserved").HasPrecision(38, 0);
            b.Property(x => x.Consumed).HasColumnType("numeric(38,0)").HasColumnName("consumed").HasPrecision(38, 0);
            b.Property(x => x.Version).HasColumnType("bigint").HasColumnName("version").IsConcurrencyToken();
            b.HasKey(x => new { x.CampaignId, x.BucketKey }).HasName("pk_promotion_capacity");
            b.HasIndex(x => new { x.CampaignId, x.Kind, x.WindowStart }).HasDatabaseName("ix_pcap_report");
            b.ToTable("promotion_capacity", "promotion", t =>
            {
                t.HasCheckConstraint("ck_pcap_key", "char_length(bucket_key) BETWEEN 1 AND 256 AND bucket_key LIKE 'pc1:%'");
                t.HasCheckConstraint("ck_pcap_version", "version > 0 AND definition_version > 0 AND scale BETWEEN 0 AND 4 AND reserved >= 0 AND consumed >= 0");
                t.HasCheckConstraint("ck_pcap_limit", "(limit_mode = 'limited' AND effective_limit_units IS NOT NULL AND effective_limit_units >= 0) OR (limit_mode = 'unlimited' AND effective_limit_units IS NULL)");
                t.HasCheckConstraint("ck_pcap_shape", "(kind=1 AND currency IS NOT NULL AND currency ~ '^[A-Z]{3}$' AND funder_role IS NULL AND provider_id IS NULL AND customer_id IS NULL AND period IS NULL AND window_start IS NULL AND window_end IS NULL) OR (kind=2 AND scale=0 AND currency IS NULL AND funder_role IS NULL AND provider_id IS NULL AND customer_id IS NULL AND period IS NULL AND window_start IS NULL AND window_end IS NULL) OR (kind=3 AND scale=0 AND currency IS NULL AND funder_role IS NULL AND provider_id IS NULL AND customer_id IS NOT NULL AND customer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND period IN ('campaign','day','week','month') AND period IS NOT NULL AND window_start IS NOT NULL AND ((window_end IS NOT NULL AND window_end>window_start) OR (window_end IS NULL AND period='campaign'))) OR (kind=4 AND currency IS NOT NULL AND currency ~ '^[A-Z]{3}$' AND funder_role IS NOT NULL AND ((funder_role='platform' AND provider_id IS NULL) OR (funder_role IN ('seller','partner') AND provider_id IS NOT NULL AND provider_id <> '00000000-0000-0000-0000-000000000000'::uuid)) AND customer_id IS NULL AND period IS NULL AND window_start IS NULL AND window_end IS NULL)");
            });
            b.HasOne<CampaignCapacityDefinitionRow>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pcap_definition");
        });
        modelBuilder.Entity<PromotionClaimDemandRow>(b =>
        {
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id").ValueGeneratedNever();
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id").ValueGeneratedNever();
            b.Property(x => x.BucketKey).HasColumnType("text").HasColumnName("bucket_key").IsRequired().ValueGeneratedNever().UseCollation("C");
            b.Property(x => x.Scale).HasColumnType("integer").HasColumnName("scale");
            b.Property(x => x.Units).HasColumnType("bigint").HasColumnName("units");
            b.Property(x => x.DefinitionVersion).HasColumnType("bigint").HasColumnName("definition_version");
            b.HasKey(x => new { x.ClaimId, x.CampaignId, x.BucketKey }).HasName("pk_promotion_claim_demands");
            b.HasIndex(x => new { x.CampaignId, x.BucketKey }).HasDatabaseName("ix_pcd_bucket");
            b.ToTable("promotion_claim_demands", "promotion", t =>
            {
                t.HasCheckConstraint("ck_pcd_units", "units > 0 AND scale BETWEEN 0 AND 4 AND definition_version > 0");
            });
            b.HasOne<PromotionClaimCampaignRow>().WithMany().HasForeignKey(x => new { x.ClaimId, x.CampaignId }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pcd_member");
            b.HasOne<PromotionCapacityRow>().WithMany().HasForeignKey(x => new { x.CampaignId, x.BucketKey }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pcd_bucket");
        });
        modelBuilder.Entity<PromotionCapacityMovementRow>(b =>
        {
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id").ValueGeneratedNever();
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id").ValueGeneratedNever();
            b.Property(x => x.BucketKey).HasColumnType("text").HasColumnName("bucket_key").IsRequired().ValueGeneratedNever().UseCollation("C");
            b.Property(x => x.TransitionVersion).HasColumnType("bigint").HasColumnName("transition_version").ValueGeneratedNever();
            b.Property(x => x.OperationId).HasColumnType("uuid").HasColumnName("operation_id");
            b.Property(x => x.Kind).HasColumnType("text").HasColumnName("kind").IsRequired();
            b.Property(x => x.ReservedDelta).HasColumnType("bigint").HasColumnName("reserved_delta");
            b.Property(x => x.ConsumedDelta).HasColumnType("bigint").HasColumnName("consumed_delta");
            b.Property(x => x.OccurredAt).HasColumnType("timestamp with time zone").HasColumnName("occurred_at");
            b.Property(x => x.Reason).HasColumnType("text").HasColumnName("reason");
            b.HasKey(x => new { x.ClaimId, x.CampaignId, x.BucketKey, x.TransitionVersion }).HasName("pk_promotion_capacity_movements");
            b.HasIndex(x => new { x.CampaignId, x.BucketKey, x.OccurredAt, x.ClaimId }).HasDatabaseName("ix_pcm_journal");
            b.ToTable("promotion_capacity_movements", "promotion", t =>
            {
                t.HasCheckConstraint("ck_pcm_kind", "((kind='reserve' AND transition_version=1 AND reserved_delta>0 AND consumed_delta=0) OR (kind='consume' AND transition_version=2 AND reserved_delta<0 AND consumed_delta>0 AND reserved_delta::numeric + consumed_delta::numeric=0) OR (kind IN ('release','expire') AND transition_version=2 AND reserved_delta<0 AND consumed_delta=0)) AND operation_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            });
            b.HasOne<PromotionClaimDemandRow>().WithMany().HasForeignKey(x => new { x.ClaimId, x.CampaignId, x.BucketKey }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pcm_demand");
        });
        modelBuilder.Entity<PromotionReconciliationStopRow>(b =>
        {
            b.Property(x => x.ScopeFingerprint).HasColumnType("text").HasColumnName("scope_fingerprint").IsRequired().ValueGeneratedNever();
            b.Property(x => x.ObservedAt).HasColumnType("timestamp with time zone").HasColumnName("observed_at");
            b.Property(x => x.StoppedAt).HasColumnType("timestamp with time zone").HasColumnName("stopped_at");
            b.Property(x => x.FaultMask).HasColumnType("integer").HasColumnName("fault_mask");
            b.Property(x => x.FindingCount).HasColumnType("integer").HasColumnName("finding_count");
            b.HasKey(x => x.ScopeFingerprint).HasName("pk_promotion_reconciliation_stops");
            b.ToTable("promotion_reconciliation_stops", "promotion", t =>
            {
                t.HasCheckConstraint("ck_prestop_scope", "scope_fingerprint ~ '^[0-9a-f]{64}$'");
                t.HasCheckConstraint("ck_prestop_fault", "fault_mask BETWEEN 1 AND 63 AND finding_count > 0 AND observed_at <= stopped_at");
            });
        });
        modelBuilder.Entity<PromotionClaimAllocationManifestRow>(b =>
        {
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id").ValueGeneratedNever();
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id");
            b.Property(x => x.TrustedNamespace).HasColumnType("text").HasColumnName("trusted_namespace").IsRequired();
            b.Property(x => x.PrincipalScope).HasColumnType("text").HasColumnName("principal_scope").IsRequired();
            b.Property(x => x.ReserveOperationId).HasColumnType("uuid").HasColumnName("reserve_operation_id");
            b.Property(x => x.ReservedEventId).HasColumnType("uuid").HasColumnName("reserved_event_id");
            b.Property(x => x.SchemaVersion).HasColumnType("integer").HasColumnName("schema_version");
            b.Property(x => x.RowCount).HasColumnType("integer").HasColumnName("row_count");
            b.Property(x => x.Fingerprint).HasColumnType("text").HasColumnName("fingerprint").IsRequired();
            b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").HasColumnName("created_at");
            b.HasKey(x => x.ClaimId).HasName("pk_promotion_claim_allocation_manifests");
            b.HasIndex(x => new { x.ClaimId, x.CampaignId }).HasDatabaseName("ix_pcam_member");
            b.HasIndex(x => new { x.TrustedNamespace, x.PrincipalScope, x.ReserveOperationId }).IsUnique().HasDatabaseName("ux_pcam_receipt");
            b.HasIndex(x => x.ReservedEventId).IsUnique().HasDatabaseName("ux_pcam_event");
            b.ToTable("promotion_claim_allocation_manifests", "promotion", t =>
            {
                t.HasCheckConstraint("ck_pcam_identity", "trusted_namespace ~ '^[0-9a-f]{64}
        {
            b.Property(x => x.TrustedNamespace).HasColumnType("text").HasColumnName("trusted_namespace").IsRequired().ValueGeneratedNever();
            b.Property(x => x.PrincipalScope).HasColumnType("text").HasColumnName("principal_scope").IsRequired().ValueGeneratedNever();
            b.Property(x => x.OperationId).HasColumnType("uuid").HasColumnName("operation_id").ValueGeneratedNever();
            b.Property(x => x.Kind).HasColumnType("text").HasColumnName("kind").IsRequired();
            b.Property(x => x.IntentHash).HasColumnType("text").HasColumnName("intent_hash").IsRequired();
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id");
            b.Property(x => x.ResultCode).HasColumnType("text").HasColumnName("result_code").IsRequired();
            b.Property(x => x.ResultVersion).HasColumnType("bigint").HasColumnName("result_version");
            b.Property(x => x.ReceiptSchema).HasColumnType("integer").HasColumnName("receipt_schema");
            b.Property(x => x.ResultPayload).HasColumnType("text").HasColumnName("result_payload").IsRequired();
            b.Property(x => x.CommittedAt).HasColumnType("timestamp with time zone").HasColumnName("committed_at");
            b.HasKey(x => new { x.TrustedNamespace, x.PrincipalScope, x.OperationId }).HasName("pk_promotion_operation_receipts");
            b.HasIndex(x => x.ClaimId).HasDatabaseName("ix_por_claim");
            b.ToTable("promotion_operation_receipts", "promotion", t =>
            {
                t.HasCheckConstraint("ck_por_identity", "char_length(trusted_namespace) BETWEEN 1 AND 128 AND principal_scope ~ '^[0-9a-f]{64}$' AND intent_hash ~ '^[0-9a-f]{64}$' AND operation_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_por_result", "kind IN ('reserve','commit','release','expire') AND char_length(result_code)>0 AND receipt_schema>0 AND char_length(result_payload)>0 AND (result_version IS NULL OR result_version>0)");
                t.HasCheckConstraint("ck_por_pending_shape", "result_code <> 'pending' OR (claim_id IS NULL AND result_version IS NULL AND receipt_schema = 1 AND result_payload = '{}')");
            });
            b.HasOne<PromotionClaimRow>().WithMany().HasForeignKey(x => x.ClaimId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_por_claim");
        });
    }
}
 AND principal_scope ~ '^[0-9a-f]{64}
        {
            b.Property(x => x.TrustedNamespace).HasColumnType("text").HasColumnName("trusted_namespace").IsRequired().ValueGeneratedNever();
            b.Property(x => x.PrincipalScope).HasColumnType("text").HasColumnName("principal_scope").IsRequired().ValueGeneratedNever();
            b.Property(x => x.OperationId).HasColumnType("uuid").HasColumnName("operation_id").ValueGeneratedNever();
            b.Property(x => x.Kind).HasColumnType("text").HasColumnName("kind").IsRequired();
            b.Property(x => x.IntentHash).HasColumnType("text").HasColumnName("intent_hash").IsRequired();
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id");
            b.Property(x => x.ResultCode).HasColumnType("text").HasColumnName("result_code").IsRequired();
            b.Property(x => x.ResultVersion).HasColumnType("bigint").HasColumnName("result_version");
            b.Property(x => x.ReceiptSchema).HasColumnType("integer").HasColumnName("receipt_schema");
            b.Property(x => x.ResultPayload).HasColumnType("text").HasColumnName("result_payload").IsRequired();
            b.Property(x => x.CommittedAt).HasColumnType("timestamp with time zone").HasColumnName("committed_at");
            b.HasKey(x => new { x.TrustedNamespace, x.PrincipalScope, x.OperationId }).HasName("pk_promotion_operation_receipts");
            b.HasIndex(x => x.ClaimId).HasDatabaseName("ix_por_claim");
            b.ToTable("promotion_operation_receipts", "promotion", t =>
            {
                t.HasCheckConstraint("ck_por_identity", "char_length(trusted_namespace) BETWEEN 1 AND 128 AND principal_scope ~ '^[0-9a-f]{64}$' AND intent_hash ~ '^[0-9a-f]{64}$' AND operation_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_por_result", "kind IN ('reserve','commit','release','expire') AND char_length(result_code)>0 AND receipt_schema>0 AND char_length(result_payload)>0 AND (result_version IS NULL OR result_version>0)");
                t.HasCheckConstraint("ck_por_pending_shape", "result_code <> 'pending' OR (claim_id IS NULL AND result_version IS NULL AND receipt_schema = 1 AND result_payload = '{}')");
            });
            b.HasOne<PromotionClaimRow>().WithMany().HasForeignKey(x => x.ClaimId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_por_claim");
        });
    }
}
 AND claim_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reserve_operation_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reserved_event_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_pcam_manifest", "schema_version = 1 AND row_count > 0 AND fingerprint ~ '^[0-9a-f]{64}
        {
            b.Property(x => x.TrustedNamespace).HasColumnType("text").HasColumnName("trusted_namespace").IsRequired().ValueGeneratedNever();
            b.Property(x => x.PrincipalScope).HasColumnType("text").HasColumnName("principal_scope").IsRequired().ValueGeneratedNever();
            b.Property(x => x.OperationId).HasColumnType("uuid").HasColumnName("operation_id").ValueGeneratedNever();
            b.Property(x => x.Kind).HasColumnType("text").HasColumnName("kind").IsRequired();
            b.Property(x => x.IntentHash).HasColumnType("text").HasColumnName("intent_hash").IsRequired();
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id");
            b.Property(x => x.ResultCode).HasColumnType("text").HasColumnName("result_code").IsRequired();
            b.Property(x => x.ResultVersion).HasColumnType("bigint").HasColumnName("result_version");
            b.Property(x => x.ReceiptSchema).HasColumnType("integer").HasColumnName("receipt_schema");
            b.Property(x => x.ResultPayload).HasColumnType("text").HasColumnName("result_payload").IsRequired();
            b.Property(x => x.CommittedAt).HasColumnType("timestamp with time zone").HasColumnName("committed_at");
            b.HasKey(x => new { x.TrustedNamespace, x.PrincipalScope, x.OperationId }).HasName("pk_promotion_operation_receipts");
            b.HasIndex(x => x.ClaimId).HasDatabaseName("ix_por_claim");
            b.ToTable("promotion_operation_receipts", "promotion", t =>
            {
                t.HasCheckConstraint("ck_por_identity", "char_length(trusted_namespace) BETWEEN 1 AND 128 AND principal_scope ~ '^[0-9a-f]{64}$' AND intent_hash ~ '^[0-9a-f]{64}$' AND operation_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_por_result", "kind IN ('reserve','commit','release','expire') AND char_length(result_code)>0 AND receipt_schema>0 AND char_length(result_payload)>0 AND (result_version IS NULL OR result_version>0)");
                t.HasCheckConstraint("ck_por_pending_shape", "result_code <> 'pending' OR (claim_id IS NULL AND result_version IS NULL AND receipt_schema = 1 AND result_payload = '{}')");
            });
            b.HasOne<PromotionClaimRow>().WithMany().HasForeignKey(x => x.ClaimId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_por_claim");
        });
    }
}
");
            });
            b.HasOne<PromotionClaimCampaignRow>().WithMany().HasForeignKey(x => new { x.ClaimId, x.CampaignId }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pcam_member");
            b.HasOne<PromotionOperationReceiptRow>().WithMany().HasForeignKey(x => new { x.TrustedNamespace, x.PrincipalScope, x.ReserveOperationId }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pcam_receipt");
        });
        modelBuilder.Entity<PromotionOperationReceiptRow>(b =>
        {
            b.Property(x => x.TrustedNamespace).HasColumnType("text").HasColumnName("trusted_namespace").IsRequired().ValueGeneratedNever();
            b.Property(x => x.PrincipalScope).HasColumnType("text").HasColumnName("principal_scope").IsRequired().ValueGeneratedNever();
            b.Property(x => x.OperationId).HasColumnType("uuid").HasColumnName("operation_id").ValueGeneratedNever();
            b.Property(x => x.Kind).HasColumnType("text").HasColumnName("kind").IsRequired();
            b.Property(x => x.IntentHash).HasColumnType("text").HasColumnName("intent_hash").IsRequired();
            b.Property(x => x.ClaimId).HasColumnType("uuid").HasColumnName("claim_id");
            b.Property(x => x.ResultCode).HasColumnType("text").HasColumnName("result_code").IsRequired();
            b.Property(x => x.ResultVersion).HasColumnType("bigint").HasColumnName("result_version");
            b.Property(x => x.ReceiptSchema).HasColumnType("integer").HasColumnName("receipt_schema");
            b.Property(x => x.ResultPayload).HasColumnType("text").HasColumnName("result_payload").IsRequired();
            b.Property(x => x.CommittedAt).HasColumnType("timestamp with time zone").HasColumnName("committed_at");
            b.HasKey(x => new { x.TrustedNamespace, x.PrincipalScope, x.OperationId }).HasName("pk_promotion_operation_receipts");
            b.HasIndex(x => x.ClaimId).HasDatabaseName("ix_por_claim");
            b.ToTable("promotion_operation_receipts", "promotion", t =>
            {
                t.HasCheckConstraint("ck_por_identity", "char_length(trusted_namespace) BETWEEN 1 AND 128 AND principal_scope ~ '^[0-9a-f]{64}$' AND intent_hash ~ '^[0-9a-f]{64}$' AND operation_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_por_result", "kind IN ('reserve','commit','release','expire') AND char_length(result_code)>0 AND receipt_schema>0 AND char_length(result_payload)>0 AND (result_version IS NULL OR result_version>0)");
                t.HasCheckConstraint("ck_por_pending_shape", "result_code <> 'pending' OR (claim_id IS NULL AND result_version IS NULL AND receipt_schema = 1 AND result_payload = '{}')");
            });
            b.HasOne<PromotionClaimRow>().WithMany().HasForeignKey(x => x.ClaimId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_por_claim");
        });
    }
}

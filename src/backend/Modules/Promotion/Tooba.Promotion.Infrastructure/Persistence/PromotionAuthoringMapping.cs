using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

/// <summary>نگاشت افزایشی نسخهٔ تألیفی، درخت شرط و اعضای مستقیم در schema خود Promotion.</summary>
internal static class PromotionAuthoringMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        CampaignCustomerSelectionMapping.Map(modelBuilder);
        BenefitOfferSelectionMapping.Map(modelBuilder);

        modelBuilder.Entity<CommercialCampaign>(b =>
        {
            b.ToTable("commercial_campaigns", t =>
            {
                t.HasCheckConstraint("ck_commercial_campaigns_revision", "revision >= 1");
                t.HasCheckConstraint("ck_commercial_campaigns_window", "effective_to IS NULL OR effective_to > effective_from");
                t.HasCheckConstraint("ck_commercial_campaigns_owner", "seller_party_id IS NULL OR seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_commercial_campaigns_market", "market IS NULL OR (char_length(market) BETWEEN 1 AND 16 AND market = btrim(market))");
                t.HasCheckConstraint("ck_commercial_campaigns_status", "status IN ('draft','confirmed')");
                t.HasCheckConstraint("ck_commercial_campaigns_confirm",
                    "(status = 'draft' AND confirmed_revision IS NULL AND participation_deadline IS NULL AND participation_fingerprint IS NULL) OR (status = 'confirmed' AND confirmed_revision IS NOT NULL AND confirmed_revision <= revision AND participation_deadline IS NOT NULL AND participation_deadline < effective_from AND participation_fingerprint IS NOT NULL)");
            });
            b.HasKey(x => x.CampaignId).HasName("pk_commercial_campaigns");
            b.Property(x => x.CampaignId).ValueGeneratedNever();
            b.Property(x => x.Name).HasMaxLength(256).IsRequired();
            b.Property(x => x.Market).HasMaxLength(16);
            b.Property(x => x.Revision).IsConcurrencyToken();
            b.Property(x => x.Status).HasMaxLength(16).IsRequired();
            b.Property(x => x.ParticipationFingerprint).HasMaxLength(128);
            b.HasIndex(x => new { x.SellerPartyId, x.CampaignId }).HasDatabaseName("ix_commercial_campaigns_owner");
        });

        modelBuilder.Entity<CampaignParticipationRequest>(b =>
        {
            b.ToTable("campaign_participation_requests", t =>
            {
                t.HasCheckConstraint("ck_campaign_participation_requests_revision", "campaign_revision >= 1");
                t.HasCheckConstraint("ck_campaign_participation_requests_seller",
                    "seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_campaign_participation_requests_status",
                    "status IN ('pending','accepted','declined','expired','superseded','excluded')");
                t.HasCheckConstraint("ck_campaign_participation_requests_response",
                    "(status = 'pending' AND responded_at IS NULL) OR (status <> 'pending' AND responded_at IS NOT NULL)");
            });
            b.HasKey(x => x.RequestId).HasName("pk_campaign_participation_requests");
            b.Property(x => x.RequestId).ValueGeneratedNever();
            b.Property(x => x.Roles).HasMaxLength(64).IsRequired();
            b.Property(x => x.Status).HasMaxLength(16).IsRequired();
            b.Property(x => x.TermsFingerprint).HasMaxLength(128).IsRequired();
            b.Property(x => x.CampaignName).HasMaxLength(256).IsRequired();
            b.Ignore(x => x.DomainEvents);
            // One request per campaign/revision/seller: replays and restarts never duplicate a letter.
            b.HasIndex(x => new { x.CampaignId, x.CampaignRevision, x.SellerPartyId })
                .IsUnique().HasDatabaseName("ux_campaign_participation_requests_recipient");
            // Seller inbox scan: newest first within the owning seller.
            b.HasIndex(x => new { x.SellerPartyId, x.CreatedAt })
                .HasDatabaseName("ix_campaign_participation_requests_seller");
            b.HasOne<CommercialCampaign>().WithMany().HasForeignKey(x => x.CampaignId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_campaign_participation_requests_campaigns");
        });

        modelBuilder.Entity<PromotionVersion>(b =>
        {
            b.ToTable("promotion_versions", t =>
            {
                t.HasCheckConstraint("ck_promotion_versions_number", "version_number >= 1");
                t.HasCheckConstraint("ck_promotion_versions_revision", "revision >= 1");
                t.HasCheckConstraint("ck_promotion_versions_draft_state", "state IN ('draft','abandoned')");
            });
            b.HasKey(x => x.PromotionVersionId).HasName("pk_promotion_versions");
            b.Property(x => x.PromotionVersionId).ValueGeneratedNever();
            b.Property(x => x.State).HasMaxLength(16).IsRequired();
            b.Property(x => x.Revision).IsConcurrencyToken();
            b.HasIndex(x => new { x.PromotionId, x.VersionNumber }).IsUnique().HasDatabaseName("ix_promotion_versions_number");
            b.HasIndex(x => x.PromotionId).IsUnique().HasFilter("state = 'draft'").HasDatabaseName("ix_promotion_versions_single_draft");
            b.HasOne<PromotionDefinition>().WithMany().HasForeignKey(x => x.PromotionId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_promotion_versions_promotions");
        });

        modelBuilder.Entity<PromotionConditionNode>(b =>
        {
            b.ToTable("promotion_condition_nodes", t =>
            {
                t.HasCheckConstraint("ck_promotion_condition_nodes_depth", "depth BETWEEN 1 AND 8");
                t.HasCheckConstraint("ck_promotion_condition_nodes_parent", "(parent_node_id IS NULL AND parent_depth IS NULL AND depth = 1 AND sort_order = 0) OR (parent_node_id IS NOT NULL AND parent_depth IS NOT NULL AND parent_depth = depth - 1 AND depth > 1)");
                t.HasCheckConstraint("ck_promotion_condition_nodes_sort", "sort_order >= 0");
                t.HasCheckConstraint("ck_promotion_condition_nodes_member_count", "member_count >= 0 AND (node_kind <> 'group' OR member_count = 0) AND (predicate_family <> 'target' OR comparison_operator IS NULL OR comparison_operator NOT IN ('eq','neq') OR member_count <= 1)");
                t.HasCheckConstraint("ck_promotion_condition_nodes_shape", "((((((((((node_kind = 'group' AND group_operator IS NOT NULL AND group_operator IN ('all','any','not') AND predicate_family IS NULL AND predicate_fact IS NULL AND comparison_operator IS NULL AND NOT include_descendants) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND predicate_family IS NOT NULL AND predicate_family = 'target' AND predicate_fact IS NOT NULL AND predicate_fact IN ('offer_id','product_id','variant_id','brand_id','category_id','seller_party_id') AND comparison_operator IS NOT NULL AND ((predicate_fact = 'offer_id' AND comparison_operator IN ('in','not_in','all_of')) OR (predicate_fact <> 'offer_id' AND comparison_operator IN ('eq','neq','in','not_in'))) AND (NOT include_descendants OR predicate_fact = 'category_id'))) AND scope_seller_id IS NULL AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND NOT include_descendants AND (member_count = 0 OR predicate_family = 'qualifying_quantity') AND (scope_seller_id IS NULL OR scope_seller_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND ((predicate_family = 'qualifying_quantity' AND predicate_fact = 'qualifying_quantity' AND reference_kind IN ('product_id','variant_id') AND comparison_operator IN ('eq','neq','lt','lte','gt','gte','between') AND scope_seller_id IS NULL AND member_count >= 0 AND value_amount > 0 AND ((comparison_operator = 'between' AND value_amount_upper >= value_amount) OR (comparison_operator <> 'between' AND value_amount_upper IS NULL)) AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND reference_codes IS NULL AND payment_method_ids IS NULL) OR (predicate_family = 'history' AND predicate_fact = 'first_purchase' AND comparison_operator = 'exists' AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL) OR (predicate_family = 'history' AND predicate_fact IN ('history_order_count','history_purchase_amount') AND (comparison_operator IN ('eq','neq','lt','lte','gt','gte','between') AND value_amount >= 0 AND ((comparison_operator = 'between' AND value_amount_upper >= value_amount) OR (comparison_operator <> 'between' AND value_amount_upper IS NULL))) AND ((history_window = 'all' AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL) OR (history_window = 'days' AND value_window_days > 0 AND value_date_from IS NULL AND value_date_to IS NULL) OR (history_window = 'dates' AND value_window_days IS NULL AND value_date_from IS NOT NULL AND value_date_to IS NOT NULL AND value_date_from <= value_date_to)) AND value_time_from IS NULL AND value_time_to IS NULL AND ((predicate_fact = 'history_order_count' AND (value_currency IS NULL AND value_unit IS NULL) AND (value_amount = trunc(value_amount) AND (value_amount_upper IS NULL OR value_amount_upper = trunc(value_amount_upper)))) OR (predicate_fact = 'history_purchase_amount' AND (value_currency ~ '^[A-Z]{3}$' AND value_unit IS NULL)))) OR (predicate_family = 'money' AND predicate_fact IN ('cart_amount','cart_line_count','cart_quantity','cart_weight') AND (comparison_operator IN ('eq','neq','lt','lte','gt','gte','between') AND value_amount >= 0 AND ((comparison_operator = 'between' AND value_amount_upper >= value_amount) OR (comparison_operator <> 'between' AND value_amount_upper IS NULL))) AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND ((predicate_fact = 'cart_amount' AND (value_currency ~ '^[A-Z]{3}$' AND value_unit IS NULL)) OR (predicate_fact = 'cart_line_count' AND (value_currency IS NULL AND value_unit IS NULL) AND (value_amount = trunc(value_amount) AND (value_amount_upper IS NULL OR value_amount_upper = trunc(value_amount_upper)))) OR (predicate_fact = 'cart_quantity' AND (value_currency IS NULL AND value_unit IS NULL)) OR (predicate_fact = 'cart_weight' AND value_currency IS NULL AND value_unit IN ('g','kg')))) OR (predicate_family = 'time' AND predicate_fact = 'clock_range' AND comparison_operator = 'between' AND value_time_from IS NOT NULL AND value_time_to IS NOT NULL AND extract(second from value_time_from) = 0 AND extract(second from value_time_to) = 0 AND scope_seller_id IS NULL AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL)))) IS TRUE) AND reference_codes IS NULL AND payment_method_ids IS NULL) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND NOT include_descendants AND member_count = 0 AND comparison_operator IN ('eq','neq','in','not_in') AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND ((predicate_family = 'context_set' AND predicate_fact IN ('market','currency') AND scope_seller_id IS NULL AND (reference_codes IS NOT NULL AND cardinality(reference_codes) BETWEEN 1 AND 200 AND array_position(reference_codes, NULL) IS NULL AND (comparison_operator NOT IN ('eq','neq') OR cardinality(reference_codes) = 1) AND payment_method_ids IS NULL AND array_position(reference_codes, '') IS NULL)) OR (predicate_family = 'logistics_set' AND predicate_fact = 'shipping_method' AND (scope_seller_id IS NULL OR scope_seller_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (reference_codes IS NOT NULL AND cardinality(reference_codes) BETWEEN 1 AND 200 AND array_position(reference_codes, NULL) IS NULL AND (comparison_operator NOT IN ('eq','neq') OR cardinality(reference_codes) = 1) AND payment_method_ids IS NULL AND array_position(reference_codes, '') IS NULL)) OR (predicate_family = 'payment_set' AND predicate_fact = 'payment_method' AND scope_seller_id IS NULL AND reference_codes IS NULL AND payment_method_ids IS NOT NULL AND cardinality(payment_method_ids) BETWEEN 1 AND 200 AND array_position(payment_method_ids, NULL) IS NULL AND (comparison_operator NOT IN ('eq','neq') OR cardinality(payment_method_ids) = 1) AND array_position(payment_method_ids, '00000000-0000-0000-0000-000000000000'::uuid) IS NULL) OR (predicate_family = 'weekday_set' AND predicate_fact = 'weekday' AND scope_seller_id IS NULL AND (reference_codes IS NOT NULL AND cardinality(reference_codes) BETWEEN 1 AND 200 AND array_position(reference_codes, NULL) IS NULL AND (comparison_operator NOT IN ('eq','neq') OR cardinality(reference_codes) = 1) AND payment_method_ids IS NULL AND array_position(reference_codes, '') IS NULL) AND cardinality(reference_codes) <= 7 AND reference_codes <@ ARRAY['sat','sun','mon','tue','wed','thu','fri']::text[])))) IS TRUE OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND predicate_family = 'product_qty' AND predicate_fact = 'qualifying_product_quantities' AND comparison_operator = 'gte' AND NOT include_descendants AND member_count = 0 AND scope_seller_id IS NULL AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND reference_kind IS NULL AND reference_codes IS NULL AND payment_method_ids IS NULL)) IS TRUE OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND predicate_family = 'sale_price' AND predicate_fact = 'offer_sale_price' AND comparison_operator IN ('eq','ne','lt','lte','gt','gte','between') AND NOT include_descendants AND member_count = 0 AND scope_seller_id IS NULL AND value_amount IS NOT NULL AND value_amount >= 0 AND ((comparison_operator = 'between' AND value_amount_upper IS NOT NULL AND value_amount_upper >= value_amount) OR (comparison_operator <> 'between' AND value_amount_upper IS NULL)) AND value_currency IS NOT NULL AND value_currency ~ '^[A-Z]{3}$' AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND reference_kind IS NULL AND reference_codes IS NULL AND payment_method_ids IS NULL)) IS TRUE) OR ((node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND predicate_family = 'bundle_target' AND predicate_fact = 'bundle_revision' AND comparison_operator = 'in' AND NOT include_descendants AND member_count = 0 AND scope_seller_id IS NULL AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND reference_kind IS NULL AND payment_method_ids IS NULL AND reference_codes IS NOT NULL AND cardinality(reference_codes) BETWEEN 1 AND 60 AND array_position(reference_codes, NULL) IS NULL AND array_to_string(reference_codes, ',') ~ '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}@[1-9][0-9]{0,18}(,[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}@[1-9][0-9]{0,18}){0,59}$') IS TRUE)");
            });
            b.HasKey(x => x.NodeId).HasName("pk_promotion_condition_nodes");
            b.Property(x => x.NodeId).ValueGeneratedNever();
            b.Property(x => x.NodeKind).HasMaxLength(16).IsRequired();
            b.Property(x => x.GroupOperator).HasMaxLength(8);
            b.Property(x => x.PredicateFamily).HasMaxLength(16);
            b.Property(x => x.PredicateFact).HasMaxLength(32);
            b.Property(x => x.ComparisonOperator).HasMaxLength(8);
            b.Property(x => x.ValueAmount).HasPrecision(19, 4);
            b.Property(x => x.ValueAmountUpper).HasPrecision(19, 4);
            b.Property(x => x.ValueCurrency).HasMaxLength(3);
            b.Property(x => x.ValueUnit).HasMaxLength(2);
            b.Property(x => x.HistoryWindow).HasMaxLength(8);
            b.Property(x => x.ReferenceCodes).HasColumnType("text[]");
            b.Property(x => x.ReferenceKind).HasMaxLength(16);
            b.Property(x => x.PaymentMethodIds).HasColumnType("uuid[]");
            b.Ignore(x => x.IsDirectTarget);
            b.Ignore(x => x.IsSingleton);
            b.Ignore(x => x.IsMembershipPredicate);
            b.Ignore(x => x.MembershipReferenceFact);
            b.HasAlternateKey(x => new { x.PromotionVersionId, x.NodeId, x.Depth }).HasName("ak_promotion_condition_nodes_version_node_depth");
            b.HasIndex(x => x.PromotionVersionId).IsUnique().HasFilter("parent_node_id IS NULL").HasDatabaseName("ix_promotion_condition_nodes_root");
            b.HasIndex(x => new { x.PromotionVersionId, x.ParentNodeId, x.SortOrder }).IsUnique().HasDatabaseName("ix_promotion_condition_nodes_tree");
            b.HasIndex(x => new { x.PromotionVersionId, x.ParentNodeId, x.ParentDepth }).HasDatabaseName("ix_promotion_condition_nodes_parent");
            b.HasOne<PromotionVersion>().WithMany().HasForeignKey(x => x.PromotionVersionId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_promotion_condition_nodes_versions");
            b.HasOne<PromotionConditionNode>().WithMany()
                .HasForeignKey(x => new { x.PromotionVersionId, x.ParentNodeId, x.ParentDepth })
                .HasPrincipalKey(x => new { x.PromotionVersionId, x.NodeId, x.Depth })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_promotion_condition_nodes_parent");
        });

        modelBuilder.Entity<PromotionConditionProductQuantity>(b =>
        {
            b.ToTable("promotion_condition_product_quantities", t =>
                t.HasCheckConstraint("ck_promotion_condition_product_quantity", "product_id <> '00000000-0000-0000-0000-000000000000'::uuid AND required_quantity > 0"));
            b.HasKey(x => new { x.NodeId, x.ProductId }).HasName("pk_promotion_condition_product_quantities");
            b.Property(x => x.NodeId).ValueGeneratedNever();
            b.Property(x => x.ProductId).ValueGeneratedNever();
            b.HasOne<PromotionConditionNode>().WithMany().HasForeignKey(x => x.NodeId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_product_quantity_condition_node");
        });

        modelBuilder.Entity<PromotionConditionSelectionSet>(b =>
        {
            b.ToTable("promotion_condition_selection_sets", t =>
            {
                t.HasCheckConstraint("ck_promotion_condition_selection_sets_counts",
                    "member_count >= 0 AND maximum_members BETWEEN 1 AND 500000 AND member_count <= maximum_members AND revision >= 1");
                t.HasCheckConstraint("ck_promotion_condition_selection_sets_kind",
                    "reference_kind IN ('offer_id','product_id','variant_id','brand_id','category_id','seller_party_id')");
            });
            b.HasKey(x => x.SelectionSetId).HasName("pk_promotion_condition_selection_sets");
            b.Property(x => x.SelectionSetId).ValueGeneratedNever();
            b.Property(x => x.AdoptedItemScopeSetId).HasColumnName("adopted_item_scope_set_id");
            b.Property(x => x.ReferenceKind).HasMaxLength(32).IsRequired();
            b.HasIndex(x => x.NodeId).IsUnique().HasDatabaseName("ux_promotion_condition_selection_sets_node");
            // Explicitly freeze the composite FK index instead of relying on provider conventions.
            b.HasIndex(x => new { x.PromotionVersionId, x.NodeId, x.NodeDepth })
                .HasDatabaseName("ix_promotion_condition_selection_sets_version_node");
            b.HasOne<PromotionConditionNode>().WithMany()
                .HasForeignKey(x => new { x.PromotionVersionId, x.NodeId, x.NodeDepth })
                .HasPrincipalKey(x => new { x.PromotionVersionId, x.NodeId, x.Depth })
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_promotion_condition_selection_sets_nodes");
        });

        modelBuilder.Entity<PromotionConditionMember>(b =>
        {
            b.ToTable("promotion_condition_members", t =>
                t.HasCheckConstraint("ck_promotion_condition_members_reference", "reference_id <> '00000000-0000-0000-0000-000000000000'::uuid"));
            b.HasKey(x => new { x.SelectionSetId, x.ReferenceId }).HasName("pk_promotion_condition_members");
            b.HasIndex(x => x.ReferenceId).HasDatabaseName("ix_promotion_condition_members_reference");
            b.HasOne<PromotionConditionSelectionSet>().WithMany().HasForeignKey(x => x.SelectionSetId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_promotion_condition_members_selection_sets");
        });

        modelBuilder.Entity<PromotionSelectionEditSession>(b =>
        {
            b.ToTable("promotion_selection_edit_sessions", t =>
            {
                t.HasCheckConstraint("ck_promotion_selection_edit_sessions_revision",
                    "base_version_revision >= 1 AND base_set_revision >= 1 AND revision >= 1 AND member_count >= 0");
                t.HasCheckConstraint("ck_promotion_selection_edit_sessions_state",
                    "state IN ('editing','confirmed','cancelled','expired')");
                t.HasCheckConstraint("ck_promotion_selection_edit_sessions_window",
                    "expires_at > created_at AND (closed_at IS NULL OR closed_at >= created_at)");
            });
            b.HasKey(x => x.SessionId).HasName("pk_promotion_selection_edit_sessions");
            b.Property(x => x.SessionId).ValueGeneratedNever();
            b.Property(x => x.State).HasMaxLength(16).IsRequired();
            b.HasIndex(x => x.ExpiresAt).HasDatabaseName("ix_promotion_selection_edit_sessions_expiry")
                .HasFilter("state = 'editing'");
            b.HasIndex(x => new { x.SelectionSetId, x.State, x.ExpiresAt })
                .HasDatabaseName("ix_promotion_selection_edit_sessions_set_state");
            b.HasOne<PromotionConditionSelectionSet>().WithMany().HasForeignKey(x => x.SelectionSetId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_promotion_selection_edit_sessions_sets");
        });

        modelBuilder.Entity<PromotionSelectionEditMember>(b =>
        {
            b.ToTable("promotion_selection_edit_members", t =>
                t.HasCheckConstraint("ck_promotion_selection_edit_members_reference",
                    "reference_id <> '00000000-0000-0000-0000-000000000000'::uuid"));
            b.HasKey(x => new { x.SessionId, x.ReferenceId }).HasName("pk_promotion_selection_edit_members");
            b.HasIndex(x => new { x.SessionId, x.IsSelected, x.ReferenceId })
                .HasDatabaseName("ix_promotion_selection_edit_members_effective");
            b.HasOne<PromotionSelectionEditSession>().WithMany().HasForeignKey(x => x.SessionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_promotion_selection_edit_members_sessions");
        });
    }
}

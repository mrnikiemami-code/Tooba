using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

/// <summary>نگاشت افزایشی نسخهٔ تألیفی، درخت شرط و اعضای مستقیم در schema خود Promotion.</summary>
internal static class PromotionAuthoringMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CommercialCampaign>(b =>
        {
            b.ToTable("commercial_campaigns", t =>
            {
                t.HasCheckConstraint("ck_commercial_campaigns_revision", "revision >= 1");
                t.HasCheckConstraint("ck_commercial_campaigns_window", "effective_to IS NULL OR effective_to > effective_from");
                t.HasCheckConstraint("ck_commercial_campaigns_owner", "seller_party_id IS NULL OR seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            });
            b.HasKey(x => x.CampaignId).HasName("pk_commercial_campaigns");
            b.Property(x => x.CampaignId).ValueGeneratedNever();
            b.Property(x => x.Name).HasMaxLength(256).IsRequired();
            b.Property(x => x.Revision).IsConcurrencyToken();
            b.HasIndex(x => new { x.SellerPartyId, x.CampaignId }).HasDatabaseName("ix_commercial_campaigns_owner");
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
                t.HasCheckConstraint("ck_promotion_condition_nodes_member_count", "member_count >= 0 AND (node_kind <> 'group' OR member_count = 0) AND (comparison_operator IS NULL OR comparison_operator NOT IN ('eq','neq') OR member_count <= 1)");
                t.HasCheckConstraint("ck_promotion_condition_nodes_shape", "((((node_kind = 'group' AND group_operator IS NOT NULL AND group_operator IN ('all','any','not') AND predicate_family IS NULL AND predicate_fact IS NULL AND comparison_operator IS NULL AND NOT include_descendants) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND predicate_family IS NOT NULL AND predicate_family = 'target' AND predicate_fact IS NOT NULL AND predicate_fact IN ('offer_id','product_id','variant_id','brand_id','category_id','seller_party_id') AND comparison_operator IS NOT NULL AND ((predicate_fact = 'offer_id' AND comparison_operator IN ('in','not_in','all_of')) OR (predicate_fact <> 'offer_id' AND comparison_operator IN ('eq','neq','in','not_in'))) AND (NOT include_descendants OR predicate_fact = 'category_id'))) AND scope_seller_id IS NULL AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND NOT include_descendants AND member_count = 0 AND (scope_seller_id IS NULL OR scope_seller_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND ((predicate_family = 'history' AND predicate_fact = 'first_purchase' AND comparison_operator = 'exists' AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL) OR (predicate_family = 'history' AND predicate_fact IN ('history_order_count','history_purchase_amount') AND (comparison_operator IN ('eq','neq','lt','lte','gt','gte','between') AND value_amount >= 0 AND ((comparison_operator = 'between' AND value_amount_upper >= value_amount) OR (comparison_operator <> 'between' AND value_amount_upper IS NULL))) AND ((history_window = 'all' AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL) OR (history_window = 'days' AND value_window_days > 0 AND value_date_from IS NULL AND value_date_to IS NULL) OR (history_window = 'dates' AND value_window_days IS NULL AND value_date_from IS NOT NULL AND value_date_to IS NOT NULL AND value_date_from <= value_date_to)) AND value_time_from IS NULL AND value_time_to IS NULL AND ((predicate_fact = 'history_order_count' AND (value_currency IS NULL AND value_unit IS NULL) AND (value_amount = trunc(value_amount) AND (value_amount_upper IS NULL OR value_amount_upper = trunc(value_amount_upper)))) OR (predicate_fact = 'history_purchase_amount' AND (value_currency ~ '^[A-Z]{3}");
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
            b.Ignore(x => x.IsDirectTarget);
            b.Ignore(x => x.IsSingleton);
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

        modelBuilder.Entity<PromotionConditionMember>(b =>
        {
            b.ToTable("promotion_condition_members", t =>
                t.HasCheckConstraint("ck_promotion_condition_members_reference", "reference_id <> '00000000-0000-0000-0000-000000000000'::uuid"));
            b.HasKey(x => new { x.NodeId, x.ReferenceId }).HasName("pk_promotion_condition_members");
            b.HasIndex(x => x.ReferenceId).HasDatabaseName("ix_promotion_condition_members_reference");
            b.HasOne<PromotionConditionNode>().WithMany().HasForeignKey(x => x.NodeId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_promotion_condition_members_nodes");
        });
    }
}
 AND value_unit IS NULL)))) OR (predicate_family = 'money' AND predicate_fact IN ('cart_amount','cart_line_count','cart_quantity','cart_weight') AND (comparison_operator IN ('eq','neq','lt','lte','gt','gte','between') AND value_amount >= 0 AND ((comparison_operator = 'between' AND value_amount_upper >= value_amount) OR (comparison_operator <> 'between' AND value_amount_upper IS NULL))) AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND ((predicate_fact = 'cart_amount' AND (value_currency ~ '^[A-Z]{3}");
            });
            b.HasKey(x => x.NodeId).HasName("pk_promotion_condition_nodes");
            b.Property(x => x.NodeId).ValueGeneratedNever();
            b.Property(x => x.NodeKind).HasMaxLength(16).IsRequired();
            b.Property(x => x.GroupOperator).HasMaxLength(8);
            b.Property(x => x.PredicateFamily).HasMaxLength(16);
            b.Property(x => x.PredicateFact).HasMaxLength(32);
            b.Property(x => x.ComparisonOperator).HasMaxLength(8);
            b.Ignore(x => x.IsDirectTarget);
            b.Ignore(x => x.IsSingleton);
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

        modelBuilder.Entity<PromotionConditionMember>(b =>
        {
            b.ToTable("promotion_condition_members", t =>
                t.HasCheckConstraint("ck_promotion_condition_members_reference", "reference_id <> '00000000-0000-0000-0000-000000000000'::uuid"));
            b.HasKey(x => new { x.NodeId, x.ReferenceId }).HasName("pk_promotion_condition_members");
            b.HasIndex(x => x.ReferenceId).HasDatabaseName("ix_promotion_condition_members_reference");
            b.HasOne<PromotionConditionNode>().WithMany().HasForeignKey(x => x.NodeId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_promotion_condition_members_nodes");
        });
    }
}
 AND value_unit IS NULL)) OR (predicate_fact = 'cart_line_count' AND (value_currency IS NULL AND value_unit IS NULL) AND (value_amount = trunc(value_amount) AND (value_amount_upper IS NULL OR value_amount_upper = trunc(value_amount_upper)))) OR (predicate_fact = 'cart_quantity' AND (value_currency IS NULL AND value_unit IS NULL)) OR (predicate_fact = 'cart_weight' AND value_currency IS NULL AND value_unit IN ('g','kg')))) OR (predicate_family = 'time' AND predicate_fact = 'clock_range' AND comparison_operator = 'between' AND value_time_from IS NOT NULL AND value_time_to IS NOT NULL AND extract(second from value_time_from) = 0 AND extract(second from value_time_to) = 0 AND scope_seller_id IS NULL AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL)))) IS TRUE");
            });
            b.HasKey(x => x.NodeId).HasName("pk_promotion_condition_nodes");
            b.Property(x => x.NodeId).ValueGeneratedNever();
            b.Property(x => x.NodeKind).HasMaxLength(16).IsRequired();
            b.Property(x => x.GroupOperator).HasMaxLength(8);
            b.Property(x => x.PredicateFamily).HasMaxLength(16);
            b.Property(x => x.PredicateFact).HasMaxLength(32);
            b.Property(x => x.ComparisonOperator).HasMaxLength(8);
            b.Ignore(x => x.IsDirectTarget);
            b.Ignore(x => x.IsSingleton);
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

        modelBuilder.Entity<PromotionConditionMember>(b =>
        {
            b.ToTable("promotion_condition_members", t =>
                t.HasCheckConstraint("ck_promotion_condition_members_reference", "reference_id <> '00000000-0000-0000-0000-000000000000'::uuid"));
            b.HasKey(x => new { x.NodeId, x.ReferenceId }).HasName("pk_promotion_condition_members");
            b.HasIndex(x => x.ReferenceId).HasDatabaseName("ix_promotion_condition_members_reference");
            b.HasOne<PromotionConditionNode>().WithMany().HasForeignKey(x => x.NodeId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_promotion_condition_members_nodes");
        });
    }
}

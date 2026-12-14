using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

/// <summary>Server-owned SetPrice benefit offer selection sets, edit sessions and idempotency receipts.</summary>
internal static class BenefitOfferSelectionMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BenefitOfferSelectionSet>(b =>
        {
            b.ToTable("promotion_benefit_offer_selection_sets", t =>
            {
                t.HasCheckConstraint("ck_benefit_offer_selection_sets_counts",
                    "member_count >= 0 AND member_count <= 500000 AND revision >= 1 AND special_price_minor > 0");
                t.HasCheckConstraint("ck_benefit_offer_selection_sets_currency", "currency ~ '^[A-Z]{3}$'");
                t.HasCheckConstraint("ck_benefit_offer_selection_sets_market", "char_length(market) BETWEEN 1 AND 16");
            });
            b.HasKey(x => x.SelectionSetId).HasName("pk_promotion_benefit_offer_selection_sets");
            b.Property(x => x.SelectionSetId).ValueGeneratedNever();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.Market).HasMaxLength(16).IsRequired();
            b.Property(x => x.Revision).IsConcurrencyToken();
            b.HasIndex(x => new { x.OwnerSellerId, x.SelectionSetId }).HasDatabaseName("ix_benefit_offer_selection_sets_owner");
        });

        modelBuilder.Entity<BenefitOfferSelectionMember>(b =>
        {
            b.ToTable("promotion_benefit_offer_selection_members", t =>
                t.HasCheckConstraint("ck_benefit_offer_selection_members_offer",
                    "offer_id <> '00000000-0000-0000-0000-000000000000'::uuid"));
            b.HasKey(x => new { x.SelectionSetId, x.OfferId }).HasName("pk_promotion_benefit_offer_selection_members");
            b.HasIndex(x => x.OfferId).HasDatabaseName("ix_benefit_offer_selection_members_offer");
            b.HasOne<BenefitOfferSelectionSet>().WithMany().HasForeignKey(x => x.SelectionSetId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_benefit_offer_selection_members_sets");
        });

        modelBuilder.Entity<BenefitOfferSelectionSession>(b =>
        {
            b.ToTable("promotion_benefit_offer_selection_sessions", t =>
            {
                t.HasCheckConstraint("ck_benefit_offer_selection_sessions_counts",
                    "member_count >= 0 AND member_count <= 500000 AND revision >= 1 AND base_set_revision >= 0 AND special_price_minor > 0");
                t.HasCheckConstraint("ck_benefit_offer_selection_sessions_state",
                    "state IN ('editing','confirmed','cancelled','expired')");
                t.HasCheckConstraint("ck_benefit_offer_selection_sessions_window",
                    "expires_at > created_at AND (closed_at IS NULL OR closed_at >= created_at)");
                t.HasCheckConstraint("ck_benefit_offer_selection_sessions_currency", "currency ~ '^[A-Z]{3}$'");
                t.HasCheckConstraint("ck_benefit_offer_selection_sessions_market", "char_length(market) BETWEEN 1 AND 16");
            });
            b.HasKey(x => x.SessionId).HasName("pk_promotion_benefit_offer_selection_sessions");
            b.Property(x => x.SessionId).ValueGeneratedNever();
            b.Property(x => x.State).HasMaxLength(16).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.Market).HasMaxLength(16).IsRequired();
            b.Property(x => x.Revision).IsConcurrencyToken();
            b.HasIndex(x => x.RequestId).IsUnique().HasDatabaseName("ux_benefit_offer_selection_sessions_request");
            b.HasIndex(x => new { x.State, x.ExpiresAt }).HasDatabaseName("ix_benefit_offer_selection_sessions_expiry");
            b.HasOne<BenefitOfferSelectionSet>().WithMany().HasForeignKey(x => x.SelectionSetId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_benefit_offer_selection_sessions_sets");
        });

        modelBuilder.Entity<BenefitOfferSelectionSessionMember>(b =>
        {
            b.ToTable("promotion_benefit_offer_selection_session_members", t =>
                t.HasCheckConstraint("ck_benefit_offer_selection_session_members_offer",
                    "offer_id <> '00000000-0000-0000-0000-000000000000'::uuid"));
            b.HasKey(x => new { x.SessionId, x.OfferId }).HasName("pk_promotion_benefit_offer_selection_session_members");
            b.HasIndex(x => new { x.SessionId, x.IsSelected, x.OfferId }).HasDatabaseName("ix_benefit_offer_selection_session_members_effective");
            b.HasOne<BenefitOfferSelectionSession>().WithMany().HasForeignKey(x => x.SessionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_benefit_offer_selection_session_members_sessions");
        });

        modelBuilder.Entity<BenefitOfferSelectionOperation>(b =>
        {
            b.ToTable("promotion_benefit_offer_selection_operations", t =>
                t.HasCheckConstraint("ck_benefit_offer_selection_operations_counts",
                    "result_revision >= 1 AND result_member_count >= 0 AND added >= 0 AND removed >= 0"));
            b.HasKey(x => x.OperationId).HasName("pk_promotion_benefit_offer_selection_operations");
            b.Property(x => x.OperationId).ValueGeneratedNever();
            b.Property(x => x.ScopeKey).HasMaxLength(64).IsRequired();
            b.Property(x => x.Kind).HasMaxLength(32).IsRequired();
            b.Property(x => x.Fingerprint).HasMaxLength(64).IsRequired();
        });
    }
}

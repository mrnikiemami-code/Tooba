using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

internal static class CampaignCustomerMatchingOperationMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CampaignCustomerMatchingOperation>(b =>
        {
            b.ToTable("campaign_customer_matching_operations", x =>
            {
                x.HasCheckConstraint("ck_campaign_customer_matching_identity", "operation_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                x.HasCheckConstraint("ck_campaign_customer_matching_counts", "input_revision >= 1 AND input_revision < 9223372036854775807 AND result_revision = input_revision + 1 AND matching_count BETWEEN 0 AND 500000 AND added_count BETWEEN 0 AND matching_count AND member_count BETWEEN added_count AND 500000");
                x.HasCheckConstraint("ck_campaign_customer_matching_kind", "operation_kind IN ('matching','delta','clear') AND removed_count BETWEEN 0 AND 500000 AND (operation_kind <> 'matching' OR removed_count = 0) AND (operation_kind <> 'clear' OR (matching_count = 0 AND added_count = 0 AND member_count = 0))");
                x.HasCheckConstraint("ck_campaign_customer_matching_fingerprint", "fingerprint ~ '^[0-9A-F]{64}$'");
            });
            b.HasKey(x => new { x.SessionId, x.OperationId }).HasName("pk_campaign_customer_matching_operations");
            b.Property(x => x.Fingerprint).HasMaxLength(64).IsRequired();
            b.Property(x => x.OperationKind).HasMaxLength(8).IsRequired();
            b.HasOne<CampaignCustomerEditSession>().WithMany().HasForeignKey(x => x.SessionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_campaign_customer_matching_session");
        });
    }
}

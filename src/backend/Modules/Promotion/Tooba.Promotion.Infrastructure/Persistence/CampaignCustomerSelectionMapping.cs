using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

internal static class CampaignCustomerSelectionMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        CampaignCustomerEditMapping.Map(modelBuilder);
        CampaignCustomerTargetTreeMapping.Map(modelBuilder);

        modelBuilder.Entity<CampaignCustomerSelectionSet>(b =>
        {
            b.ToTable("campaign_customer_selection_sets", t =>
            {
                t.HasCheckConstraint("ck_campaign_customer_sets_identity", "selection_set_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND criterion_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_campaign_customer_sets_side", "side IN ('include','exclude')");
                t.HasCheckConstraint("ck_campaign_customer_sets_counts", "member_count BETWEEN 0 AND 500000 AND revision >= 1");
            });
            b.HasKey(x => x.SelectionSetId).HasName("pk_campaign_customer_selection_sets");
            b.Property(x => x.SelectionSetId).ValueGeneratedNever();
            b.Property(x => x.Side).HasMaxLength(7).IsRequired();
            b.Property(x => x.Revision).IsConcurrencyToken();
            b.HasIndex(x => new { x.CampaignId, x.Side, x.CriterionId })
                .IsUnique().HasDatabaseName("ux_campaign_customer_sets_criterion");
            b.HasOne<CommercialCampaign>().WithMany().HasForeignKey(x => x.CampaignId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_campaign_customer_sets_campaign");
        });

        modelBuilder.Entity<CampaignCustomerSelectionMember>(b =>
        {
            b.ToTable("campaign_customer_selection_members", t =>
                t.HasCheckConstraint("ck_campaign_customer_members_user", "customer_user_id <> '00000000-0000-0000-0000-000000000000'::uuid"));
            b.HasKey(x => new { x.SelectionSetId, x.CustomerUserId }).HasName("pk_campaign_customer_selection_members");
            b.HasIndex(x => x.CustomerUserId).HasDatabaseName("ix_campaign_customer_members_user");
            b.HasOne<CampaignCustomerSelectionSet>().WithMany().HasForeignKey(x => x.SelectionSetId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_campaign_customer_members_set");
        });
    }
}

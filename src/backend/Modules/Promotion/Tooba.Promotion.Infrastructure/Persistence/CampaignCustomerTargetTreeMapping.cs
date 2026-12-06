using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

internal static class CampaignCustomerTargetTreeMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CampaignCustomerTargetTree>(b =>
        {
            b.ToTable("campaign_customer_target_trees");
            b.HasKey(x => x.CampaignId).HasName("pk_campaign_customer_target_trees");
            b.Property(x => x.CampaignId).ValueGeneratedNever();
            b.Property(x => x.DefinitionJson).HasColumnType("jsonb").IsRequired();
            b.HasOne<CommercialCampaign>().WithOne().HasForeignKey<CampaignCustomerTargetTree>(x => x.CampaignId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_campaign_customer_target_tree_campaign");
        });
    }
}

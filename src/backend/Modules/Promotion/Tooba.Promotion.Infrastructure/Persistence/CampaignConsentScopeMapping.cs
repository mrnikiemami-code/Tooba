using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

internal static class CampaignConsentScopeMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CampaignConsentScopeSnapshot>(b =>
        {
            b.ToTable("campaign_consent_scope_snapshots");
            b.HasKey(x => x.RevisionId).HasName("pk_campaign_consent_scope_snapshots");
            b.Property(x => x.RevisionId).HasColumnName("revision_id").ValueGeneratedNever();
            b.Property(x => x.TermsFingerprint).HasColumnName("terms_fingerprint").HasMaxLength(64).IsRequired();
            b.Property(x => x.ScopeMaterial).HasColumnName("scope_material").IsRequired();
            b.Property(x => x.MetadataJson).HasColumnName("metadata_json").IsRequired();
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_consent_scope_revision");
        });
        modelBuilder.Entity<CampaignConsentScopeMember>(b =>
        {
            b.ToTable("campaign_consent_scope_members");
            b.HasKey(x => new { x.RevisionId, x.SelectionSetId, x.ReferenceId }).HasName("pk_campaign_consent_scope_members");
            b.Property(x => x.RevisionId).HasColumnName("revision_id");
            b.Property(x => x.SelectionSetId).HasColumnName("selection_set_id");
            b.Property(x => x.ReferenceId).HasColumnName("reference_id");
            b.HasOne<CampaignConsentScopeSnapshot>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_consent_members_snapshot");
        });
    }
}

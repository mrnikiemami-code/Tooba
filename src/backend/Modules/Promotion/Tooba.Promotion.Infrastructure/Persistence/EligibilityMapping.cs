using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

internal sealed class EligibilityHeader
{
    public required Guid RevisionId { get; init; }
    public required string TermsFingerprint { get; init; }
    public required string Audience { get; init; }
    public bool RequiresPurchaseKey { get; init; }
    public required int RuleCount { get; init; }
}

internal sealed class EligibilityRule
{
    public required Guid RevisionId { get; init; }
    public required Guid PromotionId { get; init; }
    public required Guid PromotionVersionId { get; init; }
    public required int VersionNumber { get; init; }
    public required string Payload { get; init; }
}

internal sealed class EligibilityMember
{
    public required Guid RevisionId { get; init; }
    public required Guid SelectionSetId { get; init; }
    public required Guid ReferenceId { get; init; }
    public required string Kind { get; init; }
}

internal static class EligibilityMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EligibilityHeader>(b =>
        {
            b.ToTable("eligibility_headers", "promotion");
            b.HasKey(x => new { x.RevisionId }).HasName("pk_eligibility_headers");
            b.Property(x => x.RevisionId).HasColumnName("revision_id").HasColumnType("uuid").IsRequired().ValueGeneratedNever();
            b.Property(x => x.TermsFingerprint).HasColumnName("terms_fingerprint").HasColumnType("text").IsRequired();
            b.Property(x => x.Audience).HasColumnName("audience").HasColumnType("jsonb").IsRequired();
            b.Property(x => x.RequiresPurchaseKey).HasColumnName("requires_purchase_key")
                .HasColumnType("boolean").HasDefaultValue(false);
            b.Property(x => x.RuleCount).HasColumnName("rule_count").HasColumnType("integer").IsRequired();
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_eligibility_headers_revision");
        });
        modelBuilder.Entity<EligibilityRule>(b =>
        {
            b.ToTable("eligibility_rules", "promotion");
            b.HasKey(x => new { x.RevisionId, x.PromotionId }).HasName("pk_eligibility_rules");
            b.Property(x => x.RevisionId).HasColumnName("revision_id").HasColumnType("uuid").IsRequired().ValueGeneratedNever();
            b.Property(x => x.PromotionId).HasColumnName("promotion_id").HasColumnType("uuid").IsRequired().ValueGeneratedNever();
            b.Property(x => x.PromotionVersionId).HasColumnName("promotion_version_id").HasColumnType("uuid").IsRequired().ValueGeneratedNever();
            b.Property(x => x.VersionNumber).HasColumnName("version_number").HasColumnType("integer").IsRequired();
            b.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
            b.HasOne<EligibilityHeader>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_eligibility_rules_revision");
        });
        modelBuilder.Entity<EligibilityMember>(b =>
        {
            b.ToTable("eligibility_members", "promotion");
            b.HasKey(x => new { x.RevisionId, x.Kind, x.SelectionSetId, x.ReferenceId }).HasName("pk_eligibility_members");
            b.Property(x => x.RevisionId).HasColumnName("revision_id").HasColumnType("uuid").IsRequired().ValueGeneratedNever();
            b.Property(x => x.SelectionSetId).HasColumnName("selection_set_id").HasColumnType("uuid").IsRequired().ValueGeneratedNever();
            b.Property(x => x.ReferenceId).HasColumnName("reference_id").HasColumnType("uuid").IsRequired().ValueGeneratedNever();
            b.Property(x => x.Kind).HasColumnName("kind").HasColumnType("text").IsRequired();
            b.HasOne<EligibilityHeader>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_eligibility_members_revision");
            b.HasIndex(x => new { x.Kind, x.ReferenceId, x.RevisionId, x.SelectionSetId }).HasDatabaseName("ix_eligibility_members_lookup");
        });
    }
}

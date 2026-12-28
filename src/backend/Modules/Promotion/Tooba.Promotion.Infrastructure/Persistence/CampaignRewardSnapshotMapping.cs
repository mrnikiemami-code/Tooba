using Microsoft.EntityFrameworkCore;

namespace Tooba.Promotion.Infrastructure.Persistence;

// A 1:1 sibling of the exact S12 header (whose FK identifies the confirmed contract revision).
internal sealed class CampaignRewardSnapshot
{
    public required Guid RevisionId { get; init; }
    public required Guid CampaignId { get; init; }
    public required string TermsFingerprint { get; init; }
    public required int Format { get; init; }
    public required int Algorithm { get; init; }
    public required string PayloadHash { get; init; }
    public required string Payload { get; init; }
}

internal static class CampaignRewardSnapshotMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CampaignRewardSnapshot>(b =>
        {
            b.ToTable("campaign_reward_snapshots", "promotion", t => t.HasCheckConstraint(
                "ck_reward_snapshot_format", "format > 0 AND algorithm > 0"));
            b.HasKey(x => x.RevisionId).HasName("pk_campaign_reward_snapshots");
            b.Property(x => x.RevisionId).HasColumnName("revision_id").HasColumnType("uuid").ValueGeneratedNever();
            b.Property(x => x.CampaignId).HasColumnName("campaign_id").HasColumnType("uuid");
            b.Property(x => x.TermsFingerprint).HasColumnName("terms_fingerprint").HasColumnType("text").IsRequired();
            b.Property(x => x.Format).HasColumnName("format").HasColumnType("integer");
            b.Property(x => x.Algorithm).HasColumnName("algorithm").HasColumnType("integer");
            b.Property(x => x.PayloadHash).HasColumnName("payload_hash").HasColumnType("text").IsRequired();
            // Text, not jsonb: preserve the exact canonical bytes covered by the digest.
            b.Property(x => x.Payload).HasColumnName("payload").HasColumnType("text").IsRequired();
            b.HasOne<EligibilityHeader>().WithOne().HasForeignKey<CampaignRewardSnapshot>(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_reward_snapshot_eligibility");
        });
    }
}

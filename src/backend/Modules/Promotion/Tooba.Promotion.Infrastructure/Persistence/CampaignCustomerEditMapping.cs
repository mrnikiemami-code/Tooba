using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

internal static class CampaignCustomerEditMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        CampaignCustomerMatchingOperationMapping.Map(modelBuilder);
        modelBuilder.Entity<CampaignCustomerEditSession>(b =>
        {
            b.ToTable("campaign_customer_edit_sessions", x =>
            {
                x.HasCheckConstraint("ck_campaign_customer_edit_identity", "session_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND actor_user_id <> '00000000-0000-0000-0000-000000000000'::uuid AND criterion_id <> '00000000-0000-0000-0000-000000000000'::uuid AND selection_set_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                x.HasCheckConstraint("ck_campaign_customer_edit_directory_scope", "directory_scope_fingerprint IS NULL OR directory_scope_fingerprint ~ '^[0-9A-F]{64}$'");
                x.HasCheckConstraint("ck_campaign_customer_edit_side", "side IN ('include','exclude')");
                x.HasCheckConstraint("ck_campaign_customer_edit_revision", "base_campaign_revision >= 1 AND base_set_revision >= 0 AND revision >= 1 AND member_count BETWEEN 0 AND 500000");
                x.HasCheckConstraint("ck_campaign_customer_edit_state", "(state = 'editing' AND closed_at IS NULL) OR (state IN ('confirmed','cancelled','expired') AND closed_at IS NOT NULL)");
                x.HasCheckConstraint("ck_campaign_customer_edit_window", "expires_at > created_at AND (closed_at IS NULL OR closed_at >= created_at)");
                x.HasCheckConstraint("ck_campaign_customer_edit_new", "base_set_revision > 0 OR selection_set_id = session_id");
            });
            b.HasKey(x => x.SessionId).HasName("pk_campaign_customer_edit_sessions");
            b.Property(x => x.SessionId).ValueGeneratedNever();
            b.Property(x => x.DirectoryScopeFingerprint).HasMaxLength(64);
            b.Property(x => x.Side).HasMaxLength(7).IsRequired();
            b.Property(x => x.State).HasMaxLength(16).IsRequired();
            b.Property(x => x.Revision).IsConcurrencyToken();
            b.HasIndex(x => new { x.CampaignId, x.ActorUserId, x.CriterionId, x.Side }).HasDatabaseName("ix_campaign_customer_edit_scope");
            b.HasIndex(x => new { x.State, x.ExpiresAt }).HasDatabaseName("ix_campaign_customer_edit_expiry");
            b.HasOne<CommercialCampaign>().WithMany().HasForeignKey(x => x.CampaignId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_campaign_customer_edit_campaign");
        });
        modelBuilder.Entity<CampaignCustomerEditMember>(b =>
        {
            b.ToTable("campaign_customer_edit_members", x => x.HasCheckConstraint("ck_campaign_customer_edit_member_user", "customer_user_id <> '00000000-0000-0000-0000-000000000000'::uuid"));
            b.HasKey(x => new { x.SessionId, x.CustomerUserId }).HasName("pk_campaign_customer_edit_members");
            b.HasIndex(x => new { x.SessionId, x.IsSelected, x.CustomerUserId }).HasDatabaseName("ix_campaign_customer_edit_member_effective");
            b.HasOne<CampaignCustomerEditSession>().WithMany().HasForeignKey(x => x.SessionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_campaign_customer_edit_members_session");
        });
    }
}

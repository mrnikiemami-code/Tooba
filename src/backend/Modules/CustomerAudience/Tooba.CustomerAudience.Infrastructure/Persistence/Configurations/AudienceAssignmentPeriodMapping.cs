using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tooba.CustomerAudience.Domain.Aggregates;

namespace Tooba.CustomerAudience.Infrastructure.Persistence.Configurations;

internal sealed class AudienceAssignmentPeriodMapping : IEntityTypeConfiguration<AudienceAssignmentPeriod>
{
    public void Configure(EntityTypeBuilder<AudienceAssignmentPeriod> b)
    {
        b.ToTable("audience_assignment_periods", t =>
        {
            t.HasCheckConstraint("ck_audience_period_kind", "kind IN (1, 2)");
            t.HasCheckConstraint("ck_audience_period_end", "(\"to\" IS NULL AND ended_by IS NULL) OR (\"to\" IS NOT NULL AND ended_by IS NOT NULL AND \"to\" >= \"from\")");
        });
        b.HasKey(x => x.Id).HasName("pk_audience_assignment_periods");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantKey).HasMaxLength(128).IsRequired();
        b.Property(x => x.Market).HasMaxLength(16).IsRequired();
        b.HasOne<AudienceCustomerState>().WithMany()
            .HasForeignKey(x => new { x.TenantKey, x.Market, x.SellerKey, x.CustomerUserId }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_audience_period_state");
        b.HasOne<AudienceMaster>().WithMany()
            .HasForeignKey(x => new { x.ReferenceId, x.TenantKey, x.Market, x.SellerKey, x.Kind })
            .HasPrincipalKey(x => new { x.Id, x.TenantKey, x.Market, x.SellerKey, x.Kind }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_audience_period_master");
        b.HasIndex(x => new { x.ReferenceId, x.TenantKey, x.Market, x.SellerKey, x.Kind }).HasDatabaseName("ix_audience_period_master_scope");
        // Exact owner+customer: one open level, and one open membership per distinct group.
        b.HasIndex(x => new { x.TenantKey, x.Market, x.SellerKey, x.CustomerUserId })
            .IsUnique().HasFilter("kind = 1 AND \"to\" IS NULL").HasDatabaseName("ux_audience_current_level");
        b.HasIndex(x => new { x.TenantKey, x.Market, x.SellerKey, x.CustomerUserId, x.ReferenceId })
            .IsUnique().HasFilter("kind = 2 AND \"to\" IS NULL").HasDatabaseName("ux_audience_current_group");
        b.HasIndex(x => new { x.TenantKey, x.Market, x.SellerKey, x.CustomerUserId, x.From, x.Id })
            .HasDatabaseName("ix_audience_customer_history");
        b.HasIndex(x => new { x.ReferenceId, x.CustomerUserId }).HasFilter("\"to\" IS NULL")
            .HasDatabaseName("ix_audience_current_reference");
    }
}

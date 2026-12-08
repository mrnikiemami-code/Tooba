using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tooba.CustomerAudience.Domain.Aggregates;

namespace Tooba.CustomerAudience.Infrastructure.Persistence.Configurations;

internal sealed class AudienceMasterMapping : IEntityTypeConfiguration<AudienceMaster>
{
    public void Configure(EntityTypeBuilder<AudienceMaster> b)
    {
        b.ToTable("audience_masters", t =>
        {
            t.HasCheckConstraint("ck_audience_master_kind", "kind IN (1, 2)");
            t.HasCheckConstraint("ck_audience_master_revision", "revision >= 1");
            t.HasCheckConstraint("ck_audience_master_retirement", "(is_active AND retired_at IS NULL) OR (NOT is_active AND retired_at IS NOT NULL)");
        });
        b.HasKey(x => x.Id).HasName("pk_audience_masters");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantKey).HasMaxLength(128).IsRequired();
        b.Property(x => x.Market).HasMaxLength(16).IsRequired();
        b.Property(x => x.Code).HasMaxLength(64).IsRequired();
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.HasAlternateKey(x => new { x.Id, x.TenantKey, x.Market, x.SellerKey, x.Kind }).HasName("ak_audience_master_scope");
        b.HasIndex(x => new { x.TenantKey, x.Market, x.SellerKey, x.Kind, x.Code }).IsUnique().HasDatabaseName("ux_audience_master_code");
        b.HasIndex(x => new { x.TenantKey, x.Market, x.SellerKey, x.Kind, x.IsActive, x.Id }).HasDatabaseName("ix_audience_master_active");
        b.HasMany(x => x.Labels).WithOne().HasForeignKey(x => x.MasterId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_audience_label_master");
        b.Navigation(x => x.Labels).HasField("_labels").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

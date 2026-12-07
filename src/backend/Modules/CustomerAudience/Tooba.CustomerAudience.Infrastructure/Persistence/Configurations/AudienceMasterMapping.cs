using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tooba.CustomerAudience.Domain.Aggregates;

namespace Tooba.CustomerAudience.Infrastructure.Persistence.Configurations;

internal sealed class AudienceMasterMapping : IEntityTypeConfiguration<AudienceMaster>
{
    public void Configure(EntityTypeBuilder<AudienceMaster> b)
    {
        b.ToTable("audience_masters");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantKey).HasMaxLength(128).IsRequired();
        b.Property(x => x.Market).HasMaxLength(16).IsRequired();
        b.Property(x => x.Code).HasMaxLength(64).IsRequired();
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.HasIndex(x => new { x.TenantKey, x.Market, x.SellerKey, x.Kind, x.Code }).IsUnique();
        b.HasIndex(x => new { x.TenantKey, x.Market, x.SellerKey, x.Kind, x.IsActive, x.Id });
        b.HasMany(x => x.Labels).WithOne().HasForeignKey(x => x.MasterId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Labels).HasField("_labels").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

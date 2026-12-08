using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tooba.CustomerAudience.Domain.Aggregates;

namespace Tooba.CustomerAudience.Infrastructure.Persistence.Configurations;

internal sealed class AudienceCustomerStateMapping : IEntityTypeConfiguration<AudienceCustomerState>
{
    public void Configure(EntityTypeBuilder<AudienceCustomerState> b)
    {
        b.ToTable("audience_customer_states", t =>
            t.HasCheckConstraint("ck_audience_state_revision", "revision >= 0"));
        b.HasKey(x => new { x.TenantKey, x.Market, x.SellerKey, x.CustomerUserId }).HasName("pk_audience_customer_states");
        b.Property(x => x.TenantKey).HasMaxLength(128).IsRequired();
        b.Property(x => x.Market).HasMaxLength(16).IsRequired();
        b.Property(x => x.Revision).IsConcurrencyToken();
    }
}

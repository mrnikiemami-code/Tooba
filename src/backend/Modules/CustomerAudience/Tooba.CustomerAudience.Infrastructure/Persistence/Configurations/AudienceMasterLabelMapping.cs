using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tooba.CustomerAudience.Domain.Aggregates;

namespace Tooba.CustomerAudience.Infrastructure.Persistence.Configurations;

internal sealed class AudienceMasterLabelMapping : IEntityTypeConfiguration<AudienceMasterLabel>
{
    public void Configure(EntityTypeBuilder<AudienceMasterLabel> b)
    {
        b.ToTable("audience_master_labels");
        b.HasKey(x => new { x.MasterId, x.LanguageId }).HasName("pk_audience_master_labels");
        b.Property(x => x.Text).HasMaxLength(128).IsRequired();
    }
}

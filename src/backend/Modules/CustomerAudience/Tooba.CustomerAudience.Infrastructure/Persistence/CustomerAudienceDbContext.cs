using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.Persistence;
using Tooba.CustomerAudience.Infrastructure.Persistence.Configurations;

namespace Tooba.CustomerAudience.Infrastructure.Persistence;

/// <summary>مدل ذخیره‌سازی خصوصی CustomerAudience؛ بدون FK به سایر ماژول‌ها.</summary>
public sealed class CustomerAudienceDbContext(DbContextOptions<CustomerAudienceDbContext> options) : DbContext(options)
{
    /// <summary>نام schema متعلق به ماژول.</summary>
    public const string Schema = "customer_audience";
    /// <summary>مراجع سطح و گروه.</summary>
    public DbSet<AudienceMaster> Masters => Set<AudienceMaster>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfiguration(new AudienceMasterMapping());
        modelBuilder.ApplyConfiguration(new AudienceMasterLabelMapping());
        modelBuilder.ApplyConfiguration(new AudienceCustomerStateMapping());
        modelBuilder.ApplyConfiguration(new AudienceAssignmentPeriodMapping());
        modelBuilder.ApplyConfiguration(new AudienceBulkOperationMapping());
        modelBuilder.ApplyConfiguration(new AudienceBulkStagedCustomerMapping());
    }
}

/// <summary>کارخانه EF برای تولید مهاجرت پس از بررسی محلی.</summary>
public sealed class CustomerAudienceDbContextFactory : IDesignTimeDbContextFactory<CustomerAudienceDbContext>
{
    /// <inheritdoc />
    public CustomerAudienceDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CustomerAudienceDbContext>();
        ToobaNpgsql.ConfigureModuleContext(options, ToobaNpgsql.DesignTimeConnectionString(),
            CustomerAudienceDbContext.Schema, typeof(CustomerAudienceDbContext));
        return new CustomerAudienceDbContext(options.Options);
    }
}

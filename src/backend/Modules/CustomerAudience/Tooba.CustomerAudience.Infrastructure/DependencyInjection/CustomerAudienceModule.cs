using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Application.Ports;
using Tooba.CustomerAudience.Application.Assignments.Ports;
using Tooba.CustomerAudience.Application.Assignments.Bulk;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.CustomerAudience.Infrastructure.Directories;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.CustomerAudience.Infrastructure.Maintenance;
using Tooba.ModuleContracts;
using Tooba.Persistence;

namespace Tooba.CustomerAudience.Infrastructure.DependencyInjection;

/// <summary>Private scoped persistence and contract seams. No implicit migration or seed.</summary>
public sealed class CustomerAudienceModule : IToobaModule
{
    /// <inheritdoc />
    public string Name => "CustomerAudience";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddScoped<AudienceScopeGuard>();
        // No worker registration until explicitly enabled after the migration and authority gate.
        if (configuration.GetValue<bool>(AudienceBulkExpiryWorker.Section + ":Enabled"))
            services.AddHostedService<AudienceBulkExpiryWorker>();
        services.AddScoped<IAudienceBulkExpiryPolicy, AudienceBulkExpiryPolicy>();
        services.AddScoped<IAudienceMemberDirectory, AudienceMemberDirectory>();
        services.AddScoped<IAudienceCandidateDirectory, AudienceCandidateDirectory>();
        services.AddScoped<AudienceBulkPreviewDirectory>();
        services.AddScoped<IAudienceBulkPreviewStore>(sp => sp.GetRequiredService<AudienceBulkPreviewDirectory>());
        services.AddScoped<IAudienceBulkPreparationStore>(sp => sp.GetRequiredService<AudienceBulkPreviewDirectory>());
        services.AddScoped<AudienceMasterDirectory>();
        services.AddScoped<IAudienceMasterStore>(sp => sp.GetRequiredService<AudienceMasterDirectory>());
        services.AddScoped<ICustomerAudienceDirectory>(sp => sp.GetRequiredService<AudienceMasterDirectory>());
        services.AddScoped<AudienceAssignmentDirectory>();
        services.AddScoped<IAudienceBulkCommitStore, AudienceBulkCommitDirectory>();
        services.AddScoped<AudienceBulkLifecycleDirectory>();
        services.AddScoped<IAudienceBulkCancellationStore>(sp => sp.GetRequiredService<AudienceBulkLifecycleDirectory>());
        services.AddScoped<IAudienceBulkExpiryStore>(sp => sp.GetRequiredService<AudienceBulkLifecycleDirectory>());
        services.AddScoped<IAudienceAssignmentStore>(sp => sp.GetRequiredService<AudienceAssignmentDirectory>());
        services.AddScoped<ICustomerAudienceAssignments>(sp => sp.GetRequiredService<AudienceAssignmentDirectory>());
        services.AddScoped<ICustomerAudienceMembershipEligibility, AudienceMembershipDirectory>();
        services.AddScoped<IAudienceMembershipBatch, AudienceMembershipDirectory>();
        services.AddDbContext<CustomerAudienceDbContext>((sp, options) =>
        {
            var connection = ToobaNpgsql.ResolveForContext(sp.GetRequiredService<ICurrentCommerceContext>(),
                sp.GetRequiredService<IDatabaseConnectionResolver>());
            ToobaNpgsql.ConfigureModuleContext(options, connection, CustomerAudienceDbContext.Schema, typeof(CustomerAudienceDbContext));
        });
    }
}

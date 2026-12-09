using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tooba.BuildingBlocks.Localization;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.CustomerAudience.Endpoints.Admin;
using Tooba.CustomerAudience.Endpoints.Authorization;
using Tooba.CustomerAudience.Endpoints.Errors;

namespace Tooba.CustomerAudience.Endpoints;

/// <summary>Prepared module-owned presentation seam; Host activation requires the migration and authority gate.</summary>
public static class CustomerAudienceEndpointModule
{
    /// <summary>Maps the audience routes after activation.</summary>
    public static IEndpointRouteBuilder MapCustomerAudienceEndpoints(this IEndpointRouteBuilder app)
    {
        AudienceEndpoints.Map(app);
        return app;
    }

    /// <summary>Maps only existing reference management routes for explicit DEV authoring verification.
    /// Member reads, assignments and bulk operations are not activated by this seam.</summary>
    public static IEndpointRouteBuilder MapCustomerAudienceReferenceEndpoints(this IEndpointRouteBuilder app)
    {
        AudienceEndpoints.Map(app, referencesOnly: true);
        return app;
    }

    /// <summary>Registers the scope boundary and module-owned errors.</summary>
    public static IServiceCollection AddCustomerAudienceEndpointPresentation(this IServiceCollection services)
    {
        services.AddScoped<AudienceAccess>();
        services.AddSingleton<IErrorCatalogContributor, AudienceErrorCatalog>();
        services.AddSingleton<IErrorResourceSet, AudienceErrorResourceSet>();
        return services;
    }
}

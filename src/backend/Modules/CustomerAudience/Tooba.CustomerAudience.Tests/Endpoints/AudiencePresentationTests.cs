using System.Globalization;
using System.Reflection;
using MediatR;
using Tooba.CustomerAudience.Application.Assignments.Ports;
using Tooba.CustomerAudience.Endpoints.Admin;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Endpoints.Authorization;
using Tooba.CustomerAudience.Endpoints.Errors;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Endpoints;

public sealed class AudiencePresentationTests
{
    [Fact]
    public void Master_management_and_customer_assignment_are_independent_permissions()
    {
        Assert.Equal(new[] { "customeraudience.view" }, AudienceAccess.Required(AudienceOperation.ReadMasters));
        Assert.Equal(new[] { "customeraudience.view", "customeraudience.manage" }, AudienceAccess.Required(AudienceOperation.ManageMasters));
        Assert.Equal(new[] { "customeraudience.view", "order.view" }, AudienceAccess.Required(AudienceOperation.ReadAssignments));
        Assert.Equal(new[] { "customeraudience.view", "customeraudience.assign", "order.view" }, AudienceAccess.Required(AudienceOperation.Assign));
    }

    [Fact]
    public void Candidate_routes_require_mediator_instead_of_injecting_the_directory()
    {
        foreach (var name in new[] { "Query", "Hydrate" })
        {
            var method = typeof(AudienceCandidateEndpoints).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);
            var parameters = method!.GetParameters();
            Assert.Contains(parameters, x => x.ParameterType == typeof(ISender));
            Assert.DoesNotContain(parameters, x => x.ParameterType == typeof(IAudienceCandidateDirectory));
        }
    }

    [Fact]
    public void Every_owned_error_has_resources_and_neutral_fallback()
    {
        var resource = new AudienceErrorResourceSet();
        var codes = new[] { CustomerAudienceErrorCodes.Invalid, CustomerAudienceErrorCodes.Missing,
            CustomerAudienceErrorCodes.Conflict, CustomerAudienceErrorCodes.Retired, CustomerAudienceErrorCodes.LanguageInvalid,
            CustomerAudienceErrorCodes.Unavailable };
        Assert.Equal(codes.Length, new AudienceErrorCatalog().Contribute().Count);
        Assert.Equal(503, Assert.Single(new AudienceErrorCatalog().Contribute().Where(x => x.Code == CustomerAudienceErrorCodes.Unavailable)).HttpStatus);
        foreach (var code in codes)
        {
            Assert.True(resource.Owns(code));
            var neutral = resource.GetString(code, CultureInfo.InvariantCulture);
            var persian = resource.GetString(code, CultureInfo.GetCultureInfo("fa-IR"));
            Assert.False(string.IsNullOrWhiteSpace(neutral));
            Assert.False(string.IsNullOrWhiteSpace(persian));
            Assert.NotEqual(neutral, persian);
            Assert.Equal(neutral, resource.GetString(code, CultureInfo.GetCultureInfo("fr-FR")));
        }
        Assert.False(resource.Owns("promotion.missing"));
    }
}

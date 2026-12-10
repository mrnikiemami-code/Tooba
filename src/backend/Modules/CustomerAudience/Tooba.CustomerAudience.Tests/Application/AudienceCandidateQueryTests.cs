using Tooba.BuildingBlocks.Grid;
using Tooba.CustomerAudience.Application.Assignments.Ports;
using Tooba.CustomerAudience.Application.Assignments.Queries;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.Order.Contracts.Admin;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Application;

public sealed class AudienceCandidateQueryTests
{
    private static readonly AudienceScope Scope = new(null, "IR", Guid.NewGuid());
    private static readonly GridQueryRequest Query = new(1, 20, null, [], []);

    [Fact]
    public async Task Both_handlers_preserve_scope_and_reject_invalid_inputs_before_the_directory()
    {
        var directory = new CandidateDirectory();
        var page = new ReadAudienceCandidatePageQueryHandler(directory);
        var hydrate = new HydrateAudienceCandidatesQueryHandler(directory);
        var id = Guid.NewGuid();
        var token = CancellationToken.None;
        var rejectedPage = await page.Handle(new(Scope, Query with { PageSize = 21 }), token);
        Assert.Equal(CustomerAudienceErrorCodes.Invalid, rejectedPage.FirstError.Code);
        var rejectedIds = await hydrate.Handle(new(Scope, [id, id]), token);
        Assert.Equal(CustomerAudienceErrorCodes.Invalid, rejectedIds.FirstError.Code);
        Assert.True((await hydrate.Handle(new(Scope, Enumerable.Range(0, 21).Select(_ => Guid.NewGuid()).ToArray()), token)).IsFailure);
        Assert.True((await hydrate.Handle(new(Scope, [Guid.Empty]), token)).IsFailure);
        Assert.Equal(0, directory.Calls);

        Assert.True((await page.Handle(new(Scope, Query), token)).IsSuccess);
        Assert.Equal(new AdminCustomerSelectionScope(Scope.SellerPartyId, Scope.Market), directory.Scope);
        Assert.True((await hydrate.Handle(new(Scope, [id]), token)).IsSuccess);
        Assert.Equal(new AdminCustomerSelectionScope(Scope.SellerPartyId, Scope.Market), directory.Scope);
        Assert.Equal(2, directory.Calls);

        directory.Reject = true;
        Assert.Equal(CustomerAudienceErrorCodes.Invalid, (await page.Handle(new(Scope, Query), token)).FirstError.Code);
        Assert.Equal(CustomerAudienceErrorCodes.Invalid, (await hydrate.Handle(new(Scope, [id]), token)).FirstError.Code);
    }

    private sealed class CandidateDirectory : IAudienceCandidateDirectory
    {
        internal int Calls { get; private set; }
        internal AdminCustomerSelectionScope? Scope { get; private set; }
        internal bool Reject { get; set; }

        public Task<GridPageResponse<AdminCustomerSelectionCandidate>> ReadCandidatePageAsync(
            GridQueryRequest query, AdminCustomerSelectionScope scope, CancellationToken token)
        {
            Observe(scope);
            return Task.FromResult(new GridPageResponse<AdminCustomerSelectionCandidate>([], query.Page, query.PageSize, 0));
        }

        public Task<IReadOnlyList<AdminCustomerSelectionCandidate>> ReadByUserIdsAsync(
            IReadOnlyCollection<Guid> customerUserIds, AdminCustomerSelectionScope scope, CancellationToken token)
        {
            Observe(scope);
            return Task.FromResult<IReadOnlyList<AdminCustomerSelectionCandidate>>([]);
        }

        private void Observe(AdminCustomerSelectionScope scope)
        {
            Calls++;
            Scope = scope;
            if (Reject) throw new ArgumentException("invalid");
        }
    }
}

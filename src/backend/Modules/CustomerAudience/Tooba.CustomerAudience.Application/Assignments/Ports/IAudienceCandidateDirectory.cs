using Tooba.BuildingBlocks.Grid;
using Tooba.Order.Contracts.Admin;

namespace Tooba.CustomerAudience.Application.Assignments.Ports;

/// <summary>Bounded candidate page from the Order-owned population; the caller resolves the trusted selection scope.</summary>
public interface IAudienceCandidateDirectory
{
    Task<GridPageResponse<AdminCustomerSelectionCandidate>> ReadCandidatePageAsync(GridQueryRequest query,
        AdminCustomerSelectionScope scope, CancellationToken token);

    /// <summary>Resolves display data for one bounded candidate page (maximum 20 identities).</summary>
    Task<IReadOnlyList<AdminCustomerSelectionCandidate>> ReadByUserIdsAsync(IReadOnlyCollection<Guid> customerUserIds,
        AdminCustomerSelectionScope scope, CancellationToken token);
}

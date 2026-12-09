using Tooba.BuildingBlocks.Grid;
using Tooba.CustomerAudience.Application.Assignments.Ports;
using Tooba.Order.Contracts.Admin;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>Thin module-owned seam over the Order selection source; no customer logic is copied.</summary>
public sealed class AudienceCandidateDirectory(IAdminCustomerSelectionSource source) : IAudienceCandidateDirectory
{
    /// <inheritdoc />
    public Task<GridPageResponse<AdminCustomerSelectionCandidate>> ReadCandidatePageAsync(GridQueryRequest query,
        AdminCustomerSelectionScope scope, CancellationToken token) => source.ReadCandidatePageAsync(query, scope, token);

    /// <inheritdoc />
    public Task<IReadOnlyList<AdminCustomerSelectionCandidate>> ReadByUserIdsAsync(
        IReadOnlyCollection<Guid> customerUserIds, AdminCustomerSelectionScope scope, CancellationToken token) =>
        source.ReadByUserIdsAsync(customerUserIds, token, scope);
}

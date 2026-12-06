using Tooba.BuildingBlocks.Grid;

namespace Tooba.Order.Contracts.Admin;

/// <summary>
/// Read-only Order-owned source for promotion customer targeting.
/// The stream is bounded in memory and held under a repeatable-read source snapshot.
/// </summary>
public interface IAdminCustomerSelectionSource
{
    /// <summary>
    /// Streams matching customer User IDs in deterministic ascending order.
    /// The query's page/sort are ignored; all filters/search are evaluated by Order.
    /// </summary>
    IAsyncEnumerable<Guid> ReadMatchingCustomerUserIdsAsync(
        GridQueryRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Normalizes a matching query and produces its versioned, page-independent fingerprint.</summary>
    AdminCustomerMatchingQuery PrepareMatchingQuery(GridQueryRequest request);

    /// <summary>Counts the full normalized population without materializing customer IDs.</summary>
    Task<int> CountMatchingAsync(GridQueryRequest request, CancellationToken cancellationToken);

    /// <summary>Resolves display data for one selected grid page only (maximum 20 identities).</summary>
    Task<IReadOnlyList<AdminCustomerSelectionCandidate>> ReadByUserIdsAsync(
        IReadOnlyCollection<Guid> customerUserIds,
        CancellationToken cancellationToken);
}

/// <summary>Small display projection for a bounded selected-customer page.</summary>
public sealed record AdminCustomerSelectionCandidate(
    Guid CustomerUserId,
    string DisplayName,
    string? ContactMobile,
    int OrderCount,
    DateTimeOffset LastOrderAt,
    string Status);

/// <summary>Order-owned matching definition; fingerprint excludes paging, sorting and UI condition IDs.</summary>
public sealed record AdminCustomerMatchingQuery(GridQueryRequest Query, string Fingerprint);

using Tooba.BuildingBlocks.Results;

namespace Tooba.Catalog.Contracts.Ports;

/// <summary>Catalog-owned bounded exact identity admission lookup. No foreign persistence.</summary>
public interface ICatalogReferenceLookup
{
    /// <summary>Returns existing eligible identities for a single batch of at most 20 IDs.</summary>
    Task<Result<IReadOnlyList<Guid>>> ResolveAsync(string kind, string locale, Guid[] ids, CancellationToken token);
}

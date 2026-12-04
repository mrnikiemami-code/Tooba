using Tooba.BuildingBlocks.Results;

namespace Tooba.Party.Contracts.Ports;

/// <summary>Party-owned exact lookup of seller-capable identities, not arbitrary Party IDs.</summary>
public interface ISellerReferenceLookup
{
    /// <summary>Returns matching seller identities for a single batch of at most 20 IDs.</summary>
    Task<Result<IReadOnlyList<Guid>>> ResolveAsync(Guid[] ids, CancellationToken token);
}

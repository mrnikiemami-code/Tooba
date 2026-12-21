using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Application.Bundles.Models;

namespace Tooba.Catalog.Application.Bundles.Ports;

/// <summary>Catalog-owned port for immutable versioned bundle composition.</summary>
public interface IBundleDirectory
{
    /// <summary>Creates one immutable bundle revision after validating its component Offers.</summary>
    Task<Result<BundleRevisionView>> CreateRevisionAsync(
        BundleRevisionWriteModel model,
        CancellationToken cancellationToken);

    /// <summary>Reads one immutable bundle revision; missing → catalog.reference.request_invalid.</summary>
    Task<Result<BundleRevisionView>> GetRevisionAsync(
        Guid bundleId,
        long bundleRevision,
        CancellationToken cancellationToken);
}

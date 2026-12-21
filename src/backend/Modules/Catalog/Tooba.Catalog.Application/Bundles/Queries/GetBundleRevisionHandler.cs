using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Application.Bundles.Models;
using Tooba.Catalog.Application.Bundles.Ports;

namespace Tooba.Catalog.Application.Bundles.Queries;

/// <summary>Handles <see cref="GetBundleRevisionQuery"/>.</summary>
public sealed class GetBundleRevisionHandler : IRequestHandler<GetBundleRevisionQuery, Result<BundleRevisionView>>
{
    private readonly IBundleDirectory _bundles;

    /// <summary>Creates the handler.</summary>
    public GetBundleRevisionHandler(IBundleDirectory bundles) => _bundles = bundles;

    /// <inheritdoc />
    public Task<Result<BundleRevisionView>> Handle(
        GetBundleRevisionQuery request,
        CancellationToken cancellationToken) =>
        _bundles.GetRevisionAsync(request.BundleId, request.BundleRevision, cancellationToken);
}

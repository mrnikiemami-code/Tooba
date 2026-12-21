using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Application.Bundles.Models;
using Tooba.Catalog.Application.Bundles.Ports;

namespace Tooba.Catalog.Application.Bundles.Commands;

/// <summary>Handles <see cref="CreateBundleRevisionCommand"/>.</summary>
public sealed class CreateBundleRevisionHandler : IRequestHandler<CreateBundleRevisionCommand, Result<BundleRevisionView>>
{
    private readonly IBundleDirectory _bundles;

    /// <summary>Creates the handler.</summary>
    public CreateBundleRevisionHandler(IBundleDirectory bundles) => _bundles = bundles;

    /// <inheritdoc />
    public Task<Result<BundleRevisionView>> Handle(
        CreateBundleRevisionCommand request,
        CancellationToken cancellationToken) =>
        _bundles.CreateRevisionAsync(request.Model, cancellationToken);
}

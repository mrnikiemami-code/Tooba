using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Application.Bundles.Models;

namespace Tooba.Catalog.Application.Bundles.Commands;

/// <summary>Creates one immutable Catalog-owned bundle revision.</summary>
public sealed record CreateBundleRevisionCommand(BundleRevisionWriteModel Model)
    : IRequest<Result<BundleRevisionView>>;

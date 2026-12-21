using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Application.Bundles.Models;

namespace Tooba.Catalog.Application.Bundles.Queries;

/// <summary>Reads one immutable Catalog-owned bundle revision.</summary>
public sealed record GetBundleRevisionQuery(Guid BundleId, long BundleRevision)
    : IRequest<Result<BundleRevisionView>>;

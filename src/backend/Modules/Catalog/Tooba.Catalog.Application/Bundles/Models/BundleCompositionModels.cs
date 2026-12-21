namespace Tooba.Catalog.Application.Bundles.Models;

/// <summary>One immutable component mapping of a bundle revision to an Offer identity.</summary>
public sealed record BundleComponentWriteModel(
    Guid OfferId,
    decimal Quantity,
    Guid SellerPartyId);

/// <summary>Admin write model for one immutable Catalog-owned bundle revision.</summary>
public sealed record BundleRevisionWriteModel(
    Guid BundleId,
    long BundleRevision,
    string CompositionMode,
    Guid SellerPartyId,
    string Currency,
    string? CompositionFingerprint,
    IReadOnlyList<BundleComponentWriteModel> Components);

/// <summary>Component view returned after creating or reading a bundle revision.</summary>
public sealed record BundleComponentView(
    Guid OfferId,
    decimal Quantity,
    Guid SellerPartyId);

/// <summary>Immutable bundle revision view owned by Catalog.</summary>
public sealed record BundleRevisionView(
    Guid BundleId,
    long BundleRevision,
    string CompositionMode,
    Guid SellerPartyId,
    string Currency,
    string CompositionFingerprint,
    IReadOnlyList<BundleComponentView> Components);

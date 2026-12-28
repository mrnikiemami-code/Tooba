namespace Tooba.Offer.Contracts.Dtos;

/// <summary>
/// Offer-owned bundle composition modes. Only <see cref="FixedAllOf"/> is active for the first
/// delivery; <see cref="ChooseN"/> persists only as an explicitly gated parameter and cannot publish.
/// </summary>
public enum BundleCompositionMode
{
    /// <summary>All components and exact quantities are required; incomplete/extras get no benefit.</summary>
    FixedAllOf = 1,

    /// <summary>Owner-gated composition semantics (GATE-CHOOSE-N); not publishable.</summary>
    ChooseN = 2,
}

/// <summary>Single component mapping of an immutable bundle revision to an Offer identity.</summary>
public sealed record BundleComponent(
    Guid OfferId,
    decimal Quantity,
    Guid SellerPartyId);

/// <summary>
/// Immutable versioned bundle composition owned by Offer. Promotion references
/// <see cref="BundleId"/> + <see cref="BundleRevision"/> and never redefines components.
/// </summary>
public sealed record BundleDefinitionReference(
    Guid BundleId,
    long BundleRevision,
    BundleCompositionMode CompositionMode,
    Guid SellerPartyId,
    string Currency,
    string CompositionFingerprint,
    IReadOnlyList<BundleComponent> Components,
    bool IsPublishable,
    string? GateCode = null);

/// <summary>
/// Independent sale/gift capability fact for one Offer identity. A gift-only Offer has
/// <see cref="SaleCapable"/> false and <see cref="GiftCapable"/> true without requiring a sale price.
/// </summary>
public sealed record OfferGiftEligibilityFact(
    Guid OfferId,
    bool Exists,
    bool SaleCapable,
    bool GiftCapable,
    bool EligibleForGift,
    string? ReasonCode = null);

/// <summary>
/// Authoritative gift availability fact for one Offer identity at the current moment.
/// Availability is supplied by the owning Inventory contract; Offer never fabricates stock.
/// </summary>
public sealed record OfferGiftAvailabilityFact(
    Guid OfferId,
    bool Exists,
    bool GiftCapable,
    bool Available,
    decimal AvailableQuantity,
    string? ReasonCode = null);

/// <summary>Per-component availability fact of one bundle revision.</summary>
public sealed record BundleAvailabilityComponent(
    Guid OfferId,
    decimal RequiredQuantity,
    decimal AvailableQuantity,
    bool Sufficient);

/// <summary>
/// Fixed all-of bundle availability: available only when every component has sufficient
/// authoritative stock; <see cref="MaximumCompleteBundleUnits"/> is the largest whole number of
/// complete bundles that components can currently form.
/// </summary>
public sealed record BundleAvailabilityFact(
    Guid BundleId,
    long BundleRevision,
    bool Exists,
    bool Available,
    decimal MaximumCompleteBundleUnits,
    IReadOnlyList<BundleAvailabilityComponent> Components,
    string? ReasonCode = null);

/// <summary>Stable key for one immutable bundle revision.</summary>
public sealed record BundleRevisionKey(Guid BundleId, long BundleRevision);

/// <summary>Exact bundle sale-readiness lookup, with an already-authorized owning seller and sales channel.</summary>
public sealed record BundleSaleReadinessRequest(
    IReadOnlyCollection<BundleRevisionKey> Keys, Guid SellerPartyId, string Currency, SalesChannel Channel);

/// <summary>Exact authorized owner expected for one bundle revision in a bounded multi-owner read.</summary>
public sealed record BundleSaleProofTarget(BundleRevisionKey Key, Guid SellerPartyId);

/// <summary>One currency/channel partition; no authorization is inferred from an input seller alone.</summary>
public sealed record BundleSaleProofRequest(IReadOnlyCollection<BundleSaleProofTarget> Targets,
    string Currency, SalesChannel Channel);

/// <summary>Owner-verified component identity/capability/stock. Missing facts remain null.</summary>
public sealed record BundleSaleComponentProof(Guid OfferId, OfferReference? Identity,
    OfferGiftEligibilityFact? Capability, decimal? AvailableQuantity);

/// <summary>Exact immutable definition and current read-only readiness with reusable owner facts.</summary>
public sealed record BundleSaleProof(BundleDefinitionReference Definition, BundleSaleReadinessFact Readiness,
    IReadOnlyList<BundleSaleComponentProof> Components);

/// <summary>Independent sale capability and live stock fact; never an effective bundle price.</summary>
public sealed record BundleSaleReadinessFact(
    BundleRevisionKey Key, bool SaleCapable, bool Available, decimal MaximumCompleteBundleUnits,
    string? CompositionFingerprint, string? ReasonCode = null);

/// <summary>Single source of publishability/gating rules for bundle composition modes.</summary>
public static class BundleCompositionPolicy
{
    /// <summary>Gate identifier for choose-N composition semantics.</summary>
    public const string ChooseNGateCode = "GATE-CHOOSE-N";

    /// <summary>True only for fixed all-of, the active first-delivery composition.</summary>
    public static bool IsPublishable(BundleCompositionMode mode) => mode == BundleCompositionMode.FixedAllOf;

    /// <summary>Gate code that blocks publication, or null when the mode is active.</summary>
    public static string? BlockingGateCode(BundleCompositionMode mode) =>
        mode == BundleCompositionMode.FixedAllOf ? null : ChooseNGateCode;
}

/// <summary>Stable machine reason codes owned by the Offer bundle/gift contracts.</summary>
public static class OfferBundleContractReasons
{
    /// <summary>No authoritative bundle definition exists for the requested identity/revision.</summary>
    public const string BundleNotFound = "offer.bundle.not_found";

    /// <summary>Composition mode is gated and cannot publish or execute.</summary>
    public const string CompositionGated = "offer.bundle.composition_gated";

    /// <summary>Bundle components are incomplete or unavailable for a complete bundle.</summary>
    public const string BundleUnavailable = "offer.bundle.unavailable";

    /// <summary>Offer identity does not exist.</summary>
    public const string OfferNotFound = "offer.gift.offer_not_found";

    /// <summary>Offer has no recorded gift capability (or refuses gift use).</summary>
    public const string GiftNotEligible = "offer.gift.not_eligible";

    /// <summary>Gift-capable Offer currently has no available stock.</summary>
    public const string GiftUnavailable = "offer.gift.unavailable";

    /// <summary>Authoritative capability/availability source is not available; fail closed.</summary>
    public const string SourceUnavailable = "offer.gift.source_unavailable";
}

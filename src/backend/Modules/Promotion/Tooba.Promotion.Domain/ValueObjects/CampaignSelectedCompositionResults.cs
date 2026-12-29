using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>One immutable server-read currency partition. Sources must refer to the exact
/// candidate instances of the complete set; no rebuilding from preview results or client inputs.</summary>
internal sealed record CampaignSelectedCompositionEvidence(CampaignSelectedMerchandiseBasis Basis,
    IReadOnlyList<CampaignSelectedMerchandiseCampaign> Sources, IReadOnlyList<CampaignSelectedGiftOwnerEvidence> Gifts,
    CampaignSelectedShippingOwnerEvidence Shipping, IReadOnlyList<CampaignSelectedDeferredOwnerEvidence> Deferred,
    IReadOnlyList<CampaignSelectedFundingOwnerEvidence> Funding, CampaignSelectedCapacityOwnerEvidence CapacityOwner);

/// <summary>Diagnostic selection plus the receipt from the exact winning invocation, not a second reprice.
/// No receipt on unknown, choice, policy block, tie, no grant, or exhaustion. Checkout acceptance remains separate.</summary>
internal sealed record CampaignSelectedCompositionEvaluation(CampaignCompositionResult Result,
    CampaignSelectedPlanMaterialReceipt? WinnerReceipt = null);

using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>One immutable server-read currency partition. Sources must refer to the exact
/// candidate instances of the complete set; no rebuilding from preview results or client inputs.</summary>
public sealed record CampaignSelectedCompositionEvidence(CampaignSelectedMerchandiseBasis Basis,
    IReadOnlyList<CampaignSelectedMerchandiseCampaign> Sources, IReadOnlyList<CampaignSelectedGiftOwnerEvidence> Gifts,
    CampaignSelectedShippingOwnerEvidence Shipping, IReadOnlyList<CampaignSelectedDeferredOwnerEvidence> Deferred,
    IReadOnlyList<CampaignSelectedFundingOwnerEvidence> Funding, CampaignSelectedCapacityOwnerEvidence CapacityOwner);

/// <summary>Diagnostic selection plus the receipt from the exact winning invocation, not a second reprice.
/// No receipt on unknown, choice, policy block, tie, no grant, or exhaustion. Checkout acceptance remains separate.</summary>
public sealed record CampaignSelectedCompositionEvaluation
{
    internal CampaignSelectedCompositionEvaluation(CampaignCompositionResult Result,
        CampaignSelectedPlanMaterialReceipt? WinnerReceipt = null)
    {
        this.Result = Result;
        this.WinnerReceipt = WinnerReceipt;
    }

    /// <summary>Domain-calculated result.</summary>
    public CampaignCompositionResult Result { get; internal init; }

    /// <summary>Domain-calculated winner receipt.</summary>
    public CampaignSelectedPlanMaterialReceipt? WinnerReceipt { get; internal init; }
}

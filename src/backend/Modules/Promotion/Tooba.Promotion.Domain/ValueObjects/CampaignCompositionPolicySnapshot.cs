using Tooba.BuildingBlocks;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Exact stable owner namespace; store identity is required, never guessed from Host or locale.</summary>
public sealed record CampaignPolicyScope(string DeploymentId, ToobaEdition Edition, string? TenantId,
    Guid StoreId, string Market)
{
    public bool IsValid => !string.IsNullOrWhiteSpace(DeploymentId) && StoreId != Guid.Empty
        && !string.IsNullOrWhiteSpace(Market) && (Edition switch
        {
            ToobaEdition.Marketplace => TenantId is null,
            ToobaEdition.SingleStore => !string.IsNullOrWhiteSpace(TenantId),
            _ => false
        });
}

// These are the currently modelled rule choices. Unspecified is never an approved default.
// No production approval or configuration is supplied by this model.
public enum CampaignCompetitionScope { Unspecified = 0, CurrencyPartition = 1 }
public enum CampaignCompositionObjective { Unspecified = 0, MaximizeDirectPayableReduction = 1, FirstEligibleByApprovedOrder = 2 }
public enum CampaignCompositionPriority { Unspecified = 0, NoPriority = 1, ExplicitOwnerOrder = 2 }
public enum CampaignCompositionTie { Unspecified = 0, BlockDifferentCommitments = 1 }
public enum CampaignPricePrecedence { Unspecified = 0, SetPriceFirst = 1 }
public enum CampaignOverlapRule { Unspecified = 0, DisallowSharedQuantity = 1 }
public enum CampaignDiscountFamily { Unspecified = 0, Percentage = 1, Fixed = 2, Tier = 3 }

// These are distinct owner choices, not consequences of DisallowSharedQuantity.
// Unspecified preserves fail-closed behavior of existing approvals.
public enum CampaignResidualQuantityRule { Unspecified = 0, ExactUnconsumedNativeScope = 1 }
public enum CampaignTierConsumptionRule { Unspecified = 0, WholeAvailableScopeWithResidualThreshold = 1 }

/// <summary>Explicit approval to consume the entire proved arithmetic scope of a positive
/// standalone gift application (including repeating/capped sets), never a second tier application.</summary>
public enum CampaignGiftConsumptionRule { Unspecified = 0, WholeAvailableScope = 1 }

/// <summary>Allow preserving all direct awards and reducing only a single percentage credit
/// when the aggregate order cap is exceeded. Not a general monetary priority or a default.</summary>
public enum CampaignCreditOrderCapRule { Unspecified = 0, PreserveDirectThenSinglePercentageCredit = 1 }

/// <summary>Explicit owner approval for one baseline replay in the existing phase order.
/// Each capped campaign must have at most one monetary demand per phase; no ID priority.
/// Only percentage-only applications are divisible, and ceilings are never redistributed.</summary>
public enum CampaignDirectOrderCapRule { Unspecified = 0, UniqueMonetaryBenefitPerPhase = 1 }

/// <summary>Explicit typed parameters requiring an owner approval. No default commercial values.</summary>
public sealed record CampaignCompositionRules(CampaignCompetitionScope CompetitionScope, int MaximumStack,
    CampaignCompositionObjective Objective, CampaignCompositionPriority Priority, CampaignCompositionTie Tie,
    CampaignPricePrecedence PricePrecedence, CampaignOverlapRule Overlap, long PayableFloorMinor,
    IReadOnlyList<CampaignDiscountFamily> MerchandiseOrder,
    CampaignResidualQuantityRule ResidualQuantity = CampaignResidualQuantityRule.Unspecified,
    CampaignTierConsumptionRule TierConsumption = CampaignTierConsumptionRule.Unspecified,
    CampaignGiftConsumptionRule GiftConsumption = CampaignGiftConsumptionRule.Unspecified,
    CampaignCreditOrderCapRule CreditOrderCap = CampaignCreditOrderCapRule.Unspecified,
    CampaignDirectOrderCapRule DirectOrderCap = CampaignDirectOrderCapRule.Unspecified);

/// <summary>A versioned owner approval identity and exact scope, supplied by the future server policy catalog.</summary>
public sealed record CampaignPolicyIdentity(long Version, string Fingerprint);

/// <summary>Versioned immutable snapshot. Created only via validation and explicit canonical fingerprinting.</summary>
public sealed class CampaignCompositionPolicySnapshot
{
    internal CampaignCompositionPolicySnapshot(long version, CampaignPolicyScope scope, string approvalReference,
        DateTimeOffset effectiveFrom, DateTimeOffset effectiveTo, CampaignCompositionRules rules, string fingerprint)
    {
        Version = version;
        Scope = scope;
        ApprovalReference = approvalReference;
        EffectiveFrom = effectiveFrom;
        EffectiveTo = effectiveTo;
        Rules = rules;
        Fingerprint = fingerprint;
    }

    public long Version { get; }
    public CampaignPolicyScope Scope { get; }
    public string ApprovalReference { get; }
    public DateTimeOffset EffectiveFrom { get; }
    public DateTimeOffset EffectiveTo { get; }
    public CampaignCompositionRules Rules { get; }
    public string Fingerprint { get; }
    public CampaignPolicyIdentity Identity => new(Version, Fingerprint);

    public bool IsCurrent(CampaignPolicyIdentity? current, CampaignPolicyScope scope, DateTimeOffset now) =>
        current is not null && current.Version == Version && current.Fingerprint == Fingerprint
        && Scope == scope && now >= EffectiveFrom && now < EffectiveTo;
}

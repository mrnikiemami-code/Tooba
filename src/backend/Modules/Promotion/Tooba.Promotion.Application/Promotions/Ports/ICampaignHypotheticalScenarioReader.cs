using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>A diagnostic scenario result has no live-cart quote, material identity or acceptance token.</summary>
public sealed record CampaignHypotheticalScenarioRead(CampaignCompositionStatus Status, CampaignSimulatorEconomics? Economics = null,
    DateTimeOffset? ValidFrom = null, DateTimeOffset? ValidUntil = null)
{
    /// <summary>Internal owner/policy window; never serialized into the simulator response.</summary>
    public bool IsCurrent(DateTimeOffset now) => ValidFrom is { } from && ValidUntil is { } until
        && from <= now && now < until;
}

/// <summary>Read one independently authorized scenario for the exact persisted revision. Null means that
/// the owner material is unavailable. No store mutation, synthetic approval or live cart lookup.</summary>
public interface ICampaignHypotheticalScenarioReader
{
    Task<CampaignHypotheticalScenarioRead?> ReadAsync(CampaignContractSnapshot snapshot,
        CampaignHypotheticalScenarioInput input, Guid actor, CancellationToken token);
}

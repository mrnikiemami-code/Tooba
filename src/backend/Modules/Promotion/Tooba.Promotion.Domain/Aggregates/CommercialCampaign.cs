using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>Economic campaign authoring identity; not merchandising or an executable rule.</summary>
public sealed class CommercialCampaign
{
    private CommercialCampaign() { }

/// <summary>Promotion domain public member.</summary>
    public Guid CampaignId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public Guid? SellerPartyId { get; private set; }
/// <summary>Explicit market scope of the campaign; typed customer targeting resolves references here only.</summary>
    public string? Market { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public string Name { get; private set; } = "";
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset EffectiveFrom { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset? EffectiveTo { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public long Revision { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }
/// <summary>Lifecycle: draft | confirmed. A confirmed campaign freezes the recipient snapshot for its revision.</summary>
    public string Status { get; private set; } = CampaignStatuses.Draft;
/// <summary>The exact revision that has been confirmed and communicated to sellers.</summary>
    public long? ConfirmedRevision { get; private set; }
/// <summary>Absolute seller response deadline (server clock, UTC) for the confirmed revision.</summary>
    public DateTimeOffset? ParticipationDeadline { get; private set; }
/// <summary>Material-terms fingerprint of the confirmed participation snapshot.</summary>
    public string? ParticipationFingerprint { get; private set; }

/// <summary>Promotion domain public member.</summary>
    public static CommercialCampaign CreateDraft(Guid id, Guid? owner, string name,
        DateTimeOffset from, DateTimeOffset? to, DateTimeOffset now, string? market = null)
    {
        if (id == Guid.Empty || owner == Guid.Empty || string.IsNullOrWhiteSpace(name)
            || name.Trim().Length > 256 || (to is not null && to <= from)
            || !IsMarket(market))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        return new CommercialCampaign
        {
            CampaignId = id, SellerPartyId = owner, Name = name.Trim(), EffectiveFrom = from,
            EffectiveTo = to, Market = market, Revision = 1, CreatedAt = now, UpdatedAt = now
        };
    }

    /// <summary>
    /// Binds a not-yet-scoped campaign to the effective market at the first typed customer-target save.
    /// A later save under a different market is rejected; an already-bound campaign keeps its market.
    /// </summary>
    public bool BindMarket(string? market)
    {
        if (!IsMarket(market)) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (Market is not null) return string.Equals(Market, market, StringComparison.Ordinal);
        Market = market;
        return true;
    }

    private static bool IsMarket(string? market) =>
        market is null || (market.Length is > 0 and <= 16 && market == market.Trim());

/// <summary>Promotion domain public member.</summary>
    public void AdvanceRevision(long expectedRevision, DateTimeOffset now)
    {
        if (expectedRevision != Revision || Revision == long.MaxValue)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        Revision++;
        // A changed campaign revision cannot retain active seller consent.
        Status = CampaignStatuses.Draft;
        ConfirmedRevision = null;
        ParticipationDeadline = null;
        ParticipationFingerprint = null;
        UpdatedAt = now;
    }

    /// <summary>Updates the campaign's canonical material header and invalidates prior consent.</summary>
    public void UpdateContractDraft(long expectedRevision, string name, DateTimeOffset from,
        DateTimeOffset? to, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 256 || (to is not null && to <= from))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        AdvanceRevision(expectedRevision, now);
        Name = name.Trim();
        EffectiveFrom = from;
        EffectiveTo = to;
    }

    /// <summary>Advances the concurrency revision without discarding confirmed participation state.</summary>
    public void BumpRevision(long expectedRevision, DateTimeOffset now)
    {
        if (expectedRevision != Revision || Revision == long.MaxValue)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        Revision++;
        UpdatedAt = now;
    }

    /// <summary>Creation retry is bound to the original owner and immutable creation payload.</summary>
    public void RequireCreationReplay(Guid? owner, string name, DateTimeOffset from, DateTimeOffset? to)
    {
        if (SellerPartyId != owner)
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        if (!string.Equals(Name, name.Trim(), StringComparison.Ordinal) || EffectiveFrom != from || EffectiveTo != to)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
    }

    /// <summary>
    /// Confirms the campaign at its current revision and initiates collection. The deadline must be strictly
    /// future and strictly before the effective start, on the server clock. Confirmation alone yields
    /// participation; there is no separate send step and drafts never notify.
    /// </summary>
    public void Confirm(long expectedRevision, DateTimeOffset responseDeadline, string fingerprint, DateTimeOffset now)
    {
        if (expectedRevision != Revision || Revision == long.MaxValue)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        if (string.IsNullOrWhiteSpace(fingerprint) || fingerprint.Length > 128)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (responseDeadline <= now || responseDeadline >= EffectiveFrom)
            throw new ContractOperationException(PromotionErrorCodes.CampaignConfirmRejected);
        // Re-confirming an already-confirmed revision is only valid as an exact replay; any differing
        // deadline or terms at the same revision is rejected so recipients are never re-contacted twice.
        if (Status == CampaignStatuses.Confirmed && !IsConfirmationReplay(expectedRevision, responseDeadline, fingerprint))
            throw new ContractOperationException(PromotionErrorCodes.CampaignConfirmRejected);
        Status = CampaignStatuses.Confirmed;
        ConfirmedRevision = Revision;
        ParticipationDeadline = responseDeadline;
        ParticipationFingerprint = fingerprint;
        UpdatedAt = now;
    }

    /// <summary>An identical confirmation is an idempotent replay and is never re-communicated.</summary>
    public bool IsConfirmationReplay(long expectedRevision, DateTimeOffset responseDeadline, string fingerprint) =>
        Status == CampaignStatuses.Confirmed
        && Revision == expectedRevision
        && ConfirmedRevision == expectedRevision
        && ParticipationDeadline == responseDeadline
        && string.Equals(ParticipationFingerprint, fingerprint, StringComparison.Ordinal);

    /// <summary>
    /// Opens a materially changed revision for re-authoring. Advancing the revision invalidates prior
    /// consent; the campaign returns to draft and must be re-confirmed to collect fresh responses.
    /// </summary>
    public void BeginMaterialChange(long expectedRevision, DateTimeOffset now)
    {
        AdvanceRevision(expectedRevision, now);
    }

    /// <summary>Only a current confirmed revision can authorize a response or execution.</summary>
    public bool IsCurrentParticipation(long revision, string fingerprint) =>
        Status == CampaignStatuses.Confirmed && ConfirmedRevision == revision
        && string.Equals(ParticipationFingerprint, fingerprint, StringComparison.Ordinal);

    /// <summary>
    /// Confirms an S11 contract revision: binds the confirmed revision number and frozen terms
    /// fingerprint while advancing the campaign concurrency revision.
    /// </summary>
    public void ConfirmContract(long expectedRevision, long contractRevisionNumber,
        DateTimeOffset responseDeadline, string fingerprint, DateTimeOffset now)
    {
        if (expectedRevision != Revision || Revision == long.MaxValue)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        if (string.IsNullOrWhiteSpace(fingerprint) || fingerprint.Length > 128)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (contractRevisionNumber < 1 || responseDeadline <= now || responseDeadline >= EffectiveFrom)
            throw new ContractOperationException(PromotionErrorCodes.CampaignConfirmRejected);
        Revision++;
        Status = CampaignStatuses.Confirmed;
        ConfirmedRevision = contractRevisionNumber;
        ParticipationDeadline = responseDeadline;
        ParticipationFingerprint = fingerprint;
        UpdatedAt = now;
    }

    /// <summary>The persisted owner and validity, not caller-supplied rule metadata, govern child creation.</summary>
    public PromotionDefinition CreateRuleDraft(Guid ruleId, string name, DateTimeOffset now) =>
        PromotionDefinition.CreateCampaignRuleDraft(ruleId, name, this, now);
}

/// <summary>Commercial campaign lifecycle states.</summary>
public static class CampaignStatuses
{
    /// <summary>Authoring in progress; no seller has been contacted.</summary>
    public const string Draft = "draft";
    /// <summary>Confirmed; sellers were sent participation requests for the confirmed revision.</summary>
    public const string Confirmed = "confirmed";
}

namespace Tooba.Settlement.Contracts.Operations;

/// <summary>
/// Settlement-owned partner funding settlement scope and capability facts for consumers such as
/// Promotion. Partner funding configuration is authored outside Settlement; this contract states
/// whether Settlement can actually settle partner-funded obligations and validates the structural
/// partner scope before any future settlement contract exists.
/// <para>
/// Fail closed: until an authoritative partner ledger/multi-partner settlement contract exists,
/// both capabilities are false and validation never claims support. Partner identity resolution
/// stays owned by Party (<c>ICommercialPartnerRegistry</c>); Settlement never invents identities.
/// </para>
/// </summary>
public interface ISettlementPartnerFundingScope
{
    /// <summary>Current partner funding settlement capability. Never assumes multi-partner support.</summary>
    Task<PartnerFundingSettlementScope> GetScopeAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Structural partner funding scope validation. Returns supported only when both the scope is
    /// structurally valid and the real settlement contract supports it; otherwise fail-closed.
    /// </summary>
    Task<PartnerFundingScopeDecision> ValidateAsync(
        PartnerFundingScopeRequest request,
        CancellationToken cancellationToken);
}

/// <summary>
/// Settlement partner funding capability snapshot. <see cref="MaxSettlementPartners"/> is zero
/// while no partner settlement ledger is contracted.
/// </summary>
public sealed record PartnerFundingSettlementScope(
    bool PartnerFundingSettlementSupported,
    bool MultiplePartnerSettlementSupported,
    int MaxSettlementPartners,
    string ReasonCode);

/// <summary>One partner funding share row expressed in integer basis points (0..10000).</summary>
public sealed record PartnerFundingShare(Guid PartnerPartyId, int ShareBasisPoints);

/// <summary>Proposed campaign partner funding scope to validate against settlement capability.</summary>
public sealed record PartnerFundingScopeRequest(
    IReadOnlyList<PartnerFundingShare> Shares,
    string? Currency = null);

/// <summary>Fail-closed validation outcome with machine reason code and structural violations.</summary>
public sealed record PartnerFundingScopeDecision(
    bool IsSupported,
    string? ReasonCode,
    IReadOnlyList<string> Violations);

/// <summary>Stable machine reason codes owned by the Settlement partner funding scope contract.</summary>
public static class SettlementPartnerFundingReasons
{
    /// <summary>No authoritative partner settlement ledger/settlement contract exists yet.</summary>
    public const string PartnerLedgerContractMissing = "settlement.partner_funding.ledger_contract_missing";

    /// <summary>More than one distinct partner cannot be settled by the current contract.</summary>
    public const string MultiPartnerSettlementUnsupported = "settlement.partner_funding.multi_partner_unsupported";

    /// <summary>Structural partner scope is invalid (empty/duplicate/out-of-range/sum not 10000).</summary>
    public const string ScopeInvalid = "settlement.partner_funding.scope_invalid";
}

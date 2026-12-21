using Tooba.Settlement.Contracts.Operations;

namespace Tooba.Settlement.Infrastructure.Gateways;

/// <summary>
/// Fail-closed partner funding settlement scope gate. No authoritative partner settlement ledger
/// exists in Settlement source, so partner funding and multi-partner settlement are reported as
/// unsupported with an explicit reason; structural scope violations are reported separately.
/// </summary>
public sealed class PartnerFundingScopeGate : ISettlementPartnerFundingScope
{
    private const int FullShareBasisPoints = 10_000;

    private static readonly PartnerFundingSettlementScope UnsupportedScope = new(
        PartnerFundingSettlementSupported: false,
        MultiplePartnerSettlementSupported: false,
        MaxSettlementPartners: 0,
        ReasonCode: SettlementPartnerFundingReasons.PartnerLedgerContractMissing);

    /// <inheritdoc />
    public Task<PartnerFundingSettlementScope> GetScopeAsync(CancellationToken cancellationToken) =>
        Task.FromResult(UnsupportedScope);

    /// <inheritdoc />
    public Task<PartnerFundingScopeDecision> ValidateAsync(
        PartnerFundingScopeRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var violations = new List<string>();
        var shares = request.Shares ?? [];
        if (shares.Count == 0)
        {
            violations.Add("shares_required");
        }

        var ids = new HashSet<Guid>();
        foreach (var share in shares)
        {
            if (share is null)
            {
                violations.Add("share_row_required");
                continue;
            }

            if (share.PartnerPartyId == Guid.Empty)
            {
                violations.Add("partner_party_id_required");
            }
            else if (!ids.Add(share.PartnerPartyId))
            {
                violations.Add("duplicate_partner_party_id");
            }

            if (share.ShareBasisPoints is < 0 or > FullShareBasisPoints)
            {
                violations.Add("share_basis_points_out_of_range");
            }
        }

        if (shares.Count > 0 && shares.Sum(share => share?.ShareBasisPoints ?? 0) != FullShareBasisPoints)
        {
            violations.Add("shares_must_sum_to_10000");
        }

        if (violations.Count > 0)
        {
            return Task.FromResult(new PartnerFundingScopeDecision(
                IsSupported: false,
                ReasonCode: SettlementPartnerFundingReasons.ScopeInvalid,
                Violations: violations));
        }

        var reason = ids.Count > 1
            ? SettlementPartnerFundingReasons.MultiPartnerSettlementUnsupported
            : SettlementPartnerFundingReasons.PartnerLedgerContractMissing;
        return Task.FromResult(new PartnerFundingScopeDecision(
            IsSupported: false,
            ReasonCode: reason,
            Violations: Array.Empty<string>()));
    }
}

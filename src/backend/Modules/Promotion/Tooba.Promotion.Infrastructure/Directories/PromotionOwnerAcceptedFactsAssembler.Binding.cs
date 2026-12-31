using System.Globalization;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class PromotionOwnerAcceptedFactsAssembler
{
    internal static CampaignAcceptedPlanFacts? Assemble(CampaignAcceptedOwnerAssembly prepared, ReservePromotionClaimRequest request,
        PromotionAcceptedReserveIdentity expected, CampaignCompositionBatchProjection projection,
        CampaignCompositionPartitionInput partition, CampaignRewardBatchPreparation batch, string partitionVersion,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var c = prepared.Capture; var policy = prepared.Policy; var subject = prepared.Subject;
        var owner = c.Owner; var at = projection.EvaluatedAt; var scope = projection.Scope;
        if (scope is null || subject.ActorUserId == Guid.Empty
            || !MatchesCapture(c, scope, subject.ActorUserId, request, expected, c.RequestFingerprint, at)
            || !policy.IsCurrent(owner.Header.Policy, scope, at) || subject.CustomerId != owner.Header.Subject.CustomerId
            || subject.ValidFrom > owner.Header.AcceptedFrom || subject.ValidUntil < owner.Header.AcceptedUntil
            || projection.CartId != request.CartId || projection.CartVersion != request.CartVersion) return null;
        budget.ChargeWork(owner.Proofs.Count);
        var customerProof = owner.Proofs.Where(p => p is not null && p.Kind == CampaignAcceptedProofKind.Customer
            && p.Key == subject.CustomerId.ToString("N")).Take(2).ToArray();
        var checkoutProof = owner.Proofs.Where(p => p is not null && p.Kind == CampaignAcceptedProofKind.Checkout
            && p.Key == request.CheckoutId.ToString("N")).Take(2).ToArray();
        if (customerProof.Length != 1 || customerProof[0].Reference != subject.ApprovalReference
            || customerProof[0].Version != subject.Version.ToString(CultureInfo.InvariantCulture)
            || checkoutProof.Length != 1 || checkoutProof[0].Reference != expected.AcceptanceReference
            || c.CapacityOwner.CustomerProofReference != subject.ApprovalReference) return null;
        if (owner.Proofs.Any(p => p is null || p.ValidFrom > owner.Header.AcceptedFrom
            || p.ValidUntil < owner.Header.AcceptedUntil)) return null;

        var capture = new CampaignOwnerSelectionCapture(c.CapturedAt, c.PartitionVersion, c.PaidMaterialFingerprint,
            c.Authority, c.Capacity, c.Candidates, c.Gifts, c.Shipping, c.Deferred, c.Funding, c.CapacityOwner);
        var selected = CampaignOwnerSelectionBinder.Bind(capture, policy, subject, projection, partition, batch, partitionVersion, budget, ct);
        if (selected is null) return null;
        var legacy = c.LegacyShadow is { } old && old.EvaluatedAt == at && old.Header == owner.Header ? old : null;
        return new(selected.Candidates, selected.Authority, selected.Capacity, selected.Policy,
            selected.Evidence, owner with { EvaluatedAt = at }, legacy);
    }
}

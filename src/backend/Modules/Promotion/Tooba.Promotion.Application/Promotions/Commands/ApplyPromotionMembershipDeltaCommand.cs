using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Internal authoring use case. Not exposed to HTTP until durable edit-session and reference protection are complete.</summary>
public sealed record ApplyPromotionMembershipDeltaCommand(PromotionMembershipScope Scope, Guid VersionId,
    Guid NodeId, long ExpectedRevision, string Locale, Guid[] Add, Guid[] Remove)
    : IRequest<Result<PromotionMembershipReceipt>>;

public sealed class ApplyPromotionMembershipDeltaCommandHandler(
    IPromotionConditionMembershipStore store, IPromotionDirectReferenceAdmission admission)
    : IRequestHandler<ApplyPromotionMembershipDeltaCommand, Result<PromotionMembershipReceipt>>
{
    public Task<Result<PromotionMembershipReceipt>> Handle(ApplyPromotionMembershipDeltaCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            if (r.Add is null || r.Remove is null || r.Add.Length > 200 || r.Remove.Length > 200
                || r.Add.Length + r.Remove.Length is < 1 or > 200 || r.ExpectedRevision < 1
                || r.Add.Any(x => x == Guid.Empty) || r.Remove.Any(x => x == Guid.Empty)
                || r.Add.Distinct().Count() != r.Add.Length || r.Remove.Distinct().Count() != r.Remove.Length
                || r.Add.Intersect(r.Remove).Any())
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

            // Check actual version/node/owner before resolving any external references.
            var target = await store.InspectAsync(r.Scope, r.VersionId, r.NodeId, token);
            if (target.Revision != r.ExpectedRevision)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            await admission.RequireEligibleAsync(target.Fact, r.Locale, target.OwnerSellerId, r.Add, token);
            // Storage rechecks scope, fact and revision in its own atomic write boundary.
            return await store.ApplyAdmittedDeltaAsync(r.Scope, r.VersionId, r.NodeId, target.Fact, target.OwnerSellerId,
                r.ExpectedRevision, r.Add, r.Remove, token);
        });
}

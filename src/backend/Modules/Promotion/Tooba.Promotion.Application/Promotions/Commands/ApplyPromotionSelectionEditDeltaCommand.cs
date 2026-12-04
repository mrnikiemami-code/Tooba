using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Commands;

public sealed record ApplyPromotionSelectionEditDeltaCommand(PromotionMembershipScope Scope, Guid SessionId,
    long ExpectedSessionRevision, string Locale, Guid[] Add, Guid[] Remove)
    : IRequest<Result<PromotionSelectionEditSessionSnapshot>>;

public sealed class ApplyPromotionSelectionEditDeltaCommandHandler(IPromotionConditionMembershipStore store)
    : IRequestHandler<ApplyPromotionSelectionEditDeltaCommand, Result<PromotionSelectionEditSessionSnapshot>>
{
    public Task<Result<PromotionSelectionEditSessionSnapshot>> Handle(ApplyPromotionSelectionEditDeltaCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() =>
        {
            if (r.Add is null || r.Remove is null || r.Add.Length + r.Remove.Length is < 1 or > 200
                || r.Add.Any(x => x == Guid.Empty) || r.Remove.Any(x => x == Guid.Empty)
                || r.Add.Distinct().Count() != r.Add.Length || r.Remove.Distinct().Count() != r.Remove.Length
                || r.Add.Intersect(r.Remove).Any() || string.IsNullOrWhiteSpace(r.Locale) || r.Locale.Length > 32)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return store.ApplyEditDeltaAsync(r.Scope, r.SessionId, r.ExpectedSessionRevision,
                r.Locale, r.Add, r.Remove, token);
        });
}

using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Internal authoring use case. Not exposed to HTTP until durable edit-session and reference protection are complete.</summary>
public sealed record ApplyPromotionMembershipDeltaCommand(PromotionMembershipScope Scope, Guid VersionId,
    Guid SelectionSetId, long ExpectedVersionRevision, long ExpectedSetRevision, string Locale, Guid[] Add, Guid[] Remove)
    : IRequest<Result<PromotionMembershipReceipt>>;

public sealed class ApplyPromotionMembershipDeltaCommandHandler(
    IPromotionConditionMembershipStore store)
    : IRequestHandler<ApplyPromotionMembershipDeltaCommand, Result<PromotionMembershipReceipt>>
{
    public Task<Result<PromotionMembershipReceipt>> Handle(ApplyPromotionMembershipDeltaCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            if (r.Add is null || r.Remove is null || r.Add.Length > 200 || r.Remove.Length > 200
                || r.Add.Length + r.Remove.Length is < 1 or > 200 || r.ExpectedVersionRevision < 1
                || r.Add.Any(x => x == Guid.Empty) || r.Remove.Any(x => x == Guid.Empty)
                || r.Add.Distinct().Count() != r.Add.Length || r.Remove.Distinct().Count() != r.Remove.Length
                || r.Add.Intersect(r.Remove).Any() || r.SelectionSetId == Guid.Empty
                || r.ExpectedVersionRevision < 1 || r.ExpectedSetRevision < 1)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

            var session = await store.BeginEditAsync(r.Scope, r.VersionId, r.SelectionSetId,
                r.ExpectedVersionRevision, r.ExpectedSetRevision, token);
            var currentRevision = session.Revision;
            try
            {
                var staged = await store.ApplyEditDeltaAsync(r.Scope, session.SessionId, currentRevision,
                    r.Locale, r.Add, r.Remove, token);
                currentRevision = staged.Revision;
                return await store.ConfirmEditAsync(r.Scope, session.SessionId, currentRevision, token);
            }
            catch
            {
                try { await store.CancelEditAsync(r.Scope, session.SessionId, currentRevision, token); }
                catch { /* bounded expiry cleanup is the durable recovery path */ }
                throw;
            }
        });
}

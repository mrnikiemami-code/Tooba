using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Creates the definition, working version and root in one owner-local SaveChanges.</summary>
internal sealed class PromotionAuthoringDraftStore(PromotionDbContext db, IClock clock, IIdGenerator ids,
    IPromotionUseCaseGuard guard) : IPromotionAuthoringDraftStore
{
/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionAuthoringDraft> CreateAsync(Guid? authorizedSellerId, string name,
        DateTimeOffset effectiveFrom, DateTimeOffset? effectiveTo, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges())
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        var now = clock.UtcNow;
        var definition = PromotionDefinition.CreateComposableDraft(ids.NewId(), name, authorizedSellerId,
            effectiveFrom, effectiveTo, now);
        var version = PromotionVersion.CreateDraft(ids.NewId(), definition.PromotionId, 1, now);
        var root = PromotionConditionNode.CreateGroup(ids.NewId(), version.PromotionVersionId, null, 0, "all", now);
        db.Promotions.Add(definition);
        db.Set<PromotionVersion>().Add(version);
        db.Set<PromotionConditionNode>().Add(root);
        try
        {
            await db.SaveChangesAsync(token);
            return new(definition.PromotionId, version.PromotionVersionId, root.NodeId,
                version.VersionNumber, version.Revision, definition.Name, definition.SellerPartyId,
                definition.EffectiveFrom, definition.EffectiveTo);
        }
        finally
        {
            db.Entry(root).State = EntityState.Detached;
            db.Entry(version).State = EntityState.Detached;
            db.Entry(definition).State = EntityState.Detached;
        }
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionAuthoringDraft> GetAsync(PromotionMembershipScope scope, CancellationToken token)
    {
        if (scope.PromotionId == Guid.Empty || scope.SellerPartyId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        var query = from definition in db.Promotions.AsNoTracking()
                    join version in db.Set<PromotionVersion>().AsNoTracking()
                        on definition.PromotionId equals version.PromotionId
                    join root in db.Set<PromotionConditionNode>().AsNoTracking()
                        on version.PromotionVersionId equals root.PromotionVersionId
                    where definition.PromotionId == scope.PromotionId && definition.RuleSchemaVersion == 1
                        && (scope.SellerPartyId == null || definition.SellerPartyId == scope.SellerPartyId)
                        && version.State == "draft" && root.ParentNodeId == null
                    select new PromotionAuthoringDraft(definition.PromotionId, version.PromotionVersionId,
                        root.NodeId, version.VersionNumber, version.Revision, definition.Name,
                        definition.SellerPartyId, definition.EffectiveFrom, definition.EffectiveTo, definition.CampaignId);
        return await query.SingleOrDefaultAsync(token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
    }
}

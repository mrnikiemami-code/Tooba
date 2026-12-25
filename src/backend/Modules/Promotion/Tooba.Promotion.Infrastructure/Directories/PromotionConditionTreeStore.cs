using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Version-serialized tree operations; the root and membership are owned by the same Promotion context.</summary>
internal sealed class PromotionConditionTreeStore(PromotionDbContext db, IClock clock, IIdGenerator ids,
    IPromotionUseCaseGuard guard, IPromotionScalarReferenceAdmission scalarAdmission, IPromotionReferenceSetAdmission setAdmission,
    IPromotionDirectReferenceAdmission directAdmission, IPromotionItemScopeSelectionStore? itemScopes = null) : IPromotionConditionTreeStore
{
    private sealed record Adoption(Guid ConditionSetId, Guid SourceSetId, int MemberCount, string Market);
    private sealed record AdoptionScope(Guid? OwnerSellerId, string? Market, string? Currency, bool Workspace);

/// <summary>Replaces the complete draft tree atomically; only draft versions are mutable.</summary>
    public async Task<PromotionConditionTreeSnapshot> ReplaceAsync(PromotionMembershipScope scope, Guid versionId,
        long expectedRevision, PromotionConditionReplacementInput input, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges() || input?.Root is null || string.IsNullOrWhiteSpace(input.Locale)
            || input.Locale.Length > 32 || expectedRevision < 1) Invalid();

        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.Serializable, token);
        PromotionVersion? version = null;
        try
        {
            version = await RequireVersionAsync(scope, versionId, true, token);
            var owner = await db.Promotions.AsNoTracking()
                .Where(x => x.PromotionId == scope.PromotionId && x.RuleSchemaVersion == 1)
                .Select(x => new { x.SellerPartyId, x.CampaignId }).SingleAsync(token);
            var campaign = owner.CampaignId is { } campaignId
                ? await db.Set<CommercialCampaign>().AsNoTracking().SingleOrDefaultAsync(x => x.CampaignId == campaignId, token)
                : null;
            var currency = owner.CampaignId is { } contractCampaignId
                ? await db.Set<CampaignContractRevision>().AsNoTracking().Where(x => x.CampaignId == contractCampaignId)
                    .OrderByDescending(x => x.RevisionNumber).Select(x => x.Currency).FirstOrDefaultAsync(token)
                : null;
            var workspace = db.ActiveCampaignWorkspaceTransaction is not null;
            if (!workspace && await HasWorkspaceOnlyConditionsAsync(versionId, token)) Invalid();
            var adoptionScope = new AdoptionScope(owner.SellerPartyId,
                campaign?.Market ?? (workspace ? input.WorkspaceMarket : null),
                workspace ? input.WorkspaceCurrency : currency, workspace && campaign is not null);
            var now = clock.UtcNow;
            var nodes = new List<PromotionConditionNode>();
            var sets = new List<PromotionConditionSelectionSet>();
            var members = new List<PromotionConditionMember>();
            var productQuantities = new List<PromotionConditionProductQuantity>();
            var adoptions = new List<Adoption>();
            if (input.Root.GroupOperator is null) Invalid();
            await BuildReplacementAsync(versionId, null, 0, input.Root, adoptionScope, input.Locale.Trim(), now,
                nodes, sets, members, productQuantities, adoptions, token);
            version.AdvanceRevision(expectedRevision, now);
            version.RequireConditionNodeCapacity(0, nodes.Count);

            await db.Set<PromotionConditionSelectionSet>().Where(x => x.PromotionVersionId == versionId)
                .ExecuteDeleteAsync(token);
            for (var depth = 8; depth >= 1; depth--)
                await db.Set<PromotionConditionNode>()
                    .Where(x => x.PromotionVersionId == versionId && x.Depth == depth)
                    .ExecuteDeleteAsync(token);

            db.Set<PromotionConditionNode>().AddRange(nodes);
            db.Set<PromotionConditionSelectionSet>().AddRange(sets);
            db.Set<PromotionConditionMember>().AddRange(members);
            db.Set<PromotionConditionProductQuantity>().AddRange(productQuantities);
            await db.SaveChangesAsync(token);
            // Adopted server-owned sets copy their members inside the same transaction via one set-based
            // insert; a 500k-member scope is never enumerated in memory nor sent by the browser.
            foreach (var adoption in adoptions)
                await CopyItemScopeMembersAsync(adoption, token);
            await tx.CommitAsync(token);
            return new(nodes[0].NodeId, nodes.Count, version.Revision, adoptions.FirstOrDefault()?.Market
                ?? (nodes.Any(n => n.PredicateFamily is PromotionConditionNode.SalePriceFamily or PromotionConditionNode.ProductQuantityFamily or PromotionConditionNode.BundleRevisionFamily)
                    ? adoptionScope.Market : null));
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation
        })
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private async Task BuildReplacementAsync(Guid versionId, PromotionConditionNode? parent, int sort,
        PromotionConditionReplacementNode input, AdoptionScope adoptionScope, string locale, DateTimeOffset now,
        List<PromotionConditionNode> nodes, List<PromotionConditionSelectionSet> sets,
        List<PromotionConditionMember> members, List<PromotionConditionProductQuantity> productQuantities,
        List<Adoption> adoptions, CancellationToken token)
    {
        var ownerSellerId = adoptionScope.OwnerSellerId;
        if (input is null || nodes.Count >= PromotionVersion.MaxConditionNodes) Invalid();
        var children = input.Children ?? Array.Empty<PromotionConditionReplacementNode>();
        PromotionConditionNode node;
        if (input.BundleRevisions is { } bundles)
        {
            if (!adoptionScope.Workspace || parent is null || adoptionScope.Currency is null || adoptionScope.Market is null
                || input.GroupOperator is not null || input.TargetFact is not null || input.ComparisonOperator is not null
                || input.IncludeDescendants || input.Scalar is not null || input.ReferenceSet is not null
                || input.QualifyingQuantity is not null || input.ProductQuantities is not null || input.SalePrice is not null
                || input.DirectReferenceIds is not null || input.SelectionSetId is not null
                || input.SelectionSetRevision is not null || input.SelectionSetMemberCount is not null
                || children.Count != 0) Invalid();
            node = PromotionConditionNode.CreateBundleRevisions(ids.NewId(), versionId, parent, sort, bundles, now);
        }
        else if (input.SalePrice is { } salePrice)
        {
            if (!adoptionScope.Workspace || parent is null || adoptionScope.Currency is null || adoptionScope.Market is null
                || input.GroupOperator is not null || input.TargetFact is not null || input.ComparisonOperator is not null
                || input.IncludeDescendants || input.Scalar is not null || input.ReferenceSet is not null
                || input.QualifyingQuantity is not null || input.ProductQuantities is not null
                || input.DirectReferenceIds is not null || input.SelectionSetId is not null
                || input.SelectionSetRevision is not null || input.SelectionSetMemberCount is not null
                || children.Count != 0) Invalid();
            node = PromotionConditionNode.CreateSalePrice(ids.NewId(), versionId, parent, sort,
                salePrice.ToDomain(), adoptionScope.Currency!, now);
        }
        else if (input.ProductQuantities is { } quantities)
        {
            // Only the workspace transaction reaches the authoritative contract admission after
            // replacing the Items tree. A standalone replace cannot introduce this material.
            if (!adoptionScope.Workspace || parent is null || input.GroupOperator is not null
                || input.TargetFact is not null || input.ComparisonOperator is not null || input.IncludeDescendants
                || input.Scalar is not null || input.ReferenceSet is not null || input.QualifyingQuantity is not null
                || input.DirectReferenceIds is not null || input.SelectionSetId is not null
                || input.SelectionSetRevision is not null || input.SelectionSetMemberCount is not null
                || children.Count != 0) Invalid();
            node = PromotionConditionNode.CreateProductQuantities(ids.NewId(), versionId, parent, sort, quantities, now);
            productQuantities.AddRange(PromotionConditionProductQuantity.CreateRows(node, quantities));
        }
        else if (input.QualifyingQuantity is { } qualifying)
        {
            if (input.GroupOperator is not null || input.TargetFact is not null || input.ComparisonOperator is not null
                || input.IncludeDescendants || input.Scalar is not null || input.ReferenceSet is not null
                || input.DirectReferenceIds is { Count: > 0 } || children.Count > 0 || parent is null) Invalid();
            qualifying.RequireValid();
            node = PromotionConditionNode.CreateQualifyingQuantity(ids.NewId(), versionId, parent, sort, qualifying, now);
        }
        else if (input.ReferenceSet is { } refs)
        {
            if (input.GroupOperator is not null || input.TargetFact is not null || input.ComparisonOperator is not null
                || input.IncludeDescendants || input.Scalar is not null
                || input.DirectReferenceIds is { Count: > 0 } || children.Count > 0 || parent is null) Invalid();
            refs.RequireValid();
            node = PromotionConditionNode.CreateReferenceSet(ids.NewId(), versionId, parent, sort, refs, now);
            await setAdmission.RequireEligibleAsync(refs, ownerSellerId, token);
        }
        else if (input.Scalar is { } scalar)
        {
            if (input.GroupOperator is not null || input.TargetFact is not null || input.ComparisonOperator is not null
                || input.IncludeDescendants || input.DirectReferenceIds is { Count: > 0 } || children.Count > 0
                || parent is null) Invalid();
            scalar.RequireValid();
            node = PromotionConditionNode.CreateScalar(ids.NewId(), versionId, parent, sort, scalar, now);
            await scalarAdmission.RequireEligibleAsync(scalar, ownerSellerId, token);
        }
        else if (input.GroupOperator is { } groupOperator)
        {
            if (input.TargetFact is not null || input.ComparisonOperator is not null || input.IncludeDescendants
                || input.Scalar is not null || input.ReferenceSet is not null || input.QualifyingQuantity is not null
                || input.DirectReferenceIds is { Count: > 0 }) Invalid();
            if (groupOperator == "not" && children.Count > 1) Invalid();
            node = PromotionConditionNode.CreateGroup(ids.NewId(), versionId, parent, sort, groupOperator, now);
            nodes.Add(node);
            for (var i = 0; i < children.Count; i++)
                await BuildReplacementAsync(versionId, node, i, children[i], adoptionScope, locale, now, nodes, sets,
                    members, productQuantities, adoptions, token);
            return;
        }
        else
        {
            if (parent is null || input.TargetFact is null || input.ComparisonOperator is null) Invalid();
            node = PromotionConditionNode.CreateDirectTarget(ids.NewId(), versionId, parent, sort,
                input.TargetFact, input.ComparisonOperator, input.IncludeDescendants, now);
            var adopting = input.SelectionSetId is not null;
            if (adopting)
            {
                // Adopt a committed server-owned item-scope set instead of inlining members, so a large
                // scope persists by reference and never as a flattened browser/condition payload.
                if (input.DirectReferenceIds is { Count: > 0 } || node.IsSingleton) Invalid();
                await BindAdoptedSetAsync(node, adoptionScope, input, sets, adoptions, token);
                nodes.Add(node);
                return;
            }
            if (input.DirectReferenceIds is { } rawIds)
            {
                if (rawIds.Count > PromotionConditionSelectionSet.MaximumStaticMembers
                    || rawIds.Any(id => id == Guid.Empty) || rawIds.Distinct().Count() != rawIds.Count) Invalid();
                if (node.IsSingleton && rawIds.Count > 1) Invalid();
                if (rawIds.Count > 0)
                    await directAdmission.RequireEligibleAsync(node.MembershipReferenceFact!, locale, ownerSellerId,
                        rawIds, token);
                node.ApplyMembershipDelta(rawIds.Count, 0);
            }
            nodes.Add(node);
            if (node.IsMembershipPredicate)
            {
                var set = PromotionConditionSelectionSet.Create(ids.NewId(), node, now);
                sets.Add(set);
                if (input.DirectReferenceIds is { } refIds)
                    foreach (var refId in refIds) members.Add(PromotionConditionMember.Create(set, refId));
            }
            return;
        }
        nodes.Add(node);
        if (node.IsMembershipPredicate)
        {
            var set = PromotionConditionSelectionSet.Create(ids.NewId(), node, now);
            sets.Add(set);
        }
    }

    // The item-scope owner validates the active market and owner. The condition owns a new
    // identity and copies only the exact committed source revision inside the same transaction.
    private async Task BindAdoptedSetAsync(PromotionConditionNode node, AdoptionScope scope,
        PromotionConditionReplacementNode input, List<PromotionConditionSelectionSet> sets,
        List<Adoption> adoptions, CancellationToken token)
    {
        var declaredRevision = input.SelectionSetRevision ?? 0;
        var declaredCount = input.SelectionSetMemberCount ?? 0;
        if (declaredRevision < 1 || declaredCount < 1
            || declaredCount > PromotionConditionSelectionSet.MaximumStaticMembers
            || string.IsNullOrWhiteSpace(scope.Currency) || itemScopes is null) Invalid();
        var kind = node.MembershipReferenceFact switch
        {
            "offer_id" => "offer",
            "product_id" => "product",
            "variant_id" => "variant",
            _ => null,
        };
        if (kind is null || input.SelectionSetId is not { } sourceId || sourceId == Guid.Empty) Invalid();
        var source = await itemScopes!.GetSetAsync(new(scope.OwnerSellerId), input.SelectionSetId!.Value, token);
        if (source.OwnerSellerId != scope.OwnerSellerId || source.Kind != kind
            || !string.Equals(source.Currency, scope.Currency?.Trim(), StringComparison.OrdinalIgnoreCase)
            || (scope.Market is not null && source.Market != scope.Market)
            || adoptions.Any(x => x.Market != source.Market)
            || source.MemberCount != declaredCount || source.Revision != declaredRevision) Invalid();
        var set = PromotionConditionSelectionSet.Adopt(ids.NewId(), source.SelectionSetId, node,
            source.MemberCount, source.Revision, clock.UtcNow);
        sets.Add(set);
        adoptions.Add(new(set.SelectionSetId, source.SelectionSetId, source.MemberCount, source.Market));
        node.ApplyMembershipDelta(source.MemberCount, 0);
    }

    private NpgsqlCommand Command(string sql)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        if (db.Database.CurrentTransaction is { } tx) command.Transaction = (NpgsqlTransaction)tx.GetDbTransaction();
        return command;
    }

    private async Task CopyItemScopeMembersAsync(Adoption adoption, CancellationToken token)
    {
        await using var command = Command("""
            INSERT INTO promotion.promotion_condition_members (selection_set_id, reference_id)
            SELECT @condition, member_id FROM promotion.promotion_item_scope_selection_members
            WHERE selection_set_id = @source
            """);
        command.Parameters.Add(new NpgsqlParameter("condition", adoption.ConditionSetId));
        command.Parameters.Add(new NpgsqlParameter("source", adoption.SourceSetId));
        if (await command.ExecuteNonQueryAsync(token) != adoption.MemberCount)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionConditionNodeReceipt> AppendAsync(PromotionMembershipScope scope,
        Guid versionId, Guid parentId, long expectedRevision, PromotionConditionNodeInput input, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (input?.ProductQuantities is not null || input?.SalePrice is not null) Invalid();
        if (db.ChangeTracker.HasChanges() || input is null) Invalid();

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        PromotionVersion? version = null;
        PromotionConditionNode? node = null;
        try
        {
            version = await RequireVersionAsync(scope, versionId, true, token);
            if (await HasWorkspaceOnlyConditionsAsync(versionId, token)) Invalid();
            var parent = await RequireParentAsync(versionId, parentId, token);
            var now = clock.UtcNow;
            // Serialize all writers on the same version before examining sibling order/cardinality.
            version.AdvanceRevision(expectedRevision, now);
            await db.SaveChangesAsync(token);
            var versionNodes = db.Set<PromotionConditionNode>().Where(x => x.PromotionVersionId == versionId);
            var existingNodes = await versionNodes.CountAsync(token);
            version.RequireConditionNodeCapacity(existingNodes, 1);
            var siblings = versionNodes.Where(x => x.ParentNodeId == parentId);
            var last = await siblings.MaxAsync(x => (int?)x.SortOrder, token);
            parent.RequireAppendChild(last.HasValue);
            if (last == int.MaxValue) Invalid();
            var sort = last.GetValueOrDefault(-1) + 1;
            if (input.QualifyingQuantity is { } qualifying)
            {
                if (input.GroupOperator is not null || input.TargetFact is not null || input.ComparisonOperator is not null
                    || input.IncludeDescendants || input.Scalar is not null || input.ReferenceSet is not null) Invalid();
                node = PromotionConditionNode.CreateQualifyingQuantity(ids.NewId(), versionId, parent, sort, qualifying, now);
            }
            else if (input.ReferenceSet is { } refs)
            {
                if (input.GroupOperator is not null || input.TargetFact is not null || input.ComparisonOperator is not null
                    || input.IncludeDescendants || input.Scalar is not null) Invalid();
                var owner = await db.Promotions.AsNoTracking()
                    .Where(x => x.PromotionId == scope.PromotionId && x.RuleSchemaVersion == 1)
                    .Select(x => new { x.SellerPartyId }).SingleAsync(token);
                node = PromotionConditionNode.CreateReferenceSet(ids.NewId(), versionId, parent, sort, refs, now);
                await setAdmission.RequireEligibleAsync(refs, owner.SellerPartyId, token);
            }
            else if (input.Scalar is { } scalar)
            {
                if (input.GroupOperator is not null || input.TargetFact is not null || input.ComparisonOperator is not null
                    || input.IncludeDescendants) Invalid();
                var owner = await db.Promotions.AsNoTracking()
                    .Where(x => x.PromotionId == scope.PromotionId && x.RuleSchemaVersion == 1)
                    .Select(x => new { x.SellerPartyId }).SingleAsync(token);
                node = PromotionConditionNode.CreateScalar(ids.NewId(), versionId, parent, sort, scalar, now);
                await scalarAdmission.RequireEligibleAsync(scalar, owner.SellerPartyId, token);
            }
            else if (input.GroupOperator is not null)
            {
                if (input.TargetFact is not null || input.ComparisonOperator is not null || input.IncludeDescendants) Invalid();
                node = PromotionConditionNode.CreateGroup(ids.NewId(), versionId, parent, sort, input.GroupOperator, now);
            }
            else
            {
                if (input.TargetFact is null || input.ComparisonOperator is null) Invalid();
                node = PromotionConditionNode.CreateDirectTarget(ids.NewId(), versionId, parent, sort,
                    input.TargetFact!, input.ComparisonOperator!, input.IncludeDescendants, now);
            }
            db.Set<PromotionConditionNode>().Add(node);
            if (node.IsMembershipPredicate)
                db.Set<PromotionConditionSelectionSet>().Add(PromotionConditionSelectionSet.Create(ids.NewId(), node, now));
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            var selectionSet = node.IsMembershipPredicate
                ? await db.Set<PromotionConditionSelectionSet>().Where(x => x.NodeId == node.NodeId)
                    .Select(x => new { x.SelectionSetId, x.Revision }).SingleAsync(token)
                : null;
            return new(ToView(node, selectionSet?.SelectionSetId, selectionSet?.Revision), version.Revision);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            if (node is not null) db.Entry(node).State = EntityState.Detached;
            if (version is not null) db.Entry(version).State = EntityState.Detached;
        }
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionConditionNodePage> ReadChildrenAsync(PromotionMembershipScope scope,
        Guid versionId, Guid parentId, int page, int pageSize, CancellationToken token)
    {
        if (page is < 1 or > 100000 || pageSize is < 1 or > 20) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var version = await RequireVersionAsync(scope, versionId, false, token);
        await RequireParentAsync(versionId, parentId, token);
        var query = db.Set<PromotionConditionNode>().AsNoTracking()
            .Where(x => x.PromotionVersionId == versionId && x.ParentNodeId == parentId);
        var total = await query.CountAsync(token);
        var rows = await query.OrderBy(x => x.SortOrder).ThenBy(x => x.NodeId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new PromotionConditionNodeView(x.NodeId, x.ParentNodeId, x.Depth, x.SortOrder,
                x.NodeKind, x.GroupOperator, x.PredicateFact, x.ComparisonOperator, x.IncludeDescendants, x.MemberCount,
                db.Set<PromotionConditionSelectionSet>().Where(s => s.NodeId == x.NodeId)
                    .Select(s => (Guid?)s.SelectionSetId).FirstOrDefault(),
                db.Set<PromotionConditionSelectionSet>().Where(s => s.NodeId == x.NodeId)
                    .Select(s => (long?)s.Revision).FirstOrDefault(),
                x.PredicateFamily == "history" || x.PredicateFamily == "money" || x.PredicateFamily == "time"
                    ? new PromotionScalarOperands(x.PredicateFact!, x.ComparisonOperator!, x.ScopeSellerId,
                        x.ValueAmount, x.ValueAmountUpper, x.ValueCurrency, x.ValueUnit, x.HistoryWindow, x.ValueWindowDays,
                        x.ValueDateFrom, x.ValueDateTo, x.ValueTimeFrom, x.ValueTimeTo) : null, x.PredicateFamily == "context_set" || x.PredicateFamily == "logistics_set"
                    || x.PredicateFamily == "payment_set" || x.PredicateFamily == "weekday_set"
                    ? new PromotionReferenceSetOperands(x.PredicateFact!, x.ComparisonOperator!,
                        x.ReferenceCodes, x.PaymentMethodIds, x.ScopeSellerId) : null,
                x.PredicateFamily == "qualifying_quantity"
                    ? new PromotionQualifyingQuantityOperands(x.ReferenceKind!, x.ComparisonOperator!,
                        x.ValueAmount!.Value, x.ValueAmountUpper) : null,
                db.Set<PromotionConditionSelectionSet>().Where(s => s.NodeId == x.NodeId)
                    .Select(s => s.AdoptedItemScopeSetId).FirstOrDefault(), null,
                x.PredicateFamily == PromotionConditionNode.SalePriceFamily
                    ? PromotionSalePriceTerm.FromStored(x.ComparisonOperator!, x.ValueAmount!.Value, x.ValueAmountUpper, x.ValueCurrency!)
                    : null,
                x.PredicateFamily == PromotionConditionNode.BundleRevisionFamily
                    ? PromotionBundleRevisionOperands.FromCodes(x.ReferenceCodes) : null))
            .ToArrayAsync(token);
        rows = await ReadProductQuantitiesAsync(rows, token);
        await tx.CommitAsync(token);
        return new(rows, total, version.Revision);
    }

    public async Task<PromotionConditionNodeView> ReadNodeAsync(PromotionMembershipScope scope, Guid versionId,
        Guid nodeId, CancellationToken token)
    {
        if (nodeId == Guid.Empty) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        await RequireVersionAsync(scope, versionId, false, token);
        var node = await db.Set<PromotionConditionNode>().AsNoTracking()
            .Where(x => x.PromotionVersionId == versionId && x.NodeId == nodeId)
            .Select(x => new PromotionConditionNodeView(x.NodeId, x.ParentNodeId, x.Depth, x.SortOrder,
                x.NodeKind, x.GroupOperator, x.PredicateFact, x.ComparisonOperator, x.IncludeDescendants, x.MemberCount,
                db.Set<PromotionConditionSelectionSet>().Where(s => s.NodeId == x.NodeId)
                    .Select(s => (Guid?)s.SelectionSetId).FirstOrDefault(),
                db.Set<PromotionConditionSelectionSet>().Where(s => s.NodeId == x.NodeId)
                    .Select(s => (long?)s.Revision).FirstOrDefault(),
                x.PredicateFamily == "history" || x.PredicateFamily == "money" || x.PredicateFamily == "time"
                    ? new PromotionScalarOperands(x.PredicateFact!, x.ComparisonOperator!, x.ScopeSellerId,
                        x.ValueAmount, x.ValueAmountUpper, x.ValueCurrency, x.ValueUnit, x.HistoryWindow, x.ValueWindowDays,
                        x.ValueDateFrom, x.ValueDateTo, x.ValueTimeFrom, x.ValueTimeTo) : null,
                x.PredicateFamily == "context_set" || x.PredicateFamily == "logistics_set"
                    || x.PredicateFamily == "payment_set" || x.PredicateFamily == "weekday_set"
                    ? new PromotionReferenceSetOperands(x.PredicateFact!, x.ComparisonOperator!,
                        x.ReferenceCodes, x.PaymentMethodIds, x.ScopeSellerId) : null,
                x.PredicateFamily == "qualifying_quantity"
                    ? new PromotionQualifyingQuantityOperands(x.ReferenceKind!, x.ComparisonOperator!,
                        x.ValueAmount!.Value, x.ValueAmountUpper) : null,
                db.Set<PromotionConditionSelectionSet>().Where(s => s.NodeId == x.NodeId)
                    .Select(s => s.AdoptedItemScopeSetId).FirstOrDefault(), null,
                x.PredicateFamily == PromotionConditionNode.SalePriceFamily
                    ? PromotionSalePriceTerm.FromStored(x.ComparisonOperator!, x.ValueAmount!.Value, x.ValueAmountUpper, x.ValueCurrency!)
                    : null,
                x.PredicateFamily == PromotionConditionNode.BundleRevisionFamily
                    ? PromotionBundleRevisionOperands.FromCodes(x.ReferenceCodes) : null))
            .SingleOrDefaultAsync(token) ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
        var rows = await ReadProductQuantitiesAsync([node], token);
        await tx.CommitAsync(token);
        return rows[0];
    }

    private async Task<PromotionConditionNodeView[]> ReadProductQuantitiesAsync(
        PromotionConditionNodeView[] rows, CancellationToken token)
    {
        var ids = rows.Where(x => x.PredicateFact == PromotionConditionNode.ProductQuantityFact)
            .Select(x => x.NodeId).ToArray();
        if (ids.Length == 0) return rows;
        // Node pages contain at most 20 nodes, each with at most 40 typed operands.
        var values = await db.Set<PromotionConditionProductQuantity>().AsNoTracking()
            .Where(x => ids.Contains(x.NodeId)).OrderBy(x => x.NodeId).ThenBy(x => x.ProductId)
            .Take(ids.Length * PromotionProductQuantityOperands.MaximumProducts + 1).ToArrayAsync(token);
        if (values.Length > ids.Length * PromotionProductQuantityOperands.MaximumProducts) Invalid();
        var byNode = values.ToLookup(x => x.NodeId);
        return rows.Select(row =>
        {
            if (!ids.Contains(row.NodeId)) return row;
            var operands = new PromotionProductQuantityOperands(byNode[row.NodeId]
                .Select(x => new PromotionProductQuantity(x.ProductId, x.RequiredQuantity)).ToArray());
            operands.RequireValid();
            return row with { ProductQuantities = operands };
        }).ToArray();
    }

    private Task<bool> HasWorkspaceOnlyConditionsAsync(Guid versionId, CancellationToken token) =>
        db.Set<PromotionConditionNode>().AsNoTracking().AnyAsync(x => x.PromotionVersionId == versionId
            && (x.PredicateFamily == PromotionConditionNode.ProductQuantityFamily
                || x.PredicateFamily == PromotionConditionNode.SalePriceFamily
                || x.PredicateFamily == PromotionConditionNode.BundleRevisionFamily), token);

    private async Task<PromotionVersion> RequireVersionAsync(PromotionMembershipScope scope, Guid versionId,
        bool tracked, CancellationToken token)
    {
        if (scope.PromotionId == Guid.Empty || scope.SellerPartyId == Guid.Empty || versionId == Guid.Empty) Invalid();
        IQueryable<PromotionVersion> versions = db.Set<PromotionVersion>();
        if (!tracked) versions = versions.AsNoTracking();
        else
        {
            foreach (var entry in db.ChangeTracker.Entries<PromotionVersion>()
                .Where(x => x.Entity.PromotionVersionId == versionId).ToArray())
                entry.State = EntityState.Detached;
        }
        return await versions.SingleOrDefaultAsync(x => x.PromotionId == scope.PromotionId
            && x.PromotionVersionId == versionId && x.State == "draft"
            && db.Promotions.Any(p => p.PromotionId == x.PromotionId && p.RuleSchemaVersion == 1
                && (scope.SellerPartyId == null || p.SellerPartyId == scope.SellerPartyId)), token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
    }

    private async Task<PromotionConditionNode> RequireParentAsync(Guid versionId, Guid parentId, CancellationToken token) =>
        await db.Set<PromotionConditionNode>().AsNoTracking().SingleOrDefaultAsync(x =>
            x.PromotionVersionId == versionId && x.NodeId == parentId && x.NodeKind == "group", token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);

    private static PromotionConditionNodeView ToView(PromotionConditionNode x, Guid? selectionSetId = null, long? selectionSetRevision = null) =>
        new(x.NodeId, x.ParentNodeId, x.Depth, x.SortOrder, x.NodeKind, x.GroupOperator,
            x.PredicateFact, x.ComparisonOperator, x.IncludeDescendants, x.MemberCount, selectionSetId, selectionSetRevision,
                x.PredicateFamily == "history" || x.PredicateFamily == "money" || x.PredicateFamily == "time"
                    ? new PromotionScalarOperands(x.PredicateFact!, x.ComparisonOperator!, x.ScopeSellerId,
                        x.ValueAmount, x.ValueAmountUpper, x.ValueCurrency, x.ValueUnit, x.HistoryWindow, x.ValueWindowDays,
                        x.ValueDateFrom, x.ValueDateTo, x.ValueTimeFrom, x.ValueTimeTo) : null, x.PredicateFamily == "context_set" || x.PredicateFamily == "logistics_set"
                    || x.PredicateFamily == "payment_set" || x.PredicateFamily == "weekday_set"
                    ? new PromotionReferenceSetOperands(x.PredicateFact!, x.ComparisonOperator!,
                        x.ReferenceCodes, x.PaymentMethodIds, x.ScopeSellerId) : null,
                x.PredicateFamily == "qualifying_quantity"
                    ? new PromotionQualifyingQuantityOperands(x.ReferenceKind!, x.ComparisonOperator!,
                        x.ValueAmount!.Value, x.ValueAmountUpper) : null);

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}

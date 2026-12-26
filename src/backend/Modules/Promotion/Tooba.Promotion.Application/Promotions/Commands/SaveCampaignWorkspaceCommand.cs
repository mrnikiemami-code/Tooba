using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>One authorized save of all material draft input; actor/grant originate at the endpoint.</summary>
public sealed record SaveCampaignWorkspaceCommand(CampaignCustomerEditScope Scope,
    CampaignCustomerDirectoryGrant Grant, CampaignWorkspaceSaveInput Input) : IRequest<Result<CampaignContractSnapshot>>;

public sealed class SaveCampaignWorkspaceCommandHandler(ICampaignWorkspaceTransaction transaction,
    ICampaignContractStore contracts, IPromotionCampaignDraftStore campaigns, IPromotionConditionTreeStore conditions,
    ICampaignCustomerEditStore customers, ICampaignCustomerMatchingSource matching, IIdGenerator ids)
    : IRequestHandler<SaveCampaignWorkspaceCommand, Result<CampaignContractSnapshot>>
{
    public Task<Result<CampaignContractSnapshot>> Handle(SaveCampaignWorkspaceCommand request, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => transaction.ExecuteAsync(ct => SaveAsync(request, ct), token));

    private async Task<CampaignContractSnapshot> SaveAsync(SaveCampaignWorkspaceCommand request, CancellationToken token)
    {
        var scope = request.Scope;
        var grant = request.Grant;
        var input = request.Input;
        CampaignCustomerDirectoryGrantPolicy.Require(scope, grant);
        if (input is null || input.ExpectedRevision < 1 || input.Document is null || input.Rule?.Root is null
            || string.IsNullOrWhiteSpace(input.Rule.Name) || input.Rule.Name.Length > 256
            || string.IsNullOrWhiteSpace(input.Rule.Locale) || input.Rule.Locale.Length > 32
            || input.OpenedCustomerSets is null || input.CustomerSelections is null
            || input.OpenedCustomerSets.Count > CampaignCustomerTargetTree.MaximumNodes
            || input.CustomerSelections.Count > CampaignCustomerTargetTree.MaximumNodes) Invalid();

        var before = await contracts.GetAsync(scope.Campaign, token);
        CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(scope, grant, before.SellerPartyId);
        if (before.CampaignRevision != input.ExpectedRevision || before.RevisionId != input.OpenedRevisionId
            || before.Lifecycle != "draft") Conflict();

        // Validate the actual rule/version opened by this editor, not a newer version discovered at save time.
        var rules = await campaigns.ReadRulesAsync(scope.Campaign, 1, 20, token);
        if (rules.CampaignRevision != input.ExpectedRevision) Conflict();
        var rule = input.Rule;
        if (rule.PromotionId is null)
        {
            if (rules.TotalCount != 0 || rule.VersionId is not null || rule.ExpectedVersionRevision is not null) Conflict();
        }
        else if (rules.TotalCount != 1 || rules.Rows.Count != 1 || rule.PromotionId != rules.Rows[0].PromotionId
            || rule.VersionId != rules.Rows[0].VersionId || rule.ExpectedVersionRevision != rules.Rows[0].Revision)
            Conflict();

        var revision = await SaveCustomersAsync(scope, grant, input, token);
        var existingRule = rules.Rows.SingleOrDefault();
        if (existingRule is null)
        {
            var created = await campaigns.AppendRuleAsync(scope.Campaign, rule.Name, revision, token);
            revision = created.CampaignRevision;
            existingRule = created.Rule;
        }
        var tree = await conditions.ReplaceAsync(new(existingRule.PromotionId, grant.SellerPartyId),
            existingRule.VersionId, existingRule.Revision, new(rule.Locale, rule.Root)
            {
                WorkspaceCurrency = input.Document.Currency,
                WorkspaceMarket = input.Market ?? before.Market ?? grant.Market
            }, token);

        // The owning contract sees the condition and audience changes inside this same transaction,
        // including scope fingerprints and authoritative financial validation. Any fault rolls them all back.
        return await contracts.SaveDraftAsync(scope.Campaign, revision, input.Name, input.EffectiveFrom,
            input.EffectiveTo, input.Market ?? tree.ItemScopeMarket ?? before.Market
                ?? (input.Document.Benefits?.Any(x => x?.SetPriceScopeMode == "items" || x?.QuantityPrecision is > 0 || x?.Caps?.Any(c => c?.QuantityPrecision is > 0) == true) == true ? grant.Market : null),
            input.Document, token, input.Profile);
    }

    private async Task<long> SaveCustomersAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        CampaignWorkspaceSaveInput input, CancellationToken token)
    {
        var next = CampaignCustomerTargetTree.Validate(input.CustomerTree);
        var before = await customers.ReadTreeAsync(scope, grant, token);
        if (before.CampaignRevision != input.ExpectedRevision) Conflict();
        var oldNodes = DirectNodes(before.Definition);
        var nextNodes = DirectNodes(next);
        ValidateCustomerInputs(input, oldNodes, nextNodes);
        var opened = input.OpenedCustomerSets.ToDictionary(x => (x.Side, x.CriterionId));
        var edits = input.CustomerSelections.ToDictionary(x => (x.Side, x.CriterionId));
        var revision = input.ExpectedRevision;

        // Verify ALL opened references before making a change, including criteria that are being deleted.
        foreach (var key in oldNodes)
        {
            var expected = opened[key];
            var actual = await customers.InspectCommittedSelectionAsync(scope, grant, key.Side, key.Id, token);
            if (actual.CampaignRevision != input.ExpectedRevision || actual.SelectionSetId != expected.SelectionSetId
                || actual.SetRevision != expected.SetRevision || actual.MemberCount != expected.MemberCount) Conflict();
        }

        // The existing tree store refuses orphaned non-empty sets. Clear a deleted criterion under
        // its original authority/revision first, with the tree and contract still in the SAME transaction.
        foreach (var key in oldNodes.Where(key => !nextNodes.Contains(key)))
        {
            var expected = opened[key];
            if (expected.MemberCount > 0)
                revision = await ReplaceSelectionAsync(scope, grant, key.Side, key.Id, expected.SetRevision,
                    revision, [], null, token);
        }

        if (before.Definition is null || before.Definition.Mode != next.Mode
            || !before.Definition.Nodes.SequenceEqual(next.Nodes))
        {
            var saved = await customers.SaveTreeAsync(scope, grant, revision, next, token);
            revision = saved.CampaignRevision;
        }
        foreach (var key in nextNodes)
        {
            var edit = edits[key];
            if (edit.Preserve) continue;
            var setRevision = opened.TryGetValue(key, out var expected) ? expected.SetRevision : 0;
            revision = edit.Staged is not null
                ? await StageSelectionAsync(scope, grant, key.Side, key.Id, setRevision, revision, edit.Staged, token)
                : await ReplaceSelectionAsync(scope, grant, key.Side, key.Id, setRevision,
                    revision, edit.CustomerIds, edit.Matching, token);
        }
        return revision;
    }

    private async Task<long> StageSelectionAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        string side, Guid criterionId, long expectedSetRevision, long campaignRevision,
        CampaignWorkspaceStagedSelection staged, CancellationToken token)
    {
        var session = await customers.BeginAsync(scope, grant, ids.NewId(), side, criterionId,
            campaignRevision, expectedSetRevision, token);
        if (staged.Clear && session.MemberCount > 0)
            session = (await customers.ClearAsync(scope, grant, session.SessionId, ids.NewId(), session.Revision, token)).Session;
        foreach (var batch in staged.Remove.Chunk(200))
            session = (await customers.ApplyDeltaAsync(scope, grant, session.SessionId, ids.NewId(),
                session.Revision, [], batch, token)).Session;
        foreach (var batch in staged.Add.Chunk(200))
            session = (await customers.ApplyDeltaAsync(scope, grant, session.SessionId, ids.NewId(),
                session.Revision, batch, [], token)).Session;
        if (staged.Matching is not null)
        {
            var plan = matching.PrepareMatches(scope, grant, staged.Matching.Query, token);
            session = (await customers.SelectAllMatchingAsync(scope, grant, session.SessionId, ids.NewId(),
                session.Revision, staged.Matching.ExpectedMatchingCount, staged.Matching.Fingerprint, plan, token)).Session;
        }
        var confirmed = await customers.ConfirmAsync(scope, grant, session.SessionId, session.Revision, token);
        return confirmed.CommittedCampaignRevision
            ?? throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
    }

    private async Task<long> ReplaceSelectionAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        string side, Guid criterionId, long expectedSetRevision, long campaignRevision, IReadOnlyList<Guid> customerIds,
        CampaignWorkspaceMatchingSelection? filter, CancellationToken token)
    {
        var session = await customers.BeginAsync(scope, grant, ids.NewId(), side, criterionId,
            campaignRevision, expectedSetRevision, token);
        if (session.MemberCount > 0)
            session = (await customers.ClearAsync(scope, grant, session.SessionId, ids.NewId(), session.Revision, token)).Session;
        foreach (var batch in customerIds.Chunk(200))
            session = (await customers.ApplyDeltaAsync(scope, grant, session.SessionId, ids.NewId(),
                session.Revision, batch, [], token)).Session;
        if (filter is not null)
        {
            var plan = matching.PrepareMatches(scope, grant, filter.Query, token);
            session = (await customers.SelectAllMatchingAsync(scope, grant, session.SessionId, ids.NewId(),
                session.Revision, filter.ExpectedMatchingCount, filter.Fingerprint, plan, token)).Session;
        }
        var confirmed = await customers.ConfirmAsync(scope, grant, session.SessionId, session.Revision, token);
        return confirmed.CommittedCampaignRevision
            ?? throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
    }

    private static HashSet<(string Side, Guid Id)> DirectNodes(CampaignCustomerTreeDefinition? tree) =>
        (tree?.Nodes ?? []).Where(x => x.Kind == "direct_customer").Select(x => (x.Side, x.Id)).ToHashSet();

    private static void ValidateCustomerInputs(CampaignWorkspaceSaveInput input,
        HashSet<(string Side, Guid Id)> oldNodes, HashSet<(string Side, Guid Id)> nextNodes)
    {
        if (input.OpenedCustomerSets.Any(x => x is null || x.CriterionId == Guid.Empty
            || x.Side is not ("include" or "exclude") || x.SetRevision < 0 || x.SelectionSetId == Guid.Empty
            || x.MemberCount is < 0 or > CampaignCustomerSelectionSet.MaximumMembers
            || (x.SelectionSetId is null && (x.SetRevision != 0 || x.MemberCount != 0))
            || (x.SelectionSetId is not null && x.SetRevision < 1))
            || input.OpenedCustomerSets.Count != oldNodes.Count
            || !oldNodes.SetEquals(input.OpenedCustomerSets.Select(x => (x.Side, x.CriterionId)))) Conflict();

        if (input.CustomerSelections.Any(x => x is null || x.CriterionId == Guid.Empty
            || x.Side is not ("include" or "exclude") || x.CustomerIds is null
            || x.CustomerIds.Count > CampaignCustomerSelectionSet.MaximumMembers
            || x.CustomerIds.Any(id => id == Guid.Empty) || x.CustomerIds.Distinct().Count() != x.CustomerIds.Count
            || (x.Preserve && (x.CustomerIds.Count != 0 || x.Matching is not null || x.Staged is not null
                || !oldNodes.Contains((x.Side, x.CriterionId))))
            || (x.Matching is { } filter && !ValidMatching(filter))
            || (x.Staged is not null && (x.Preserve || x.CustomerIds.Count != 0 || x.Matching is not null
                || !ValidStaged(x.Staged, oldNodes.Contains((x.Side, x.CriterionId))))))
            || input.CustomerSelections.Count != nextNodes.Count
            || !nextNodes.SetEquals(input.CustomerSelections.Select(x => (x.Side, x.CriterionId)))) Invalid();
    }

    private static bool ValidMatching(CampaignWorkspaceMatchingSelection filter) =>
        filter.Query is not null && filter.ExpectedMatchingCount is >= 0 and <= CampaignCustomerSelectionSet.MaximumMembers
        && filter.Fingerprint is not null && filter.Fingerprint.Length == 64
        && filter.Fingerprint.All(Uri.IsHexDigit);

    private static bool ValidStaged(CampaignWorkspaceStagedSelection staged, bool existing)
    {
        if (staged.Add is null || staged.Remove is null
            || staged.Add.Count > CampaignCustomerSelectionSet.MaximumMembers
            || staged.Remove.Count > CampaignCustomerSelectionSet.MaximumMembers
            || staged.Add.Any(id => id == Guid.Empty) || staged.Remove.Any(id => id == Guid.Empty))
            return false;
        var addSet = new HashSet<Guid>(staged.Add);
        var removeSet = new HashSet<Guid>(staged.Remove);
        if (addSet.Count != staged.Add.Count || removeSet.Count != staged.Remove.Count
            || addSet.Overlaps(removeSet)
            || (staged.Clear && staged.Remove.Count != 0)
            || (!existing && staged.Remove.Count != 0)
            || (!staged.Clear && staged.Add.Count == 0 && staged.Remove.Count == 0 && staged.Matching is null))
            return false;
        return staged.Matching is null || ValidMatching(staged.Matching);
    }

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void Conflict() => throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
}

using System.Reflection;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>
/// Offline command-boundary coverage for the composite workspace save: opened set identity checks,
/// preserved server-owned sets, staged edits and deleted-criterion cleanup wiring. Real database
/// persistence and rollback remain covered by the explicit DEV provider tests.
/// </summary>
public sealed class CampaignWorkspaceSaveCommandTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid CampaignId = Guid.NewGuid();
    private static readonly Guid SellerId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly Guid RevisionId = Guid.NewGuid();
    private static readonly Guid PromotionId = Guid.NewGuid();
    private static readonly Guid VersionId = Guid.NewGuid();
    private static readonly Guid RootNodeId = Guid.NewGuid();
    private static readonly string Fingerprint = new('A', 64);

    [Fact]
    public async Task Unrelated_save_preserves_large_unchanged_server_selection_without_customer_mutation()
    {
        var criterion = Guid.NewGuid();
        var selectionSetId = Guid.NewGuid();
        var tree = Tree(criterion);
        var opened = new[] { new CampaignWorkspaceOpenedCustomerSet("include", criterion, selectionSetId, 7, 500_000) };
        var selections = new[] { new CampaignWorkspaceCustomerSelection("include", criterion, true, []) };
        var committed = new[]
        {
            new CampaignCustomerCommittedSelection("include", criterion, selectionSetId, 500_000, 7, 1)
        };
        var harness = Harness.Create(tree, committed, tree, new Dictionary<Guid, int> { [criterion] = 500_000 });

        var result = await harness.Handler.Handle(new(new(
            new(CampaignId, SellerId), ActorId), new(ActorId, CampaignId, SellerId, "IR"),
            Input(tree, opened, selections)), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsFailure ? result.FirstError.Code : "ok");
        Assert.Equal(new[] { criterion }, harness.Customer.Inspected.Select(x => x.CriterionId));
        Assert.Empty(harness.Customer.Begins);
        Assert.Empty(harness.Customer.Clears);
        Assert.Empty(harness.Customer.Deltas);
        Assert.Empty(harness.Customer.SelectAlls);
        Assert.Empty(harness.Customer.Confirms);
        Assert.Empty(harness.Customer.Trees);
        Assert.Empty(harness.Matching.Prepared);
        Assert.Equal(0, harness.Campaigns.Appends);
        Assert.Equal(1, harness.Conditions.ReplaceCalls);
        Assert.Equal(1, harness.Contracts.SaveCalls);
        Assert.Equal(1L, harness.Contracts.SavedExpectedRevision);
    }

    [Fact]
    public async Task Explicit_edit_and_criterion_deletion_clear_and_stage_before_atomic_contract_save()
    {
        var kept = Guid.NewGuid();
        var deleted = Guid.NewGuid();
        var keptSetId = Guid.NewGuid();
        var deletedSetId = Guid.NewGuid();
        var added = Guid.NewGuid();
        var oldTree = Tree(kept, deleted);
        var nextTree = Tree(kept);
        var opened = new[]
        {
            new CampaignWorkspaceOpenedCustomerSet("include", kept, keptSetId, 2, 1),
            new CampaignWorkspaceOpenedCustomerSet("include", deleted, deletedSetId, 3, 2),
        };
        var matching = new CampaignWorkspaceMatchingSelection(new GridQueryRequest(1, 20, "", [], []), 5, Fingerprint);
        var selections = new[]
        {
            new CampaignWorkspaceCustomerSelection("include", kept, false, [],
                Staged: new CampaignWorkspaceStagedSelection(false, [added], [], matching)),
        };
        var committed = new[]
        {
            new CampaignCustomerCommittedSelection("include", kept, keptSetId, 1, 2, 1),
            new CampaignCustomerCommittedSelection("include", deleted, deletedSetId, 2, 3, 1),
        };
        var harness = Harness.Create(oldTree, committed, oldTree, new Dictionary<Guid, int>
        {
            [kept] = 1,
            [deleted] = 2,
        });
        harness.Customer.NextTree = nextTree;

        var result = await harness.Handler.Handle(new(new(
            new(CampaignId, SellerId), ActorId), new(ActorId, CampaignId, SellerId, "IR"),
            Input(nextTree, opened, selections)), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsFailure ? result.FirstError.Code : "ok");
        Assert.Equal(2, harness.Customer.Inspected.Count);
        Assert.Equal("inspect:", harness.Customer.Events[0][..8]);
        Assert.Equal("inspect:", harness.Customer.Events[1][..8]);
        var treeEvent = harness.Customer.Events.IndexOf("tree");
        Assert.True(treeEvent > harness.Customer.Events.IndexOf($"confirm:{deleted}"));
        Assert.True(harness.Customer.Events.IndexOf($"begin:{kept}") > treeEvent);
        Assert.True(harness.Customer.Events.IndexOf($"confirm:{kept}") > harness.Customer.Events.IndexOf($"begin:{kept}"));

        Assert.Equal(2, harness.Customer.Begins.Count);
        Assert.Equal(("include", deleted, 3L, 1L), harness.Customer.Begins[0]);
        Assert.Equal(("include", kept, 2L, 3L), harness.Customer.Begins[1]);
        Assert.Equal(new[] { ("include", deleted) }, harness.Customer.Clears);
        var delta = Assert.Single(harness.Customer.Deltas);
        Assert.Equal(("include", kept), (delta.Side, delta.CriterionId));
        Assert.Equal(new[] { added }, delta.Add);
        Assert.Empty(delta.Remove);
        Assert.Equal(new[] { ("include", kept, 5, Fingerprint, Fingerprint) }, harness.Customer.SelectAlls);
        Assert.Same(matching.Query, Assert.Single(harness.Matching.Prepared));
        Assert.Equal(new[] { deleted, kept }, harness.Customer.Confirms.Select(x => x.CriterionId));

        var savedTree = Assert.Single(harness.Customer.Trees);
        Assert.Equal(2L, savedTree.ExpectedCampaignRevision);
        Assert.Equal(nextTree.Mode, savedTree.Definition.Mode);
        Assert.Equal(CampaignCustomerTargetTree.Validate(nextTree).Nodes, savedTree.Definition.Nodes);
        Assert.Equal(1, harness.Contracts.SaveCalls);
        Assert.Equal(4L, harness.Contracts.SavedExpectedRevision);
        Assert.Equal(1, harness.Conditions.ReplaceCalls);
        Assert.Equal("IR", harness.Conditions.LastWorkspaceMarket);
        Assert.Equal("IRR", harness.Conditions.LastWorkspaceCurrency);
    }

    [Fact]
    public async Task Stale_opened_selection_identity_rejects_before_any_workspace_or_selection_write()
    {
        var criterion = Guid.NewGuid();
        var selectionSetId = Guid.NewGuid();
        var tree = Tree(criterion);
        var opened = new[] { new CampaignWorkspaceOpenedCustomerSet("include", criterion, selectionSetId, 2, 2) };
        var selections = new[] { new CampaignWorkspaceCustomerSelection("include", criterion, true, []) };
        var committed = new[]
        {
            new CampaignCustomerCommittedSelection("include", criterion, selectionSetId, 2, 3, 1)
        };
        var harness = Harness.Create(tree, committed, tree, new Dictionary<Guid, int> { [criterion] = 2 });

        var result = await harness.Handler.Handle(new(new(
            new(CampaignId, SellerId), ActorId), new(ActorId, CampaignId, SellerId, "IR"),
            Input(tree, opened, selections)), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(PromotionErrorCodes.AuthoringRevisionConflict, result.FirstError.Code);
        Assert.Single(harness.Customer.Inspected);
        Assert.Empty(harness.Customer.Begins);
        Assert.Empty(harness.Customer.Clears);
        Assert.Empty(harness.Customer.Deltas);
        Assert.Empty(harness.Customer.SelectAlls);
        Assert.Empty(harness.Customer.Confirms);
        Assert.Empty(harness.Customer.Trees);
        Assert.Equal(0, harness.Conditions.ReplaceCalls);
        Assert.Equal(0, harness.Contracts.SaveCalls);
    }

    [Fact]
    public async Task Disjoint_staged_mixed_edits_apply_remove_and_add_batches_in_order()
    {
        var criterion = Guid.NewGuid();
        var selectionSetId = Guid.NewGuid();
        var tree = Tree(criterion);
        var removed = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var added = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var opened = new[] { new CampaignWorkspaceOpenedCustomerSet("include", criterion, selectionSetId, 4, 5) };
        var selections = new[]
        {
            new CampaignWorkspaceCustomerSelection("include", criterion, false, [],
                Staged: new CampaignWorkspaceStagedSelection(false, added, removed)),
        };
        var committed = new[]
        {
            new CampaignCustomerCommittedSelection("include", criterion, selectionSetId, 5, 4, 1),
        };
        var harness = Harness.Create(tree, committed, tree, new Dictionary<Guid, int> { [criterion] = 5 });

        var result = await harness.Handler.Handle(new(new(
            new(CampaignId, SellerId), ActorId), new(ActorId, CampaignId, SellerId, "IR"),
            Input(tree, opened, selections)), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsFailure ? result.FirstError.Code : "ok");
        Assert.Empty(harness.Customer.Clears);
        Assert.Equal(2, harness.Customer.Deltas.Count);
        Assert.Empty(harness.Customer.Deltas[0].Add);
        Assert.Equal(removed, harness.Customer.Deltas[0].Remove);
        Assert.Equal(added, harness.Customer.Deltas[1].Add);
        Assert.Empty(harness.Customer.Deltas[1].Remove);
        Assert.Equal(("include", criterion, 2L, 6), Assert.Single(harness.Customer.Confirms));
        Assert.Equal(1, harness.Contracts.SaveCalls);
        Assert.Equal(2L, harness.Contracts.SavedExpectedRevision);
    }

    [Fact]
    public async Task Staged_duplicate_or_overlapping_ids_reject_before_any_write()
    {
        var criterion = Guid.NewGuid();
        var selectionSetId = Guid.NewGuid();
        var existing = Guid.NewGuid();
        var other = Guid.NewGuid();
        var invalid = new (string Name, Guid[] Add, Guid[] Remove)[]
        {
            ("duplicate add", [existing, existing], [other]),
            ("duplicate remove", [other], [existing, existing]),
            ("cross-list overlap", [existing, other], [other]),
        };
        foreach (var (name, add, remove) in invalid)
        {
            var tree = Tree(criterion);
            var opened = new[] { new CampaignWorkspaceOpenedCustomerSet("include", criterion, selectionSetId, 2, 2) };
            var selections = new[]
            {
                new CampaignWorkspaceCustomerSelection("include", criterion, false, [],
                    Staged: new CampaignWorkspaceStagedSelection(false, add, remove)),
            };
            var committed = new[]
            {
                new CampaignCustomerCommittedSelection("include", criterion, selectionSetId, 2, 2, 1),
            };
            var harness = Harness.Create(tree, committed, tree, new Dictionary<Guid, int> { [criterion] = 2 });

            var result = await harness.Handler.Handle(new(new(
                new(CampaignId, SellerId), ActorId), new(ActorId, CampaignId, SellerId, "IR"),
                Input(tree, opened, selections)), CancellationToken.None);

            Assert.True(result.IsFailure, $"{name}: expected validation failure");
            if (result.IsFailure) Assert.Equal(PromotionErrorCodes.CampaignValidation, result.FirstError.Code);
            Assert.Empty(harness.Customer.Events);
            Assert.Empty(harness.Customer.Inspected);
            Assert.Empty(harness.Customer.Begins);
            Assert.Empty(harness.Customer.Clears);
            Assert.Empty(harness.Customer.Deltas);
            Assert.Empty(harness.Customer.SelectAlls);
            Assert.Empty(harness.Customer.Confirms);
            Assert.Empty(harness.Customer.Trees);
            Assert.Empty(harness.Matching.Prepared);
            Assert.Equal(0, harness.Campaigns.Appends);
            Assert.Equal(0, harness.Conditions.ReplaceCalls);
            Assert.Equal(0, harness.Contracts.SaveCalls);
        }
    }

    private static CampaignWorkspaceSaveInput Input(CampaignCustomerTreeDefinition tree,
        IReadOnlyList<CampaignWorkspaceOpenedCustomerSet> opened,
        IReadOnlyList<CampaignWorkspaceCustomerSelection> selections) =>
        new(1, RevisionId, "Workspace save", Now, null, "IR", CampaignContractStoreTests.WorkspaceDocument(), null,
            tree, opened, selections,
            new(PromotionId, VersionId, 1, "Rule", "en-US", new PromotionConditionReplacementNode("all", null, null, false)));

    private static CampaignCustomerTreeDefinition Tree(params Guid[] criteria)
    {
        var include = Guid.NewGuid();
        var exclude = Guid.NewGuid();
        var nodes = new List<CampaignCustomerTreeNode>
        {
            new(include, null, "include", 0, "group", "all"),
            new(exclude, null, "exclude", 0, "group", "any"),
        };
        for (var index = 0; index < criteria.Length; index++)
            nodes.Add(new(criteria[index], include, "include", index, "direct_customer", "in"));
        return new("selected", nodes);
    }

    private sealed class Harness
    {
        public required InlineTransaction Transaction { get; init; }
        public required FakeContractStore Contracts { get; init; }
        public required FakeCampaignStore Campaigns { get; init; }
        public required FakeConditionStore Conditions { get; init; }
        public required RecordingCustomerStore Customer { get; init; }
        public required FakeMatchingSource Matching { get; init; }
        public required SaveCampaignWorkspaceCommandHandler Handler { get; init; }

        public static Harness Create(CampaignCustomerTreeDefinition currentTree,
            IEnumerable<CampaignCustomerCommittedSelection> committed,
            CampaignCustomerTreeDefinition nextTree,
            IReadOnlyDictionary<Guid, int> openedCounts)
        {
            var contracts = new FakeContractStore();
            var campaigns = new FakeCampaignStore(new(PromotionId, VersionId, RootNodeId, 1, 1, "Rule", SellerId, Now, null, CampaignId));
            var conditions = new FakeConditionStore(RootNodeId);
            var customer = DispatchProxy.Create<ICampaignCustomerEditStore, RecordingCustomerStore>();
            var recorded = (RecordingCustomerStore)(object)customer;
            recorded.Tree = currentTree;
            recorded.NextTree = nextTree;
            foreach (var row in committed) recorded.Committed[(row.Side, row.CriterionId)] = row;
            foreach (var pair in openedCounts) recorded.OpenedCounts[pair.Key] = pair.Value;
            var matching = new FakeMatchingSource(Fingerprint);
            var transaction = new InlineTransaction();
            var handler = new SaveCampaignWorkspaceCommandHandler(transaction, contracts, campaigns, conditions,
                customer, matching, new SeqIds());
            return new()
            {
                Transaction = transaction, Contracts = contracts, Campaigns = campaigns, Conditions = conditions,
                Customer = recorded, Matching = matching, Handler = handler,
            };
        }
    }

    private sealed class InlineTransaction : ICampaignWorkspaceTransaction
    {
        public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken token) => work(token);
    }

    private sealed class SeqIds : IIdGenerator
    {
        public Guid NewId() => Guid.NewGuid();
    }

    private sealed class FakeContractStore : ICampaignContractStore
    {
        public int SaveCalls { get; private set; }
        public long? SavedExpectedRevision { get; private set; }
        private readonly CampaignContractSnapshot snapshot = new(
            CampaignId, SellerId, "Workspace", Now, null, 1, RevisionId, 1, 1, "draft", "IR", "IRR",
            null, null, Now, null, null, null, null, null, null,
            CampaignContractStoreTests.WorkspaceDocument(), [], []);

        public Task<CampaignContractSnapshot> GetAsync(PromotionCampaignScope scope, CancellationToken token, Guid? revisionId = null) =>
            Task.FromResult(snapshot);

        public Task<CampaignContractSnapshot> SaveDraftAsync(PromotionCampaignScope scope, long expectedRevision,
            string name, DateTimeOffset from, DateTimeOffset? to, string? market, CampaignContractDocument document,
            CancellationToken token, CampaignContractProfile? profile = null)
        {
            SaveCalls++;
            SavedExpectedRevision = expectedRevision;
            return Task.FromResult(snapshot with
            {
                CampaignRevision = expectedRevision + 1, Name = name, RevisionId = Guid.NewGuid(), Document = document,
            });
        }

        public Task<CampaignContractTransitionResult> TransitionAsync(PromotionCampaignScope scope, long expectedRevision,
            Guid revisionId, string nextStatus, string? reason, Guid? actorPartyId, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<CampaignParticipationTerms?> GetParticipationTermsAsync(Guid campaignId, long revisionNumber, CancellationToken token) =>
            Task.FromResult<CampaignParticipationTerms?>(null);

        public Task<CampaignParticipationTerms?> GetCurrentParticipationTermsAsync(Guid campaignId, long revisionNumber, CancellationToken token) =>
            Task.FromResult<CampaignParticipationTerms?>(null);

        public Task<CampaignGiftReplacementQuote> QuoteGiftReplacementAsync(Guid campaignId, long revisionNumber,
            Guid sellerPartyId, Guid giftRowId, string proposedRowKind, Guid proposedReferenceOfferId,
            Guid? proposedBundleId, long? proposedBundleRevision, CancellationToken token) =>
            throw new NotSupportedException();
    }

    private sealed class FakeCampaignStore(PromotionAuthoringDraft rule) : IPromotionCampaignDraftStore
    {
        public int Appends { get; private set; }

        public Task<PromotionCampaignDraft> CreateAsync(Guid? authorizedOwnerSellerId, string name,
            DateTimeOffset from, DateTimeOffset? to, CancellationToken token, Guid? creationId = null) =>
            throw new NotSupportedException();

        public Task<PromotionCampaignDraftPage> ListAsync(Guid? authorizedOwnerSellerId, int page, int pageSize, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<PromotionCampaignDraftPage> ListSellerOwnedAsync(int page, int pageSize, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<PromotionCampaignDraft> GetAsync(PromotionCampaignScope scope, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<PromotionCampaignRuleReceipt> AppendRuleAsync(PromotionCampaignScope scope, string name,
            long expectedRevision, CancellationToken token)
        {
            Appends++;
            return Task.FromResult(new PromotionCampaignRuleReceipt(rule, expectedRevision + 1));
        }

        public Task<PromotionCampaignRulePage> ReadRulesAsync(PromotionCampaignScope scope, int page, int pageSize,
            CancellationToken token) => Task.FromResult(new PromotionCampaignRulePage([rule], 1, 1));
    }

    private sealed class FakeConditionStore(Guid rootNodeId) : IPromotionConditionTreeStore
    {
        public int ReplaceCalls { get; private set; }
        public string? LastWorkspaceMarket { get; private set; }
        public string? LastWorkspaceCurrency { get; private set; }

        public Task<PromotionConditionNodeReceipt> AppendAsync(PromotionMembershipScope scope, Guid versionId,
            Guid parentId, long expectedRevision, PromotionConditionNodeInput input, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<PromotionConditionNodePage> ReadChildrenAsync(PromotionMembershipScope scope, Guid versionId,
            Guid parentId, int page, int pageSize, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<PromotionConditionNodeView> ReadNodeAsync(PromotionMembershipScope scope, Guid versionId,
            Guid nodeId, CancellationToken token) => throw new NotSupportedException();

        public Task<PromotionConditionTreeSnapshot> ReplaceAsync(PromotionMembershipScope scope, Guid versionId,
            long expectedRevision, PromotionConditionReplacementInput input, CancellationToken token)
        {
            ReplaceCalls++;
            LastWorkspaceMarket = input.WorkspaceMarket;
            LastWorkspaceCurrency = input.WorkspaceCurrency;
            return Task.FromResult(new PromotionConditionTreeSnapshot(rootNodeId, 1, expectedRevision + 1, input.WorkspaceMarket));
        }
    }

    private sealed class FakeMatchingSource(string fingerprint) : ICampaignCustomerMatchingSource
    {
        public List<GridQueryRequest> Prepared { get; } = [];

        public CampaignCustomerMatchingPlan PrepareMatches(CampaignCustomerEditScope scope,
            CampaignCustomerDirectoryGrant grant, GridQueryRequest request, CancellationToken token)
        {
            Prepared.Add(request);
            return new CampaignCustomerMatchingPlan(fingerprint, grant, EmptyMatches());
        }

        public Task<CampaignCustomerMatchingPreview> PreviewMatchesAsync(CampaignCustomerEditScope scope,
            CampaignCustomerDirectoryGrant grant, GridQueryRequest request, CancellationToken token) =>
            Task.FromResult(new CampaignCustomerMatchingPreview(fingerprint, 5));

        private static async IAsyncEnumerable<Guid> EmptyMatches()
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    public class RecordingCustomerStore : DispatchProxy
    {
        public CampaignCustomerTreeDefinition? Tree { get; set; }
        public CampaignCustomerTreeDefinition? NextTree { get; set; }
        public Dictionary<(string Side, Guid CriterionId), CampaignCustomerCommittedSelection> Committed { get; } = [];
        public Dictionary<Guid, int> OpenedCounts { get; } = [];
        public List<(string Side, Guid CriterionId)> Inspected { get; } = [];
        public List<string> Events { get; } = [];
        public List<(string Side, Guid CriterionId, long ExpectedSetRevision, long ExpectedCampaignRevision)> Begins { get; } = [];
        public List<(string Side, Guid CriterionId)> Clears { get; } = [];
        public List<(string Side, Guid CriterionId, IReadOnlyCollection<Guid> Add, IReadOnlyCollection<Guid> Remove)> Deltas { get; } = [];
        public List<(string Side, Guid CriterionId, int ExpectedCount, string Fingerprint, string PlanFingerprint)> SelectAlls { get; } = [];
        public List<(string Side, Guid CriterionId, long CommittedCampaignRevision, int MemberCount)> Confirms { get; } = [];
        public List<(long ExpectedCampaignRevision, CampaignCustomerTreeDefinition Definition)> Trees { get; } = [];
        private readonly Dictionary<Guid, CampaignCustomerEditSnapshot> sessions = [];

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            var name = method!.Name;
            return name switch
            {
                nameof(ICampaignCustomerEditStore.ReadTreeAsync) =>
                    Task.FromResult(new CampaignCustomerTreeReceipt(
                        Tree is null ? null : CampaignCustomerTargetTree.Validate(Tree), 1)),
                nameof(ICampaignCustomerEditStore.InspectCommittedSelectionAsync) => Inspect(args!),
                nameof(ICampaignCustomerEditStore.BeginAsync) => Begin(args!),
                nameof(ICampaignCustomerEditStore.ClearAsync) => Clear(args!),
                nameof(ICampaignCustomerEditStore.ApplyDeltaAsync) => Delta(args!),
                nameof(ICampaignCustomerEditStore.SelectAllMatchingAsync) => SelectAll(args!),
                nameof(ICampaignCustomerEditStore.ConfirmAsync) => Confirm(args!),
                nameof(ICampaignCustomerEditStore.SaveTreeAsync) => SaveTree(args!),
                _ => throw new NotSupportedException(name),
            };
        }

        private Task<CampaignCustomerCommittedSelection> Inspect(object?[] args)
        {
            var side = (string)args[2]!;
            var criterion = (Guid)args[3]!;
            Inspected.Add((side, criterion));
            Events.Add($"inspect:{criterion}");
            return Task.FromResult(Committed[(side, criterion)]);
        }

        private Task<CampaignCustomerEditSnapshot> Begin(object?[] args)
        {
            var requestId = (Guid)args[2]!;
            var side = (string)args[3]!;
            var criterion = (Guid)args[4]!;
            var expectedCampaignRevision = (long)args[5]!;
            var expectedSetRevision = (long)args[6]!;
            Begins.Add((side, criterion, expectedSetRevision, expectedCampaignRevision));
            Events.Add($"begin:{criterion}");
            var count = OpenedCounts.TryGetValue(criterion, out var opened) ? opened : 0;
            var selectionSetId = Committed.TryGetValue((side, criterion), out var committed) && committed.SelectionSetId is { } id
                ? id : Guid.NewGuid();
            var session = new CampaignCustomerEditSnapshot(requestId, selectionSetId, criterion, side,
                expectedCampaignRevision, expectedSetRevision, 0, count, "editing", Now.AddHours(1), null, null);
            sessions[requestId] = session;
            return Task.FromResult(session);
        }

        private Task<CampaignCustomerDeltaReceipt> Clear(object?[] args)
        {
            var session = sessions[(Guid)args[2]!];
            Clears.Add((session.Side, session.CriterionId));
            Events.Add($"clear:{session.CriterionId}");
            var next = session with { Revision = session.Revision + 1, MemberCount = 0 };
            sessions[session.SessionId] = next;
            return Task.FromResult(new CampaignCustomerDeltaReceipt(next, 0, session.MemberCount));
        }

        private Task<CampaignCustomerDeltaReceipt> Delta(object?[] args)
        {
            var session = sessions[(Guid)args[2]!];
            var add = (IReadOnlyCollection<Guid>)args[5]!;
            var remove = (IReadOnlyCollection<Guid>)args[6]!;
            Deltas.Add((session.Side, session.CriterionId, add, remove));
            Events.Add($"delta:{session.CriterionId}");
            var next = session with
            {
                Revision = session.Revision + 1,
                MemberCount = session.MemberCount + add.Count - remove.Count,
            };
            sessions[session.SessionId] = next;
            return Task.FromResult(new CampaignCustomerDeltaReceipt(next, add.Count, remove.Count));
        }

        private Task<CampaignCustomerAllMatchingReceipt> SelectAll(object?[] args)
        {
            var session = sessions[(Guid)args[2]!];
            var operationId = (Guid)args[3]!;
            var expectedCount = (int)args[5]!;
            var fingerprint = (string)args[6]!;
            var plan = (CampaignCustomerMatchingPlan)args[7]!;
            SelectAlls.Add((session.Side, session.CriterionId, expectedCount, fingerprint, plan.Fingerprint));
            Events.Add($"select-all:{session.CriterionId}");
            var next = session with { Revision = session.Revision + 1, MemberCount = expectedCount };
            sessions[session.SessionId] = next;
            return Task.FromResult(new CampaignCustomerAllMatchingReceipt(next, operationId, expectedCount,
                Math.Max(0, expectedCount - session.MemberCount)));
        }

        private Task<CampaignCustomerEditSnapshot> Confirm(object?[] args)
        {
            var session = sessions[(Guid)args[2]!];
            var confirmed = session with
            {
                State = "confirmed",
                CommittedCampaignRevision = session.BaseCampaignRevision + 1,
                CommittedSetRevision = session.BaseSetRevision + 1,
            };
            Confirms.Add((session.Side, session.CriterionId, confirmed.CommittedCampaignRevision!.Value, session.MemberCount));
            Events.Add($"confirm:{session.CriterionId}");
            return Task.FromResult(confirmed);
        }

        private Task<CampaignCustomerTreeReceipt> SaveTree(object?[] args)
        {
            var expectedCampaignRevision = (long)args[2]!;
            var definition = (CampaignCustomerTreeDefinition)args[3]!;
            Trees.Add((expectedCampaignRevision, definition));
            Events.Add("tree");
            return Task.FromResult(new CampaignCustomerTreeReceipt(definition, expectedCampaignRevision + 1));
        }
    }
}

using System.Data.Common;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.Order.Contracts.Admin;
using Tooba.Localization.Contracts.Ports;
using Tooba.Promotion.Infrastructure.Queries;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;
using Xunit.Abstractions;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>Explicit DEV-only opt-in; ordinary offline test runs cannot write to a database.</summary>
public sealed class CampaignCustomerProviderFactAttribute : FactAttribute
{
    public CampaignCustomerProviderFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_OPT_IN") != "CONFIRMED_DEV")
            Skip = "Requires confirmed existing DEV database and explicit opt-in; NOT_RUN for provider acceptance.";
    }
}

/// <summary>
/// Real Promotion PostgreSQL and real CQRS handlers, with controlled trusted Order/grant seam.
/// This does not establish real Order SQL, server authentication, MediatR pipeline or browser evidence.
/// </summary>
public sealed class CampaignCustomerProviderTests(ITestOutputHelper output)
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly string Fingerprint = new('A', 64);
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);

    [CampaignCustomerProviderFact]
    [Trait("Evidence", "PromotionPostgres")]
    public async Task Campaign_grid_filters_latest_localized_summary_before_paging_and_keeps_owner_scope()
    {
        await using var f = await Fixture.CreateAsync(0);
        var seller = Assert.IsType<Guid>(f.Grant.SellerPartyId);
        var extra = Guid.NewGuid();
        var foreign = Guid.NewGuid();
        var prefix = "grid-" + f.CampaignId.ToString("N");
        var from = new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero);
        try
        {
            await using (var writer = f.Open())
            {
                writer.Add(CommercialCampaign.CreateDraft(extra, seller, prefix + " B", from, null, from));
                writer.Add(CommercialCampaign.CreateDraft(foreign, Guid.NewGuid(), prefix + " C", from, null, from));
                await writer.SaveChangesAsync(Ct);
                writer.ChangeTracker.Clear();
                var contract = CampaignContractStoreTests.WorkspaceContractStore(writer);
                await contract.SaveDraftAsync(new PromotionCampaignScope(f.CampaignId, seller), 1,
                    "Canonical title", from, null, "IR", CampaignContractStoreTests.WorkspaceDocument(), Ct,
                    new CampaignContractProfile(new Dictionary<string, string>
                    {
                        ["fa-IR"] = prefix + " فارسی",
                        ["en-US"] = prefix + " English"
                    }, null, false));
            }
            await using var reader = f.Open();
            var grid = new PromotionCampaignGridReader(reader, new GridLanguages());
            var query = new GridQueryRequest(1, 1, prefix, [new GridSortRequest("name", "asc")], []);
            var first = await grid.QueryAsync(seller, false, query, "fa-IR", Ct);
            var second = await grid.QueryAsync(seller, false, query with { Page = 2 }, "fa-IR", Ct);
            Assert.Equal(2, first.TotalCount);
            Assert.Equal(2, second.TotalCount);
            Assert.Equal(new[] { f.CampaignId, extra }.Order(), first.Rows.Concat(second.Rows).Select(row => row.CampaignId).Order());
            var advanced = new GridAdvancedFilterExpression(
                [new("1", "budget", "greaterThan", "0", null, null),
                 new("2", "name", "contains", "فارسی", null, null),
                 new("3", "status", "equals", "active", null, null)],
                ["and", "or"]);
            var result = await grid.QueryAsync(seller, false, query with { AdvancedFilter = advanced }, "fa-IR", Ct);
            var row = Assert.Single(result.Rows);
            Assert.Equal(1, result.TotalCount);
            Assert.Equal(f.CampaignId, row.CampaignId);
            Assert.Equal(prefix + " فارسی", row.Summary!.DisplayName);
            Assert.Equal(1_000_000L, row.Summary.BudgetCapMinor);
            var en = await grid.QueryAsync(seller, false, query with { Search = "English" }, "en-US", Ct);
            Assert.Equal(prefix + " English", Assert.Single(en.Rows).Summary!.DisplayName);
            var platform = await grid.QueryAsync(null, false, query, "fa-IR", Ct);
            Assert.Empty(platform.Rows);
            Assert.Equal(0, platform.TotalCount);
        }
        finally
        {
            await using var cleanup = f.Open();
            await cleanup.Set<CommercialCampaign>().Where(row => row.CampaignId == extra || row.CampaignId == foreign)
                .ExecuteDeleteAsync(Ct);
        }
    }

    private sealed class GridLanguages : ILanguageLookup
    {
        public Task<IReadOnlyList<LanguageLookupSnapshot>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<LanguageLookupSnapshot>>(
                [new(Guid.NewGuid(), "fa-IR", "fa-IR", "fa", true) { IsActive = true, SortOrder = 1 },
                 new(Guid.NewGuid(), "en-US", "en-US", "en", false) { IsActive = true, SortOrder = 2 }]);
    }

    [CampaignCustomerProviderFact]
    [Trait("Evidence", "PromotionPostgres")]
    public async Task Workspace_rolls_back_customer_selection_rule_and_contract_after_downstream_fault()
    {
        await using var f = await Fixture.CreateAsync(2);
        await using var writer = f.Open();
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero));
        var ids = new WorkspaceTestIds();
        var guard = new TestGuard();
        // This existing campaign is already seeded; the unused seller/scalar/reference admissions
        // cannot be invoked by this empty group / explicit customer selection fixture.
        var campaigns = new PromotionCampaignDraftStore(writer, clock, ids, guard, null!);
        var rules = new PromotionConditionTreeStore(writer, clock, ids, guard, null!, null!, null!);
        var contracts = new FaultAfterContractSave(CampaignContractStoreTests.WorkspaceContractStore(writer), writer);
        var handler = new SaveCampaignWorkspaceCommandHandler(new CampaignWorkspaceTransaction(writer),
            contracts, campaigns, rules, f.CreateStore(writer), new CampaignCustomerMatchingSource(f.Directory, campaigns), ids);
        var input = new CampaignWorkspaceSaveInput(1, null, "Workspace rollback", clock.UtcNow, null, "IR",
            CampaignContractStoreTests.WorkspaceDocument(), null, f.Tree, [],
            [new("include", f.Criterion, false, [Id(1)])],
            new(null, null, null, "Workspace rule", "en-US", new("all", null, null, false)));
        var result = await handler.Handle(new(f.Scope, f.Grant, input), Ct);
        Assert.True(result.IsFailure);
        Assert.Equal(PromotionErrorCodes.CampaignValidation, result.FirstError.Code);
        Assert.True(contracts.ReachedAfterRealSave); // not a preflight rejection

        await using var independent = f.Open();
        Assert.Equal(1L, (await independent.Set<CommercialCampaign>().AsNoTracking()
            .SingleAsync(x => x.CampaignId == f.CampaignId, Ct)).Revision);
        Assert.False(await independent.Set<CampaignCustomerTargetTree>().AnyAsync(x => x.CampaignId == f.CampaignId, Ct));
        Assert.False(await independent.Set<CampaignCustomerSelectionSet>().AnyAsync(x => x.CampaignId == f.CampaignId, Ct));
        Assert.False(await independent.Set<CampaignCustomerEditSession>().AnyAsync(x => x.CampaignId == f.CampaignId, Ct));
        Assert.False(await independent.Promotions.AnyAsync(x => x.CampaignId == f.CampaignId, Ct));
        Assert.False(await independent.Set<CampaignContractRevision>().AnyAsync(x => x.CampaignId == f.CampaignId, Ct));
    }

    private sealed class WorkspaceTestIds : IIdGenerator
    {
        public Guid NewId() => Guid.NewGuid();
    }

    private sealed class FaultAfterContractSave(ICampaignContractStore inner, PromotionDbContext db) : ICampaignContractStore
    {
        public bool ReachedAfterRealSave { get; private set; }
        public Task<CampaignContractSnapshot> GetAsync(PromotionCampaignScope scope, CancellationToken token, Guid? revisionId = null) =>
            inner.GetAsync(scope, token, revisionId);
        public async Task<CampaignContractSnapshot> SaveDraftAsync(PromotionCampaignScope scope, long expectedRevision,
            string name, DateTimeOffset from, DateTimeOffset? to, string? market, CampaignContractDocument document,
            CancellationToken token, CampaignContractProfile? profile = null)
        {
            Assert.True(await db.Set<CampaignCustomerSelectionSet>().AnyAsync(x => x.CampaignId == scope.CampaignId, token));
            Assert.True(await db.Promotions.AnyAsync(x => x.CampaignId == scope.CampaignId, token));
            var result = await inner.SaveDraftAsync(scope, expectedRevision, name, from, to, market, document, token, profile);
            Assert.NotNull(result.RevisionId);
            ReachedAfterRealSave = true;
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        }
        public Task<CampaignContractTransitionResult> TransitionAsync(PromotionCampaignScope scope, long expectedRevision,
            Guid revisionId, string nextStatus, string? reason, Guid? actorPartyId, CancellationToken token) =>
            inner.TransitionAsync(scope, expectedRevision, revisionId, nextStatus, reason, actorPartyId, token);
        public Task<CampaignParticipationTerms?> GetParticipationTermsAsync(Guid campaignId, long revisionNumber, CancellationToken token) =>
            inner.GetParticipationTermsAsync(campaignId, revisionNumber, token);
        public Task<CampaignParticipationTerms?> GetCurrentParticipationTermsAsync(Guid campaignId, long revisionNumber, CancellationToken token) =>
            inner.GetCurrentParticipationTermsAsync(campaignId, revisionNumber, token);
        public Task<CampaignGiftReplacementQuote> QuoteGiftReplacementAsync(Guid campaignId, long revisionNumber,
            Guid sellerPartyId, Guid giftRowId, string proposedRowKind, Guid proposedReferenceOfferId,
            Guid? proposedBundleId, long? proposedBundleRevision, CancellationToken token) =>
            inner.QuoteGiftReplacementAsync(campaignId, revisionNumber, sellerPartyId, giftRowId,
                proposedRowKind, proposedReferenceOfferId, proposedBundleId, proposedBundleRevision, token);
    }

    [CampaignCustomerProviderFact]
    [Trait("Evidence", "PromotionPostgres")]
    public async Task First_typed_save_persists_market_and_conflicting_market_cannot_replace_it()
    {
        await using var f = await Fixture.CreateAsync(1);
        var admission = new RecordingMembershipAdmission();
        await using var writer = f.Open();
        var store = f.CreateStore(writer, admission);
        var typed = f.Tree with
        {
            Nodes = f.Tree.Nodes.Select(n => n.Id == f.Criterion
                ? n with { Kind = "membership_level" } : n).ToArray()
        };

        var saved = await store.SaveTreeAsync(f.Scope, f.Grant, 1, typed, Ct);
        Assert.Equal(2L, saved.CampaignRevision);
        Assert.Equal("IR", admission.Market);
        await using (var reader = f.Open())
        {
            var persisted = await reader.Set<CommercialCampaign>().AsNoTracking()
                .SingleAsync(x => x.CampaignId == f.CampaignId, Ct);
            Assert.Equal("IR", persisted.Market);
            Assert.Equal(2L, persisted.Revision);
            var reopened = await f.CreateStore(reader, admission).ReadTreeAsync(f.Scope, f.Grant, Ct);
            Assert.Equal(typed.Nodes.Single(n => n.Id == f.Criterion), reopened.Definition!.Nodes.Single(n => n.Id == f.Criterion));
        }

        await Assert.ThrowsAsync<ContractOperationException>(() =>
            store.SaveTreeAsync(f.Scope, f.Grant with { Market = "TR" }, 2, typed, Ct));
        await Assert.ThrowsAsync<ContractOperationException>(() =>
            store.SaveTreeAsync(f.Scope, f.Grant with { Market = "TR" }, 2, f.Tree, Ct));
        await Assert.ThrowsAsync<ContractOperationException>(() =>
            store.ReadTreeAsync(f.Scope, f.Grant with { Market = "TR" }, Ct));
        await using var independent = f.Open();
        var unchanged = await independent.Set<CommercialCampaign>().AsNoTracking()
            .SingleAsync(x => x.CampaignId == f.CampaignId, Ct);
        Assert.Equal("IR", unchanged.Market);
        Assert.Equal(2L, unchanged.Revision);
    }

    [CampaignCustomerProviderFact]
    [Trait("Evidence", "PromotionPostgres")]
    public async Task Tree_delta_replay_scope_confirm_cancel_and_independent_reread()
    {
        await using var f = await Fixture.CreateAsync(201);
        var scope = f.Scope;
        var grant = f.Grant;
        var store = f.Store;
        var tree = await new SaveCampaignCustomerTargetTreeCommandHandler(store)
            .Handle(new(scope, grant, 1, f.Tree), Ct);
        Assert.True(tree.IsSuccess);
        Assert.Equal(2L, tree.Value.CampaignRevision);
        var begin = new BeginCampaignCustomerEditCommandHandler(store);
        var wrongSide = await begin.Handle(new(scope, grant, Guid.NewGuid(), "exclude", f.Criterion, 2, 0), Ct);
        Assert.False(wrongSide.IsSuccess);
        var request = new BeginCampaignCustomerEditCommand(scope, grant, Guid.NewGuid(), "include", f.Criterion, 2, 0);
        var started = await begin.Handle(request, Ct);
        Assert.True(started.IsSuccess);
        Assert.Equal(1L, started.Value.Revision);
        var replayBegin = await begin.Handle(request, Ct);
        Assert.True(replayBegin.IsSuccess);
        Assert.Equal(started.Value, replayBegin.Value);
        var get = new GetCampaignCustomerEditQueryHandler(store);
        Assert.False((await get.Handle(new(scope, grant with { Market = "TR" }, request.RequestId), Ct)).IsSuccess);
        Assert.False((await get.Handle(new(scope, grant with { ActorUserId = Guid.NewGuid() }, request.RequestId), Ct)).IsSuccess);

        var delta = new ApplyCampaignCustomerDeltaCommandHandler(store);
        var op = new ApplyCampaignCustomerDeltaCommand(scope, grant, request.RequestId, Guid.NewGuid(), 1,
            Enumerable.Range(1, 200).Select(Id).ToArray(), []);
        Assert.False((await delta.Handle(op with { Add = Enumerable.Range(1, 201).Select(Id).ToArray() }, Ct)).IsSuccess);
        var staged = await delta.Handle(op, Ct);
        Assert.True(staged.IsSuccess);
        Assert.Equal(200, staged.Value.AddedCount);
        Assert.Equal(200, staged.Value.Session.MemberCount);
        var replay = await delta.Handle(op, Ct);
        Assert.True(replay.IsSuccess);
        Assert.Equal(staged.Value, replay.Value);
        Assert.False((await delta.Handle(op with { Add = [Id(201)] }, Ct)).IsSuccess);
        Assert.False((await delta.Handle(op with { OperationId = Guid.NewGuid() }, Ct)).IsSuccess);
        var page = await new ReadSelectedCampaignCustomersQueryHandler(store)
            .Handle(new(scope, grant, request.RequestId, 2, new(2, 20, null, [], [])), Ct);
        Assert.True(page.IsSuccess);
        Assert.Equal(200, page.Value.TotalCount);
        Assert.Equal(Enumerable.Range(21, 20).Select(Id), page.Value.Rows.Select(x => x.CustomerUserId));
        Assert.Equal(0, f.Directory.MatchingStreamCalls); // selected-first path must not enumerate the full directory.
        var inspect = new InspectCampaignCustomerCommittedSelectionQuery(scope, grant, "include", f.Criterion);
        var before = await new InspectCampaignCustomerCommittedSelectionQueryHandler(store).Handle(inspect, Ct);
        Assert.True(before.IsSuccess);
        Assert.Equal(0, before.Value.MemberCount);

        // Denial on the directory seam must roll back and preserve staged state.
        f.Directory.Denied = true;
        var confirm = new ConfirmCampaignCustomerEditCommandHandler(store);
        Assert.False((await confirm.Handle(new(scope, grant, request.RequestId, 2), Ct)).IsSuccess);
        Assert.Equal(0, await f.CommittedCountAsync());
        f.Directory.Denied = false;
        var saved = await confirm.Handle(new(scope, grant, request.RequestId, 2), Ct);
        Assert.True(saved.IsSuccess);
        Assert.Equal("confirmed", saved.Value.State);
        Assert.Equal(200, await f.CommittedCountAsync());
        await using var reader = f.Open();
        var reread = await new InspectCampaignCustomerCommittedSelectionQueryHandler(f.CreateStore(reader)).Handle(inspect, Ct);
        Assert.True(reread.IsSuccess);
        Assert.Equal(200, reread.Value.MemberCount);
        Assert.Equal(saved.Value.SelectionSetId, reread.Value.SelectionSetId);
        Assert.Equal(3L, reread.Value.CampaignRevision);
        Assert.Equal(2L, reread.Value.SetRevision);

        var reopened = await begin.Handle(request with { RequestId = Guid.NewGuid(), ExpectedCampaignRevision = 3, ExpectedSetRevision = 2 }, Ct);
        Assert.True(reopened.IsSuccess);
        Assert.Equal(200, reopened.Value.MemberCount);
        var clear = new ClearCampaignCustomerSelectionCommandHandler(store);
        var clearRequest = new ClearCampaignCustomerSelectionCommand(scope, grant, reopened.Value.SessionId, Guid.NewGuid(), 1);
        var cleared = await clear.Handle(clearRequest, Ct);
        Assert.True(cleared.IsSuccess);
        Assert.Equal(200, cleared.Value.RemovedCount);
        Assert.Equal(0, cleared.Value.Session.MemberCount);
        Assert.Equal(cleared.Value, (await clear.Handle(clearRequest, Ct)).Value);
        Assert.Equal(200, await f.CommittedCountAsync());
        var cancelled = await new CancelCampaignCustomerEditCommandHandler(store)
            .Handle(new(scope, grant, reopened.Value.SessionId, 2), Ct);
        Assert.True(cancelled.IsSuccess);
        Assert.Equal(200, await f.CommittedCountAsync());
        output.WriteLine("Promotion PostgreSQL: tree, 200/201 delta, retry conflict, restricted denial, independent commit and cancel verified.");
    }

    [CampaignCustomerProviderFact]
    [Trait("Evidence", "PromotionPostgres")]
    public async Task All_matching_rollback_and_concurrent_retry_preserve_exact_membership()
    {
        await using var f = await Fixture.CreateAsync(250);
        var s = await f.StartAsync();
        var key = Guid.NewGuid();
        var store = f.Store;
        // First 200 IDs may be staged before the stream count mismatch; transaction must roll them all back.
        await Assert.ThrowsAsync<ContractOperationException>(() => store.SelectAllMatchingAsync(f.Scope, f.Grant,
            s.SessionId, key, 1, 250, Fingerprint, new(Fingerprint, f.Grant, f.Directory.Stream(220, Ct)), Ct));
        await using var independent = f.Open();
        Assert.Equal(0, await independent.Set<CampaignCustomerEditMember>().CountAsync(x => x.SessionId == s.SessionId));
        Assert.Equal(0, await independent.Set<CampaignCustomerMatchingOperation>().CountAsync(x => x.SessionId == s.SessionId));
        Assert.Equal(1L, (await store.GetAsync(f.Scope, f.Grant, s.SessionId, Ct)).Revision);
        await using var other = f.Open();
        var a = store.SelectAllMatchingAsync(f.Scope, f.Grant, s.SessionId, key, 1, 250, Fingerprint,
            new(Fingerprint, f.Grant, f.Directory.Stream(250, Ct)), Ct);
        var b = f.CreateStore(other).SelectAllMatchingAsync(f.Scope, f.Grant, s.SessionId, key, 1, 250, Fingerprint,
            new(Fingerprint, f.Grant, f.Directory.Stream(250, Ct)), Ct);
        var receipts = await Task.WhenAll(a, b);
        Assert.Equal(receipts[0], receipts[1]);
        Assert.Equal(250, receipts[0].AddedCount);
        Assert.Equal(250, await independent.Set<CampaignCustomerEditMember>().CountAsync(x => x.SessionId == s.SessionId));
        Assert.Equal(1, await independent.Set<CampaignCustomerMatchingOperation>().CountAsync(x => x.SessionId == s.SessionId));
        Assert.Equal(0, await f.CommittedCountAsync());
        output.WriteLine("Promotion PostgreSQL: partial-stage rollback and concurrent same-key replay verified.");
    }

    [CampaignCustomerProviderFact]
    [Trait("Evidence", "PromotionPostgres")]
    public async Task F07_half_million_authored_members_return_only_exact_seller_letter_pages()
    {
        const int count = 500_000;
        // Reuse the existing confirmed-DEV preflight and test-owned campaign. All scale
        // rows and seeded letter remain in a serializable transaction which is rolled back.
        await using var f = await Fixture.CreateAsync(1);
        await using var writer = f.Open();
        var now = new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero);
        var from = now.AddDays(10);
        var deadline = now.AddDays(2);
        await using var tx = await writer.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, Ct);
        writer.ActiveCampaignWorkspaceTransaction = tx;
        try
        {
            var campaign = await writer.Set<CommercialCampaign>().SingleAsync(x => x.CampaignId == f.CampaignId, Ct);
            var rule = campaign.CreateRuleDraft(Guid.NewGuid(), "F07 provider", now);
            var version = PromotionVersion.CreateDraft(Guid.NewGuid(), rule.PromotionId, 1, now);
            var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version.PromotionVersionId, null, 0, "all", now);
            var node = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version.PromotionVersionId,
                root, 0, "offer_id", "in", false, now);
            node.ApplyMembershipDelta(count, 0);
            var set = PromotionConditionSelectionSet.Create(Guid.NewGuid(), node, now);
            writer.AddRange(rule, version, root, node, set);
            await writer.SaveChangesAsync(Ct);
            // Deterministic test reference values, all owned by the new condition set. No external
            // Offer rows are created; this proves the Promotion provider's read path, not live eligibility.
            var inserted = await writer.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO promotion.promotion_condition_members (selection_set_id, reference_id)
                SELECT {set.SelectionSetId}, lpad(to_hex(n), 32, '0')::uuid
                FROM generate_series(1, {count}) AS n
                """, Ct);
            Assert.Equal(count, inserted);
            writer.ChangeTracker.Clear();

            var contracts = CampaignContractStoreTests.WorkspaceContractStore(writer);
            var sellerId = Assert.IsType<Guid>(f.Grant.SellerPartyId);
            var scope = new PromotionCampaignScope(f.CampaignId, sellerId);
            var document = CampaignContractStoreTests.WorkspaceDocument() with { ParticipationDeadline = deadline };
            var saved = await contracts.SaveDraftAsync(scope, 1, "F07 provider", from, null, "IR", document, Ct);
            // Seed a confirmed revision/request using domain methods inside the rollback-only fixture.
            // Actual confirmation is exercised separately by the regular behavior tests.
            var revision = await writer.Set<CampaignContractRevision>().SingleAsync(x => x.RevisionId == saved.RevisionId, Ct);
            campaign = await writer.Set<CommercialCampaign>().SingleAsync(x => x.CampaignId == f.CampaignId, Ct);
            revision.TransitionTo("confirmed", now);
            campaign.ConfirmContract(saved.CampaignRevision, revision.RevisionNumber, deadline, revision.TermsFingerprint, now);
            var request = CampaignParticipationRequest.Create(Guid.NewGuid(), f.CampaignId, revision.RevisionNumber,
                sellerId, ["selling"], deadline, revision.TermsFingerprint, revision.Name, from, null, now);
            writer.Add(request);
            await writer.SaveChangesAsync(Ct);
            writer.ChangeTracker.Clear();
            var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            var workingSetBefore = process.WorkingSet64;
            var peakWorkingSetBefore = process.PeakWorkingSet64;
            var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
            var managedHeapBefore = GC.GetTotalMemory(forceFullCollection: true);

            f.StartMeasure();
            f.SetMeasurePhase("summary");
            var summaryTimer = Stopwatch.StartNew();
            var terms = Assert.IsType<CampaignParticipationTerms>(await contracts.GetParticipationTermsAsync(
                f.CampaignId, revision.RevisionNumber, Ct));
            summaryTimer.Stop();
            var group = Assert.Single(terms.ItemScope);
            Assert.Empty(group.Ids);
            var reference = Assert.Single(group.Selections!);
            Assert.Equal(count, reference.MemberCount);

            var store = new CampaignParticipationStore(writer, new FixedClock(now), new WorkspaceTestIds(),
                new TestGuard(), new CampaignContractStoreTests.ScopeResolver(), contracts);
            Task<SellerParticipationScopePage> Read(Guid sellerId, long setRevision, int members, int page) =>
                store.ReadScopePageAsync(sellerId, request.RequestId, revision.RevisionId, revision.TermsFingerprint,
                    group.Kind, reference.SelectionSetId, setRevision, members, page, Ct);
            f.SetMeasurePhase("first-page");
            var pagesTimer = Stopwatch.StartNew();
            var first = await Read(sellerId, reference.SetRevision, count, 1);
            f.SetMeasurePhase("last-page");
            var last = await Read(sellerId, reference.SetRevision, count, 25000);
            Assert.Equal(20, first.Ids.Count);
            Assert.Equal(20, last.Ids.Count);
            Guid Reference(int n) => Guid.Parse(n.ToString("x").PadLeft(32, '0'));
            Assert.Equal(Enumerable.Range(1, 20).Select(Reference), first.Ids);
            Assert.Equal(Enumerable.Range(count - 19, 20).Select(Reference), last.Ids);
            f.SetMeasurePhase("negatives");
            var foreign = await Assert.ThrowsAsync<ContractOperationException>(() => Read(Guid.NewGuid(), reference.SetRevision, count, 1));
            Assert.Equal(PromotionErrorCodes.ParticipationRequestMissing, foreign.Code);
            await Assert.ThrowsAsync<ContractOperationException>(() => Read(sellerId, reference.SetRevision + 1, count, 1));
            await Assert.ThrowsAsync<ContractOperationException>(() => Read(sellerId, reference.SetRevision, count - 1, 1));
            pagesTimer.Stop();
            var commandMeasure = f.StopMeasure();
            process.Refresh();
            var workingSetAfter = process.WorkingSet64;
            var peakWorkingSetAfter = process.PeakWorkingSet64;
            var allocatedAfter = GC.GetTotalAllocatedBytes(precise: true);
            var managedHeapAfter = GC.GetTotalMemory(forceFullCollection: true);
            var summaryBytes = JsonSerializer.SerializeToUtf8Bytes(terms, jsonOptions).Length;
            var firstPageBytes = JsonSerializer.SerializeToUtf8Bytes(first, jsonOptions).Length;
            var lastPageBytes = JsonSerializer.SerializeToUtf8Bytes(last, jsonOptions).Length;
            var normalizedFirstPageBytes = JsonSerializer.SerializeToUtf8Bytes(first with { Page = 1 }, jsonOptions).Length;
            var normalizedLastPageBytes = JsonSerializer.SerializeToUtf8Bytes(last with { Page = 1 }, jsonOptions).Length;

            Assert.Equal(0, commandMeasure.UnboundedMemberCommands);
            Assert.Equal(normalizedFirstPageBytes, normalizedLastPageBytes);
            var phases = string.Join(";", commandMeasure.ByPhase.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}"));
            output.WriteLine($"F07 real Promotion PostgreSQL summary: {count} members, zero inline IDs, {summaryTimer.ElapsedMilliseconds} ms; summaryUtf8Bytes={summaryBytes}");
            output.WriteLine($"F07 first/last exact 20-row pages and negative checks: {pagesTimer.ElapsedMilliseconds} ms; first20Utf8Bytes={firstPageBytes}; last20Utf8Bytes={lastPageBytes}; samePageNumberUtf8Bytes={normalizedFirstPageBytes}; samePageNumberEqual={normalizedFirstPageBytes == normalizedLastPageBytes}; pageSize=20");
            output.WriteLine($"F07 read-path queries: total={commandMeasure.Total}; memberCommands={commandMeasure.MemberCommands}; unboundedMemberCommands={commandMeasure.UnboundedMemberCommands}; byPhase={phases}");
            output.WriteLine($"F07 read-path memory: method=GC.GetTotalAllocatedBytes(precise)+Process.WorkingSet64/PeakWorkingSet64+GC.GetTotalMemory(true); elapsedMs={summaryTimer.ElapsedMilliseconds + pagesTimer.ElapsedMilliseconds}; allocatedBytes={allocatedAfter - allocatedBefore}; workingSetBeforeBytes={workingSetBefore}; workingSetAfterBytes={workingSetAfter}; peakWorkingSetBeforeBytes={peakWorkingSetBefore}; peakWorkingSetAfterBytes={peakWorkingSetAfter}; managedHeapBeforeBytes={managedHeapBefore}; managedHeapAfterBytes={managedHeapAfter}; scope=summary+first/last20pages+stale/foreign negatives only; excludes setup/500k insert/rollback");
        }
        finally
        {
            writer.ActiveCampaignWorkspaceTransaction = null;
            await tx.RollbackAsync(Ct);
            writer.ChangeTracker.Clear();
        }
        await using var independent = f.Open();
        Assert.False(await independent.Promotions.AnyAsync(x => x.CampaignId == f.CampaignId, Ct));
        Assert.False(await independent.Set<CampaignContractRevision>().AnyAsync(x => x.CampaignId == f.CampaignId, Ct));
    }

    [CampaignCustomerProviderFact]
    [Trait("Evidence", "PromotionPostgres")]
    public async Task Fifteen_thousand_selected_are_staged_paged_and_committed()
    {
        await ScaleAsync(15_000);
    }

    [CampaignCustomerProviderFact]
    [Trait("Evidence", "PromotionPostgres")]
    public async Task Five_hundred_thousand_selected_are_staged_paged_and_committed()
    {
        await ScaleAsync(500_000);
    }

    [CampaignCustomerProviderFact]
    [Trait("Evidence", "PromotionPostgres")]
    public async Task Large_sparse_selection_uses_one_promotion_reader_and_bounded_admission()
    {
        const int selected = 2_100;
        await using var f = await Fixture.CreateAsync(15_000);
        var s = await f.StartAsync();
        await f.Store.SelectAllMatchingAsync(f.Scope, f.Grant, s.SessionId, Guid.NewGuid(), 1, selected,
            Fingerprint, new(Fingerprint, f.Grant, f.Directory.Stream(selected, Ct)), Ct);
        var beforeReads = f.EffectiveReadCount;
        var beforeBatches = f.Directory.AdmissionBatchCalls;
        var beforeStream = f.Directory.MatchingStreamCalls;
        var saved = await f.Store.ConfirmAsync(f.Scope, f.Grant, s.SessionId, 2, Ct);
        Assert.Equal("confirmed", saved.State);
        Assert.Equal(beforeReads + 1, f.EffectiveReadCount);
        Assert.Equal(beforeBatches + 11, f.Directory.AdmissionBatchCalls);
        Assert.Equal(beforeStream, f.Directory.MatchingStreamCalls);
        Assert.Equal(selected, await f.CommittedCountAsync());
        output.WriteLine("Sparse selection: one Promotion reader, 11 bounded admission calls, exact committed count.");
    }

    private async Task ScaleAsync(int count)
    {
        await using var f = await Fixture.CreateAsync(count);
        var s = await f.StartAsync();
        var timer = Stopwatch.StartNew();
        var staged = await f.Store.SelectAllMatchingAsync(f.Scope, f.Grant, s.SessionId, Guid.NewGuid(), 1, count,
            Fingerprint, new(Fingerprint, f.Grant, f.Directory.Stream(count, Ct)), Ct);
        output.WriteLine($"Promotion-only synthetic directory: stage {count}: {timer.ElapsedMilliseconds} ms");
        Assert.Equal(count, staged.Session.MemberCount);
        Assert.Equal(0, await f.CommittedCountAsync());
        timer.Restart();
        var page = await f.Store.ReadSelectedAsync(f.Scope, f.Grant, s.SessionId, 2, new(1, 20, null, [], []), Ct);
        Assert.Equal(count, page.TotalCount);
        Assert.Equal(20, page.Rows.Count);
        Assert.All(page.Rows, row => Assert.True(row.IsSelected));
        Assert.Equal(Enumerable.Range(1, 20).Select(Id), page.Rows.Select(x => x.CustomerUserId));
        output.WriteLine($"Promotion-only synthetic directory: selected-page {count}: {timer.ElapsedMilliseconds} ms");
        var invalidPage = new GridQueryRequest(1, 21, null, [], []);
        await Assert.ThrowsAsync<ContractOperationException>(() => f.Store.ReadSelectedAsync(f.Scope, f.Grant, s.SessionId, 2, invalidPage, Ct));
        // A missing final identity must fail closed even in the large streaming path.
        if (count == 15_000)
        {
            f.Directory.DeniedUserId = Id(count);
            await Assert.ThrowsAsync<ContractOperationException>(() => f.Store.ConfirmAsync(f.Scope, f.Grant, s.SessionId, 2, Ct));
            Assert.Equal(0, await f.CommittedCountAsync());
            Assert.Equal(2L, (await f.Store.GetAsync(f.Scope, f.Grant, s.SessionId, Ct)).Revision);
            f.Directory.DeniedUserId = null;
        }
        var beforeStream = f.Directory.MatchingStreamCalls;
        var beforeBatches = f.Directory.AdmissionBatchCalls;
        var beforeReads = f.EffectiveReadCount;
        timer.Restart();
        var confirmed = await f.Store.ConfirmAsync(f.Scope, f.Grant, s.SessionId, 2, Ct);
        var confirmMs = timer.ElapsedMilliseconds;
        Assert.Equal("confirmed", confirmed.State);
        Assert.Equal(beforeStream + 1, f.Directory.MatchingStreamCalls);
        Assert.Equal(beforeBatches, f.Directory.AdmissionBatchCalls);
        Assert.Equal(beforeReads + 1, f.EffectiveReadCount);
        timer.Restart();
        Assert.Equal(count, await f.CommittedCountAsync());
        var rereadMs = timer.ElapsedMilliseconds;
        output.WriteLine($"Promotion-only synthetic directory: confirm {count}: {confirmMs} ms; independent count: {rereadMs} ms; effective SQL readers: 1; admission streams: 1; explicit admission batches: 0");
        var inspectStreams = f.Directory.MatchingStreamCalls;
        var inspectBatches = f.Directory.AdmissionBatchCalls;
        var committed = await f.Store.InspectCommittedSelectionAsync(f.Scope, f.Grant, "include", f.Criterion, Ct);
        Assert.Equal(count, committed.MemberCount);
        Assert.Equal(inspectStreams + 1, f.Directory.MatchingStreamCalls);
        Assert.Equal(inspectBatches, f.Directory.AdmissionBatchCalls);
        if (count == 15_000)
        {
            f.Directory.DeniedUserId = Id(count);
            await Assert.ThrowsAsync<ContractOperationException>(() =>
                f.Store.InspectCommittedSelectionAsync(f.Scope, f.Grant, "include", f.Criterion, Ct));
            Assert.Equal(count, await f.CommittedCountAsync());
            f.Directory.DeniedUserId = null;
            var reopened = await f.Store.BeginAsync(f.Scope, f.Grant, Guid.NewGuid(), "include", f.Criterion, 3, 2, Ct);
            var cleared = await f.Store.ClearAsync(f.Scope, f.Grant, reopened.SessionId, Guid.NewGuid(), 1, Ct);
            Assert.Equal(0, cleared.Session.MemberCount);
            f.Directory.DeniedUserId = Id(count);
            await Assert.ThrowsAsync<ContractOperationException>(() => f.Store.ConfirmAsync(f.Scope, f.Grant, reopened.SessionId, 2, Ct));
            Assert.Equal(count, await f.CommittedCountAsync());
            Assert.Equal(2L, (await f.Store.GetAsync(f.Scope, f.Grant, reopened.SessionId, Ct)).Revision);
            f.Directory.DeniedUserId = null;
            beforeStream = f.Directory.MatchingStreamCalls;
            beforeBatches = f.Directory.AdmissionBatchCalls;
            var saved = await f.Store.ConfirmAsync(f.Scope, f.Grant, reopened.SessionId, 2, Ct);
            Assert.Equal("confirmed", saved.State);
            Assert.Equal(beforeStream + 1, f.Directory.MatchingStreamCalls);
            Assert.Equal(beforeBatches, f.Directory.AdmissionBatchCalls);
            Assert.Equal(0, await f.CommittedCountAsync());
        }
        // These timings are not Order-provider plans, process peak memory, HTTP or browser measurements.
    }

    // Counts actual execution of the canonical effective-set SQL, not just logical method calls.
    private sealed class EffectiveReadCounter : DbCommandInterceptor
    {
        private readonly object gate = new();
        private int count;
        private bool measuring;
        private string phase = "idle";
        private List<(string Phase, bool Member, bool Bounded)> measured = [];
        public int Count => Volatile.Read(ref count);

        public void StartMeasuring()
        {
            lock (gate)
            {
                measured = [];
                phase = "read";
                measuring = true;
            }
        }

        public void SetPhase(string value)
        {
            lock (gate) phase = value;
        }

        public (int Total, int MemberCommands, int UnboundedMemberCommands, Dictionary<string, int> ByPhase) StopMeasuring()
        {
            lock (gate)
            {
                measuring = false;
                phase = "idle";
                var snapshot = measured.ToArray();
                return (snapshot.Length,
                    snapshot.Count(x => x.Member),
                    snapshot.Count(x => x.Member && !x.Bounded),
                    snapshot.GroupBy(x => x.Phase).ToDictionary(g => g.Key, g => g.Count()));
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            var text = command.CommandText;
            if (text.Contains("SELECT effective.customer_user_id", StringComparison.Ordinal))
                Interlocked.Increment(ref count);
            lock (gate)
            {
                if (measuring)
                {
                    var member = text.Contains("promotion_condition_members", StringComparison.OrdinalIgnoreCase);
                    var bounded = !member
                        || text.Contains("count(", StringComparison.OrdinalIgnoreCase)
                        || text.Contains("LIMIT", StringComparison.OrdinalIgnoreCase)
                        || text.Contains("EXISTS", StringComparison.OrdinalIgnoreCase);
                    measured.Add((phase, member, bounded));
                }
            }
            return new(result);
        }
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly DbContextOptions<PromotionDbContext> options;
        private readonly PromotionDbContext db;
        private readonly EffectiveReadCounter effectiveReads;
        public int EffectiveReadCount => effectiveReads.Count;
        public void StartMeasure() => effectiveReads.StartMeasuring();
        public void SetMeasurePhase(string phase) => effectiveReads.SetPhase(phase);
        public (int Total, int MemberCommands, int UnboundedMemberCommands, Dictionary<string, int> ByPhase) StopMeasure() =>
            effectiveReads.StopMeasuring();
        private readonly FixedClock clock = new(new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero));
        public Guid CampaignId { get; } = Guid.NewGuid();
        public Guid Criterion { get; } = Guid.NewGuid();
        public CampaignCustomerEditScope Scope { get; }
        public CampaignCustomerDirectoryGrant Grant { get; }
        public CampaignCustomerTreeDefinition Tree { get; }
        public ControlledDirectory Directory { get; }
        public CampaignCustomerEditStore Store { get; }

        private Fixture(DbContextOptions<PromotionDbContext> options, int count, EffectiveReadCounter effectiveReads)
        {
            this.options = options;
            this.effectiveReads = effectiveReads;
            db = Open();
            var actor = Guid.NewGuid();
            var seller = Guid.NewGuid();
            Scope = new(new(CampaignId, seller), actor);
            Grant = new(actor, CampaignId, seller, "IR");
            var include = Guid.NewGuid();
            var exclude = Guid.NewGuid();
            Tree = new("selected", [new(include, null, "include", 0, "group", "all"),
                new(exclude, null, "exclude", 0, "group", "any"), new(Criterion, include, "include", 0, "direct_customer", "in")]);
            Directory = new(count);
            Store = CreateStore(db);
        }

        public static async Task<Fixture> CreateAsync(int count)
        {
            var raw = Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_CONNECTION");
            var expectedDb = Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_DB");
            var expectedHost = Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_HOST");
            var expectedPort = Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_PORT");
            if (Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_OPT_IN") != "CONFIRMED_DEV"
                || string.IsNullOrWhiteSpace(raw) || string.IsNullOrWhiteSpace(expectedHost)
                || expectedDb is not ("tooba_alpha" or "tooba_marketplace") || !int.TryParse(expectedPort, out var port))
                throw new InvalidOperationException("Explicit existing DEV database preflight is required.");
            var cs = new NpgsqlConnectionStringBuilder(raw);
            if (cs.Database != expectedDb || cs.Host != expectedHost || cs.Port != port || cs.Host.Contains(','))
                throw new InvalidOperationException("Connection does not match the explicitly confirmed DEV database target.");
            var builder = new DbContextOptionsBuilder<PromotionDbContext>();
            ToobaNpgsql.ConfigureModuleContext(builder, cs.ConnectionString, PromotionDbContext.Schema, typeof(PromotionDbContext));
            var counter = new EffectiveReadCounter();
            builder.AddInterceptors(counter);
            await using (var probe = new PromotionDbContext(builder.Options))
            {
                Assert.Equal(expectedDb, await probe.Database.SqlQuery<string>($"""SELECT current_database()::text AS "Value" """).SingleAsync());
                var applied = await probe.Database.GetAppliedMigrationsAsync();
                Assert.Contains("20261206050000_CampaignCustomerTargetTree", applied);
            }
            var fixture = new Fixture(builder.Options, count, counter);
            try
            {
                fixture.db.Add(CommercialCampaign.CreateDraft(fixture.CampaignId, fixture.Grant.SellerPartyId,
                    "PROVIDER-TEST-" + fixture.CampaignId, fixture.clock.UtcNow, null, fixture.clock.UtcNow));
                await fixture.db.SaveChangesAsync();
                fixture.db.ChangeTracker.Clear();
                return fixture;
            }
            catch { await fixture.DisposeAsync(); throw; }
        }

        public PromotionDbContext Open() => new(options);
        public CampaignCustomerEditStore CreateStore(PromotionDbContext context, ICampaignCustomerMembershipAdmission? admission = null) =>
            new(context, clock, new TestGuard(), Directory, admission ?? new UnusedMembershipAdmission(),
                new FixedEdition(ToobaEdition.Marketplace), UnresolvedCommerce.Instance, UnresolvedStoreMarket.Instance);

        public async Task<CampaignCustomerEditSnapshot> StartAsync()
        {
            var tree = await Store.SaveTreeAsync(Scope, Grant, 1, Tree, Ct);
            return await Store.BeginAsync(Scope, Grant, Guid.NewGuid(), "include", Criterion, tree.CampaignRevision, 0, Ct);
        }

        public async Task<int> CommittedCountAsync()
        {
            await using var reader = Open();
            var id = CampaignId;
            return await reader.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value"
                FROM promotion.campaign_customer_selection_members m
                JOIN promotion.campaign_customer_selection_sets s ON s.selection_set_id=m.selection_set_id
                WHERE s.campaign_id={id}
                """).SingleAsync();
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var cleanup = Open();
                await using var tx = await cleanup.Database.BeginTransactionAsync();
                var id = CampaignId;
                // All deletes are scoped to the unique test-owned campaign; session/set FK cascades own their children.
                await cleanup.Set<CampaignCustomerEditSession>().Where(x => x.CampaignId == id).ExecuteDeleteAsync();
                await cleanup.Set<CampaignCustomerSelectionSet>().Where(x => x.CampaignId == id).ExecuteDeleteAsync();
                await cleanup.Set<CampaignCustomerTargetTree>().Where(x => x.CampaignId == id).ExecuteDeleteAsync();
                var revisionIds = await cleanup.Set<CampaignContractRevision>().Where(x => x.CampaignId == id)
                    .Select(x => x.RevisionId).ToArrayAsync();
                if (revisionIds.Length > 0)
                {
                    await cleanup.Set<CampaignGiftValuation>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignTierCap>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignBenefitTierComponent>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignBenefitTierGift>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignBenefitTier>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignBenefitCap>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignBenefitGiftItem>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignBenefitSetPriceTarget>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignBenefitCombinationItem>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignBenefitShippingMethod>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignFundingAllocation>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignFundingPlan>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignFunderLimit>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignLimits>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignBenefit>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                    await cleanup.Set<CampaignContractRevision>().Where(x => revisionIds.Contains(x.RevisionId)).ExecuteDeleteAsync();
                }
                await cleanup.Set<CommercialCampaign>().Where(x => x.CampaignId == id).ExecuteDeleteAsync();
                await tx.CommitAsync();
                Assert.False(await cleanup.Set<CommercialCampaign>().AnyAsync(x => x.CampaignId == id));
            }
            finally { await db.DisposeAsync(); }
        }
    }

    private sealed class TestGuard : IPromotionUseCaseGuard
    {
        public Task EnsureCanMutateAsync(CancellationToken cancellationToken)
        { cancellationToken.ThrowIfCancellationRequested(); return Task.CompletedTask; }
    }

    // This provider fixture targets selection sets only; typed trees must never reach admission here.
    private sealed class UnusedMembershipAdmission : ICampaignCustomerMembershipAdmission
    {
        public Task RequireAdmissibleTreeAsync(IReadOnlyList<CampaignCustomerTreeNode> nodes, string? market,
            Guid? sellerPartyId, ToobaEdition requestEdition, string? tenantId, CancellationToken token) =>
            throw new NotSupportedException("No typed criterion belongs to this fixture.");
    }

    private sealed class RecordingMembershipAdmission : ICampaignCustomerMembershipAdmission
    {
        public string? Market { get; private set; }
        public Task RequireAdmissibleTreeAsync(IReadOnlyList<CampaignCustomerTreeNode> nodes, string? market,
            Guid? sellerPartyId, ToobaEdition requestEdition, string? tenantId, CancellationToken token)
        {
            Market = market;
            Assert.Equal(ToobaEdition.Marketplace, requestEdition);
            Assert.NotNull(sellerPartyId);
            Assert.Contains(nodes, n => n.Kind == "membership_level");
            return Task.CompletedTask;
        }
    }

    private sealed class FixedEdition(ToobaEdition edition) : ICurrentEdition
    {
        public EditionContext? Current { get; } = new(edition, "test");
    }

    private sealed class UnresolvedCommerce : ICurrentCommerceContext
    {
        public static readonly UnresolvedCommerce Instance = new();
        public CommerceContext? Current => null;
    }

    private sealed class UnresolvedStoreMarket : ICurrentStoreCommerceContext
    {
        public static readonly UnresolvedStoreMarket Instance = new();
        public StoreCommerceContext? Current => null;
    }

    // Controlled Order contract only. No real customer records are read/written, and no Order provider PASS is claimed.
    private sealed class ControlledDirectory(int count) : IAdminCustomerSelectionSource
    {
        public bool Denied { get; set; }
        public int MatchingStreamCalls { get; private set; }
        public int AdmissionBatchCalls { get; private set; }
        public Guid? DeniedUserId { get; set; }
        private bool Admitted(Guid id) => !Denied && id != DeniedUserId && id.CompareTo(Id(1)) >= 0 && id.CompareTo(Id(count)) <= 0;
        public async IAsyncEnumerable<Guid> Stream(int size, [EnumeratorCancellation] CancellationToken token)
        {
            await Task.Yield();
            for (var i = 1; i <= size; i++) { token.ThrowIfCancellationRequested(); yield return Id(i); }
        }
        public IAsyncEnumerable<Guid> ReadMatchingCustomerUserIdsAsync(GridQueryRequest request, CancellationToken cancellationToken = default, AdminCustomerSelectionScope? scope = null)
        {
            MatchingStreamCalls++;
            return AllowedStream(cancellationToken);
        }
        private async IAsyncEnumerable<Guid> AllowedStream([EnumeratorCancellation] CancellationToken token)
        {
            await foreach (var id in Stream(count, token))
                if (Admitted(id)) yield return id;
        }
        public AdminCustomerMatchingQuery PrepareMatchingQuery(GridQueryRequest request, AdminCustomerSelectionScope? scope = null) => new(request, Fingerprint);
        public Task<int> CountMatchingAsync(GridQueryRequest request, CancellationToken cancellationToken, AdminCustomerSelectionScope? scope = null) => Task.FromResult(Denied ? 0 : count - (DeniedUserId.HasValue ? 1 : 0));
        public async IAsyncEnumerable<Guid> ReadMatchingSelectedUserIdsAsync(GridQueryRequest request, AdminCustomerSelectionScope scope, IAsyncEnumerable<Guid[]> selectedBatches, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var batch in selectedBatches.WithCancellation(cancellationToken))
            {
                Assert.InRange(batch.Length, 1, 200);
                foreach (var id in batch.Where(Admitted)) yield return id;
            }
        }
        public Task<GridPageResponse<AdminCustomerSelectionCandidate>> ReadCandidatePageAsync(GridQueryRequest request, AdminCustomerSelectionScope scope, CancellationToken cancellationToken) => throw new NotSupportedException("Not part of this controlled provider fixture.");
        public Task<IReadOnlyList<AdminCustomerSelectionCandidate>> ReadByUserIdsAsync(IReadOnlyCollection<Guid> customerUserIds, CancellationToken cancellationToken, AdminCustomerSelectionScope? scope = null)
        {
            Assert.InRange(customerUserIds.Count, 1, 20);
            return Task.FromResult<IReadOnlyList<AdminCustomerSelectionCandidate>>(customerUserIds.Where(Admitted).Select(id => new AdminCustomerSelectionCandidate(id, "fixture", null, 1, DateTimeOffset.UnixEpoch, "active")).ToArray());
        }
        public Task<IReadOnlyList<Guid>> ReadAdmittedUserIdsAsync(IReadOnlyCollection<Guid> customerUserIds, AdminCustomerSelectionScope scope, CancellationToken cancellationToken)
        {
            AdmissionBatchCalls++;
            Assert.InRange(customerUserIds.Count, 1, 200);
            return Task.FromResult<IReadOnlyList<Guid>>(customerUserIds.Where(Admitted).ToArray());
        }
    }
}

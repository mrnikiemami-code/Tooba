using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCompositionGateTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;
    private static readonly CampaignPolicyScope Scope = new("test-deployment", ToobaEdition.SingleStore,
        "tenant-a", Guid.NewGuid(), "IR");
    private static readonly Guid Campaign = Guid.NewGuid(), Revision = Guid.NewGuid();

    private static CampaignRewardWorkBudget Budget() => new(new(100_000, 1_000_000));

    private static CampaignCompositionRules Rules(IReadOnlyList<CampaignDiscountFamily>? order = null) =>
        new(CampaignCompetitionScope.CurrencyPartition, 2, CampaignCompositionObjective.MaximizeDirectPayableReduction,
            CampaignCompositionPriority.NoPriority, CampaignCompositionTie.BlockDifferentCommitments,
            CampaignPricePrecedence.SetPriceFirst, CampaignOverlapRule.DisallowSharedQuantity, 0,
            order ?? [CampaignDiscountFamily.Percentage, CampaignDiscountFamily.Fixed, CampaignDiscountFamily.Tier]);

    private static CampaignCompositionPolicySnapshot Policy(long version = 1, CampaignCompositionRules? rules = null) =>
        CampaignCompositionPolicySnapshotFactory.Create(version, Scope, "TEST-ONLY-APPROVAL", Start,
            Start.AddDays(1), rules ?? Rules(), Budget(), default);

    private static CampaignGateContext Context(CampaignCompositionPolicySnapshot? policy) =>
        new(Campaign, Revision, 7, Scope, policy?.Identity, Start.AddHours(1));

    private sealed class Verifier(string gateId, Func<CampaignGateEvidence, CampaignGateEvidence?>? edit = null)
        : ICampaignExecutionGateVerifier
    {
        public string GateId { get; } = gateId;
        public CampaignGateEvidence? Verify(CampaignGateContext context, CampaignCompositionPolicySnapshot policy, CancellationToken token)
        {
            var evidence = new CampaignGateEvidence(GateId, context.CampaignId, context.RevisionId,
                context.CommercialRevision, context.Scope, policy.Identity, "TEST-ONLY-PROOF",
                policy.EffectiveFrom, policy.EffectiveTo);
            return edit is null ? evidence : edit(evidence);
        }
    }

    [Fact]
    public void Frozen_owner_catalog_matches_s11_contract_and_local_proofs_stay_distinct()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? path = null;
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "opencode", "tasks",
                "TOOBA-PROMOTION-S11-OPERATIONAL-CLOSURE", "s11-contract.json");
            if (File.Exists(candidate)) { path = candidate; break; }
            dir = dir.Parent;
        }
        Assert.NotNull(path);
        using var document = JsonDocument.Parse(File.ReadAllText(path!));
        var expected = document.RootElement.GetProperty("ownerGates").EnumerateArray()
            .Select(x => x.GetProperty("id").GetString()!).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(16, expected.Length);
        Assert.Equal(expected, CampaignExecutionGateCatalog.OwnerGates);
        Assert.Empty(CampaignExecutionGateCatalog.LocalProofGates.Intersect(expected));
        Assert.Equal(4, CampaignExecutionGateCatalog.LocalProofGates.Count);
    }

    [Fact]
    public void No_policy_or_missing_verifiers_cannot_authorize_even_empty_requested_gates()
    {
        var policy = Policy();
        foreach (var current in new CampaignCompositionPolicySnapshot?[] { null, policy })
        {
            var report = CampaignExecutionGatePolicy.Evaluate(Context(current), current, [], [], Budget(), default);
            Assert.False(report.AllSatisfied);
            Assert.Equal(CampaignExecutionGateCatalog.AlwaysRequired, report.Decisions.Select(d => d.GateId));
            Assert.All(report.Decisions, d => Assert.Equal(CampaignGateStatus.Blocked, d.Status));
        }
    }

    [Fact]
    public void Gate_specific_fixture_requires_exact_scope_revision_policy_and_exclusive_validity()
    {
        var policy = Policy();
        var context = Context(policy);
        var verifiers = CampaignExecutionGateCatalog.AlwaysRequired.Select(id => new Verifier(id)).ToArray();
        Assert.True(CampaignExecutionGatePolicy.Evaluate(context, policy, [], verifiers, Budget(), default).AllSatisfied);
        foreach (var stale in new[] {
            context with { CurrentApprovedPolicy = Policy(2).Identity },
            context with { Scope = Scope with { TenantId = "tenant-b" } },
            context with { At = policy.EffectiveTo },
            context with { At = policy.EffectiveFrom.AddTicks(-10) },
            context with { RevisionId = Guid.Empty }
        })
            Assert.False(CampaignExecutionGatePolicy.Evaluate(stale, policy, [], verifiers, Budget(), default).AllSatisfied);

        var gate = CampaignExecutionGateCatalog.AlwaysRequired[0];
        foreach (var edit in new Func<CampaignGateEvidence, CampaignGateEvidence?>[] {
            e => null, e => e with { RevisionId = Guid.NewGuid() }, e => e with { CommercialRevision = 8 },
            e => e with { Scope = Scope with { StoreId = Guid.NewGuid() } },
            e => e with { Policy = Policy(2).Identity }, e => e with { GateId = "GATE-TAX-ORDERING" },
            e => e with { EffectiveTo = context.At }, e => e with { ProofReference = "" }
        })
        {
            var modified = verifiers.Skip(1).Append(new Verifier(gate, edit)).ToArray();
            var report = CampaignExecutionGatePolicy.Evaluate(context, policy, [], modified, Budget(), default);
            Assert.False(report.AllSatisfied);
            Assert.Equal(CampaignGateReason.MissingOrInvalidEvidence, report.Decisions.Single(x => x.GateId == gate).Reason);
        }
    }

    [Fact]
    public void Unknown_and_local_gate_cannot_be_satisfied_by_wildcard_or_duplicate_verifiers()
    {
        var policy = Policy();
        var verifiers = CampaignExecutionGateCatalog.AlwaysRequired.Select(id => new Verifier(id)).ToList();
        var local = CampaignExecutionGateCatalog.LocalProofGates[0];
        verifiers.Add(new Verifier("GATE-FUTURE"));
        verifiers.Add(new Verifier("*"));
        verifiers.Add(new Verifier(verifiers[0].GateId));
        var report = CampaignExecutionGatePolicy.Evaluate(Context(policy), policy, [local, "GATE-FUTURE"],
            verifiers, Budget(), default);
        Assert.False(report.AllSatisfied);
        Assert.Equal(CampaignGateReason.UnknownGate, report.Decisions.Single(x => x.GateId == "GATE-FUTURE").Reason);
        Assert.Equal(CampaignGateReason.MissingVerifier, report.Decisions.Single(x => x.GateId == local).Reason);
        Assert.Equal(CampaignGateReason.AmbiguousVerifier, report.Decisions.Single(x => x.GateId == verifiers[0].GateId).Reason);
    }

    [Fact]
    public void Policy_snapshot_freezes_order_and_fingerprint_binds_scope_revision_and_parameters()
    {
        var order = new List<CampaignDiscountFamily> { CampaignDiscountFamily.Percentage, CampaignDiscountFamily.Fixed, CampaignDiscountFamily.Tier };
        var policy = Policy(rules: Rules(order));
        var same = Policy();
        Assert.Equal(same.Fingerprint, policy.Fingerprint);
        order.Reverse();
        Assert.Equal(CampaignDiscountFamily.Percentage, policy.Rules.MerchandiseOrder[0]);
        Assert.NotEqual(policy.Fingerprint, Policy(rules: Rules(order)).Fingerprint);
        Assert.NotEqual(policy.Fingerprint, Policy(2).Fingerprint);
        Assert.NotEqual(policy.Fingerprint, Policy(rules: Rules() with { MaximumStack = 3 }).Fingerprint);
        Assert.Throws<ContractOperationException>(() => Policy(rules: Rules() with { Objective = CampaignCompositionObjective.Unspecified }));
        Assert.Throws<ContractOperationException>(() => Policy(rules: Rules([CampaignDiscountFamily.Fixed, CampaignDiscountFamily.Fixed, CampaignDiscountFamily.Tier])));
    }

    [Fact]
    public void Exhaustion_and_cancellation_do_not_return_partial_gate_or_policy_results()
    {
        var policy = Policy();
        Assert.Throws<CampaignRewardResourceLimitException>(() => CampaignExecutionGatePolicy.Evaluate(
            Context(policy), policy, [], [], new CampaignRewardWorkBudget(new(1, 100)), default));
        Assert.Throws<OperationCanceledException>(() => CampaignExecutionGatePolicy.Evaluate(
            Context(policy), policy, [], [], Budget(), new CancellationToken(true)));
        Assert.Throws<CampaignRewardResourceLimitException>(() => CampaignCompositionPolicySnapshotFactory.Create(
            1, Scope, "test", Start, Start.AddDays(1), Rules(), new CampaignRewardWorkBudget(new(100, 1)), default));
    }
}

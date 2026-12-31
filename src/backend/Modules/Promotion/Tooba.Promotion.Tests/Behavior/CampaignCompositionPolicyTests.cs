using System.Security.Cryptography;
using System.Text;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCompositionPolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch.AddHours(1);
    private static readonly CampaignPolicyScope Scope = new("test", ToobaEdition.Marketplace, null, Id(900), "IR");
    private static readonly string Baseline = new('a', 64);
    private static CampaignRewardWorkBudget Budget(long work = 100_000, long bytes = 1_000_000) => new(new(work, bytes));
    private static readonly Guid SellerA = Id(200), SellerB = Id(201);
    private static readonly CampaignCompositionResourceKey LineA = new(CampaignCompositionResourceKind.PaidLine, SellerA, Id(100));
    private static readonly CampaignCompositionResourceKey LineB = new(CampaignCompositionResourceKind.PaidLine, SellerB, Id(101));
    private static readonly CampaignCompositionResourceKey Package = new(CampaignCompositionResourceKind.PaidLine, SellerA, Id(102), Id(300), 2);
    private static readonly CampaignCompositionResourceKey Component = Package with
    { Kind = CampaignCompositionResourceKind.PaidBundleComponent, ComponentOfferId = Id(301) };
    private static readonly CampaignCompositionResourceKey Shipment = new(CampaignCompositionResourceKind.ShipmentGroup, SellerA, Id(103));
    private static readonly CampaignCompositionCapacityKey Stock = new(CampaignCompositionCapacityKind.OfferSupply, SellerA, Id(500));

    private sealed class Verifier(string gate) : ICampaignExecutionGateVerifier
    {
        public string GateId => gate;
        public CampaignGateEvidence? Verify(CampaignGateContext c, CampaignCompositionPolicySnapshot policy, CancellationToken token) =>
            new(gate, c.CampaignId, c.RevisionId, c.CommercialRevision, c.Scope, policy.Identity,
                "TEST-ONLY-PROOF", policy.EffectiveFrom, policy.EffectiveTo);
    }

    private sealed record Outcome(long Reduction, bool? HasGrant = null, string? Fingerprint = null,
        IReadOnlyList<CampaignCompositionAdditionalDemand>? Demands = null,
        CampaignCompositionAlternativeStatus Status = CampaignCompositionAlternativeStatus.Calculated);

    private sealed class Calculator(Func<IReadOnlyList<CampaignCompositionCandidate>, Outcome> calculate,
        Action<int, ICampaignCompositionWorkBudget>? step = null) : ICampaignCompositionRepricer
    {
        internal readonly List<string> Calls = [];
        public CampaignCompositionAlternative Reprice(CampaignCompositionAuthorityFacts authority,
            IReadOnlyList<CampaignCompositionCandidate> selected, CampaignCompositionCapacitySnapshot capacity,
            CampaignCompositionPolicySnapshot policy, ICampaignCompositionWorkBudget budget, CancellationToken token)
        {
            var identity = string.Join(",", selected.Select(c => c.Id.CampaignId.ToString("N")));
            Calls.Add(identity);
            step?.Invoke(Calls.Count, budget);
            var o = calculate(selected);
            var ids = selected.Select(c => c.Id).ToArray();
            if (o.Status != CampaignCompositionAlternativeStatus.Calculated)
                return new(o.Status, authority.BaselineFingerprint, policy.Identity, authority.Currency, ids);
            string fp = o.Fingerprint ?? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))).ToLowerInvariant();
            return new(o.Status, authority.BaselineFingerprint, policy.Identity, authority.Currency, ids,
                authority.OriginalDirectPayableMinor - o.Reduction, o.HasGrant ?? o.Reduction > 0, fp, o.Demands ?? []);
        }
    }

    private sealed class Fixture
    {
        internal CampaignCompositionPolicySnapshot Policy { get; }
        internal CampaignCompositionAuthorityFacts Authority { get; }
        internal CampaignCompositionCapacitySnapshot Capacity { get; }

        internal Fixture(int max = 2, CampaignCompositionObjective objective = CampaignCompositionObjective.MaximizeDirectPayableReduction,
            CampaignCompositionPriority priority = CampaignCompositionPriority.NoPriority)
        {
            Assert.True(CampaignRewardCurrency.TryCreate("IRR", 0, out var currency));
            Policy = CampaignCompositionPolicySnapshotFactory.Create(1, Scope, "TEST-ONLY-APPROVAL",
                At.AddHours(-1), At.AddHours(1),
                new(CampaignCompetitionScope.CurrencyPartition, max, objective,
                    priority, CampaignCompositionTie.BlockDifferentCommitments,
                    CampaignPricePrecedence.SetPriceFirst, CampaignOverlapRule.DisallowSharedQuantity, 0,
                    [CampaignDiscountFamily.Percentage, CampaignDiscountFamily.Fixed, CampaignDiscountFamily.Tier]), Budget(), default);
            Authority = new(true, Scope, Id(901), 7, currency, At, Baseline, 1000, Policy.Identity,
                [new(LineA, 0, 10, "fixture-line-a", []), new(LineB, 0, 10, "fixture-line-b", []),
                 new(Package, 0, 2, "fixture-bundle", []), new(Component, 0, 2, "fixture-component", []),
                 new(Shipment, 0, 1, "fixture-shipment", [LineA.SubjectId])]);
            Capacity = new(true, Baseline, currency, [new(Stock, 0, 5, 3, 1, "fixture-stock")]);
        }

        internal CampaignCompositionCandidate Candidate(int n, bool combinable = true,
            CampaignCompositionResourceKey? line = null, params CampaignCompositionExclusiveSlice[] claims)
        {
            line ??= LineA;
            var id = new CampaignCompositionCandidateId(Id(n), Id(400 + n));
            var context = new CampaignGateContext(id.CampaignId, id.RevisionId, 7, Scope, Policy.Identity, At);
            var gates = CampaignExecutionGatePolicy.Evaluate(context, Policy, [],
                CampaignExecutionGateCatalog.AlwaysRequired.Select(g => new Verifier(g)).ToArray(), Budget(), default);
            return new(id, 7, new string('b', 64), Authority.Currency, line.SellerId, combinable,
                [Id(600 + n), Id(700 + n)], [line.SubjectId], [line.SellerId], true, claims, [], gates);
        }

        internal CampaignCompositionResult Run(Calculator calculator, CampaignCompositionCandidate[] candidates,
            CampaignRewardWorkBudget? budget = null, CampaignCompositionCapacitySnapshot? capacity = null,
            CancellationToken token = default) => CampaignCompositionPolicy.Evaluate(new(true, candidates),
                Authority, capacity ?? Capacity, Policy, calculator, budget ?? Budget(), token);
    }

    private static Calculator Two() => new(cs => new(cs.Count == 2 ? 30 : cs[0].Id.CampaignId == Id(1) ? 20 : 25));

    [Theory]
    [InlineData(true, true, 30, 3)]
    [InlineData(true, false, 25, 2)]
    [InlineData(false, true, 25, 2)]
    [InlineData(false, false, 25, 2)]
    public void Mutual_permission_and_best_complete_repricing_not_independent_sum(bool a, bool b, int score, int visits)
    {
        var f = new Fixture();
        var first = f.Candidate(1, a);
        var second = f.Candidate(2, b, LineB); // distinct sellers are still in the same competition scope
        var c = Two();
        var result = f.Run(c, [first, second]);
        Assert.Equal(CampaignCompositionStatus.Evaluated, result.Status);
        Assert.Equal((long)score, result.Winner!.DirectReductionMinor);
        Assert.Equal(visits, c.Calls.Count);
        Assert.Equal(score == 30 ? 2 : 1, result.Winner.CandidateIds.Count);
        var shuffled = Two();
        var repeated = f.Run(shuffled, [second, first]);
        Assert.Equal(c.Calls, shuffled.Calls);
        Assert.Equal(result.Winner.CandidateIds.ToArray(), repeated.Winner!.CandidateIds.ToArray());
        Assert.Equal(result.Winner.CommitmentFingerprint, repeated.Winner.CommitmentFingerprint);
    }

    [Fact]
    public void Exact_half_open_slices_conflict_but_adjacent_slices_and_other_sellers_do_not()
    {
        var f = new Fixture();
        var a = f.Candidate(1, true, LineA, new CampaignCompositionExclusiveSlice(LineA, 0, 0, 2));
        var b = f.Candidate(2, true, LineA, new CampaignCompositionExclusiveSlice(LineA, 0, 1, 2));
        var c = Two();
        Assert.Equal(25L, f.Run(c, [a, b]).Winner!.DirectReductionMinor);
        Assert.Equal(2, c.Calls.Count);
        var adjacent = b with { InvariantClaims = [new(LineA, 0, 2, 2)] };
        Assert.Equal(30L, f.Run(Two(), [a, adjacent]).Winner!.DirectReductionMinor);
        var other = f.Candidate(2, true, LineB, new CampaignCompositionExclusiveSlice(LineB, 0, 0, 2));
        Assert.Equal(30L, f.Run(Two(), [a, other]).Winner!.DirectReductionMinor);
        // The same physical line cannot be declared under another seller or outside candidate scope.
        var foreign = other with { InvariantClaims = [new(LineA, 0, 0, 1)] };
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, f.Run(Two(), [a, foreign]).Status);
        var incompleteShipment = f.Candidate(2, true, Package, new CampaignCompositionExclusiveSlice(Shipment, 0, 0, 1));
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, f.Run(Two(), [incompleteShipment]).Status);
    }

    [Fact]
    public void Bundle_components_are_bound_to_their_exact_indivisible_paid_package_slice()
    {
        var f = new Fixture();
        var componentOnly = f.Candidate(1, true, Package, new CampaignCompositionExclusiveSlice(Component, 0, 0, 1));
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, f.Run(Two(), [componentOnly]).Status);
        var a = componentOnly with { InvariantClaims = [new(Component, 0, 0, 1), new(Package, 0, 0, 1)] };
        var b = f.Candidate(2, true, Package, new CampaignCompositionExclusiveSlice(Package, 0, 0, 1));
        Assert.Equal(25L, f.Run(Two(), [a, b]).Winner!.DirectReductionMinor);
        Assert.Equal(30L, f.Run(Two(), [a, b with { InvariantClaims = [new(Package, 0, 1, 1)] }]).Winner!.DirectReductionMinor);
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, f.Run(Two(),
            [a with { InvariantClaims = [new(Component with { BundleRevision = 3 }, 0, 0, 1), new(Package, 0, 0, 1)] }]).Status);
    }

    [Fact]
    public void Shared_stock_counts_paid_baseline_once_and_rejects_three_way_overflow()
    {
        var f = new Fixture(3);
        var candidates = new[] { f.Candidate(1), f.Candidate(2), f.Candidate(3) };
        int Weight(CampaignCompositionCandidate c) => c.Id.CampaignId == Id(1) ? 10 : c.Id.CampaignId == Id(2) ? 20 : 30;
        var calculator = new Calculator(cs => new(cs.Sum(Weight), Demands: cs.Select(_ =>
            new CampaignCompositionAdditionalDemand(Stock, 0, 1)).ToArray()));
        var result = f.Run(calculator, candidates);
        Assert.Equal(CampaignCompositionStatus.Evaluated, result.Status);
        Assert.Equal(50L, result.Winner!.DirectReductionMinor);
        Assert.Equal(2, result.Winner.CandidateIds.Count);
        Assert.Equal(2L, Assert.Single(result.Winner.AdditionalDemands).Units);
        Assert.Equal(7, calculator.Calls.Count);
        var missing = f.Capacity with { Entries = [] };
        var failed = f.Run(calculator, candidates, capacity: missing);
        Assert.Equal(CampaignCompositionReason.UnprovedCapacity, failed.Reason);
        Assert.Null(failed.Winner);
        var unknown = f.Capacity with { Entries = [f.Capacity.Entries[0] with { AvailableUnits = null }] };
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, f.Run(calculator, candidates, capacity: unknown).Status);
    }

    [Fact]
    public void Tie_is_not_guid_priority_and_zero_money_with_a_grant_is_not_an_automatic_winner()
    {
        var f = new Fixture(1);
        var candidates = new[] { f.Candidate(1), f.Candidate(2) };
        var tied = f.Run(new(_ => new(25)), candidates);
        Assert.Equal(CampaignCompositionStatus.PolicyBlocked, tied.Status);
        Assert.Equal(CampaignCompositionReason.DifferentCommitmentsTie, tied.Reason);
        Assert.Null(tied.Winner);
        // Only identical commitment material may deduplicate.
        var equal = f.Run(new(_ => new(25, Fingerprint: new string('c', 64))), candidates);
        Assert.Equal(CampaignCompositionStatus.Evaluated, equal.Status);
        Assert.Equal(25L, equal.Winner!.DirectReductionMinor);
        var sameHashDifferentDemand = f.Run(new(cs => new(25, Fingerprint: new string('c', 64),
            Demands: cs[0].Id.CampaignId == Id(1) ? [new(Stock, 0, 1)] : [])), candidates);
        Assert.Equal(CampaignCompositionReason.DifferentCommitmentsTie, sameHashDifferentDemand.Reason);
        Assert.Equal(CampaignCompositionReason.DifferentCommitmentsTie,
            f.Run(new(_ => new(0, HasGrant: true)), candidates).Reason);
        Assert.Equal(CampaignCompositionStatus.NoEligible, f.Run(new(_ => new(0)), candidates).Status);
        var higher = new Fixture(2);
        Assert.Equal(30L, higher.Run(new(cs => new(cs.Count == 1 ? 25 : 30)),
            [higher.Candidate(1), higher.Candidate(2)]).Winner!.DirectReductionMinor);
    }

    [Fact]
    public void Missing_policy_gate_or_proof_never_reprices_and_unknown_or_exhaustion_discards_prior_best()
    {
        var f = new Fixture();
        var a = f.Candidate(1);
        var b = f.Candidate(2);
        var calculator = Two();
        Assert.Equal(CampaignCompositionStatus.PolicyBlocked, CampaignCompositionPolicy.Evaluate(new(true, [a]),
            f.Authority, f.Capacity, null, calculator, Budget(), default).Status);
        Assert.Equal(CampaignCompositionReason.MissingOrStalePolicy, CampaignCompositionPolicy.Evaluate(new(true, [a]),
            f.Authority with { EvaluatedAt = f.Policy.EffectiveTo }, f.Capacity, f.Policy, calculator, Budget(), default).Reason);
        Assert.Equal(CampaignCompositionReason.MissingGateEvidence, f.Run(calculator, [a with { Gates = null }]).Reason);
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, f.Run(calculator, [a, a]).Status);
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, f.Run(calculator, [a with { InvariantClaimsComplete = false }]).Status);
        Assert.Empty(calculator.Calls);
        var incomplete = f.Run(new(cs => cs.Count == 1 ? new(20) : new(0, Status: CampaignCompositionAlternativeStatus.Unknown)), [a, b]);
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, incomplete.Status);
        Assert.Null(incomplete.Winner);
        var exhausting = new Calculator(_ => new(20), (n, budget) => { if (n == 2) budget.ChargeWork(long.MaxValue); });
        var exhausted = f.Run(exhausting, [a, b]);
        Assert.Equal(2, exhausting.Calls.Count);
        Assert.Equal(CampaignCompositionStatus.ResourceLimit, exhausted.Status);
        Assert.Null(exhausted.Winner);
        Assert.Null(f.Run(Two(), [a, b], Budget(1)).Winner);
        Assert.Equal(CampaignCompositionStatus.ResourceLimit, f.Run(Two(), [a, b], Budget(bytes: 1)).Status);
        using var cancellation = new CancellationTokenSource();
        var cancelling = new Calculator(_ => new(20), (_, _) => cancellation.Cancel());
        Assert.ThrowsAny<OperationCanceledException>(() => f.Run(cancelling, [a, b], token: cancellation.Token));
    }

    [Fact]
    public void Bounded_DFS_matches_small_exhaustive_oracle_and_is_order_independent()
    {
        var f = new Fixture(3);
        var candidates = Enumerable.Range(1, 6).Select(n => f.Candidate(n, n != 5, LineA,
            new CampaignCompositionExclusiveSlice(LineA, 0, n % 3, 1))).ToArray();
        var scores = candidates.Select((c, i) => (c.Id.CampaignId, Score: 1L << i)).ToDictionary(x => x.CampaignId, x => x.Score);
        var expected = new HashSet<string>(StringComparer.Ordinal);
        long best = 0;
        for (var mask = 1; mask < 1 << candidates.Length; mask++)
        {
            var rows = candidates.Where((_, i) => (mask & (1 << i)) != 0).ToArray();
            if (rows.Length > 3 || (rows.Length > 1 && rows.Any(c => !c.CombinableWithCampaigns))
                || rows.Select(c => c.InvariantClaims[0].OffsetScaled).Distinct().Count() != rows.Length) continue;
            expected.Add(string.Join(",", rows.Select(c => c.Id.CampaignId.ToString("N"))));
            best = Math.Max(best, rows.Sum(c => scores[c.Id.CampaignId]));
        }
        var calc = new Calculator(cs => new(cs.Sum(c => scores[c.Id.CampaignId])));
        var result = f.Run(calc, candidates.Reverse().ToArray());
        Assert.Equal(CampaignCompositionStatus.Evaluated, result.Status);
        Assert.Equal(best, result.Winner!.DirectReductionMinor);
        Assert.Equal(expected.Count, calc.Calls.Count);
        Assert.True(expected.SetEquals(calc.Calls));
    }

    [Fact]
    public void First_uses_approved_rank_not_id_or_best_score_and_stops_after_first_proved_grant()
    {
        var f = new Fixture(1, CampaignCompositionObjective.FirstEligibleByApprovedOrder, CampaignCompositionPriority.ExplicitOwnerOrder);
        CampaignCompositionCandidate Rank(CampaignCompositionCandidate c, int rank) => c with { SelectionOrder = new(c.Id,
            c.CommercialRevision, rank, 1, "TEST-ONLY-ORDER", Scope, f.Policy.Identity, At.AddMinutes(-1), At.AddMinutes(1)) };
        var first = Rank(f.Candidate(2), 1);
        var next = Rank(f.Candidate(1), 2);
        var c = new Calculator(cs => new(cs[0].Id == first.Id ? 20L : 90L));
        var result = f.Run(c, [next, first]);
        Assert.Equal(CampaignCompositionReason.FirstEligible, result.Reason);
        Assert.Equal(first.Id, Assert.Single(result.Winner!.CandidateIds));
        Assert.Equal(20L, result.Winner.DirectReductionMinor);
        Assert.Single(c.Calls);

        var zero = f.Run(new(cs => new(cs[0].Id == first.Id ? 0L : 90L)), [first, next]);
        Assert.Equal(next.Id, Assert.Single(zero.Winner!.CandidateIds));
        var capacity = f.Run(new(cs => new(20, Demands: cs[0].Id == first.Id ? [new(Stock, 0, 3)] : [])), [first, next]);
        Assert.Equal(next.Id, Assert.Single(capacity.Winner!.CandidateIds));
        var unknown = new Calculator(_ => new(0, Status: CampaignCompositionAlternativeStatus.Unknown));
        Assert.Null(f.Run(unknown, [first, next]).Winner);
        Assert.Single(unknown.Calls);
        Assert.Null(f.Run(Two(), [first, next with { SelectionOrder = next.SelectionOrder! with { Rank = 1 } }]).Winner);
        Assert.Null(f.Run(Two(), [first, next with { SelectionOrder = null }]).Winner);
        Assert.Null(f.Run(Two(), [first, next with { SelectionOrder = first.SelectionOrder }]).Winner);
        Assert.Null(f.Run(Two(), [first, next with { SelectionOrder = next.SelectionOrder! with { ValidUntil = At } }]).Winner);

        var forty = Enumerable.Range(1, 40).Select(i => Rank(f.Candidate(i), 41 - i)).ToArray();
        var one = new Calculator(_ => new(1));
        Assert.Equal(Id(40), Assert.Single(f.Run(one, forty).Winner!.CandidateIds).CampaignId);
        Assert.Single(one.Calls);
    }

    [Fact]
    public void Best_singleton_can_use_approved_priority_only_for_equal_positive_score()
    {
        var f = new Fixture(1, priority: CampaignCompositionPriority.ExplicitOwnerOrder);
        CampaignCompositionCandidate Rank(CampaignCompositionCandidate c, int rank) => c with { SelectionOrder = new(c.Id,
            c.CommercialRevision, rank, 1, "TEST-ONLY-ORDER", Scope, f.Policy.Identity, At.AddMinutes(-1), At.AddMinutes(1)) };
        var a = Rank(f.Candidate(2), 1); var b = Rank(f.Candidate(1), 2);
        Assert.Equal(a.Id, Assert.Single(f.Run(new(_ => new(25)), [b, a]).Winner!.CandidateIds));
        Assert.Equal(b.Id, Assert.Single(f.Run(new(cs => new(cs[0].Id == b.Id ? 26 : 25)), [a, b]).Winner!.CandidateIds));
        Assert.Null(f.Run(new(_ => new(0, HasGrant: true)), [a, b]).Winner);
        Assert.NotEqual(f.Policy.Identity, new Fixture(1).Policy.Identity);
    }
}

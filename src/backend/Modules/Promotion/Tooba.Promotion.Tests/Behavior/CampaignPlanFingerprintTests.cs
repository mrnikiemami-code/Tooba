using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignPlanFingerprintTests
{
    private static readonly string Hash = new('a', 64);
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;
    private static readonly DateTimeOffset End = Start.AddHours(1);

    private static CampaignRewardWorkBudget Budget() => new(new(100_000, 1_000_000));

    private static CampaignPlanMaterial Fixture()
    {
        var scope = new CampaignPolicyScope("fixture", ToobaEdition.SingleStore, "tenant-a", Guid.NewGuid(), "IR");
        var policy = new CampaignPolicyIdentity(1, Hash);
        var header = new CampaignPlanHeader(scope, new(Guid.NewGuid(), Guid.NewGuid(), null),
            Guid.NewGuid(), 3, Guid.NewGuid(), Guid.NewGuid(), "IRR", 0, policy, 7, Start, End);
        var revision = new CampaignPlanRevision(Guid.NewGuid(), Guid.NewGuid(), 4, Guid.NewGuid(), Guid.NewGuid(), 1,
            Hash, Hash, null, 1, 2, true);
        var seller = Guid.NewGuid();
        var line = new CampaignPlanPaidLine(Guid.NewGuid(), seller, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            null, null, null, 1.25m, 2, Guid.NewGuid(), "pricing", "price-v1", Start, End, null, 100, 125);
        var second = line with { LineId = Guid.NewGuid(), OfferId = Guid.NewGuid(), PriceId = Guid.NewGuid() };
        var benefit = Guid.NewGuid();
        var allocation = new CampaignPlanAllocation(revision.RevisionId, benefit, Guid.NewGuid(),
            CampaignPlanDimension.Merchandise, seller, line.LineId, null, null, 1.25m, 2, 125, 25, 100);
        var next = allocation with { AllocationId = Guid.NewGuid(), LineId = second.LineId };
        var funding = new CampaignPlanFunding(revision.RevisionId, benefit, Guid.NewGuid(), Guid.NewGuid(), 0,
            CampaignPlanDimension.Merchandise, "seller", seller, seller, null, 10000, 50, 0, 1, "reversal-v1");
        return new(header,
            [new("pricing", "one", "v1", Start, End), new("catalog", "two", "v2", Start, End)],
            [line, second], [revision], [new(revision.RevisionId, seller, "selling", "consent-v1", Hash, Start, End)],
            [new(Guid.NewGuid(), seller, 1, "method", 10, [line.LineId, second.LineId])], Guid.NewGuid(), null, [],
            [allocation, next], [funding], [new("budget-a", 1, 100, 50), new("budget-b", 1, 100, 0)],
            CampaignExecutionGateCatalog.AlwaysRequired.Select(g => new CampaignGateDecision(g,
                CampaignGateStatus.SatisfiedByApprovedEvidence, CampaignGateReason.Verified, revision.CampaignId,
                revision.RevisionId, revision.CommercialRevision, scope, policy, "TEST-ONLY-PROOF", Start, End)).ToArray(),
            200, 10, 0, 0);
    }

    private static CampaignPlanHashes HashPlan(CampaignPlanMaterial m) =>
        CampaignPlanFingerprint.Compute(m, Budget(), default);

    [Fact]
    public void Unordered_facts_have_stable_hash_but_allocation_order_is_material()
    {
        var material = Fixture();
        var baseline = HashPlan(material);
        var shuffled = material with
        {
            Sources = material.Sources.Reverse().ToArray(),
            PaidLines = material.PaidLines.Reverse().ToArray(),
            Capacity = material.Capacity.Reverse().ToArray(),
            Gates = material.Gates.Reverse().ToArray(),
            Shipping = [material.Shipping[0] with { LineIds = material.Shipping[0].LineIds.Reverse().ToArray() }]
        };
        Assert.Equal(baseline, HashPlan(shuffled));
        var reversed = HashPlan(material with { Allocations = material.Allocations.Reverse().ToArray() });
        Assert.Equal(baseline.PlanId, reversed.PlanId);
        Assert.NotEqual(baseline.PlanFingerprint, reversed.PlanFingerprint);
        Assert.NotEqual(baseline.PlanId, baseline.PlanFingerprint);
    }

    [Fact]
    public void Quantity_price_seller_consent_funding_capacity_and_null_are_all_bound()
    {
        var m = Fixture();
        var baseline = HashPlan(m);
        var a = m.PaidLines[0];
        foreach (var variation in new[]
        {
            m with { PaidLines = [a with { Quantity = 1.26m }, m.PaidLines[1]] },
            m with { PaidLines = [a with { PriceId = Guid.NewGuid() }, m.PaidLines[1]] },
            m with { PaidLines = [a with { SellerId = Guid.NewGuid() }, m.PaidLines[1]] },
            m with { Consents = [m.Consents[0] with { ProofReference = "consent-v2" }] },
            m with { Funding = [m.Funding[0] with { Minor = 49 }] },
            m with { Capacity = [m.Capacity[0] with { Version = 2 }, m.Capacity[1]] },
            m with { Sources = [m.Sources[0] with { Version = "v3" }, m.Sources[1]] },
            m with { PaymentMethodId = Guid.NewGuid() }
        })
        {
            var changed = HashPlan(variation);
            Assert.Equal(baseline.PlanId, changed.PlanId);
            Assert.NotEqual(baseline.PlanFingerprint, changed.PlanFingerprint);
        }
        var zero = HashPlan(m with { Allocations = [m.Allocations[0] with { Original = 0 }, m.Allocations[1]] });
        var unknown = HashPlan(m with { Allocations = [m.Allocations[0] with { Original = null }, m.Allocations[1]] });
        Assert.NotEqual(zero.PlanFingerprint, unknown.PlanFingerprint);
    }

    [Fact]
    public void Tenant_scope_actor_and_fixed_accepted_window_are_bound()
    {
        var m = Fixture();
        var baseline = HashPlan(m);
        var scope = m.Header.Scope with { TenantId = "tenant-b" };
        var differentScope = m with { Header = m.Header with { Scope = scope },
            Gates = m.Gates.Select(g => g with { Scope = scope }).ToArray() };
        Assert.NotEqual(baseline.PlanFingerprint, HashPlan(differentScope).PlanFingerprint);
        Assert.NotEqual(baseline.PlanId, HashPlan(m with { Header = m.Header with
            { Subject = m.Header.Subject with { ActorUserId = Guid.NewGuid() } } }).PlanId);
        Assert.NotEqual(baseline.PlanFingerprint, HashPlan(m with { Header = m.Header with
            { AcceptedUntil = End.AddMinutes(-1) } }).PlanFingerprint);
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa-IR");
            Assert.Equal(baseline, HashPlan(m));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void Duplicate_rows_unproved_gates_and_inexact_quantities_do_not_produce_plan_hash()
    {
        var m = Fixture();
        foreach (var invalid in new[]
        {
            m with { PaidLines = [m.PaidLines[0], m.PaidLines[0]] },
            m with { Sources = [m.Sources[0], m.Sources[0]] },
            m with { Gates = m.Gates.Skip(1).ToArray() },
            m with { Gates = [m.Gates[0] with { Status = CampaignGateStatus.Blocked }, .. m.Gates.Skip(1)] },
            m with { PaidLines = [m.PaidLines[0] with { Quantity = 1.251m }, m.PaidLines[1]] },
            m with { Header = m.Header with { AcceptedUntil = End.AddTicks(1) } }
        })
            Assert.Throws<ContractOperationException>(() => HashPlan(invalid));
        Assert.Throws<CampaignRewardResourceLimitException>(() => CampaignPlanFingerprint.Compute(m,
            new CampaignRewardWorkBudget(new(100_000, 10)), default));
    }

    [Fact]
    public void Intent_hash_binds_operation_type_and_normalized_payload_but_not_retry_key_or_guest_secret()
    {
        var m = Fixture();
        var h = m.Header;
        CheckoutGiftSelection Gift() =>
            new(Guid.NewGuid(), Guid.NewGuid(), Hash, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var request = new ReservePromotionClaimRequest(Guid.NewGuid(), Guid.NewGuid(), h.CheckoutId, h.OrderIntentId,
            h.CartId, h.CartVersion, 1, HashPlan(m).PlanFingerprint, h.Policy.Version,
            new(new("IRR", Guid.NewGuid()), 1, [Gift(), Gift()], Guid.NewGuid()), "first-secret");
        string Reserve(ReservePromotionClaimRequest r) =>
            CampaignClaimIntentHash.Reserve(h.Scope, "fixture-checkout", h.Subject, r, Budget(), default);
        var original = Reserve(request);
        Assert.Equal(original, Reserve(request with { OperationId = Guid.NewGuid(), GuestSecret = "replacement-secret",
            Selections = request.Selections with { Gifts = request.Selections.Gifts.Reverse().ToArray() } }));
        Assert.NotEqual(original, Reserve(request with { CartVersion = 4 }));
        Assert.NotEqual(original, Reserve(request with { Selections = request.Selections with { ProtectedCouponReference = null } }));
        var commit = new CommitPromotionClaimRequest(request.OperationId, request.ClaimId, h.CheckoutId, 1,
            h.OrderIntentId, Guid.NewGuid(), Guid.NewGuid());
        string Commit(CommitPromotionClaimRequest r) =>
            CampaignClaimIntentHash.Commit(h.Scope, "fixture-order", h.Subject, r, Budget(), default);
        Assert.Equal(Commit(commit), Commit(commit with { OperationId = Guid.NewGuid() }));
        Assert.NotEqual(Commit(commit), Commit(commit with { ExpectedClaimVersion = 2 }));
        var release = new ReleasePromotionClaimRequest(commit.OperationId, commit.ClaimId, commit.CheckoutId,
            1, commit.OrderIntentId, commit.OrderId, commit.FinalOrderEventId, PromotionClaimReleaseReason.CheckoutCancelled);
        Assert.NotEqual(Commit(commit), CampaignClaimIntentHash.Release(h.Scope, "fixture-order", h.Subject, release, Budget(), default));
    }

    [Fact]
    public void Canonical_writer_stack_and_pooled_utf8_paths_preserve_v1_bytes()
    {
        const string domain = "canonical-fixture";
        var large = new string('ش', 300);
        using var writer = new CampaignCanonicalWriter(domain, Budget(), default);
        writer.Text("a"); writer.Text(large); writer.Number(42); writer.Text(null); writer.Flag(true);
        var encoded = "S17:canonical-fixture\nI1\nS1:a\nS600:" + large + "\nI42\nN\nB1\n";
        var expected = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(encoded))).ToLowerInvariant();
        Assert.Equal(expected, writer.Complete());
    }
}

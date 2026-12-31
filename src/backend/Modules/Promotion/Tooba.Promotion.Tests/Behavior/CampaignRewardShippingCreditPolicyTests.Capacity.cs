using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    private static CampaignSelectedCapacityBinding Bucket(ShippingFixture f, CampaignSelectedMovementIdentity identity,
        string key, long? limit, int scale = 0, DateTimeOffset? windowEnd = null, CampaignCapacityCalendarApproval? calendar = null)
    {
        var c = f.Source.Candidate;
        return new(identity, c.Id, c.CommercialRevision, c.TermsFingerprint, f.Source.PayloadHash!,
            c.Gates!.Decisions.Single(g => g.GateId == "GATE-BUDGET-FUNDING-RESIDUAL-REFUND").ProofReference!,
            CampaignCapacityBucketKey.Create(identity)!, scale, limit.HasValue ? "limited" : "unlimited", limit, 7,
            "TEST-ONLY-CAPACITY-" + key, windowEnd, calendar);
    }

    private static CampaignSelectedCapacityOwnerEvidence CapacityOwner(ShippingFixture f,
        CampaignSelectedCapacityBinding[] bindings, Guid? customer = null) =>
        new(true, f.Basis.Scope, f.Basis.CartId, f.Basis.CartVersion, f.Basis.EvaluatedAt, f.Basis.Money.Currency,
            f.Authority.BaselineFingerprint, f.Policy.Identity, 1, customer, customer.HasValue ? "TEST-ONLY-CUSTOMER" : null, bindings);

    private static CampaignCompositionCapacityEntry CapacityEntry(CampaignSelectedCapacityBinding b, long available) =>
        new(new(CampaignCompositionCapacityKind.ClaimBucket, BucketKey: b.BucketKey), b.Scale, available, 0,
            b.OwnerVersion, b.ProofReference);

    private static CampaignCompositionCapacitySnapshot CapacitySnapshot(ShippingFixture f, params CampaignCompositionCapacityEntry[] entries) =>
        new(true, f.Authority.BaselineFingerprint, f.Basis.Money.Currency, entries);

    private static CampaignSelectedCapacityPhaseResult Capacity(ShippingFixture f, CampaignSelectedFundingOwnerEvidence proof,
        CampaignSelectedCapacityOwnerEvidence? owner, CampaignCompositionCapacitySnapshot? capacity,
        params CampaignSelectedDeferredOwnerEvidence[] deferred) =>
        CampaignSelectedCapacityPhase.Calculate(f.Basis, f.Authority, [f.Source], f.Policy, [], f.Evidence,
            deferred, [proof], capacity, owner, StageBudget(), default);

    [Fact]
    public void Selected_capacity_uses_combined_final_cost_once_and_enforces_live_remaining_not_static_cap()
    {
        var cash = Benefit("percentage_off") with { BenefitId = Id(801), PercentageBps = 1000 };
        var credit = Credit() with { BenefitId = Id(802) };
        var (stage, deferred) = Deferred(Stage([Shipping("percentage"), cash, credit]));
        var (f, proof) = Fund(stage, budgetCap: 2000000, sellerCap: 2000000);
        var id = f.Source.Candidate.Id.CampaignId;
        var budget = Bucket(f, new(CampaignSelectedMovementKind.LifetimeBudget, id, "IRR"), "budget", 2000000);
        var order = Bucket(f, new(CampaignSelectedMovementKind.OrderCount, id), "order", null);
        var seller = Bucket(f, new(CampaignSelectedMovementKind.FunderCost, id, "IRR", "seller", Seller), "seller", 1500000);
        var owner = CapacityOwner(f, [seller, budget, order]);
        var snapshot = CapacitySnapshot(f, CapacityEntry(budget, 1200000), CapacityEntry(seller, 1100000));
        var result = Capacity(f, proof, owner, snapshot, deferred);
        Assert.Equal(CampaignSelectedCapacityPhaseStatus.Prepared, result.Status);
        var p = result.Preview!;
        Assert.True(p.HasGrant);
        Assert.Equal(3, p.Movements.Count);
        Assert.Equal(2, p.AdditionalDemands.Count);
        Assert.All(p.AdditionalDemands, d => Assert.Equal(1100000L, d.Units));
        var orderMovement = p.Movements.Single(m => m.Binding.Identity.Kind == CampaignSelectedMovementKind.OrderCount);
        Assert.Equal(1L, orderMovement.Units);
        Assert.Null(orderMovement.AvailableUnits);
        Assert.Equal("unlimited", orderMovement.Binding.LimitMode);
        var reversed = Capacity(f, proof, owner with { Bindings = [order, budget, seller] },
            CapacitySnapshot(f, CapacityEntry(seller, 1100000), CapacityEntry(budget, 1200000)), deferred).Preview!;
        Assert.Equal(p.AdditionalDemands.ToArray(), reversed.AdditionalDemands.ToArray());
        Assert.Equal(p.Movements.ToArray(), reversed.Movements.ToArray());
        Assert.Equal(CampaignSelectedCapacityPhaseReason.CapacityExceeded, Capacity(f, proof, owner,
            CapacitySnapshot(f, CapacityEntry(budget, 1099999), CapacityEntry(seller, 1100000)), deferred).Reason);
        Assert.Equal(CampaignSelectedCapacityPhaseReason.CapacityExceeded, Capacity(f, proof, owner,
            CapacitySnapshot(f, CapacityEntry(budget, 1200000), CapacityEntry(seller, 1099999)), deferred).Reason);
        foreach (var bad in new[]
        {
            owner with { Bindings = [budget, order] },
            owner with { Bindings = [budget, order, seller with { BucketKey = budget.BucketKey }] },
            owner with { Bindings = [budget, order, seller with { OwnerVersion = 8 }] },
            owner with { Bindings = [budget, order, seller with { GateProofReference = "STALE" }] },
            owner with { Bindings = [budget, order, seller with { PayloadHash = Fingerprint }] },
            owner with { Bindings = [budget, order, seller with { LimitMode = "unlimited", EffectiveLimitUnits = null }] },
            owner with { BaselineFingerprint = Fingerprint }
        }) Assert.Null(Capacity(f, proof, bad, snapshot, deferred).Preview);
        Assert.Null(Capacity(f, proof, owner, CapacitySnapshot(f, CapacityEntry(budget, 1200000),
            CapacityEntry(seller, 1100000) with { BaselineDemand = 1 }), deferred).Preview);
    }

    [Fact]
    public void Selected_capacity_customer_window_requires_known_customer_and_half_open_owner_window()
    {
        var (f, proof) = Fund(Stage([Shipping("percentage")]));
        var terms = f.Source.Terms;
        f = f with { Source = f.Source with { Terms = terms with { Document = terms.Document with
        {
            Limits = terms.Document.Limits! with { MaxCampaignOrders = 2, MaxUsesPerCustomer = 1, PerCustomerPeriod = "day" }
        } } } };
        var id = f.Source.Candidate.Id.CampaignId;
        var customer = Id(19001);
        var budget = Bucket(f, new(CampaignSelectedMovementKind.LifetimeBudget, id, "IRR"), "budget", null);
        var order = Bucket(f, new(CampaignSelectedMovementKind.OrderCount, id), "order", 2);
        var funder = Bucket(f, new(CampaignSelectedMovementKind.FunderCost, id, "IRR", "seller", Seller), "seller", null);
        var calendar = new CampaignCapacityCalendarApproval(f.Basis.Scope, f.Policy.Identity, id, "day", 1,
            "TEST-ONLY-CALENDAR", At.AddDays(-1), At.AddDays(2), CampaignCapacityCalendar.Gregorian,
            TimeZoneInfo.Utc, "TEST-ONLY-UTC-RULES", null);
        var count = Bucket(f, new(CampaignSelectedMovementKind.CustomerCount, id, CustomerId: customer,
            Period: "day", WindowStart: At), "customer-day", 1, windowEnd: At.AddDays(1), calendar: calendar);
        var owner = CapacityOwner(f, [budget, order, funder, count], customer);
        var snapshot = CapacitySnapshot(f, CapacityEntry(order, 1), CapacityEntry(count, 1));
        var p = Capacity(f, proof, owner, snapshot).Preview!;
        Assert.Equal(4, p.Movements.Count);
        Assert.All(p.AdditionalDemands, demand => Assert.Equal(1L, demand.Units));
        Assert.Equal(CampaignSelectedCapacityPhaseReason.CustomerWindowUnproved,
            Capacity(f, proof, owner with { CustomerId = null, CustomerProofReference = null }, snapshot).Reason);
        Assert.Equal(CampaignSelectedCapacityPhaseReason.CustomerWindowUnproved,
            Capacity(f, proof, owner with { Bindings = [budget, order, funder, count with { WindowEnd = At }] }, snapshot).Reason);
        Assert.Equal(CampaignSelectedCapacityPhaseReason.CustomerWindowUnproved,
            Capacity(f, proof, owner with { Bindings = [budget, order, funder, count with { Calendar = null }] }, snapshot).Reason);
        Assert.Equal(CampaignSelectedCapacityPhaseReason.CustomerWindowUnproved,
            Capacity(f, proof, owner with { Bindings = [budget, order, funder, count with { WindowEnd = At.AddHours(23) }] }, snapshot).Reason);
        Assert.Equal(CampaignSelectedCapacityPhaseReason.CapacityExceeded,
            Capacity(f, proof, owner, CapacitySnapshot(f, CapacityEntry(order, 1), CapacityEntry(count, 0))).Reason);
        Assert.Equal(CampaignSelectedCapacityPhaseReason.CapacityExceeded,
            Capacity(f, proof, owner, CapacitySnapshot(f, CapacityEntry(order, 0), CapacityEntry(count, 1))).Reason);
    }

    [Fact]
    public void Selected_capacity_zero_award_creates_no_counter_and_requires_no_fake_bucket()
    {
        var (f, proof) = Fund(Stage([Shipping("free", cap: 0)]));
        var owner = CapacityOwner(f, []);
        var snapshot = CapacitySnapshot(f);
        var p = Capacity(f, proof, owner, snapshot).Preview!;
        Assert.False(p.HasGrant);
        Assert.Empty(p.Movements);
        Assert.Empty(p.AdditionalDemands);
        var order = Bucket(f, new(CampaignSelectedMovementKind.OrderCount, f.Source.Candidate.Id.CampaignId), "order", null);
        Assert.Null(Capacity(f, proof, owner with { Bindings = [order] }, snapshot).Preview);
        Assert.Null(Capacity(f, proof, null, snapshot).Preview);
        Assert.Null(Capacity(f, proof, owner, null).Preview);
    }
}

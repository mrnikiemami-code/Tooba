using System.Numerics;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Stable allocation identity with exact weight and accounting capacity.</summary>
public readonly record struct CampaignRewardAllocationInput(Guid Id, long CapacityMinor, CampaignRewardFraction Weight);
/// <summary>Actual apportioned minor amount for the stable identity.</summary>
public readonly record struct CampaignRewardAllocation(Guid Id, long Minor);
/// <summary>Frozen allocation identity, canonical order and basis-point share.</summary>
public readonly record struct CampaignRewardFundingShare(Guid AllocationId, int AllocationOrder, int ShareBps);

/// <summary>Pure monetary apportionment. One capped, exact weighted policy, with canonical
/// stable identities. No loop depends on the number of minor units.</summary>
public static class CampaignRewardAllocator
{
    private const int MaxWeightBits = 4096;
    private sealed record Row(Guid Id, long Capacity, BigInteger Weight);

    /// <summary>Allocates an exact amount within capacities, rejecting invalid or insufficient inputs.</summary>
    public static bool TryAllocate(long amount, IReadOnlyList<CampaignRewardAllocationInput> inputs,
        out IReadOnlyList<CampaignRewardAllocation> allocations)
    {
        allocations = [];
        if (!CampaignRewardMath.IsMinor(amount)) return false;

        var ids = new HashSet<Guid>();
        var eligible = new List<CampaignRewardAllocationInput>();
        Int128 capacity = 0;
        BigInteger commonDenominator = BigInteger.One;
        foreach (var input in inputs)
        {
            if (input.Id == Guid.Empty || !ids.Add(input.Id)
                || !CampaignRewardMath.IsMinor(input.CapacityMinor) || !input.Weight.IsValid)
                return false;
            if (input.CapacityMinor == 0 || input.Weight.IsZero) continue;
            eligible.Add(input);
            capacity += input.CapacityMinor;
            // Exact common denominator; reject resource overflow rather than approximate weights.
            var gcd = BigInteger.GreatestCommonDivisor(commonDenominator, input.Weight.Denominator);
            commonDenominator = commonDenominator / gcd * input.Weight.Denominator;
            if (commonDenominator.GetBitLength() > MaxWeightBits) return false;
        }

        if (capacity < amount) return false;
        var assigned = ids.ToDictionary(id => id, _ => 0L);
        if (amount == 0)
        {
            allocations = Freeze(assigned);
            return true;
        }

        var rows = new List<Row>(eligible.Count);
        BigInteger weightTotal = BigInteger.Zero;
        foreach (var row in eligible)
        {
            var weight = row.Weight.Numerator * (commonDenominator / row.Weight.Denominator);
            weightTotal += weight;
            if (weightTotal.GetBitLength() > MaxWeightBits) return false;
            rows.Add(new(row.Id, row.CapacityMinor, weight));
        }

        // Sort by saturation breakpoint cap/weight ascending. Once the first row does not
        // saturate, the rest cannot saturate at this same water level.
        rows.Sort((left, right) =>
        {
            var order = (left.Capacity * right.Weight).CompareTo(right.Capacity * left.Weight);
            return order != 0 ? order : left.Id.CompareTo(right.Id);
        });
        var remaining = amount;
        int first = 0;
        for (; first < rows.Count && remaining > 0; first++)
        {
            var row = rows[first];
            if (remaining * row.Weight < row.Capacity * weightTotal) break;
            assigned[row.Id] = row.Capacity;
            remaining -= row.Capacity;
            weightTotal -= row.Weight;
        }

        if (remaining > 0)
        {
            if (weightTotal <= 0) return false;
            var remainders = new List<(Guid Id, BigInteger Remainder)>(rows.Count - first);
            long floorTotal = 0;
            for (int i = first; i < rows.Count; i++)
            {
                var row = rows[i];
                var floor = BigInteger.DivRem(remaining * row.Weight, weightTotal, out var remainder);
                if (floor < 0 || floor > row.Capacity || !CampaignRewardMath.TryAddMinor(floorTotal, (long)floor, out var next))
                    return false;
                floorTotal = next;
                assigned[row.Id] = (long)floor;
                if (remainder > 0 && floor < row.Capacity) remainders.Add((row.Id, remainder));
            }
            var leftover = remaining - floorTotal;
            if (leftover < 0 || leftover > remainders.Count) return false;
            foreach (var row in remainders.OrderByDescending(r => r.Remainder).ThenBy(r => r.Id).Take((int)leftover))
                assigned[row.Id]++;
        }

        if (!CampaignRewardMath.TrySumMinor(assigned.Values, out var sum) || sum != amount
            || inputs.Any(i => assigned[i.Id] > i.CapacityMinor || i.Weight.IsZero && assigned[i.Id] != 0))
            return false;
        allocations = Freeze(assigned);
        return true;
    }

    /// <summary>Use the already-frozen S11 shares policy once, after validating exact 10000 BPS.
    /// Stored allocation order wins remainder ties, followed by canonical allocation ID.</summary>
    public static bool TryAllocateFunding(long amount, IReadOnlyList<CampaignRewardFundingShare> shares,
        out IReadOnlyList<CampaignRewardAllocation> allocations)
    {
        allocations = [];
        if (!CampaignRewardMath.IsMinor(amount) || shares.Count == 0) return false;
        var ids = new HashSet<Guid>();
        long total = 0;
        foreach (var share in shares)
        {
            if (share.AllocationId == Guid.Empty || !ids.Add(share.AllocationId)
                || share.AllocationOrder < 0 || share.ShareBps is < 0 or > 10000) return false;
            total += share.ShareBps;
            if (total > 10000) return false;
        }
        if (total != 10000) return false;
        var ordered = shares.OrderBy(s => s.AllocationOrder).ThenBy(s => s.AllocationId).ToArray();
        var amounts = CampaignContractRules.AllocateShares(amount, ordered.Select(s => (int?)s.ShareBps).ToArray());
        if (!CampaignRewardMath.TrySumMinor(amounts, out var sum) || sum != amount
            || ordered.Where((s, i) => s.ShareBps == 0 && amounts[i] != 0).Any()) return false;
        allocations = Array.AsReadOnly(ordered.Select((s, i) => new CampaignRewardAllocation(s.AllocationId, amounts[i])).ToArray());
        return true;
    }

    private static IReadOnlyList<CampaignRewardAllocation> Freeze(Dictionary<Guid, long> assigned) =>
        Array.AsReadOnly(assigned.OrderBy(p => p.Key).Select(p => new CampaignRewardAllocation(p.Key, p.Value)).ToArray());
}

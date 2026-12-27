using System.Numerics;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Native unit SetPrice consumption arithmetic for ONE already-proved economic group.
/// Never expands physical units, changes the promised special unit price, chooses a better
/// qualifier, re-quotes, or authorizes a discount. Caller must first prove exact frozen
/// matrix owner/identity, paid quote, seller, UOM, step and compatible quantity-cap basis.</summary>
public static class CampaignRewardSetPriceUnitMath
{
    /// <remarks>quantityRemaining is physical quantity in the proven common UOM (major
    /// quantity units, not currency or cart-line count). priorRawSavings is the exact
    /// accumulated saving of previous canonical groups, never rounded. moneyCapMinor is
    /// the authored whole-benefit minor-unit cap; null is absent, zero means no consumption.
    /// A positive cap uses the final half-away boundary without a rounded unit saving.</remarks>
    public static bool TrySelect(long baseUnitMinor, long specialUnitMinor, long availableScaled,
        int precision, decimal? step, bool bundle, CampaignRewardFraction? quantityRemaining,
        CampaignRewardFraction priorRawSavings, long? moneyCapMinor,
        out CampaignRewardSetPriceStepSelection? selection)
    {
        selection = null;
        if (!CampaignRewardMath.IsMinor(baseUnitMinor) || !CampaignRewardMath.IsMinor(specialUnitMinor)
            || specialUnitMinor <= 0 || !CampaignRewardMath.IsMinor(availableScaled)
            || !CampaignRewardMath.TryQuantityFactor(precision, out var factor)
            || bundle && (precision != 0 || step is not (null or 1m))
            || quantityRemaining is { } quantity && !quantity.IsValid
            || !priorRawSavings.IsValid || moneyCapMinor is long cap && !CampaignRewardMath.IsMinor(cap))
            return false;

        long nativeStep = 1;
        if (step is decimal increment && !CampaignQuantity.TryToScaled(increment, precision, out nativeStep))
            return false;
        if (nativeStep <= 0 || availableScaled % nativeStep != 0
            || !CampaignRewardMath.TryQuantity((decimal)availableScaled / factor, precision, step, bundle,
                allowZero: true, out var checkedQty) || availableScaled != checkedQty)
            return false;
        if (!FitsRoundedLimit(priorRawSavings, moneyCapMinor ?? CampaignRewardMath.MaximumMinor)
            || moneyCapMinor == 0 && !priorRawSavings.IsZero) return false;

        if (availableScaled == 0 || baseUnitMinor <= specialUnitMinor)
            return TryFinish(0, nativeStep, availableScaled, precision, baseUnitMinor, specialUnitMinor,
                false, false, availableScaled == 0 ? "NO_AVAILABLE_QUANTITY" : "PRICE_NOT_LOWER",
                priorRawSavings, moneyCapMinor, out selection);

        var delta = baseUnitMinor - specialUnitMinor;
        BigInteger steps = availableScaled / nativeStep;
        var initialSteps = steps;
        if (quantityRemaining is { } remainingQuantity)
        {
            // Largest whole number of owner steps not exceeding the exact physical cap.
            var count = remainingQuantity.Numerator * factor / (remainingQuantity.Denominator * nativeStep);
            steps = BigInteger.Min(steps, count);
        }
        bool quantityCapApplied = steps < initialSteps;
        var afterQuantityCap = steps;
        if (moneyCapMinor is long moneyCap)
        {
            if (moneyCap == 0) steps = 0;
            else
            {
                // A nonnegative final half-away award fits C iff totalRaw < C + 1/2.
                // Let totalRaw = N/D + n * delta * step / factor. Strict inequality
                // gives n <= floor((A-1)/B) with integer A/B; equality at a half
                // minor would round upward and must not be admitted.
                BigInteger availableNumerator = (((BigInteger)2 * moneyCap + 1) * priorRawSavings.Denominator
                    - 2 * priorRawSavings.Numerator) * factor;
                BigInteger perStepDenominator = 2 * priorRawSavings.Denominator * delta * nativeStep;
                if (availableNumerator <= 0 || perStepDenominator <= 0) return false;
                steps = BigInteger.Min(steps, (availableNumerator - 1) / perStepDenominator);
            }
        }
        bool moneyCapApplied = steps < afterQuantityCap;
        // steps has only decreased from the already-bounded available quantity.
        long consumed = (long)steps * nativeStep;
        return TryFinish(consumed, nativeStep, availableScaled, precision, baseUnitMinor, specialUnitMinor,
            quantityCapApplied, moneyCapApplied, consumed == 0 ? "SETPRICE_NATIVE_CAP" : "SETPRICE_UNIT_SELECTION",
            priorRawSavings, moneyCapMinor, out selection);
    }

    private static bool TryFinish(long consumed, long step, long available, int precision, long baseUnit,
        long specialUnit, bool quantityCapApplied, bool moneyCapApplied, string reason,
        CampaignRewardFraction priorRawSavings, long? moneyCap, out CampaignRewardSetPriceStepSelection? selection)
    {
        selection = null;
        if (consumed < 0 || consumed > available || consumed % step != 0
            || !CampaignRewardMath.TryExtended(baseUnit, consumed, precision, out var rawBase)
            || !CampaignRewardMath.TryExtended(specialUnit, consumed, precision, out var rawSpecial)
            || !rawBase.TrySubtract(rawSpecial, out var rawSavings)
            || !priorRawSavings.TryAdd(rawSavings, out var aggregate)
            || !FitsRoundedLimit(aggregate, moneyCap ?? CampaignRewardMath.MaximumMinor))
            return false;
        selection = new(available, step, precision, baseUnit, specialUnit, consumed,
            rawBase, rawSpecial, rawSavings, quantityCapApplied, moneyCapApplied, reason);
        return true;
    }

    private static bool FitsRoundedLimit(CampaignRewardFraction raw, long limit) =>
        raw.IsValid && CampaignRewardMath.IsMinor(limit)
        && 2 * raw.Numerator < ((BigInteger)2 * limit + 1) * raw.Denominator;
}

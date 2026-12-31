using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Build the actual merchandise basis once per whole, final-fenced currency partition.
/// Reuse S13's proven rounding and allocation. Never sum candidate bases or quotes, supply or shipping.</summary>
public static class CampaignSelectedMerchandiseBasisCompiler
{
    /// <summary>Missing authority stays explicit; resource exhaustion and cancellation propagate to the request fence.</summary>
    public static CampaignSelectedMerchandisePreparation Prepare(CampaignPolicyScope? scope, Guid cartId,
        int cartVersion, DateTimeOffset at, string currencyCode, int? currencyScale, QuantityRoundingMode? ownerRounding,
        IReadOnlyList<EligibilityPurchase> purchases, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (scope is not { IsValid: true })
            return new(CampaignSelectedMerchandiseStatus.MissingScope);
        if (!currencyScale.HasValue || !CampaignRewardCurrency.TryCreate(currencyCode, currencyScale.Value, out var currency))
            return new(CampaignSelectedMerchandiseStatus.MissingCurrency);
        if (!ownerRounding.HasValue || !Enum.IsDefined(ownerRounding.Value))
            return new(CampaignSelectedMerchandiseStatus.MissingRounding);
        if (cartId == Guid.Empty || cartVersion <= 0 || purchases is not { Count: > 0 })
            return Unproved();
        // Compiler performs grouped sort and capped weighted allocation. Charge independent
        // of numeric quantities, before it allocates any dictionaries or arrays.
        var n = purchases.Count;
        budget.ChargeProduct(n, 8L * (1 + (int)Math.Ceiling(Math.Log2(n))));
        budget.ChargePayload(512L * n);
        foreach (var p in purchases)
        {
            token.ThrowIfCancellationRequested();
            if (p is null || p.MerchandisingCampaignId == Guid.Empty
                || p.RewardFacts?.Price?.MerchandisingCampaignId == Guid.Empty
                || (p.Bundle is null ? p.BundleCompositionFingerprint is not null
                    : !CampaignCanonicalWriter.IsFingerprint(p.BundleCompositionFingerprint))) return Unproved();
        }
        if (!CampaignRewardPaidBasisCompiler.TryCompile(currency, ownerRounding.Value, ownerRounding.Value,
            at, purchases, out var money, out _) || money is null) return Unproved();
        token.ThrowIfCancellationRequested();
        // Hash the complete paid material once. The invocation stamp remains clock-bound,
        // but the reusable material digest is independent of evaluation time and retry.
        // This is not the accepted plan; source validity/TTL and ownership still need binding.
        using var w = new CampaignCanonicalWriter("tooba.promotion.selected-merchandise-material", budget, token);
        w.Scope(scope); w.Id(cartId); w.Number(cartVersion);
        w.Text(currency.Code); w.Number(currency.Scale); w.Number((int)ownerRounding.Value);
        w.Number(money.TotalMinor); w.OrderedCount(money.Groups.Count);
        foreach (var group in money.Groups)
        {
            token.ThrowIfCancellationRequested();
            var k = group.Key;
            w.Id(k.SellerId); w.Id(k.OfferId); w.Id(k.VariantId); w.Id(k.ProductId);
            w.Id(k.Bundle?.BundleId); w.Number(k.Bundle?.BundleRevision); w.Text(k.CompositionFingerprint);
            w.Id(k.Price.PriceId); w.Text(k.Price.Authority); w.Text(k.Price.OwnerVersion);
            w.Number(k.Price.ValidFrom.UtcTicks); w.Number(k.Price.ValidTo?.UtcTicks);
            w.Text(k.Price.Currency); w.Number(k.Price.AuthoredScale);
            w.Id(k.Price.MerchandisingCampaignId); w.Flag(k.Price.ImmutableAuthoredAmount);
            w.Number(k.QuantityPrecision); w.Number(k.UnitMinor);
            w.Flag(k.QuantityPolicy is not null);
            if (k.QuantityPolicy is { } q)
            {
                w.Id(q.UnitOfMeasureId); w.Number(q.DecimalPlaces); w.Number((int)q.RoundingMode);
                w.Flag(q.Step.HasValue);
                if (q.Step is decimal step) w.Quantity(step, q.DecimalPlaces);
            }
            w.Number(group.ScaledQuantity); w.Number(group.BaseMinor);
            w.OrderedCount(group.Lines.Count);
            foreach (var line in group.Lines)
            {
                w.Id(line.LineId); w.Number(line.ScaledQuantity); w.Number(line.BaseMinor);
            }
        }
        var stable = w.Complete();
        using var invocation = new CampaignCanonicalWriter("tooba.promotion.selected-merchandise-invocation", budget, token);
        invocation.Text(stable); invocation.Number(at.UtcTicks);
        return new(CampaignSelectedMerchandiseStatus.Prepared,
            new(scope, cartId, cartVersion, at, ownerRounding.Value, money, invocation.Complete(), stable));
    }

    private static CampaignSelectedMerchandisePreparation Unproved() =>
        new(CampaignSelectedMerchandiseStatus.UnprovedPaidBasis);
}

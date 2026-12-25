/** Adapter only: the same selected gift rows drive the shared picker and existing tier model. */
import { previewGiftBundleKey, previewGiftOfferKey, type PreviewGiftItem } from "./preview-gift-candidates-base.ts";
import { previewTierGiftKey, type PreviewTierBenefit, type PreviewTierRow } from "./preview-model-tiers.ts";

export function tierGiftItems(tier: PreviewTierRow): PreviewGiftItem[] {
  return (tier.benefits ?? []).filter(gift => gift.kind === "gift-pack").map(gift => {
    const bundle = Boolean(gift.giftBundleId);
    const key = bundle ? previewGiftBundleKey(gift.giftBundleId!, gift.giftBundleRevision ?? 0) : previewGiftOfferKey(gift.giftOfferId ?? "");
    return {
      key, kind: bundle ? "bundle" : "offer", rowId: gift.giftRowId,
      ...(bundle ? { bundleId: gift.giftBundleId!, bundleRevision: gift.giftBundleRevision ?? undefined,
        referenceOfferId: gift.giftOfferId, components: gift.giftBundleComponents ?? [] } : { offerId: gift.giftOfferId ?? undefined }),
      productTitle: gift.giftMeta?.productTitle ?? "", variantLabel: gift.giftMeta?.variantLabel ?? "",
      sellerId: gift.giftSellerId ?? "", sellerName: gift.giftMeta?.sellerName ?? "",
      quantity: gift.giftQty ?? 0, quantityPrecision: gift.giftQuantityPrecision, quantityStep: gift.giftQuantityStep,
      quantityMetadataPending: gift.giftQuantityMetadataPending,
      capability: gift.giftMeta?.capability === "sale-and-gift" ? "sale-and-gift" : "gift-only",
      authorization: gift.giftMeta?.authorization === "authorized" ? "authorized" : "pending",
      provenance: gift.giftProvenance, fixtureLabel: gift.giftFixtureLabel,
    };
  });
}

export function withTierGiftItems(tier: PreviewTierRow, items: readonly PreviewGiftItem[]): PreviewTierRow {
  const existing = new Map((tier.benefits ?? []).filter(gift => gift.kind === "gift-pack").map(gift => [previewTierGiftKey(gift), gift]));
  const gifts: PreviewTierBenefit[] = items.map(item => {
    const key = item.kind === "bundle" ? item.key : item.offerId ?? "";
    const old = existing.get(key);
    return {
      ...old, kind: "gift-pack", percentageBps: null, amountMinor: null,
      giftRowId: old?.giftRowId ?? item.rowId,
      giftOfferId: item.kind === "bundle" ? item.referenceOfferId ?? null : item.offerId ?? null,
      giftBundleId: item.kind === "bundle" ? item.bundleId : null,
      giftBundleRevision: item.kind === "bundle" ? item.bundleRevision : null,
      giftBundleComponents: item.components, giftSellerId: item.sellerId,
      giftProvenance: item.provenance, giftFixtureLabel: item.fixtureLabel,
      giftQty: item.quantity, giftQuantityPrecision: item.quantityPrecision, giftQuantityStep: item.quantityStep,
      giftQuantityMetadataPending: item.quantityMetadataPending,
      giftMeta: { productTitle: item.productTitle, variantLabel: item.variantLabel ?? "", sellerName: item.sellerName,
        capability: item.capability, authorization: item.authorization === "authorized" ? "authorized" : "pending" },
    };
  });
  return { ...tier, benefits: [...(tier.benefits ?? []).filter(gift => gift.kind !== "gift-pack"), ...gifts] };
}

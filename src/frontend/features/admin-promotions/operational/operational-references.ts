/**
 * Authoritative reference-label resolution and id collection for the operational workspace.
 * Server-owned labels (offers, products, sellers, bundles, markets, …) are fetched from the real
 * paged reference APIs so the operator sees real identities, never fabricated fixture labels.
 * Split out of the transport controller to keep each module within the source-size boundary (AQ-07).
 */
import type { CampaignConditionNode } from "../api/campaign-condition-api.ts";
import type { CampaignContractSnapshot } from "../api/campaign-contract-api.ts";
import {
  loadPromotionReferencePage, loadBundleReferenceRevisions, bundleReferenceIdentity,
  type PromotionOfferPurpose,
  type PromotionPagedReferenceKind,
  type PromotionReferenceRow,
  type PromotionReferenceRequest,
} from "../api/condition-reference-api.ts";
import { loadSellerReferencePage } from "../api/seller-promotion-reference-api.ts";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";
import { isGuid } from "./preview-ids.ts";
import type { RuleTreeRead } from "./preview-rule-tree-mapper.ts";

export type ReferenceLookup = {
  offers: Map<string, PromotionReferenceRow>;
  products: Map<string, PromotionReferenceRow>;
  variants: Map<string, PromotionReferenceRow>;
  sellers: Map<string, PromotionReferenceRow>;
  brands: Map<string, PromotionReferenceRow>;
  categories: Map<string, PromotionReferenceRow>;
  bundles: Map<string, PromotionReferenceRow>;
  markets: Map<string, PromotionReferenceRow>;
  labelOf(id: string): string;
};

export type ReferenceReadOptions = { lane?: "admin" | "seller"; sellerId?: string; locale?: string };

export async function loadReferenceRows(
  kind: PromotionPagedReferenceKind,
  ids: readonly string[],
  request: PromotionReferenceRequest,
  purpose: PromotionOfferPurpose = "gift",
  options: ReferenceReadOptions = {},
): Promise<Map<string, PromotionReferenceRow>> {
  const map = new Map<string, PromotionReferenceRow>();
  const isMarket = kind === "market";
  const lane = options.lane ?? "admin";
  const unique = [...new Set(
    ids
      .map(id => id.trim())
      .filter(id => (isMarket ? id.length > 0 : isGuid(id)))
      .map(id => (isMarket ? id.toUpperCase() : id.toLowerCase())),
  )];
  for (let index = 0; index < unique.length; index += 20) {
    const chunk = unique.slice(index, index + 20);
    try {
      const page = lane === "seller"
        ? await loadSellerReferencePage(kind, "", 1, chunk, purpose, request,
            { sellerId: options.sellerId, locale: options.locale })
        : await loadPromotionReferencePage(kind, "", 1, chunk, purpose, request);
      for (const row of page.rows) {
        const key = row.id.trim();
        if (isMarket) {
          map.set(key, row);
          map.set(key.toUpperCase(), row);
        } else map.set(key.toLowerCase(), row);
      }
    } catch {
      // Unavailable references fall back to their raw identity label.
    }
  }
  return map;
}

/** Exact revision metadata is keyed separately from current Catalog reference rows. */
export async function loadHistoricalBundleRows(keys: readonly string[], request: PromotionReferenceRequest, options: ReferenceReadOptions): Promise<Map<string, PromotionReferenceRow>> {
  try {
    const rows = await loadBundleReferenceRevisions(keys, request, options.lane, options.sellerId);
    return new Map(rows.map(row => [bundleReferenceIdentity(row.id, row.bundle?.bundleRevision), row]));
  } catch { return new Map(); }
}

export function buildReferenceLookup(parts: Omit<ReferenceLookup, "labelOf">): ReferenceLookup {
  const empty = new Map<string, PromotionReferenceRow>();
  const pick = (map: Map<string, PromotionReferenceRow>, id: string): PromotionReferenceRow | undefined =>
    map.get(id) ?? map.get(id.toLowerCase());
  const labelOf = (id: string): string => {
    const key = id.trim();
    const row = pick(parts.offers, key) ?? pick(parts.products, key) ?? pick(parts.variants, key)
      ?? pick(parts.brands, key) ?? pick(parts.categories, key) ?? pick(parts.sellers, key)
      ?? pick(parts.bundles, key) ?? parts.markets.get(key) ?? parts.markets.get(key.toUpperCase());
    return row && row.label.trim() ? row.label : id;
  };
  return {
    offers: parts.offers ?? empty,
    products: parts.products ?? empty,
    variants: parts.variants ?? empty,
    sellers: parts.sellers ?? empty,
    brands: parts.brands ?? empty,
    categories: parts.categories ?? empty,
    bundles: parts.bundles ?? empty,
    markets: parts.markets ?? empty,
    labelOf,
  };
}

function collectKeyedGuids(value: unknown, key: string, out: Set<string>): void {
  if (Array.isArray(value)) {
    for (const entry of value) collectKeyedGuids(entry, key, out);
    return;
  }
  if (!value || typeof value !== "object") return;
  for (const [name, entry] of Object.entries(value as Record<string, unknown>)) {
    if (name === key && typeof entry === "string" && isGuid(entry)) out.add(entry.toLowerCase());
    else collectKeyedGuids(entry, key, out);
  }
}

export function collectCampaignBundleIds(campaign: PreviewCampaign): string[] {
  const ids = new Set<string>();
  collectKeyedGuids(campaign.rewards, "bundleId", ids);
  return [...ids];
}

export function collectContractReferences(contract: CampaignContractSnapshot, out: {
  offers: Set<string>; products: Set<string>; bundles: Set<string>; bundleRevisions?: Set<string>;
}): void {
  const document = contract.document;
  if (!document) return;
  const addBundle = (id: string | null, revision: number | null) => {
    if (!id || !isGuid(id)) return;
    out.bundles.add(id);
    const key = bundleReferenceIdentity(id, revision);
    if (key) out.bundleRevisions?.add(key);
  };
  for (const benefit of document.benefits) {
    addBundle(benefit.bundleId, benefit.bundleRevision);
    for (const gift of benefit.giftItems) {
      if (gift.offerId && isGuid(gift.offerId)) out.offers.add(gift.offerId);
      addBundle(gift.bundleId, gift.bundleRevision);
    }
    for (const target of benefit.setPriceTargets) {
      if (target.targetKind === "bundle") addBundle(target.bundleId, target.bundleRevision);
      else if (isGuid(target.offerId)) out.offers.add(target.offerId);
    }
    for (const item of benefit.combinationItems) {
      if (isGuid(item.productId)) out.products.add(item.productId);
    }
    for (const tier of benefit.tiers) {
      for (const gift of tier.gifts) {
        if (gift.offerId && isGuid(gift.offerId)) out.offers.add(gift.offerId);
        addBundle(gift.bundleId, gift.bundleRevision);
      }
    }
  }
}

export function collectTreeReferences(trees: readonly RuleTreeRead[], out: {
  offers: Set<string>; products: Set<string>; variants: Set<string>;
  sellers: Set<string>; brands: Set<string>; categories: Set<string>; markets: Set<string>;
  bundles?: Set<string>; bundleRevisions?: Set<string>;
}): void {
  for (const tree of trees) {
    const nodes: CampaignConditionNode[] = [tree.root];
    for (const list of tree.children.values()) nodes.push(...list);
    for (const node of nodes) {
      for (const bundle of node.bundleRevisions?.keys ?? []) {
        out.bundles?.add(bundle.bundleId);
        const key = bundleReferenceIdentity(bundle.bundleId, bundle.bundleRevision);
        if (key) out.bundleRevisions?.add(key);
      }
      const members = tree.members.get(node.nodeId);
      if (!members || members.length === 0) continue;
      const fact = node.predicateFact ?? node.referenceSet?.fact ?? "";
      const target = fact === "offer_id" ? out.offers
        : fact === "product_id" ? out.products
        : fact === "variant_id" ? out.variants
        : fact === "seller_party_id" ? out.sellers
        : fact === "brand_id" ? out.brands
        : fact === "category_id" ? out.categories
        : null;
      if (!target) continue;
      for (const id of members) if (isGuid(id)) target.add(id);
      if (node.referenceSet && node.referenceSet.fact === "market") {
        for (const code of node.referenceSet.codes ?? []) {
          const trimmed = code.trim();
          if (trimmed) out.markets.add(trimmed);
        }
      }
    }
    for (const node of nodes) {
      if (node.referenceSet && node.referenceSet.fact === "market") {
        for (const code of node.referenceSet.codes ?? []) {
          const trimmed = code.trim();
          if (trimmed) out.markets.add(trimmed);
        }
      }
    }
  }
}

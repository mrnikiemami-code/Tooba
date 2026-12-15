/**
 * S11-A ITEM-SCOPE-REFACTOR — centralized rule item scope (preview model only).
 * The Items tab owns every item-identifying selection. One explicit scope per stable RuleId;
 * empty is invalid and never interpreted as "all". No browser expansion Product x Seller.
 */
import type { OwnerRef, SelectorGroup, SelectorLeaf, SelectorNode } from "./preview-owner-conditions.ts";
import { ownerSelectorValid } from "./preview-owner-conditions.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";

export type PreviewServerSelectionRef = {
  selectionSetId: string;
  setRevision: number;
  memberCount: number;
  currency: string;
  specialPriceMinor: number;
};

export type PreviewItemScopeDirect = {
  offers: OwnerRef[];
  products: OwnerRef[];
  variants: OwnerRef[];
  serverSelection?: PreviewServerSelectionRef | null;
};

export type PreviewItemScopeMode = "none" | "all" | "direct" | "dynamic";

export type PreviewItemScope = {
  mode: PreviewItemScopeMode;
  direct: PreviewItemScopeDirect;
  /** Reuses the existing owner dynamic selector builder (product/variant/brand/category/seller/salePrice/market/currency). */
  dynamic: SelectorGroup;
};

export type PreviewItemOfferFacts = {
  offerId: string;
  productId: string;
  variantId: string;
  categoryId: string;
  brandId: string;
  sellerPartyId: string;
  sellerLabel?: string;
  unitPriceMinor: number;
  currency: string;
  active: boolean;
};

export type PreviewItemScopeContext = {
  market: string;
  currency: string;
  /** Set for seller-owned campaigns / seller previews: only this seller's Offers are authorized. */
  authorizedSellerId?: string | null;
};

export type PreviewItemScopeIssueCode =
  | "scope-missing"
  | "scope-empty"
  | "scope-invalid-reference"
  | "scope-explicit-limit"
  | "scope-dynamic-invalid"
  | "scope-setprice-requires-offers"
  | "scope-setprice-price-mismatch"
  | "scope-setprice-currency-mismatch"
  | "scope-setprice-ineligible-offer"
  | "scope-setprice-selection-missing";

export type PreviewItemScopeResolution = {
  status: "invalid" | "valid" | "server-owned";
  issues: PreviewItemScopeIssueCode[];
  matchedOffers: PreviewItemOfferFacts[];
  scopedOfferIds: string[];
  distinct: { products: number | null; variants: number | null; offers: number | null; sellers: number | null };
  /** True when counts come from the server-owned selection set rather than the sample catalog. */
  serverOwned: boolean;
};

export function previewEmptySelectorGroup(id = "item-scope-root"): SelectorGroup {
  return { id, kind: "group", operator: "all", children: [] };
}

export function previewEmptyItemScope(): PreviewItemScope {
  return { mode: "none", direct: { offers: [], products: [], variants: [], serverSelection: null }, dynamic: previewEmptySelectorGroup() };
}

export function previewCloneItemScope(scope: PreviewItemScope): PreviewItemScope {
  return structuredClone(scope);
}

/** Preview-only sample item catalog aligned with the existing owner-selector sample references. */
const SAMPLE_OFFER_ROWS: ReadonlyArray<[string, string, string, string, string, string, string, number, boolean]> = [
  ["sample-offer-1001", "sample-product-shampoo", "sample-variant-400", "sample-category-hair", "sample-brand-avid", "sample-seller-health", "سلامت‌کالا", 249_000, true],
  ["sample-offer-1002", "sample-product-shampoo", "sample-variant-800", "sample-category-hair", "sample-brand-avid", "sample-seller-health", "سلامت‌کالا", 425_000, true],
  ["sample-offer-1003", "sample-product-shampoo", "sample-variant-400", "sample-category-hair", "sample-brand-avid", "sample-seller-green", "بازار سبز", 235_000, true],
  ["sample-offer-1004", "sample-product-conditioner", "sample-variant-400", "sample-category-hair", "sample-brand-seagull", "sample-seller-health", "سلامت‌کالا", 189_000, true],
  ["sample-offer-1005", "sample-product-soap", "sample-variant-pack6", "sample-category-personal", "sample-brand-bahar", "sample-seller-health", "سلامت‌کالا", 115_000, true],
  ["sample-offer-1007", "sample-product-shoe", "sample-variant-42", "sample-category-sports", "sample-brand-arman", "sample-seller-sport", "اسپرت‌لند", 3_850_000, true],
  ["sample-offer-1008", "sample-product-shoe", "sample-variant-42", "sample-category-sports", "sample-brand-arman", "sample-seller-sport", "اسپرت‌لند", 3_990_000, true],
  ["sample-offer-1009", "sample-product-soap", "sample-variant-pack6", "sample-category-personal", "sample-brand-bahar", "sample-seller-green", "بازار سبز", 360_000, true],
  ["sample-offer-1011", "sample-product-shampoo", "sample-variant-400", "sample-category-hair", "sample-brand-avid", "sample-seller-green", "بازار سبز", 255_000, false],
  ["sample-offer-1012", "sample-product-conditioner", "sample-variant-400", "sample-category-hair", "sample-brand-seagull", "sample-seller-health", "سلامت‌کالا", 95_000, true],
  ["sample-offer-1013", "sample-product-shoe", "sample-variant-42", "sample-category-sports", "sample-brand-arman", "sample-seller-health", "سلامت‌کالا", 3_700_000, true],
];

export const PREVIEW_ITEM_SCOPE_OFFERS: readonly PreviewItemOfferFacts[] = SAMPLE_OFFER_ROWS.map((row) => ({
  offerId: row[0], productId: row[1], variantId: row[2], categoryId: row[3], brandId: row[4], sellerPartyId: row[5], sellerLabel: row[6],
  unitPriceMinor: row[7], currency: "IRR", active: row[8],
}));

/** Product mapping for the classic preview cart offers (sample preview mapping only). */
const PREVIEW_OFFER_PRODUCT: Readonly<Record<string, string>> = {
  "offer-1": "sample-product-shoe", "offer-2": "sample-product-conditioner", "offer-3": "sample-product-shampoo",
  "offer-4": "sample-product-soap", "offer-5": "sample-product-soap",
};

export function previewOfferProductId(offerId: string): string {
  return PREVIEW_OFFER_PRODUCT[offerId] ?? "product-" + offerId;
}

function validRef(ref: OwnerRef): boolean {
  return (ref.source === "reference" || ref.source === "sample") && Boolean(ref.id.trim()) && Boolean(ref.label.trim());
}

function idsOf(refs: readonly OwnerRef[]): string[] {
  return refs.filter(validRef).map((ref) => ref.id);
}

function selectionLeafMatches(leaf: SelectorLeaf, values: readonly string[]): boolean {
  const ids = idsOf(leaf.refs);
  if (ids.length === 0) return false;
  const hit = ids.some((id) => values.includes(id));
  if (leaf.operator === "any") return hit;
  if (leaf.operator === "all") return ids.every((id) => values.includes(id));
  if (leaf.operator === "none") return !hit;
  if (leaf.operator === "eq") return values.includes(ids[0]!);
  if (leaf.operator === "ne") return !values.includes(ids[0]!);
  return false;
}

function priceLeafMatches(leaf: SelectorLeaf, facts: PreviewItemOfferFacts, currency: string): boolean {
  if ((leaf.currency?.id ?? "") !== currency) return false;
  const from = leaf.from.trim() === "" ? null : Number(leaf.from);
  const to = leaf.to.trim() === "" ? null : Number(leaf.to);
  if (from !== null && !Number.isFinite(from)) return false;
  if (to !== null && !Number.isFinite(to)) return false;
  if (leaf.operator === "between") return from !== null && to !== null && facts.unitPriceMinor >= from && facts.unitPriceMinor <= to;
  if (from !== null) {
    if (leaf.operator === "gt") return facts.unitPriceMinor > from;
    if (leaf.operator === "gte") return facts.unitPriceMinor >= from;
    if (leaf.operator === "lt") return facts.unitPriceMinor < from;
    if (leaf.operator === "lte") return facts.unitPriceMinor <= from;
    if (leaf.operator === "eq") return facts.unitPriceMinor === from;
    if (leaf.operator === "ne") return facts.unitPriceMinor !== from;
  }
  return false;
}

function selectorLeafMatches(leaf: SelectorLeaf, facts: PreviewItemOfferFacts, ctx: PreviewItemScopeContext): boolean {
  switch (leaf.field) {
    case "product": return selectionLeafMatches(leaf, [facts.productId]);
    case "variant": return selectionLeafMatches(leaf, [facts.variantId]);
    case "brand": return selectionLeafMatches(leaf, [facts.brandId]);
    case "category": return selectionLeafMatches(leaf, [facts.categoryId]);
    case "seller": return selectionLeafMatches(leaf, [facts.sellerPartyId]);
    case "market": return selectionLeafMatches(leaf, [ctx.market]);
    case "currency": return selectionLeafMatches(leaf, [ctx.currency]);
    case "salePrice": return priceLeafMatches(leaf, facts, ctx.currency);
    case "attribute": return false; // unsupported at offer level in this preview; fails closed
  }
}

function selectorGroupMatches(node: SelectorNode, facts: PreviewItemOfferFacts, ctx: PreviewItemScopeContext): boolean {
  if (node.kind === "leaf") return selectorLeafMatches(node, facts, ctx);
  if (node.children.length === 0) return false;
  if (node.operator === "all") return node.children.every((child) => selectorGroupMatches(child, facts, ctx));
  if (node.operator === "any") return node.children.some((child) => selectorGroupMatches(child, facts, ctx));
  return node.children.length === 1 && !selectorGroupMatches(node.children[0]!, facts, ctx);
}

export function previewItemScopeDynamicValid(scope: PreviewItemScope): boolean {
  if (scope.dynamic.kind !== "group" || scope.dynamic.children.length === 0) return false;
  return ownerSelectorValid(scope.dynamic, "offer", true);
}

function authorized(facts: PreviewItemOfferFacts, ctx: PreviewItemScopeContext): boolean {
  if (!facts.active) return false;
  if (facts.currency !== ctx.currency) return false;
  if (ctx.authorizedSellerId && facts.sellerPartyId !== ctx.authorizedSellerId) return false;
  return true;
}

export function previewItemScopeMatchesFacts(scope: PreviewItemScope, facts: PreviewItemOfferFacts, ctx: PreviewItemScopeContext): boolean {
  if (!authorized(facts, ctx)) return false;
  if (scope.mode === "all") return true;
  if (scope.mode !== "direct") return false;
  const direct = scope.direct;
  return direct.offers.some((ref) => validRef(ref) && ref.id === facts.offerId)
    || direct.products.some((ref) => validRef(ref) && ref.id === facts.productId)
    || direct.variants.some((ref) => validRef(ref) && ref.id === facts.variantId);
}

export function previewItemScopeIssues(
  scope: PreviewItemScope,
  rule: { rewards: readonly PreviewReward[] },
  ctx: { currency: string; ownerSellerId?: string | null },
): PreviewItemScopeIssueCode[] {
  const issues = new Set<PreviewItemScopeIssueCode>();
  const requires = previewRuleItemBearing(rule.rewards);
  const direct = scope.direct;
  const explicitCount = direct.offers.length + direct.products.length + direct.variants.length;
  const explicitValidCount = idsOf(direct.offers).length + idsOf(direct.products).length + idsOf(direct.variants).length;
  const invalidRef = [...direct.offers, ...direct.products, ...direct.variants].some((ref) => !validRef(ref));
  if (scope.mode === "none") {
    if (requires) issues.add("scope-missing");
  } else if (scope.mode === "direct") {
    if (invalidRef) issues.add("scope-invalid-reference");
    if (explicitCount > 200) issues.add("scope-explicit-limit");
    const serverCount = direct.serverSelection?.memberCount ?? 0;
    if (explicitValidCount === 0 && serverCount <= 0) issues.add("scope-empty");
  } else if (scope.mode === "dynamic") {
    if (!previewItemScopeDynamicValid(scope)) issues.add("scope-dynamic-invalid");
  }

  // SetPrice unit guard: explicit eligible Offers only, valid currency, target strictly below current price.
  const unit = rule.rewards.find((reward): reward is Extract<PreviewReward, { kind: "line-target-price" }> => reward.kind === "line-target-price");
  if (unit && !(unit.design?.offerPrices?.length ?? 0)) {
    const selection = direct.serverSelection;
    if (scope.mode !== "direct" || (!selection && direct.offers.length === 0 && direct.products.length === 0 && direct.variants.length === 0)) {
      issues.add("scope-setprice-selection-missing");
    } else if (!selection && (direct.products.length > 0 || direct.variants.length > 0)) {
      issues.add("scope-setprice-requires-offers");
    }
    if (selection) {
      if (selection.memberCount <= 0) issues.add("scope-setprice-selection-missing");
      if (selection.specialPriceMinor !== unit.priceMinor) issues.add("scope-setprice-price-mismatch");
      if (selection.currency !== ctx.currency) issues.add("scope-setprice-currency-mismatch");
    } else if (direct.offers.length > 0) {
      for (const ref of direct.offers) {
        const amount = ref.price?.amount ?? null;
        if (amount === null || !Number.isSafeInteger(amount) || amount <= 0 || amount <= unit.priceMinor
            || ref.price?.currency !== ctx.currency || (ctx.ownerSellerId && ref.price?.sellerId !== ctx.ownerSellerId))
          issues.add("scope-setprice-ineligible-offer");
      }
    }
  }
  return [...issues];
}

/** Reward kinds whose purchased goods are determined by the rule Items scope. */
export function previewRewardUsesItemScope(reward: PreviewReward): boolean {
  switch (reward.kind) {
    case "line-percentage": case "cart-percentage": case "line-fixed": case "cart-fixed":
    case "line-target-price": case "quantity-tier": case "gift-line": case "deferred-credit":
      return true;
    default:
      return false;
  }
}

export function previewRuleItemBearing(rewards: readonly PreviewReward[]): boolean {
  return rewards.some(previewRewardUsesItemScope);
}

export function previewResolveItemScope(
  scope: PreviewItemScope,
  options: { offers?: readonly PreviewItemOfferFacts[]; ctx: PreviewItemScopeContext; rule?: { rewards: readonly PreviewReward[] }; ownerSellerId?: string | null },
): PreviewItemScopeResolution {
  const catalog = options.offers ?? PREVIEW_ITEM_SCOPE_OFFERS;
  const ctx = options.ctx;
  const issues = options.rule ? previewItemScopeIssues(scope, options.rule, { currency: ctx.currency, ownerSellerId: options.ownerSellerId }) : [];
  const empty: PreviewItemScopeResolution = {
    status: issues.length > 0 ? "invalid" : "valid", issues, matchedOffers: [], scopedOfferIds: [],
    distinct: { products: 0, variants: 0, offers: 0, sellers: 0 }, serverOwned: false,
  };
  if (scope.mode === "none") return { ...empty, status: "invalid", issues: issues.length ? issues : ["scope-missing"] };
  if (scope.mode === "direct" && (scope.direct.serverSelection?.memberCount ?? 0) > 0) {
    const count = scope.direct.serverSelection!.memberCount;
    const distinctOffers = scope.direct.offers.length;
    return {
      status: issues.length > 0 ? "invalid" : "server-owned", issues, matchedOffers: [], scopedOfferIds: [],
      distinct: { products: null, variants: null, offers: count, sellers: null }, serverOwned: true,
      ...(distinctOffers > 0 ? {} : {}),
    };
  }
  if (scope.mode === "dynamic") {
    if (!previewItemScopeDynamicValid(scope)) return { ...empty, status: "invalid", issues: issues.length ? issues : ["scope-dynamic-invalid"] };
    const matched = catalog.filter((facts) => authorized(facts, ctx) && selectorGroupMatches(scope.dynamic, facts, ctx));
    return summarize(matched, issues);
  }
  const matched = catalog.filter((facts) => previewItemScopeMatchesFacts(scope, facts, ctx));
  const explicitOnly = scope.mode === "direct" && matched.length === 0;
  if (explicitOnly) {
    // Explicit references not present in the sample catalog: report selected identity counts only, no fabricated matching.
    const direct = scope.direct;
    const distinct = {
      products: direct.products.length || (direct.offers.length ? null : 0),
      variants: direct.variants.length || (direct.offers.length ? null : 0),
      offers: direct.offers.length || null,
      sellers: null,
    };
    return { status: issues.length > 0 ? "invalid" : "valid", issues, matchedOffers: [], scopedOfferIds: [], distinct: distinct as PreviewItemScopeResolution["distinct"], serverOwned: false };
  }
  return summarize(matched, issues);
}

function summarize(matched: PreviewItemOfferFacts[], issues: PreviewItemScopeIssueCode[]): PreviewItemScopeResolution {
  const distinctProducts = new Set(matched.map((offer) => offer.productId));
  const distinctVariants = new Set(matched.map((offer) => offer.variantId));
  const distinctSellers = new Set(matched.map((offer) => offer.sellerPartyId));
  return {
    status: issues.length > 0 ? "invalid" : "valid", issues, matchedOffers: matched,
    scopedOfferIds: matched.map((offer) => offer.offerId),
    distinct: { products: distinctProducts.size, variants: distinctVariants.size, offers: matched.length, sellers: distinctSellers.size },
    serverOwned: false,
  };
}

/** Cart-line scope check used by the preview evaluator; server-owned sets fail closed in samples. */
export function previewItemScopeMatchesLine(
  scope: PreviewItemScope,
  line: { offerId: string; variantId: string; categoryId: string; brandId: string; sellerPartyId: string; unitPriceMinor: number },
  ctx: PreviewItemScopeContext,
): boolean {
  const sample = PREVIEW_ITEM_SCOPE_OFFERS.find((offer) => offer.offerId === line.offerId);
  const facts: PreviewItemOfferFacts = sample
    ? {
        offerId: line.offerId, productId: sample.productId, variantId: sample.variantId,
        categoryId: sample.categoryId, brandId: sample.brandId, sellerPartyId: sample.sellerPartyId,
        unitPriceMinor: line.unitPriceMinor, currency: sample.currency, active: sample.active,
      }
    : {
        offerId: line.offerId, productId: previewOfferProductId(line.offerId), variantId: line.variantId,
        categoryId: line.categoryId, brandId: line.brandId, sellerPartyId: line.sellerPartyId,
        unitPriceMinor: line.unitPriceMinor, currency: ctx.currency, active: true,
      };
  if (scope.mode === "all") return authorized(facts, ctx);
  if (scope.mode === "dynamic") return authorized(facts, ctx) && selectorGroupMatches(scope.dynamic, facts, ctx);
  if (scope.mode === "direct") {
    if ((scope.direct.serverSelection?.memberCount ?? 0) > 0) return false; // server-owned membership cannot be fabricated in sample
    return previewItemScopeMatchesFacts(scope, facts, ctx);
  }
  return false;
}

/** SetPrice per-Offer guard shared by validation and tests: strictly below current price, currency/scope match. */
export function previewSetPriceOfferEligible(
  offer: OwnerRef,
  specialPriceMinor: number,
  ctx: { currency: string; ownerSellerId?: string | null },
): boolean {
  const price = offer.price;
  if (!price || price.amount === null || !Number.isSafeInteger(price.amount) || price.amount <= 0) return false;
  if (!Number.isSafeInteger(specialPriceMinor) || specialPriceMinor <= 0) return false;
  if (price.currency !== ctx.currency) return false;
  if (ctx.ownerSellerId && price.sellerId !== ctx.ownerSellerId) return false;
  return price.amount > specialPriceMinor;
}

/**
 * S11-A ITEM-SCOPE-REFACTOR — campaign-first participation & funding helpers (preview model only).
 * Sellers are derived from rule item scopes and gift-supply dependencies, never invited manually.
 * Responses are visibly fixture-simulated; no real consent, notification or contract is claimed.
 */
import type { ApprovedCatalogSnapshot } from "./catalog-snapshot.ts";
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import { PREVIEW_NOW_ISO } from "./preview-model-base.ts";
import { previewCampaignRules } from "./preview-model-campaign.ts";
import type { PreviewItemScope, PreviewItemScopeContext } from "./preview-model-item-scope.ts";
import { PREVIEW_ITEM_SCOPE_OFFERS, previewResolveItemScope } from "./preview-model-item-scope.ts";
import type { PreviewConditionNode } from "./preview-model-conditions.ts";
import { PREVIEW_OFFERS, PREVIEW_SELLERS, legacyApprovedCatalog } from "./catalog.ts";
import { PREVIEW_SHARED_BUNDLE, PREVIEW_PARTNERS, previewFundingPlanFor, previewResolveFundingPlan, type PreviewEdition, type PreviewFundingPlan } from "./preview-model-final-preview.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { previewGiftIsV2 } from "./preview-gift-candidates.ts";
import type { PreviewGiftValuationRowInput } from "./preview-funding-model.ts";

export type PreviewSellerResponse = "pending" | "accepted" | "declined" | "no-response";
export type PreviewSellerParticipationRecord = { response: PreviewSellerResponse; acceptedTermsFingerprint?: string };
export type PreviewParticipationState = {
  /** ISO date/time; must precede campaign start for marketplace campaigns. */
  responseDeadline?: string;
  responses?: Record<string, PreviewSellerParticipationRecord>;
  /**
   * Local design-preview review marker only; no real dispatch or notification.
   */
  requestSentAt?: string;
  /** Material terms at the last confirmed preview review. */
  requestFingerprint?: string;
};

export type PreviewParticipationRole = "selling" | "gift-supplier";
export type PreviewParticipationCandidate = { sellerId: string; labels?: Record<string, string>; roles: PreviewParticipationRole[] };
export type PreviewParticipationConsequence = {
  mode: "implicit-store" | "seller-owned" | "platform";
  candidates: PreviewParticipationCandidate[];
  accepted: string[];
  pending: string[];
  declined: string[];
  noResponse: string[];
  termsChanged: string[];
  excluded: string[];
  issues: PreviewParticipationIssueCode[];
  candidatesPending: boolean;
  candidateTotal?: number;
  /** No relevant eligible scope configured yet — a draft-definition gap, not an error/zero state. */
  scopeUnconfigured?: boolean;
  /** The authoritative seller resolution request failed — a retryable request failure, not empty. */
  scopeFailed?: boolean;
  /** The authoritative seller resolution is still in flight — distinct from a valid empty result. */
  scopeLoading?: boolean;
};
export type PreviewParticipationIssueCode =
  | "participation-deadline-missing" | "participation-deadline-invalid" | "participation-deadline-after-start"
  | "participation-candidates-pending" | "participation-no-accepted-sellers";

const SAMPLE_SELLER_LABELS: Readonly<Record<string, Record<string, string>>> = {
  "sample-seller-health": { "lang-fa": "سلامت‌کالا", "lang-en": "Salamat Kala", "lang-ru": "Саламат Кала" },
  "sample-seller-green": { "lang-fa": "بازار سبز", "lang-en": "Green Market", "lang-ru": "Грин Маркет" },
  "sample-seller-sport": { "lang-fa": "اسپرت‌لند", "lang-en": "Sportland", "lang-ru": "Спортленд" },
};
export function previewSellerLabels(sellerId: string, catalog = legacyApprovedCatalog()): Record<string, string> | undefined {
  if (!catalog.operational && SAMPLE_SELLER_LABELS[sellerId]) return SAMPLE_SELLER_LABELS[sellerId];
  const fixture = catalog.PREVIEW_SELLERS.find((row) => row.id === sellerId);
  if (fixture) return { ...fixture.labels, "lang-ru": fixture.labels["lang-en"] ?? fixture.id };
  return catalog.operational ? undefined : { "lang-en": sellerId };
}

function sellerFromLegacyOffers(ids: readonly string[]): string[] {
  const sellers = new Set<string>();
  for (const id of ids) {
    const preview = PREVIEW_OFFERS.find((offer) => offer.id === id);
    if (preview) sellers.add(preview.sellerPartyId);
    const sample = PREVIEW_ITEM_SCOPE_OFFERS.find((offer) => offer.offerId === id);
    if (sample) sellers.add(sample.sellerPartyId);
  }
  return [...sellers];
}

function sellersForLegacyValue(field: string, values: readonly string[]): string[] {
  if (field === "sellerPartyId" || field === "seller") return [...values];
  if (field === "offerId" || field === "offer") return sellerFromLegacyOffers(values);
  const sellers = new Set<string>();
  for (const sample of PREVIEW_ITEM_SCOPE_OFFERS) {
    const hit = (field === "categoryId" || field === "category") ? values.includes(sample.categoryId)
      : (field === "brandId" || field === "brand") ? values.includes(sample.brandId)
        : (field === "productId" || field === "product") ? values.includes(sample.productId)
          : (field === "variantId" || field === "variant") ? values.includes(sample.variantId) : false;
    if (hit) sellers.add(sample.sellerPartyId);
  }
  for (const offer of PREVIEW_OFFERS) {
    const hit = (field === "categoryId" || field === "category") ? values.includes(offer.categoryId)
      : (field === "brandId" || field === "brand") ? values.includes(offer.brandId) : false;
    if (hit) sellers.add(offer.sellerPartyId);
  }
  return [...sellers];
}

function legacySellerCandidates(condition: PreviewConditionNode, rewards: readonly PreviewReward[], collector: Set<string>): void {
  const visit = (node: PreviewConditionNode) => {
    if (node.kind === "group") { node.children.forEach(visit); return; }
    const owner = node.ownerCondition;
    if (owner && ["offer", "variant", "brand", "category", "seller"].includes(owner.type)) {
      if (owner.mode === "dynamic") {
        const leaves: Array<{ field: string; ids: string[] }> = [];
        const walkSelector = (child: import("./preview-owner-conditions.ts").SelectorNode): void => {
          if (child.kind === "group") { for (const grandchild of child.children) walkSelector(grandchild); return; }
          leaves.push({ field: child.field, ids: child.refs.map((ref) => ref.id) });
        };
        walkSelector(owner.selector);
        for (const leaf of leaves) for (const seller of sellersForLegacyValue(leaf.field, leaf.ids)) collector.add(seller);
      } else {
        for (const seller of sellersForLegacyValue(owner.type, owner.refs.map((ref) => ref.id))) collector.add(seller);
      }
    } else if (!owner && ["offerId", "variantId", "categoryId", "brandId", "sellerPartyId"].includes(node.field)) {
      const values = node.value.kind === "set" ? node.value.values : [];
      for (const seller of sellersForLegacyValue(node.field, values)) collector.add(seller);
    }
  };
  visit(condition);
  for (const reward of rewards) {
    if (reward.kind === "line-percentage" || reward.kind === "line-fixed" || reward.kind === "quantity-tier"
        || reward.kind === "nth-item" || reward.kind === "gift-line" || reward.kind === "line-target-price") {
      const target = reward.target;
      if (target.kind === "offer" || target.kind === "category" || target.kind === "brand" || target.kind === "seller") {
        for (const seller of sellersForLegacyValue(target.kind, target.ids)) collector.add(seller);
      }
    }
  }
}

function giftSupplierSellers(reward: PreviewReward, collector: Set<string>): void {
  if (reward.kind !== "gift-line") return;
  if (previewGiftIsV2(reward.design)) {
    for (const item of reward.design?.giftItems ?? []) {
      if (item && typeof item.sellerId === "string" && item.sellerId.trim()) collector.add(item.sellerId);
    }
    return;
  }
  if (reward.giftMode === "pack") { collector.add(PREVIEW_SHARED_BUNDLE.sellerPartyId); return; }
  if (giftSupplierFromOffer(reward.giftVariantId)) collector.add(giftSupplierFromOffer(reward.giftVariantId)!);
  for (const choice of reward.choices ?? []) {
    const seller = giftSupplierFromOffer(choice);
    if (seller) collector.add(seller);
  }
  for (const option of reward.design?.choiceOptions ?? []) {
    const seller = giftSupplierFromOffer(option.offerId);
    if (seller) collector.add(seller);
  }
}

export function giftSupplierFromOffer(offerId: string, catalog = legacyApprovedCatalog()): string | null {
  if (!offerId) return null;
  const classic = catalog.PREVIEW_OFFERS.find((offer) => offer.id === offerId);
  if (classic) return classic.sellerPartyId;
  const sample = catalog.operational ? undefined : PREVIEW_ITEM_SCOPE_OFFERS.find((offer) => offer.offerId === offerId);
  return sample?.sellerPartyId ?? null;
}

export function previewParticipationScope(campaign: PreviewCampaign, edition: PreviewEdition): {
  mode: PreviewParticipationConsequence["mode"];
  sellerId: string | null;
  candidates: string[];
  candidateRoles: Record<string, PreviewParticipationRole[]>;
  candidatesPending: boolean;
} {
  if (edition === "single-store") return { mode: "implicit-store", sellerId: null, candidates: [], candidateRoles: {}, candidatesPending: false };
  const ownerSeller = campaign.ownerSellerId ?? (edition === "marketplace-seller" ? "seller-1" : null);
  if (ownerSeller) return { mode: "seller-owned", sellerId: ownerSeller, candidates: [ownerSeller], candidateRoles: { [ownerSeller]: ["selling"] }, candidatesPending: false };
  const selling = new Set<string>();
  const gift = new Set<string>();
  let pending = false;
  const ctx: PreviewItemScopeContext = { market: "IR", currency: campaign.currencyCode ?? "IRR", authorizedSellerId: null };
  for (const rule of previewCampaignRules(campaign)) {
    const scope: PreviewItemScope | undefined = rule.itemScope;
    if (scope) {
      const direct = scope.direct;
      if (scope.mode === "direct" && (direct.serverSelection?.memberCount ?? 0) > 0) {
        pending = true; // server-owned selection membership cannot be expanded into candidate IDs in the browser
        for (const ref of direct.offers) if (ref.price?.sellerId) selling.add(ref.price.sellerId);
      } else if (scope.mode === "direct" && direct.offers.length > 0) {
        let resolved = false;
        const resolution = previewResolveItemScope(scope, { ctx });
        for (const offer of resolution.matchedOffers) { selling.add(offer.sellerPartyId); resolved = true; }
        for (const ref of direct.offers) if (ref.price?.sellerId) { selling.add(ref.price.sellerId); resolved = true; }
        if (!resolved && (direct.products.length > 0 || direct.variants.length > 0)) pending = true;
      } else {
        const resolution = previewResolveItemScope(scope, { ctx });
        if (resolution.serverOwned) pending = true;
        for (const offer of resolution.matchedOffers) selling.add(offer.sellerPartyId);
        if (scope.mode === "all") {
          // An all-items scope authorizes every active line in the campaign currency (see
          // previewItemScopeMatchesLine), which includes the classic preview catalog offers used by
          // simulator scenarios; those fixture sellers are real candidates for this scope.
          for (const seller of PREVIEW_SELLERS) selling.add(seller.id);
        }
      }
    } else if (rule.rewards.some((reward) => reward.kind !== "shipping" && reward.kind !== "loyalty-points")) {
      const legacy = new Set<string>();
      legacySellerCandidates(rule.condition, rule.rewards, legacy);
      if (legacy.size === 0) pending = true; // legacy scope needs server-side resolution before seller discovery
      legacy.forEach((seller) => selling.add(seller));
    }
    for (const reward of rule.rewards) giftSupplierSellers(reward, gift);
  }
  const candidateRoles: Record<string, PreviewParticipationRole[]> = {};
  const candidates = [...new Set([...selling, ...gift])].sort();
  for (const sellerId of candidates) {
    const roles: PreviewParticipationRole[] = [];
    if (selling.has(sellerId)) roles.push("selling");
    if (gift.has(sellerId)) roles.push("gift-supplier");
    candidateRoles[sellerId] = roles;
  }
  return { mode: "platform", sellerId: null, candidates, candidateRoles, candidatesPending: pending };
}

export function previewParticipationDeadlineIssues(campaign: PreviewCampaign, edition: PreviewEdition): PreviewParticipationIssueCode[] {
  if (edition === "single-store") return [];
  if (campaign.ownerSellerId || edition === "marketplace-seller") return [];
  const issues: PreviewParticipationIssueCode[] = [];
  const deadline = campaign.participation?.responseDeadline?.trim() ?? "";
  if (!deadline) issues.push("participation-deadline-missing");
  else {
    const deadlineAt = Date.parse(deadline);
    const startAt = Date.parse(campaign.validFrom);
    if (!Number.isFinite(deadlineAt)) issues.push("participation-deadline-invalid");
    else if (Number.isFinite(startAt) && deadlineAt >= startAt) issues.push("participation-deadline-after-start");
  }
  return issues;
}

/** Deterministic material-terms fingerprint: any material change invalidates previous acceptance. */
export function previewMaterialTermsFingerprint(campaign: PreviewCampaign, scopeFingerprints?: Record<string, string | null | undefined>): string {
  const material = {
    currencyCode: campaign.currencyCode ?? "",
    ownerSellerId: campaign.ownerSellerId ?? null,
    validFrom: campaign.validFrom,
    validTo: campaign.validTo,
    deadline: campaign.participation?.responseDeadline ?? "",
    rules: previewCampaignRules(campaign).map((rule) => ({ id: rule.id, condition: rule.condition, rewards: rule.rewards, itemScope: rule.itemScope ?? null })),
    fundingPlan: campaign.fundingPlan ?? null,
    benefitFunding: campaign.benefitFunding ?? null,
    // v2 funding is materially different from legacy: changing a share must invalidate acceptance.
    fundingPlanV2: campaign.fundingPlanV2 ?? null,
    benefitFundingV2: campaign.benefitFundingV2 ?? null,
    finalLimits: campaign.finalLimits ?? null,
    // Material v2 caps: budget, general caps, per-benefit/tier caps and funder commitments must
    // invalidate a previous seller acceptance. Funder rows are ordered by their stable key so the
    // fingerprint never depends on authoring order.
    limitsV2: campaign.limitsV2
      ? {
          version: campaign.limitsV2.version,
          budget: campaign.limitsV2.budget,
          maxOrders: campaign.limitsV2.maxOrders,
          maxUsesPerCustomer: campaign.limitsV2.maxUsesPerCustomer,
          perCustomerPeriod: campaign.limitsV2.perCustomerPeriod,
          maxMonetaryPerOrderMinor: campaign.limitsV2.maxMonetaryPerOrderMinor,
          benefitCaps: campaign.limitsV2.benefitCaps,
          tierCaps: campaign.limitsV2.tierCaps,
          funderLimits: [...campaign.limitsV2.funderLimits]
            .sort((a, b) => a.key.localeCompare(b.key))
            .map((row) => ({ key: row.key, capMinor: row.capMinor })),
        }
      : null,
    targetCustomers: campaign.targetCustomers ?? null,
    scopeFingerprints: scopeFingerprints ?? null,
  };
  const text = JSON.stringify(material);
  let h1 = 0x811c9dc5, h2 = 0x9e3779b9;
  for (let index = 0; index < text.length; index += 1) {
    const code = text.charCodeAt(index);
    h1 = Math.imul(h1 ^ code, 16777619) >>> 0;
    h2 = Math.imul(h2 + code, 16777619) >>> 0;
  }
  return h1.toString(16).padStart(8, "0") + h2.toString(16).padStart(8, "0");
}

export type PreviewResolvedParticipationInput = {
  sellerIds: string[];
  pending?: boolean;
  failed?: boolean;
  unconfigured?: boolean;
  truncated?: boolean;
  candidateTotal?: number;
  scopeFingerprints?: Record<string, string | null | undefined>;
};

/** Gift-supply sellers derived from the campaign itself, independent of the Items-scope read path. */
function campaignGiftSuppliers(campaign: PreviewCampaign, catalog: ApprovedCatalogSnapshot): Set<string> {
  const gift = new Set<string>();
  for (const rule of previewCampaignRules(campaign)) for (const reward of rule.rewards) {
    if (!catalog.operational) giftSupplierSellers(reward, gift);
    else for (const row of previewGiftValuationInputs(reward, catalog)) if (row.supplierId) gift.add(row.supplierId);
  }
  return gift;
}

export function previewParticipationConsequence(campaign: PreviewCampaign, edition: PreviewEdition, resolved?: PreviewResolvedParticipationInput, nowIso: string = PREVIEW_NOW_ISO, catalog = legacyApprovedCatalog()): PreviewParticipationConsequence {
  const sellerId = campaign.ownerSellerId ?? null;
  const scope: ReturnType<typeof previewParticipationScope> = !catalog.operational ? previewParticipationScope(campaign, edition)
    : edition === "single-store" ? { mode: "implicit-store", sellerId: null, candidates: [], candidateRoles: {}, candidatesPending: false }
    : sellerId ? { mode: "seller-owned", sellerId, candidates: [sellerId], candidateRoles: { [sellerId]: ["selling"] }, candidatesPending: false }
    : { mode: "platform", sellerId: null, candidates: [], candidateRoles: {}, candidatesPending: true };
  const useResolved = scope.mode === "platform" && resolved !== undefined;
  // Resolved scope carries selling sellers only; gift-supply roles always come from the campaign so
  // supplier-only sellers are never dropped (or granted selling permission) by the resolved path.
  const resolvedIds = useResolved ? [...new Set(resolved!.sellerIds)].sort() : [];
  const giftSuppliers = scope.mode === "platform" ? campaignGiftSuppliers(campaign, catalog) : new Set<string>();
  const candidateIds = useResolved ? [...new Set([...resolvedIds, ...giftSuppliers])].sort() : scope.candidates;
  const candidates: PreviewParticipationCandidate[] = candidateIds.map((sellerId) => {
    const roles: PreviewParticipationRole[] = [];
    const selling = useResolved ? resolvedIds.includes(sellerId) : (scope.candidateRoles[sellerId] ?? []).includes("selling");
    if (selling) roles.push("selling");
    if (giftSuppliers.has(sellerId)) roles.push("gift-supplier");
    return { sellerId, labels: previewSellerLabels(sellerId, catalog), roles };
  });
  const candidatesPending = useResolved ? Boolean(resolved!.pending || resolved!.truncated) : scope.candidatesPending;
  const issues: PreviewParticipationIssueCode[] = [];
  if (scope.mode === "platform") {
    issues.push(...previewParticipationDeadlineIssues(campaign, edition));
    if (candidatesPending) issues.push("participation-candidates-pending");
  }
  const fingerprint = previewMaterialTermsFingerprint(campaign, useResolved ? resolved!.scopeFingerprints : undefined);
  const accepted: string[] = [];
  const pending: string[] = [];
  const declined: string[] = [];
  const noResponse: string[] = [];
  const termsChanged: string[] = [];
  if (scope.mode === "seller-owned" && scope.sellerId) {
    // The authenticated owner participates implicitly for its own authorized role only.
    accepted.push(scope.sellerId);
  } else if (scope.mode === "platform" && !catalog.operational) {
    // Simulated response records and the fixed preview clock never represent actual consent.
    const deadline = campaign.participation?.responseDeadline?.trim() ?? "";
    const deadlineAt = Date.parse(deadline);
    const nowAt = Date.parse(nowIso);
    const windowClosed = Number.isFinite(deadlineAt) && Number.isFinite(nowAt) && nowAt >= deadlineAt;
    for (const sellerId of candidates.map(row => row.sellerId)) {
      const record = campaign.participation?.responses?.[sellerId];
      if (!record || record.response === "pending") {
        // Pending is a real state only inside the window; after the cutoff it deterministically
        // becomes «بدون پاسخ» rather than staying indefinitely pending.
        if (windowClosed) noResponse.push(sellerId); else pending.push(sellerId);
        continue;
      }
      if (record.response === "accepted") {
        if (!record.acceptedTermsFingerprint || record.acceptedTermsFingerprint !== fingerprint) termsChanged.push(sellerId);
        else accepted.push(sellerId);
      } else if (record.response === "declined") declined.push(sellerId);
      else noResponse.push(sellerId);
    }
    if (candidates.length > 0 && accepted.length === 0) issues.push("participation-no-accepted-sellers");
  }
  const excluded = [...pending, ...declined, ...noResponse, ...termsChanged];
  return {
    mode: scope.mode, candidates, accepted, pending, declined, noResponse, termsChanged, excluded, issues, candidatesPending,
    candidateTotal: useResolved && resolved!.truncated ? Math.max(resolved!.candidateTotal ?? 0, candidates.length) : candidates.length,
    // Only meaningful for a platform campaign whose scope resolution is the source of truth; a
    // seller-owned/implicit-store campaign has no external scope read to fail or leave unconfigured.
    scopeUnconfigured: useResolved ? Boolean(resolved!.unconfigured) : false,
    scopeFailed: useResolved ? Boolean(resolved!.failed) : false,
    scopeLoading: useResolved ? Boolean(resolved!.pending) : Boolean(scope.candidatesPending),
  };
}

/** Seller is admitted for execution only when accepted (implicit store always admitted). */
export function previewSellerAdmitted(consequence: PreviewParticipationConsequence, sellerId: string): boolean {
  if (consequence.mode === "implicit-store") return true;
  if (consequence.mode === "seller-owned") return consequence.accepted.includes(sellerId);
  return consequence.accepted.includes(sellerId);
}

export type PreviewGiftValuationAuthority = {
  authority: "marketplace" | "supplier" | "ambiguous";
  marketplaceShareBps: number;
  supplierIds: string[];
};

function giftSupplierIds(reward: PreviewReward): string[] {
  if (reward.kind !== "gift-line") return [];
  const sellers = new Set<string>();
  giftSupplierSellers(reward, sellers);
  return [...sellers].sort();
}

export function previewGiftFundingPlan(campaign: PreviewCampaign, edition: PreviewEdition, reward: PreviewReward): PreviewFundingPlan {
  const defaultPlan = campaign.fundingPlan ?? previewFundingPlanFor(edition === "marketplace-seller" || campaign.ownerSellerId ? "seller" : "platform", edition);
  return previewResolveFundingPlan(defaultPlan, campaign.benefitFunding ?? {}, reward.id);
}

/** PROMO-GIFT-OFFER-VALUATION-001 authority matrix, resolved per actual gift funding allocation. */
export function previewGiftValuationAuthority(campaign: PreviewCampaign, edition: PreviewEdition, reward: PreviewReward): PreviewGiftValuationAuthority {
  const plan = previewGiftFundingPlan(campaign, edition, reward);
  const marketplaceShareBps = edition === "single-store"
    ? 0
    : plan.allocations.filter((row) => row.partyType === "platform" && row.shareBps > 0).reduce((sum, row) => sum + row.shareBps, 0);
  const supplierIds = giftSupplierIds(reward);
  if (marketplaceShareBps > 0) return { authority: "marketplace", marketplaceShareBps, supplierIds };
  if (supplierIds.length === 1) return { authority: "supplier", marketplaceShareBps: 0, supplierIds };
  return { authority: "ambiguous", marketplaceShareBps: 0, supplierIds };
}

export function previewGiftValuationIssues(campaign: PreviewCampaign, edition: PreviewEdition, reward: PreviewReward): Array<"gift-valuation-missing" | "gift-valuation-not-marketplace" | "gift-valuation-authority-ambiguous"> {
  if (reward.kind !== "gift-line") return [];
  const authority = previewGiftValuationAuthority(campaign, edition, reward);
  if (authority.authority === "ambiguous") return ["gift-valuation-authority-ambiguous"];
  if (authority.authority === "supplier") return ["gift-valuation-not-marketplace"];
  const amount = reward.design?.giftValuationMinor;
  if (amount === undefined || amount === null || !Number.isSafeInteger(amount) || amount <= 0) return ["gift-valuation-missing"];
  return [];
}

/**
 * Distinct gift identities inside one reward, each with its own supplier. This is the granularity
 * the funding valuation authority is evaluated at: one v2 collection may contain many offers,
 * bundles and suppliers, so a single scalar on the reward is not sufficient.
 */
export function previewGiftValuationInputs(reward: PreviewReward, catalog = legacyApprovedCatalog()): PreviewGiftValuationRowInput[] {
  if (reward.kind !== "gift-line" && reward.kind !== "quantity-tier" && reward.kind !== "spend-tier") return [];
  const rows: PreviewGiftValuationRowInput[] = [];
  if (reward.kind === "gift-line" && previewGiftIsV2(reward.design)) {
    for (const item of reward.design?.giftItems ?? []) {
      if (!item || !item.key) continue;
      rows.push({ key: item.key, title: item.productTitle, supplierId: item.sellerId?.trim() ? item.sellerId : null, supplierName: item.sellerName, quantity: item.quantity });
    }
    return rows;
  }
  if (reward.kind === "gift-line") {
    if (reward.giftMode === "pack") {
      for (const component of reward.components ?? []) {
        rows.push({
          key: `pack:${component.offerId}`, title: component.offerId,
          supplierId: giftSupplierFromOffer(component.offerId, catalog), quantity: component.quantity,
        });
      }
      return rows;
    }
    const offers = reward.giftMode === "choice"
      ? [...(reward.choices ?? []), ...(reward.design?.choiceOptions ?? []).map((option) => option.offerId)]
      : [reward.giftVariantId];
    for (const offerId of offers) {
      if (!offerId) continue;
      rows.push({ key: `gift:${offerId}`, title: offerId, supplierId: giftSupplierFromOffer(offerId, catalog), quantity: reward.giftQty });
    }
    return rows;
  }
  // Tier gift components: only when the tier row carries an explicit gift identity.
  for (const tier of reward.tiers) {
    for (const benefit of tier.benefits ?? []) {
      if (!benefit.giftOfferId) continue;
      rows.push({
        key: `${tier.id}:${benefit.giftOfferId}`, title: benefit.giftMeta?.productTitle ?? benefit.giftOfferId,
        supplierId: giftSupplierFromOffer(benefit.giftOfferId, catalog), supplierName: benefit.giftMeta?.sellerName, quantity: benefit.giftQty ?? 1,
      });
    }
  }
  return rows;
}

export { PREVIEW_PARTNERS };

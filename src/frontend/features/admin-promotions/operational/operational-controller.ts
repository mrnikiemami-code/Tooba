/**
 * Operational transport controller for the approved promotion workspace.
 * Reads and persists the real campaign through the authorized typed Host APIs and maps
 * between server snapshots and the owner-approved authoring model. No fixture data.
 */
import {
  createCampaignConditionApi,
  type CampaignConditionApi,
  type CampaignConditionNode,
  type CampaignConditionRule,
} from "../api/campaign-condition-api.ts";
import {
  CampaignCustomerApiError,
  createCampaignCustomerSelectionApi,
  type CampaignCustomerCommitted,
  type CampaignCustomerOwner,
} from "../api/campaign-customer-selection-api.ts";
import {
  createCampaignCustomerTreeApi,
  type CampaignCustomerTreeDefinition,
  type CampaignCustomerTreeSnapshot,
} from "../api/campaign-customer-tree-api.ts";
import {
  createCampaignContractApi,
  type CampaignContractSnapshot,
} from "../api/campaign-contract-api.ts";
import {
  createCommercialCampaignApi,
  type CommercialCampaignDraft,
} from "../api/commercial-campaign-api.ts";
import {
  loadPromotionReferencePage,
  type PromotionOfferPurpose,
  type PromotionPagedReferenceKind,
  type PromotionReferenceRow,
} from "../api/condition-reference-api.ts";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";
import { previewEmptyCustomerTarget } from "../approved/preview-model-customers.ts";
import { previewEmptyItemScope } from "../approved/preview-model-item-scope.ts";
import type { PreviewEdition } from "../approved/preview-model-final-preview.ts";
import { isGuid } from "./preview-ids.ts";
import { assembleOperationalCampaign } from "./preview-campaign-assembler.ts";
import { mapPreviewCampaignToContractDocument, type ContractReverseOptions } from "./preview-contract-mapper.ts";
import { mapPreviewCustomerTarget, type DirectCustomerCriterion } from "./preview-customer-mapper.ts";
import { mapPreviewRuleTree, type RuleTreeRead } from "./preview-rule-tree-mapper.ts";
import type { ScopeSetMembers } from "./preview-scope-mapper.ts";
import type {
  PromotionWorkspaceController,
  WorkspaceListStatus,
  WorkspaceOpenResult,
  WorkspaceOpenStatus,
} from "../approved/workspace-controller.ts";

export type OperationalRuntime = {
  owner: CampaignCustomerOwner;
  request: (path: string, init: RequestInit) => Promise<Response>;
  locale: string;
  edition?: PreviewEdition;
  sellerAuthorized?: boolean;
  authenticatedSellerPartyId?: string;
  now?: () => string;
};

export class OperationalMappingError extends Error {
  readonly issues: string[];
  constructor(issues: readonly string[]) {
    super(issues.length > 0 ? issues.join(" • ") : "operational.mapping-failed");
    this.issues = issues.length > 0 ? [...issues] : ["operational.mapping-failed"];
    this.name = "OperationalMappingError";
  }
}

const newUuid = (): string => globalThis.crypto.randomUUID();

function issuesOf(error: unknown): string[] {
  if (error instanceof OperationalMappingError) return error.issues;
  if (error instanceof CampaignCustomerApiError) return [error.code || `admin.http.${error.status}`];
  if (error instanceof RangeError) return [error.message || "invalid-input"];
  if (error instanceof Error) return [error.message || "operational.failed"];
  return ["operational.failed"];
}

/* ————————————————————— authoritative reference labels ————————————————————— */

type ReferenceLookup = {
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

async function loadReferenceRows(
  kind: PromotionPagedReferenceKind,
  ids: readonly string[],
  purpose: PromotionOfferPurpose = "gift",
): Promise<Map<string, PromotionReferenceRow>> {
  const map = new Map<string, PromotionReferenceRow>();
  const isMarket = kind === "market";
  const unique = [...new Set(
    ids
      .map(id => id.trim())
      .filter(id => (isMarket ? id.length > 0 : isGuid(id)))
      .map(id => (isMarket ? id.toUpperCase() : id.toLowerCase())),
  )];
  for (let index = 0; index < unique.length; index += 20) {
    const chunk = unique.slice(index, index + 20);
    try {
      const page = await loadPromotionReferencePage(kind, "", 1, chunk, purpose);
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

function buildReferenceLookup(parts: Omit<ReferenceLookup, "labelOf">): ReferenceLookup {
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

function collectContractReferences(contract: CampaignContractSnapshot, out: {
  offers: Set<string>; products: Set<string>; bundles: Set<string>;
}): void {
  const document = contract.document;
  if (!document) return;
  for (const benefit of document.benefits) {
    if (benefit.bundleId && isGuid(benefit.bundleId)) out.bundles.add(benefit.bundleId);
    for (const gift of benefit.giftItems) {
      if (gift.offerId && isGuid(gift.offerId)) out.offers.add(gift.offerId);
      if (gift.bundleId && isGuid(gift.bundleId)) out.bundles.add(gift.bundleId);
    }
    for (const target of benefit.setPriceTargets) {
      if (isGuid(target.offerId)) out.offers.add(target.offerId);
    }
    for (const item of benefit.combinationItems) {
      if (isGuid(item.productId)) out.products.add(item.productId);
    }
    for (const tier of benefit.tiers) {
      for (const gift of tier.gifts) {
        if (gift.offerId && isGuid(gift.offerId)) out.offers.add(gift.offerId);
        if (gift.bundleId && isGuid(gift.bundleId)) out.bundles.add(gift.bundleId);
      }
    }
  }
}

function collectTreeReferences(trees: readonly RuleTreeRead[], out: {
  offers: Set<string>; products: Set<string>; variants: Set<string>;
  sellers: Set<string>; brands: Set<string>; categories: Set<string>; markets: Set<string>;
}): void {
  for (const tree of trees) {
    const nodes: CampaignConditionNode[] = [tree.root];
    for (const list of tree.children.values()) nodes.push(...list);
    for (const node of nodes) {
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

/* ————————————————————— server readers ————————————————————— */

async function readAllRules(api: CampaignConditionApi, campaignId: string): Promise<{
  rules: CampaignConditionRule[]; campaignRevision: number;
}> {
  const rules: CampaignConditionRule[] = [];
  let campaignRevision = 0;
  let page = 1;
  for (;;) {
    const result = await api.readRules(campaignId, page);
    rules.push(...result.rows);
    campaignRevision = result.campaignRevision;
    if (result.rows.length === 0 || rules.length >= result.totalCount) break;
    if (++page > 10000) break;
  }
  return { rules, campaignRevision };
}

async function readAllChildren(
  api: CampaignConditionApi, promotionId: string, versionId: string, parentId: string,
): Promise<CampaignConditionNode[]> {
  const all: CampaignConditionNode[] = [];
  let page = 1;
  for (;;) {
    const result = await api.readChildren(promotionId, versionId, parentId, page);
    all.push(...result.rows);
    if (result.rows.length === 0 || all.length >= result.totalCount) break;
    if (++page > 10000) break;
  }
  return all.sort((a, b) => a.sortOrder - b.sortOrder || a.nodeId.localeCompare(b.nodeId));
}

async function readCommittedMemberIds(
  api: CampaignConditionApi, promotionId: string, versionId: string, selectionSetId: string,
): Promise<string[]> {
  if (!isGuid(selectionSetId)) return [];
  const ids: string[] = [];
  let after: string | null = null;
  for (;;) {
    const page = await api.readCommittedMembers(promotionId, versionId, selectionSetId.toLowerCase(), after);
    ids.push(...page.referenceIds);
    if (!page.nextCursor || page.nextCursor === after || page.referenceIds.length === 0
        || ids.length >= page.totalCount) break;
    after = page.nextCursor;
  }
  return [...new Set(ids)];
}

async function readFullTree(api: CampaignConditionApi, rule: CampaignConditionRule): Promise<RuleTreeRead> {
  const top = await api.readTree(rule.promotionId, rule.versionId, rule.rootNodeId);
  const children = new Map<string, CampaignConditionNode[]>();
  const members = new Map<string, string[]>();
  children.set(top.root.nodeId, top.children);
  const queue: CampaignConditionNode[] = [top.root, ...top.children];
  const seen = new Set<string>([top.root.nodeId, ...top.children.map(node => node.nodeId)]);
  while (queue.length > 0) {
    const node = queue.shift()!;
    if (node.nodeKind === "group" && node.nodeId !== top.root.nodeId) {
      const nodeChildren = await readAllChildren(api, rule.promotionId, rule.versionId, node.nodeId);
      children.set(node.nodeId, nodeChildren);
      for (const child of nodeChildren) {
        if (!seen.has(child.nodeId)) {
          seen.add(child.nodeId);
          queue.push(child);
        }
      }
    }
    if (node.selectionSetId && node.memberCount > 0) {
      members.set(node.nodeId, await readCommittedMemberIds(api, rule.promotionId, rule.versionId, node.selectionSetId));
    }
  }
  return { root: top.root, children, members };
}

async function readSelectedCustomerIds(
  api: ReturnType<typeof createCampaignCustomerSelectionApi>,
  sessionId: string, revision: number,
): Promise<string[]> {
  const ids: string[] = [];
  let page = 1;
  for (;;) {
    const result = await api.page(sessionId, revision, { page, pageSize: 20, sorts: [], filters: {}, search: "" }, true);
    for (const row of result.rows) ids.push(row.customerUserId.toLowerCase());
    if (result.rows.length === 0 || ids.length >= result.total) break;
    if (++page > 10000) break;
  }
  return [...new Set(ids)];
}

async function readDirectCustomers(
  runtime: OperationalRuntime, campaignId: string, snapshot: CampaignCustomerTreeSnapshot,
): Promise<Map<string, string[]>> {
  const result = new Map<string, string[]>();
  for (const node of snapshot.definition?.nodes ?? []) {
    if (node.kind !== "direct_customer") continue;
    const entry = snapshot.committed.get(node.id);
    if (!entry || entry.memberCount === 0) continue;
    const api = createCampaignCustomerSelectionApi({
      campaignId, owner: runtime.owner, side: node.side, criterionId: node.id,
    }, runtime.request);
    let sessionId: string | null = null;
    let revision = 0;
    try {
      const session = await api.begin(newUuid(), snapshot.campaignRevision, entry.setRevision);
      sessionId = session.sessionId;
      revision = session.revision;
      result.set(node.id, await readSelectedCustomerIds(api, sessionId, revision));
    } finally {
      if (sessionId) await api.cancel(sessionId, revision).catch(() => undefined);
    }
  }
  return result;
}

function buildReverseOptions(lookup: ReferenceLookup): ContractReverseOptions {
  return {
    offerLabelOf: id => lookup.labelOf(id),
    variantLabelOf: id => lookup.offers.get(id.toLowerCase())?.offer?.variantLabel ?? null,
    offerSellerOf: id => {
      const row = lookup.offers.get(id.toLowerCase());
      const sellerId = row?.price?.sellerId;
      if (!sellerId) return null;
      return { sellerId, sellerName: row.offer?.sellerLabel ?? lookup.labelOf(sellerId) };
    },
    bundleLabelOf: id => lookup.labelOf(id),
    bundleSellerOf: id => {
      const bundle = lookup.bundles.get(id.toLowerCase())?.bundle;
      if (!bundle?.sellerPartyId) return null;
      return { sellerId: bundle.sellerPartyId, sellerName: bundle.sellerLabel ?? lookup.labelOf(bundle.sellerPartyId) };
    },
    bundleComponentsOf: (id, revision) => {
      const bundle = lookup.bundles.get(id.toLowerCase())?.bundle;
      if (!bundle || bundle.bundleRevision !== revision) return null;
      return (bundle.components ?? []).map(component => ({
        offerId: component.offerId,
        quantity: component.quantity,
        availability: bundle.isPublishable ? ("available" as const) : ("unknown" as const),
      }));
    },
    productLabelOf: id => lookup.labelOf(id),
  };
}

export async function loadOperationalCampaign(
  runtime: OperationalRuntime, campaignId: string,
): Promise<WorkspaceOpenResult> {
  try {
    const commercialApi = createCommercialCampaignApi(runtime.owner, runtime.request, runtime.authenticatedSellerPartyId);
    const contractApi = createCampaignContractApi(runtime.owner, runtime.request);
    const conditionApi = createCampaignConditionApi(runtime.owner, runtime.request);
    const treeApi = createCampaignCustomerTreeApi({ campaignId, owner: runtime.owner }, runtime.request);
    const [commercial, contract, customerTree] = await Promise.all([
      commercialApi.read(campaignId),
      contractApi.read(campaignId),
      treeApi.snapshot(),
    ]);
    const rulePage = await readAllRules(conditionApi, campaignId);
    const trees: RuleTreeRead[] = [];
    for (const rule of rulePage.rules) trees.push(await readFullTree(conditionApi, rule));

    const wanted = {
      offers: new Set<string>(), products: new Set<string>(), variants: new Set<string>(),
      sellers: new Set<string>(), brands: new Set<string>(), categories: new Set<string>(),
      bundles: new Set<string>(), markets: new Set<string>(),
    };
    collectContractReferences(contract, wanted);
    collectTreeReferences(trees, wanted);
    const bundleIds = collectCampaignBundleIds(assembleOperationalCampaign({
      commercial, contract, rules: [], customerTree: null, labelOf: id => id,
    }).campaign);
    for (const id of bundleIds) wanted.bundles.add(id);
    if (contract.sellerPartyId && isGuid(contract.sellerPartyId)) wanted.sellers.add(contract.sellerPartyId);

    const [offers, products, variants, sellers, brands, categories, bundles, markets] = await Promise.all([
      loadReferenceRows("offer", [...wanted.offers]),
      loadReferenceRows("product", [...wanted.products]),
      loadReferenceRows("variant", [...wanted.variants]),
      loadReferenceRows("seller", [...wanted.sellers]),
      loadReferenceRows("brand", [...wanted.brands]),
      loadReferenceRows("category", [...wanted.categories]),
      loadReferenceRows("bundle", [...wanted.bundles]),
      loadReferenceRows("market", [...wanted.markets]),
    ]);
    const lookup = buildReferenceLookup({ offers, products, variants, sellers, brands, categories, bundles, markets });
    const directMembers = await readDirectCustomers(runtime, campaignId, customerTree);
    const assembled = assembleOperationalCampaign({
      commercial,
      contract,
      rules: rulePage.rules.map((rule, index) => ({ rule, tree: trees[index] ?? null })),
      customerTree,
      directMembers,
      reverse: buildReverseOptions(lookup),
      labelOf: lookup.labelOf,
    });
    return { campaign: assembled.campaign, issues: assembled.issues.map(issue => issue.code) };
  } catch (error) {
    return { campaign: null, issues: issuesOf(error) };
  }
}

export async function listOperationalCampaigns(runtime: OperationalRuntime): Promise<{
  campaigns: PreviewCampaign[]; issues: string[];
}> {
  const commercialApi = createCommercialCampaignApi(runtime.owner, runtime.request, runtime.authenticatedSellerPartyId);
  const contractApi = createCampaignContractApi(runtime.owner, runtime.request);
  const rows: CommercialCampaignDraft[] = [];
  let page = 1;
  for (;;) {
    const result = await commercialApi.list(page);
    rows.push(...result.rows);
    if (result.rows.length === 0 || rows.length >= result.totalCount) break;
    if (++page > 10000) break;
  }
  const campaigns: PreviewCampaign[] = [];
  const issues: string[] = [];
  for (const row of rows) {
    try {
      const contract = await contractApi.read(row.campaignId);
      const assembled = assembleOperationalCampaign({ commercial: row, contract, rules: [], customerTree: null });
      campaigns.push(assembled.campaign);
      issues.push(...assembled.issues.map(issue => issue.code));
    } catch (error) {
      issues.push(...issuesOf(error));
    }
  }
  return { campaigns, issues };
}

export async function createOperationalCampaign(
  runtime: OperationalRuntime, name: string,
): Promise<WorkspaceOpenResult> {
  try {
    const commercialApi = createCommercialCampaignApi(runtime.owner, runtime.request, runtime.authenticatedSellerPartyId);
    const finalName = (name ?? "").trim() || "New campaign";
    const now = new Date(runtime.now?.() ?? Date.now());
    const effectiveFrom = now.toISOString();
    const effectiveTo = new Date(now.getTime() + 30 * 24 * 60 * 60 * 1000).toISOString();
    const created = await commercialApi.create({ name: finalName, effectiveFrom, effectiveTo }, newUuid());
    return loadOperationalCampaign(runtime, created.campaignId);
  } catch (error) {
    return { campaign: null, issues: issuesOf(error) };
  }
}

/* ————————————————————— persistence ————————————————————— */

function definitionSignature(definition: CampaignCustomerTreeDefinition | null): string {
  if (!definition) return "";
  const nodes = [...definition.nodes]
    .map(node => ({
      id: node.id, parentId: node.parentId, side: node.side, sortOrder: node.sortOrder,
      kind: node.kind, operator: node.operator,
    }))
    .sort((a, b) => a.id.localeCompare(b.id));
  return JSON.stringify({ mode: definition.mode, nodes });
}

async function syncDirectCustomerSelection(
  runtime: OperationalRuntime, campaignId: string, criterion: DirectCustomerCriterion,
): Promise<void> {
  const api = createCampaignCustomerSelectionApi({
    campaignId, owner: runtime.owner, side: criterion.side, criterionId: criterion.criterionId,
  }, runtime.request);
  const entry: CampaignCustomerCommitted = await api.committed();
  const target = [...new Set(criterion.customerIds.map(id => id.toLowerCase()))];
  const session = await api.begin(newUuid(), entry.campaignRevision, entry.setRevision);
  let revision = session.revision;
  try {
    const current = new Set(await readSelectedCustomerIds(api, session.sessionId, revision));
    if (criterion.selectAll) {
      // The frozen predicate replaces prior membership: clear, apply explicit rows, then union
      // the server-verified all-matching snapshot confirmed by its own count and fingerprint.
      if (current.size > 0) {
        const cleared = await api.clear(session.sessionId, revision, newUuid());
        revision = cleared.revision;
      }
      for (let index = 0; index < target.length; index += 200) {
        const updated = await api.delta(session.sessionId, revision, newUuid(), target.slice(index, index + 200), []);
        revision = updated.revision;
      }
      const query = {
        page: 1, pageSize: 20, sorts: [],
        search: criterion.selectAll.search ?? "",
        filters: criterion.selectAll.filters,
        advancedFilter: criterion.selectAll.advancedFilter,
      };
      const preview = await api.preview(query);
      const selected = await api.selectAll(session.sessionId, revision, newUuid(), query, preview);
      revision = selected.revision;
      await api.confirm(session.sessionId, revision);
      return;
    }
    const targetSet = new Set(target);
    const add = target.filter(id => !current.has(id));
    const remove = [...current].filter(id => !targetSet.has(id));
    if (add.length === 0 && remove.length === 0) {
      await api.cancel(session.sessionId, revision).catch(() => undefined);
      return;
    }
    for (let index = 0; index < Math.max(add.length, remove.length); index += 200) {
      const addChunk = add.slice(index, index + 200);
      const removeChunk = remove.slice(index, index + 200);
      if (addChunk.length === 0 && removeChunk.length === 0) break;
      const updated = await api.delta(session.sessionId, revision, newUuid(), addChunk, removeChunk);
      revision = updated.revision;
    }
    await api.confirm(session.sessionId, revision);
  } catch (error) {
    await api.cancel(session.sessionId, revision).catch(() => undefined);
    throw error;
  }
}

type PreviewRuleShape = NonNullable<PreviewCampaign["rules"]>[number];

async function readScopeSetMembers(
  conditionApi: CampaignConditionApi, rule: CampaignConditionRule,
  previewRule: PreviewRuleShape,
): Promise<ScopeSetMembers> {
  const direct = previewRule.itemScope?.direct;
  if (!direct) return {};
  const members: ScopeSetMembers = {};
  const read = async (ref: { selectionSetId: string; memberCount: number } | null | undefined): Promise<string[] | null> => {
    if (!ref || ref.memberCount <= 0 || !isGuid(ref.selectionSetId)) return null;
    return readCommittedMemberIds(conditionApi, rule.promotionId, rule.versionId, ref.selectionSetId);
  };
  members.offerSet = await read(direct.offerSet);
  members.productSet = await read(direct.productSet);
  members.variantSet = await read(direct.variantSet);
  members.serverSelection = await read(direct.serverSelection);
  return members;
}

function ruleNameOf(campaign: PreviewCampaign, previewRule: PreviewRuleShape, contractName: string): string {
  const explicit = (previewRule.name ?? "").trim();
  if (explicit) return explicit.slice(0, 256);
  const localized = Object.values(campaign.names ?? {}).find(value => typeof value === "string" && value.trim());
  const fallback = (typeof localized === "string" && localized.trim()) || contractName.trim() || "Rule";
  return fallback.slice(0, 256);
}

async function saveRules(
  runtime: OperationalRuntime, conditionApi: CampaignConditionApi, campaignId: string,
  campaign: PreviewCampaign, campaignRevision: number, contractName: string, ownerSellerId: string | null,
): Promise<void> {
  const rulePage = await readAllRules(conditionApi, campaignId);
  const previewRules = campaign.rules ?? [];
  let serverRules = rulePage.rules;
  if (serverRules.length === 0) {
    const first = previewRules[0];
    if (first) {
      const appended = await conditionApi.appendRule(
        campaignId, ruleNameOf(campaign, first, contractName), campaignRevision,
      );
      serverRules = [appended.rule];
    }
  }
  for (let index = 0; index < previewRules.length; index += 1) {
    const previewRule = previewRules[index]!;
    const serverRule = serverRules.find(rule => rule.promotionId === previewRule.id.toLowerCase()) ?? serverRules[index];
    if (!serverRule) throw new OperationalMappingError(["rule.missing"]);
    const members = await readScopeSetMembers(conditionApi, serverRule, previewRule);
    const mapped = mapPreviewRuleTree({
      condition: previewRule.condition,
      itemScope: previewRule.itemScope ?? previewEmptyItemScope(),
      rule: { rewards: previewRule.rewards },
      currency: campaign.currencyCode ?? "",
      ownerSellerId,
      members,
    });
    if (!mapped.ok) throw new OperationalMappingError(mapped.issues.map(issue => issue.code));
    await conditionApi.replaceTree(serverRule.promotionId, {
      versionId: serverRule.versionId,
      expectedRevision: serverRule.revision,
      locale: runtime.locale,
      root: mapped.root,
    });
  }
}

export async function saveOperationalCampaign(
  runtime: OperationalRuntime, campaign: PreviewCampaign, description: string | undefined,
): Promise<WorkspaceOpenResult> {
  try {
    const campaignId = campaign.id;
    if (!isGuid(campaignId)) throw new OperationalMappingError(["campaign.id-invalid"]);
    const contractApi = createCampaignContractApi(runtime.owner, runtime.request);
    const conditionApi = createCampaignConditionApi(runtime.owner, runtime.request);
    const treeApi = createCampaignCustomerTreeApi({ campaignId, owner: runtime.owner }, runtime.request);

    const contract = await contractApi.read(campaignId);
    if (contract.lifecycle !== "draft") throw new OperationalMappingError(["contract.not-draft"]);

    const customerMapped = mapPreviewCustomerTarget(campaign.targetCustomers ?? previewEmptyCustomerTarget());
    if (!customerMapped.ok) throw new OperationalMappingError(customerMapped.issues.map(issue => issue.code));

    const currentTree = await treeApi.read();
    let campaignRevision = currentTree.campaignRevision;
    if (definitionSignature(currentTree.definition) !== definitionSignature(customerMapped.definition)) {
      const savedTree = await treeApi.save(campaignRevision, customerMapped.definition);
      campaignRevision = savedTree.campaignRevision;
    }
    if (customerMapped.directCriteria.length > 0) {
      for (const criterion of customerMapped.directCriteria) {
        await syncDirectCustomerSelection(runtime, campaignId, criterion);
      }
      const refreshed = await treeApi.read();
      campaignRevision = refreshed.campaignRevision;
    }

    const ownerSellerId = contract.sellerPartyId ?? campaign.ownerSellerId ?? null;
    const bundleIds = collectCampaignBundleIds(campaign);
    const bundles = bundleIds.length > 0
      ? await loadReferenceRows("bundle", bundleIds)
      : new Map<string, PromotionReferenceRow>();
    const mappedContract = mapPreviewCampaignToContractDocument(
      { ...campaign, description: description ?? campaign.description ?? "" },
      {
        currency: campaign.currencyCode,
        ownerSellerId,
        edition: runtime.edition ?? "marketplace-platform",
        sellerAuthorized: runtime.sellerAuthorized,
        partnerIdOf: () => null,
        sellerPartyIdOf: sellerId => (isGuid(sellerId) ? sellerId.toLowerCase() : null),
        bundleOfferIdOf: (bundleId, revision) => {
          const bundle = bundles.get(bundleId.toLowerCase())?.bundle;
          if (!bundle || bundle.bundleRevision !== revision) return null;
          const components = bundle.components ?? [];
          const seller = (bundle.sellerPartyId ?? "").toLowerCase();
          const matching = components.find(component =>
            component.sellerPartyId.toLowerCase() === seller && isGuid(component.offerId))
            ?? components.find(component => isGuid(component.offerId));
          return matching ? matching.offerId.toLowerCase() : null;
        },
        bundleRevisionOf: bundleId => {
          const bundle = bundles.get(bundleId.toLowerCase())?.bundle;
          return typeof bundle?.bundleRevision === "number" ? bundle.bundleRevision : null;
        },
        participationDeadline: contract.participationDeadline,
      },
    );
    if (!mappedContract.ok) throw new OperationalMappingError(mappedContract.issues.map(issue => issue.code));

    await saveRules(runtime, conditionApi, campaignId, campaign, campaignRevision, mappedContract.contractName, ownerSellerId);

    const freshContract = await contractApi.read(campaignId);
    await contractApi.save(campaignId, {
      expectedRevision: freshContract.campaignRevision,
      name: mappedContract.contractName,
      effectiveFrom: mappedContract.effectiveFrom,
      effectiveTo: mappedContract.effectiveTo,
      market: freshContract.market,
      document: mappedContract.document,
      profile: mappedContract.profile,
    });

    return loadOperationalCampaign(runtime, campaignId);
  } catch (error) {
    return { campaign: null, issues: issuesOf(error) };
  }
}

/* ————————————————————— workspace controller ————————————————————— */

export function createPromotionWorkspaceController(
  runtime: OperationalRuntime, notify?: () => void,
): PromotionWorkspaceController {
  const state = {
    listStatus: "loading" as WorkspaceListStatus,
    listError: null as string | null,
    openStatus: "idle" as WorkspaceOpenStatus,
    openError: null as string | null,
    saving: false,
    saveError: null as string | null,
    listVersion: 0,
    campaigns: [] as PreviewCampaign[],
  };
  let listToken = 0;

  async function refreshList(): Promise<void> {
    const token = ++listToken;
    state.listStatus = "loading";
    state.listError = null;
    notify?.();
    try {
      const result = await listOperationalCampaigns(runtime);
      if (token !== listToken) return;
      state.campaigns = result.campaigns;
      state.listStatus = "ready";
    } catch (error) {
      if (token !== listToken) return;
      state.listStatus = "error";
      state.listError = issuesOf(error).join(" • ");
    }
    state.listVersion += 1;
    notify?.();
  }

  return {
    operational: true,
    get listStatus() { return state.listStatus; },
    get listError() { return state.listError; },
    get openStatus() { return state.openStatus; },
    get openError() { return state.openError; },
    get saving() { return state.saving; },
    get saveError() { return state.saveError; },
    get listVersion() { return state.listVersion; },
    get campaigns() { return state.campaigns; },
    reloadList() { void refreshList(); },
    async openCampaign(campaignId: string): Promise<WorkspaceOpenResult> {
      state.openStatus = "loading";
      state.openError = null;
      notify?.();
      const result = await loadOperationalCampaign(runtime, campaignId);
      state.openStatus = result.campaign ? "ready" : "error";
      state.openError = result.campaign ? null : result.issues.join(" • ");
      notify?.();
      return result;
    },
    async createCampaign(name: string): Promise<WorkspaceOpenResult> {
      state.openStatus = "loading";
      state.openError = null;
      notify?.();
      const result = await createOperationalCampaign(runtime, name);
      state.openStatus = result.campaign ? "ready" : "error";
      state.openError = result.campaign ? null : result.issues.join(" • ");
      notify?.();
      if (result.campaign) await refreshList();
      return result;
    },
    async saveCampaign(campaign: PreviewCampaign, description: string | undefined): Promise<WorkspaceOpenResult> {
      state.saving = true;
      state.saveError = null;
      notify?.();
      const result = await saveOperationalCampaign(runtime, campaign, description);
      state.saving = false;
      state.saveError = result.campaign ? null : result.issues.join(" • ");
      notify?.();
      if (result.campaign) await refreshList();
      return result;
    },
    clearSaveError() {
      state.saveError = null;
      notify?.();
    },
  };
}

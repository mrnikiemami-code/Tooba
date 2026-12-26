import { bundleCompositionLabel, componentNamesFromOffers, referenceOfferEligible, supportedGiftBundle } from "../api/campaign-reference-admission.ts";
import { bundleReferenceIdentity } from "../api/condition-reference-api.ts";
/**
 * Operational transport controller for the approved promotion workspace.
 * Reads and persists the real campaign through the authorized typed Host APIs and maps
 * between server snapshots and the owner-approved authoring model. No fixture data.
 */
import {
  createCampaignConditionApi,
  type CampaignConditionApi,
  type CampaignConditionNode,
  type CampaignConditionReplacementNode,
  type CampaignConditionRule,
} from "../api/campaign-condition-api.ts";
import {
  CampaignCustomerApiError,
  createCampaignCustomerSelectionApi,
  campaignCustomerMatchingQuery,
  type CampaignCustomerOwner,
} from "../api/campaign-customer-selection-api.ts";
import {
  createCampaignCustomerTreeApi,
} from "../api/campaign-customer-tree-api.ts";
import { createCampaignContractApi, type CampaignContractSnapshot } from "../api/campaign-contract-api.ts";
import type { CampaignWorkspaceOpenedCustomerSet, CampaignWorkspaceCustomerSelection, CampaignWorkspaceRuleEdit } from "../api/campaign-workspace-api.ts";
import type { PromotionReferenceRow } from "../api/condition-reference-api.ts";
import { createItemScopeSelectionApi, type ItemScopeApiScope } from "../api/item-scope-api.ts";
import {
  createCommercialCampaignApi,
} from "../api/commercial-campaign-api.ts";
import {
  buildReferenceLookup,
  collectCampaignBundleIds,
  collectContractReferences,
  collectTreeReferences,
  loadReferenceRows, loadHistoricalBundleRows,
  type ReferenceLookup,
} from "./operational-references.ts";
import type { PreviewCampaign, PreviewCampaignListRow, PreviewRule } from "../approved/preview-model-campaign.ts";
import { previewEmptyCustomerTarget } from "../approved/preview-model-customers.ts";
import { previewEmptyItemScope } from "../approved/preview-model-item-scope.ts";
import {
  customerSelectionActorKey,
  customerSelectionOwnerKey,
} from "../approved/preview-customer-selection-reference.ts";
import type { PreviewEdition } from "../approved/preview-model-final-preview.ts";
import { isGuid } from "./preview-ids.ts";
import { matchesOperationalBundleReadback } from "./operational-bundle-readback.ts";
import { assembleOperationalCampaign, previewStatusOfLifecycle } from "./preview-campaign-assembler.ts";
import { mapPreviewCampaignToContractDocument, type ContractReverseOptions } from "./preview-contract-mapper.ts";
import { mapPreviewCustomerTarget, type DirectCustomerCriterion } from "./preview-customer-mapper.ts";
import { mapPreviewRuleTree, type RuleTreeRead } from "./preview-rule-tree-mapper.ts";
import { MAX_INLINE_SCOPE_SET_MEMBERS, type ScopeSetMembers } from "./preview-scope-mapper.ts";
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
  languageId?: string;
  edition?: PreviewEdition;
  sellerAuthorized?: boolean;
  authenticatedSellerPartyId?: string;
  /** Owner lane: seller lane resolves reference labels only through server-authenticated seller routes. */
  lane?: "admin" | "seller";
  /** Stable authenticated actor/panel identity bound to hydrated customer selection references. */
  actorKey?: string;
  now?: () => string;
};

function referenceOptions(runtime: OperationalRuntime) {
  return {
    lane: runtime.lane ?? (runtime.owner.kind === "seller" ? "seller" as const : "admin" as const),
    sellerId: runtime.authenticatedSellerPartyId,
    locale: runtime.locale,
  };
}

type OpenedWorkspace = {
  contract: CampaignContractSnapshot;
  rules: readonly CampaignConditionRule[];
  customerSets: readonly CampaignWorkspaceOpenedCustomerSet[];
  actorKey: string;
  ownerKey: string;
};
type OperationalOpenResult = WorkspaceOpenResult & { opened?: OpenedWorkspace };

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
  if (error instanceof CampaignCustomerApiError) {
    const code = error.code || `admin.http.${error.status}`;
    return code === "promotion.authoring.revision_conflict" ? [code, "contract.stale"] : [code];
  }
  if (error instanceof RangeError) return [error.message || "invalid-input"];
  if (error instanceof Error) return [error.message || "operational.failed"];
  return ["operational.failed"];
}

/* ————————————————————— server readers ————————————————————— */

async function readAllRules(api: CampaignConditionApi, campaignId: string): Promise<{
  rules: CampaignConditionRule[]; campaignRevision: number;
}> {
  const rules: CampaignConditionRule[] = [];
  let campaignRevision = 0;
  let total = -1;
  let page = 1;
  for (;;) {
    const result = await api.readRules(campaignId, page);
    if (page === 1) { campaignRevision = result.campaignRevision; total = result.totalCount; }
    if (result.campaignRevision !== campaignRevision || result.totalCount !== total) throw new OperationalMappingError(["contract.stale"]);
    rules.push(...result.rows);
    if (rules.length === total) break;
    if (result.rows.length === 0 || rules.length > total || ++page > 10000) throw new OperationalMappingError(["contract.stale"]);
  }
  if (new Set(rules.map(rule => rule.promotionId)).size !== rules.length) throw new OperationalMappingError(["contract.stale"]);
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
  expectedCount: number, expectedRevision: number | null,
): Promise<string[]> {
  if (!isGuid(selectionSetId) || expectedCount < 1 || expectedCount > MAX_INLINE_SCOPE_SET_MEMBERS
      || expectedRevision === null) throw new OperationalMappingError(["scope.members-unresolved"]);
  const ids = new Set<string>();
  let after: string | null = null;
  for (let read = 0; read < expectedCount; read++) {
    const page = await api.readCommittedMembers(promotionId, versionId, selectionSetId.toLowerCase(), after);
    if (page.totalCount !== expectedCount || page.revision !== expectedRevision || page.referenceIds.length === 0)
      throw new OperationalMappingError(["scope.members-unresolved"]);
    for (const id of page.referenceIds) ids.add(id.toLowerCase());
    if (ids.size > expectedCount) throw new OperationalMappingError(["scope.members-unresolved"]);
    if (ids.size === expectedCount && !page.nextCursor) return [...ids];
    if (!page.nextCursor || page.nextCursor === after) break;
    after = page.nextCursor;
  }
  throw new OperationalMappingError(["scope.members-unresolved"]);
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
    if (node.selectionSetId && node.memberCount > 0 && node.memberCount <= MAX_INLINE_SCOPE_SET_MEMBERS) {
      // Only bounded sets are downloaded; a large set stays server-owned and is resolved by reference.
      members.set(node.nodeId, await readCommittedMemberIds(api, rule.promotionId, rule.versionId,
        node.selectionSetId, node.memberCount, node.selectionSetRevision));
    }
  }
  return { root: top.root, children, members };
}

function buildReverseOptions(lookup: ReferenceLookup, currency: string): ContractReverseOptions {
  return {
    offerLabelOf: id => lookup.labelOf(id),
    variantLabelOf: id => lookup.offers.get(id.toLowerCase())?.offer?.variantLabel ?? null,
    offerQuantityPolicyOf: id => {
      const offer = lookup.offers.get(id.toLowerCase())?.offer;
      return offer?.quantityPrecision !== undefined ? { quantityPrecision: offer.quantityPrecision, quantityStep: offer.quantityStep ?? null } : null;
    },
    offerSellerOf: id => {
      const row = lookup.offers.get(id.toLowerCase());
      const sellerId = row?.price?.sellerId;
      if (!sellerId) return null;
      return { sellerId, sellerName: row.offer?.sellerLabel ?? lookup.labelOf(sellerId) };
    },
    giftOfferAuthorityOf: id => {
      const row = lookup.offers.get(id.toLowerCase());
      if (!row || row.source !== "reference") return "pending";
      return referenceOfferEligible(row, { purpose: "gift", allowPendingValuation: true }) ? "authorized" : "unauthorized";
    },
    giftBundleAuthorityOf: (id, revision, referenceOfferId) => {
      const row = lookup.bundles.get(bundleReferenceIdentity(id, revision));
      const bundle = row?.bundle;
      if (!row || !bundle || row.source !== "reference") return "pending";
      const components = bundle.components ?? [];
      if (bundle.bundleRevision !== revision || bundle.currency !== currency || !supportedGiftBundle(row)
          || !referenceOfferId || !components.some(component =>
            component.offerId.toLowerCase() === referenceOfferId.toLowerCase())) return "unauthorized";
      const facts = components.map(component => lookup.offers.get(component.offerId.toLowerCase()));
      if (facts.some(fact => !fact || fact.source !== "reference")) return "pending";
      return facts.every(fact => fact && referenceOfferEligible(fact, {
        purpose: "gift", sellerId: bundle.sellerPartyId, allowPendingValuation: true,
      })) ? "authorized" : "unauthorized";
    },
    bundleLabelOf: (id, revision) => {
      const row = lookup.bundles.get(revision === undefined ? id.toLowerCase() : bundleReferenceIdentity(id, revision));
      return row ? bundleCompositionLabel(row, componentNamesFromOffers(row, lookup.offers)) : "";
    },
    bundleSellerOf: (id, revision) => {
      const bundle = lookup.bundles.get(revision === undefined ? id.toLowerCase() : bundleReferenceIdentity(id, revision))?.bundle;
      if (!bundle?.sellerPartyId) return null;
      return { sellerId: bundle.sellerPartyId, sellerName: bundle.sellerLabel ?? lookup.labelOf(bundle.sellerPartyId) };
    },
    bundleComponentsOf: (id, revision) => {
      const bundle = lookup.bundles.get(bundleReferenceIdentity(id, revision))?.bundle;
      if (!bundle || bundle.bundleRevision !== revision) return null;
      return (bundle.components ?? []).map(component => ({
        offerId: component.offerId,
        quantity: component.quantity,
        availability: "unknown" as const,
      }));
    },
    productLabelOf: id => lookup.labelOf(id),
  };
}

export async function loadOperationalCampaign(
  runtime: OperationalRuntime, campaignId: string,
): Promise<OperationalOpenResult> {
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
    if (commercial.sellerPartyId !== contract.sellerPartyId || commercial.revision !== contract.campaignRevision || customerTree.campaignRevision !== contract.campaignRevision
        || rulePage.campaignRevision !== contract.campaignRevision) throw new OperationalMappingError(["contract.stale"]);
    const trees: RuleTreeRead[] = [];
    for (const rule of rulePage.rules) trees.push(await readFullTree(conditionApi, rule));

    const wanted = {
      offers: new Set<string>(), products: new Set<string>(), variants: new Set<string>(),
      sellers: new Set<string>(), brands: new Set<string>(), categories: new Set<string>(),
      bundles: new Set<string>(), bundleRevisions: new Set<string>(), markets: new Set<string>(),
    };
    collectContractReferences(contract, wanted);
    collectTreeReferences(trees, wanted);
    const bundleIds = collectCampaignBundleIds(assembleOperationalCampaign({
      commercial, contract, rules: [], customerTree: null, labelOf: id => id,
    }).campaign);
    for (const id of bundleIds) wanted.bundles.add(id);
    if (contract.sellerPartyId && isGuid(contract.sellerPartyId)) wanted.sellers.add(contract.sellerPartyId);

    const refs = referenceOptions(runtime);
    const [offers, products, variants, sellers, brands, categories, bundles, markets, historicalBundles] = await Promise.all([
      loadReferenceRows("offer", [...wanted.offers], runtime.request, "gift", refs),
      loadReferenceRows("product", [...wanted.products], runtime.request, "gift", refs),
      loadReferenceRows("variant", [...wanted.variants], runtime.request, "gift", refs),
      loadReferenceRows("seller", [...wanted.sellers], runtime.request, "gift", refs),
      loadReferenceRows("brand", [...wanted.brands], runtime.request, "gift", refs),
      loadReferenceRows("category", [...wanted.categories], runtime.request, "gift", refs),
      loadReferenceRows("bundle", [...wanted.bundles], runtime.request, "gift", refs),
      loadReferenceRows("market", [...wanted.markets], runtime.request, "gift", refs),
      loadHistoricalBundleRows([...wanted.bundleRevisions], runtime.request, refs),
    ]);
    for (const [key, row] of historicalBundles) bundles.set(key, row);
    const componentIds = [...new Set([...bundles.values()].flatMap(row => row.bundle?.components?.map(component => component.offerId.toLowerCase()) ?? []))]
      .filter(id => !offers.has(id));
    const componentOffers = await loadReferenceRows("offer", componentIds, runtime.request, "gift", refs);
    for (const [id, row] of componentOffers) offers.set(id, row);
    const lookup = buildReferenceLookup({ offers, products, variants, sellers, brands, categories, bundles, markets });
    const finalRules = await readAllRules(conditionApi, campaignId);
    const versionKey = (rules: readonly CampaignConditionRule[]) => JSON.stringify(rules.map(rule => [rule.promotionId, rule.versionId, rule.revision]));
    if (finalRules.campaignRevision !== contract.campaignRevision || versionKey(finalRules.rules) !== versionKey(rulePage.rules))
      throw new OperationalMappingError(["contract.stale"]);
    const customerSets = [...customerTree.committed.values()].map(row => ({
      side: row.side, criterionId: row.criterionId, selectionSetId: row.selectionSetId ?? null,
      setRevision: row.setRevision, memberCount: row.memberCount,
    }));
    const actorKey = customerSelectionActorKey(runtime.actorKey);
    const ownerKey = customerSelectionOwnerKey(runtime.owner);
    const assembled = assembleOperationalCampaign({
      commercial,
      contract,
      rules: rulePage.rules.map((rule, index) => ({ rule, tree: trees[index] ?? null })),
      customerTree,
      actorKey,
      ownerKey,
      reverse: buildReverseOptions(lookup, contract.document?.currency ?? ""),
      labelOf: lookup.labelOf,
    });
    return { campaign: assembled.campaign, issues: assembled.issues.map(issue => issue.code),
      opened: { contract, rules: rulePage.rules, customerSets, actorKey, ownerKey } };
  } catch (error) {
    return { campaign: null, issues: issuesOf(error) };
  }
}

export async function listOperationalCampaigns(runtime: OperationalRuntime, page = 1): Promise<{
  campaigns: PreviewCampaignListRow[]; totalCount: number; issues: string[];
}> {
  const commercialApi = createCommercialCampaignApi(runtime.owner, runtime.request, runtime.authenticatedSellerPartyId);
  const result = await commercialApi.list(page, true);
  const campaigns = result.rows.map(row => {
    const summary = row.summary;
    if (!summary) throw new OperationalMappingError(["admin.invalid-response"]);
    const localizedNames = summary.localizedNames && Object.keys(summary.localizedNames).length > 0 ? summary.localizedNames : null;
    return {
      id: row.campaignId, names: localizedNames ?? {},
      ...(localizedNames ? {} : { contractName: summary.name }),
      ownerSellerId: row.sellerPartyId, status: previewStatusOfLifecycle(summary.lifecycle),
      validFrom: summary.effectiveFrom, validTo: summary.effectiveTo ?? "",
      limits: { budgetMinor: summary.budgetCapMinor },
    };
  });
  return { campaigns, totalCount: result.totalCount, issues: [] };
}

export async function createOperationalCampaign(
  runtime: OperationalRuntime, name: string,
): Promise<OperationalOpenResult> {
  try {
    const commercialApi = createCommercialCampaignApi(runtime.owner, runtime.request, runtime.authenticatedSellerPartyId);
    const finalName = (name ?? "").trim() || "New campaign";
    const now = new Date(runtime.now?.() ?? Date.now());
    const effectiveFrom = now.toISOString();
    const effectiveTo = new Date(now.getTime() + 30 * 24 * 60 * 60 * 1000).toISOString();
    const created = await commercialApi.create({ name: finalName, effectiveFrom, effectiveTo }, newUuid());
    return { ...await loadOperationalCampaign(runtime, created.campaignId), writeCommitted: true };
  } catch (error) {
    return { campaign: null, issues: issuesOf(error) };
  }
}

/* ————————————————————— persistence ————————————————————— */

type CustomerSelectionMatchingPayload = NonNullable<CampaignWorkspaceCustomerSelection["matching"]>;

async function previewSelectionMatching(
  runtime: OperationalRuntime, campaignId: string, side: DirectCustomerCriterion["side"], criterionId: string,
  filter: NonNullable<DirectCustomerCriterion["selectAll"]>,
): Promise<{ matchingCount: number; fingerprint: string; payload: CustomerSelectionMatchingPayload }> {
  const api = createCampaignCustomerSelectionApi({ campaignId, owner: runtime.owner, side, criterionId }, runtime.request);
  const query = { page: 1, pageSize: 20, sorts: [], search: filter.search ?? "",
    filters: filter.filters, advancedFilter: filter.advancedFilter };
  const preview = await api.preview(query);
  return {
    matchingCount: preview.matchingCount,
    fingerprint: preview.fingerprint.toLowerCase(),
    payload: { query: campaignCustomerMatchingQuery(query), expectedMatchingCount: preview.matchingCount, fingerprint: preview.fingerprint },
  };
}

async function planCustomerSelections(
  runtime: OperationalRuntime, campaignId: string, opened: OpenedWorkspace, criteria: readonly DirectCustomerCriterion[],
): Promise<CampaignWorkspaceCustomerSelection[]> {
  const actorKey = customerSelectionActorKey(runtime.actorKey);
  const ownerKey = customerSelectionOwnerKey(runtime.owner);
  const existingFor = (criterion: DirectCustomerCriterion) => opened.customerSets.find(
    row => row.side === criterion.side && row.criterionId.toLowerCase() === criterion.criterionId.toLowerCase());
  return Promise.all(criteria.map(async (criterion): Promise<CampaignWorkspaceCustomerSelection> => {
    const existing = existingFor(criterion);
    const reference = criterion.reference;
    if (reference) {
      if (reference.campaignId !== campaignId.toLowerCase()
          || reference.campaignRevision !== opened.contract.campaignRevision
          || reference.actorKey !== actorKey || reference.ownerKey !== ownerKey
          || reference.side !== criterion.side
          || reference.criterionId !== criterion.criterionId.toLowerCase()) {
        throw new OperationalMappingError(["customer.reference-stale"]);
      }
      const committedSelectionSetId = existing?.selectionSetId?.toLowerCase() ?? null;
      if ((existing && (reference.selectionSetId !== committedSelectionSetId
              || reference.setRevision !== existing.setRevision
              || reference.memberCount !== existing.memberCount))
          || (!existing && (reference.selectionSetId !== null || reference.setRevision !== 0 || reference.memberCount !== 0))) {
        throw new OperationalMappingError(["customer.reference-stale"]);
      }
      if (!reference.staged) {
        return existing
          ? { criterionId: criterion.criterionId, side: criterion.side, preserve: true, customerIds: [] }
          : { criterionId: criterion.criterionId, side: criterion.side, preserve: false, customerIds: [] };
      }
      const staged = reference.staged;
      let matching: CustomerSelectionMatchingPayload | undefined;
      if (staged.matching) {
        // Recheck the frozen predicate now, but keep the fingerprinted predicate the user confirmed.
        const fresh = await previewSelectionMatching(runtime, campaignId, criterion.side, criterion.criterionId,
          staged.matching.filterSnapshot);
        if (fresh.matchingCount !== staged.matching.expectedMatchingCount
            || fresh.fingerprint !== staged.matching.fingerprint.toLowerCase()) {
          throw new OperationalMappingError(["customer.matching-changed"]);
        }
        matching = {
          query: fresh.payload.query,
          expectedMatchingCount: staged.matching.expectedMatchingCount,
          fingerprint: staged.matching.fingerprint,
        };
      }
      return {
        criterionId: criterion.criterionId, side: criterion.side, preserve: false, customerIds: [],
        staged: {
          clear: staged.clear,
          add: staged.add.map(id => id.toLowerCase()),
          remove: staged.remove.map(id => id.toLowerCase()),
          ...(matching ? { matching } : {}),
        },
      };
    }
    // Legacy explicit-ID/preview path has no committed reference to compare against; replace it explicitly.
    const target = [...new Set(criterion.customerIds.map(id => id.toLowerCase()))];
    const edit: CampaignWorkspaceCustomerSelection = {
      criterionId: criterion.criterionId, side: criterion.side, preserve: false, customerIds: target,
    };
    if (criterion.selectAll) {
      const fresh = await previewSelectionMatching(runtime, campaignId, criterion.side, criterion.criterionId, criterion.selectAll);
      if (criterion.selectAllCount !== undefined && fresh.matchingCount !== criterion.selectAllCount)
        throw new OperationalMappingError(["customer.matching-changed"]);
      edit.matching = fresh.payload;
    }
    return edit;
  }));
}

type PreviewRuleShape = NonNullable<PreviewCampaign["rules"]>[number];

async function readScopeSetMembers(
  runtime: OperationalRuntime, previewRule: PreviewRuleShape,
  ownerSellerId: string | null, currency: string, market: string | null,
): Promise<ScopeSetMembers> {
  const direct = previewRule.itemScope?.direct;
  if (!direct) return {};
  const scope: ItemScopeApiScope = runtime.owner.kind === "seller"
    ? { kind: "seller-self" }
    : runtime.owner.kind === "admin-seller"
      ? { kind: "seller", sellerPartyId: runtime.owner.sellerPartyId }
      : { kind: "platform" };
  const api = createItemScopeSelectionApi(scope, runtime.request);
  const read = async (
    ref: { selectionSetId: string; setRevision: number; memberCount: number } | null | undefined,
    kind: "offer" | "product" | "variant",
  ): Promise<string[] | null> => {
    // A large set is adopted by reference inside the owning transaction. Only bounded sets
    // are read, from their real source-set API, never from a condition membership endpoint.
    if (!ref || ref.memberCount <= 0 || ref.memberCount > MAX_INLINE_SCOPE_SET_MEMBERS) return null;
    if (!isGuid(ref.selectionSetId)) throw new OperationalMappingError(["scope.members-unresolved"]);
    const requireSource = async () => {
      const set = await api.getSet(ref.selectionSetId);
      if (set.selectionSetId.toLowerCase() !== ref.selectionSetId.toLowerCase()
          || (set.ownerSellerId ?? null) !== ownerSellerId || set.kind !== kind || set.currency !== currency
          || (market !== null && set.market !== market)
          || set.revision !== ref.setRevision || set.memberCount !== ref.memberCount)
        throw new OperationalMappingError(["scope.members-unresolved"]);
      return set;
    };
    const source = await requireSource();
    const session = await api.begin(newUuid(), { selectionSetId: source.selectionSetId,
      expectedSetRevision: source.revision, kind, currency });
    try {
      if (session.selectionSetId !== source.selectionSetId || session.baseSetRevision !== source.revision
          || session.memberCount !== source.memberCount || session.state !== "editing")
        throw new OperationalMappingError(["scope.members-unresolved"]);
      const ids = new Set<string>();
      for (let page = 1; page <= Math.ceil(source.memberCount / 20); page++) {
        const result = await api.selected(session.sessionId, session.revision, { page, pageSize: 20, searchTerms: [] });
        if (result.totalCount !== source.memberCount || result.revision !== session.revision)
          throw new OperationalMappingError(["scope.members-unresolved"]);
        for (const id of result.ids) ids.add(id.toLowerCase());
      }
      if (ids.size !== source.memberCount) throw new OperationalMappingError(["scope.members-unresolved"]);
      await requireSource();
      return [...ids];
    } finally {
      await api.cancel(session.sessionId, session.revision).catch(() => undefined);
    }
  };
  const members: ScopeSetMembers = {};
  members.offerSet = await read(direct.offerSet, "offer");
  members.productSet = await read(direct.productSet, "product");
  members.variantSet = await read(direct.variantSet, "variant");
  members.serverSelection = await read(direct.serverSelection, "offer");
  return members;
}

function ruleNameOf(campaign: PreviewCampaign, previewRule: PreviewRuleShape, contractName: string): string {
  const explicit = (previewRule.name ?? "").trim();
  if (explicit) return explicit.slice(0, 256);
  const localized = Object.values(campaign.names ?? {}).find(value => typeof value === "string" && value.trim());
  const fallback = (typeof localized === "string" && localized.trim()) || contractName.trim() || "Rule";
  return fallback.slice(0, 256);
}

function buildRuleRoot(
  campaign: PreviewCampaign, previewRule: PreviewRule, ownerSellerId: string | null,
  members: ScopeSetMembers,
): CampaignConditionReplacementNode {
  const mapped = mapPreviewRuleTree({
    condition: previewRule.condition,
    itemScope: previewRule.itemScope ?? previewEmptyItemScope(),
    rule: { rewards: previewRule.rewards },
    currency: campaign.currencyCode ?? "",
    ownerSellerId,
    members,
  });
  if (!mapped.ok) throw new OperationalMappingError(mapped.issues.map(issue => issue.code));
  return mapped.root;
}

// Map the exact opened version; the owning command validates its concurrency token again.
async function planRuleTree(
  runtime: OperationalRuntime, opened: OpenedWorkspace,
  campaign: PreviewCampaign, contractName: string, ownerSellerId: string | null, currency: string,
): Promise<CampaignWorkspaceRuleEdit> {
  const previewRules = campaign.rules ?? [];
  if (previewRules.length !== 1 || opened.rules.length > 1) throw new OperationalMappingError(["rule.missing"]);
  const previewRule = previewRules[0]!;
  const serverRule = opened.rules[0];
  if (serverRule && serverRule.promotionId !== previewRule.id.toLowerCase()) throw new OperationalMappingError(["rule.missing"]);
  const members = await readScopeSetMembers(runtime, previewRule, ownerSellerId, currency, opened.contract.market);
  return {
    promotionId: serverRule?.promotionId ?? null, versionId: serverRule?.versionId ?? null,
    expectedVersionRevision: serverRule?.revision ?? null, name: ruleNameOf(campaign, previewRule, contractName),
    locale: runtime.locale, root: buildRuleRoot(campaign, previewRule, ownerSellerId, members),
  };
}

export async function saveOperationalCampaign(
  runtime: OperationalRuntime, campaign: PreviewCampaign, description: string | undefined, opened?: OpenedWorkspace,
): Promise<OperationalOpenResult> {
  try {
    const campaignId = campaign.id;
    if (!isGuid(campaignId)) throw new OperationalMappingError(["campaign.id-invalid"]);
    const contractApi = createCampaignContractApi(runtime.owner, runtime.request);
    if (!opened || opened.contract.campaignId !== campaignId || opened.contract.campaignRevision !== campaign.version)
      throw new OperationalMappingError(["contract.stale"]);
    const contract = opened.contract;
    if (contract.lifecycle !== "draft") throw new OperationalMappingError(["contract.not-draft"]);
    if (customerSelectionActorKey(runtime.actorKey) !== opened.actorKey
        || customerSelectionOwnerKey(runtime.owner) !== opened.ownerKey)
      throw new OperationalMappingError(["customer.authority-changed"]);

    // The record owner is fixed by the authorized route scope at creation; the draft contract carries
    // no owner field, so an edited owner can never be persisted here. Reject the change instead of
    // silently pretending to save it, so the workspace never reports success for a dropped edit.
    const recordOwner = (contract.sellerPartyId ?? "").toLowerCase() || null;
    const editedOwner = (campaign.ownerSellerId ?? "").toLowerCase() || null;
    if (editedOwner !== recordOwner) throw new OperationalMappingError(["campaign.owner-change-unsupported"]);

    // Preflight: run every mapping and read-only lookup before the first write so no mapping
    // failure can follow a committed customer/rule/contract change.
    const customerMapped = mapPreviewCustomerTarget(campaign.targetCustomers ?? previewEmptyCustomerTarget());
    if (!customerMapped.ok) throw new OperationalMappingError(customerMapped.issues.map(issue => issue.code));

    const ownerSellerId = contract.sellerPartyId ?? campaign.ownerSellerId ?? null;
    const bundleIds = collectCampaignBundleIds(campaign);
    const bundles = bundleIds.length > 0
      ? await loadReferenceRows("bundle", bundleIds, runtime.request, "gift", referenceOptions(runtime))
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
        bundleRevisionOf: bundleId => {
          const bundle = bundles.get(bundleId.toLowerCase())?.bundle;
          return typeof bundle?.bundleRevision === "number" ? bundle.bundleRevision : null;
        },
        participationDeadline: contract.participationDeadline,
      },
    );
    if (!mappedContract.ok) throw new OperationalMappingError(mappedContract.issues.map(issue => issue.code));

    const rule = await planRuleTree(runtime, opened, campaign, mappedContract.contractName, ownerSellerId, mappedContract.document.currency);
    const customerSelections = await planCustomerSelections(runtime, campaignId, opened, customerMapped.directCriteria);
    const saved = await contractApi.saveWorkspace(campaignId, {
      expectedRevision: contract.campaignRevision, openedRevisionId: contract.revisionId,
      name: mappedContract.contractName, effectiveFrom: mappedContract.effectiveFrom,
      effectiveTo: mappedContract.effectiveTo, market: contract.market, document: mappedContract.document,
      profile: mappedContract.profile, customerTree: customerMapped.definition, openedCustomerSets: opened.customerSets,
      customerSelections, rule,
    });
    const reread = await loadOperationalCampaign(runtime, campaignId);
    if (reread.campaign && reread.campaign.version !== saved.campaignRevision)
      return { campaign: reread.campaign, issues: [...reread.issues, "contract.stale"], writeCommitted: true };
    if (!matchesOperationalBundleReadback(campaign, mappedContract.document, reread.campaign, reread.opened?.contract.document ?? null))
      return { campaign: reread.campaign, issues: [...reread.issues, "contract.stale"], writeCommitted: true };
    return { ...reread, writeCommitted: true };
  } catch (error) {
    return { campaign: null, issues: issuesOf(error) };
  }
}

/**
 * Authorized draft → confirmed transition. Reads the live contract so the transition is bound to its
 * current revisionId and campaignRevision (server authority, no client-invented revision), then confirms
 * through the real transition endpoint. Publish and activation are later, still-gated transitions and are
 * deliberately not performed here; consent is a separate seller-owned phase and is never simulated.
 */
export async function confirmOperationalCampaign(
  runtime: OperationalRuntime, campaign: PreviewCampaign,
): Promise<WorkspaceOpenResult> {
  try {
    const campaignId = campaign.id;
    if (!isGuid(campaignId)) throw new OperationalMappingError(["campaign.id-invalid"]);
    const contractApi = createCampaignContractApi(runtime.owner, runtime.request);
    const contract = await contractApi.read(campaignId);
    if (contract.lifecycle !== "draft") throw new OperationalMappingError(["contract.not-draft"]);
    if (contract.revisionId === null) throw new OperationalMappingError(["contract.revision-missing"]);
    if (contract.campaignRevision !== campaign.version) throw new OperationalMappingError(["contract.stale"]);
    if (campaign.authoringBlockers && campaign.authoringBlockers.length > 0) {
      throw new OperationalMappingError(campaign.authoringBlockers.map(blocker => blocker.code));
    }
    await contractApi.transition(campaignId, {
      expectedRevision: contract.campaignRevision,
      revisionId: contract.revisionId,
      nextStatus: "confirmed",
      reason: null,
    });
    return { ...await loadOperationalCampaign(runtime, campaignId), writeCommitted: true };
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
    listWarning: null as string | null,
    openStatus: "idle" as WorkspaceOpenStatus,
    openError: null as string | null,
    saving: false,
    saveError: null as string | null,
    confirming: false,
    confirmError: null as string | null,
    listVersion: 0,
    campaigns: [] as PreviewCampaignListRow[],
    totalCount: 0,
  };
  let listToken = 0;
  const openedEdits = new Map<string, OpenedWorkspace>();
  function register(result: OperationalOpenResult): WorkspaceOpenResult {
    const { opened, ...publicResult } = result;
    if (!opened || !result.campaign || result.issues.length) return publicResult;
    const editToken = newUuid();
    openedEdits.set(editToken, opened);
    if (openedEdits.size > 8) openedEdits.delete(openedEdits.keys().next().value!);
    return { ...publicResult, editToken };
  }

  async function refreshList(): Promise<void> {
    const token = ++listToken;
    state.listStatus = "loading";
    state.listError = null;
    state.listWarning = null;
    notify?.();
    try {
      const result = await listOperationalCampaigns(runtime);
      if (token !== listToken) return;
      state.campaigns = result.campaigns;
      state.totalCount = result.totalCount;
      state.listStatus = "ready";
      // Partial load failures must stay visible instead of silently omitting rows from the list.
      state.listWarning = result.issues.length > 0 ? [...new Set(result.issues)].join(" • ") : null;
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
    get listWarning() { return state.listWarning; },
    get openStatus() { return state.openStatus; },
    get openError() { return state.openError; },
    get saving() { return state.saving; },
    get saveError() { return state.saveError; },
    get confirming() { return state.confirming; },
    get confirmError() { return state.confirmError; },
    get listVersion() { return state.listVersion; },
    get campaigns() { return state.campaigns; },
    reloadList() { void refreshList(); },
    async readListPage(page) {
      if (page === 1 && state.listStatus === "ready")
        return { rows: [...state.campaigns], total: state.totalCount };
      const result = await listOperationalCampaigns(runtime, page);
      return { rows: result.campaigns, total: result.totalCount };
    },
    async openCampaign(campaignId: string): Promise<WorkspaceOpenResult> {
      state.openStatus = "loading";
      state.openError = null;
      notify?.();
      const result = register(await loadOperationalCampaign(runtime, campaignId));
      state.openStatus = result.campaign ? "ready" : "error";
      state.openError = result.campaign ? null : result.issues.join(" • ");
      notify?.();
      return result;
    },
    async createCampaign(name: string): Promise<WorkspaceOpenResult> {
      state.openStatus = "loading";
      state.openError = null;
      notify?.();
      const result = register(await createOperationalCampaign(runtime, name));
      state.openStatus = result.campaign ? "ready" : "error";
      state.openError = result.campaign ? null : result.issues.join(" • ");
      notify?.();
      if (result.campaign || result.writeCommitted) await refreshList();
      return result;
    },
    async saveCampaign(campaign: PreviewCampaign, description: string | undefined, editToken?: string | null): Promise<WorkspaceOpenResult> {
      state.saving = true;
      state.saveError = null;
      notify?.();
      const result = register(await saveOperationalCampaign(runtime, campaign, description, editToken ? openedEdits.get(editToken) : undefined));
      if (editToken && result.writeCommitted) openedEdits.delete(editToken);
      state.saving = false;
      state.saveError = result.campaign ? null : result.issues.join(" • ");
      notify?.();
      if (result.campaign || result.writeCommitted) await refreshList();
      return result;
    },
    async confirmCampaign(campaign: PreviewCampaign): Promise<WorkspaceOpenResult> {
      state.confirming = true;
      state.confirmError = null;
      notify?.();
      const result = await confirmOperationalCampaign(runtime, campaign);
      state.confirming = false;
      state.confirmError = result.campaign ? null : result.issues.join(" • ");
      notify?.();
      if (result.campaign || result.writeCommitted) await refreshList();
      return result;
    },
    clearSaveError() {
      state.saveError = null;
      notify?.();
    },
  };
}

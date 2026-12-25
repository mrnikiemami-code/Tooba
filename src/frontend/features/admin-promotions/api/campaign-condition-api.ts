import { CampaignCustomerApiError, campaignCustomerTreePath, type CampaignCustomerOwner } from "./campaign-customer-selection-api.ts";
import { commercialCampaignCollectionPath } from "./commercial-campaign-api.ts";
import { parseCampaignSalePrice, type CampaignSalePriceTerm } from "./campaign-sale-price.ts";
import { readBundleRevisionOperands, type CampaignBundleRevisionOperands } from "./campaign-bundle-revisions.ts";

export type CampaignConditionFact =
  | "seller_party_id" | "brand_id" | "category_id" | "product_id" | "variant_id" | "offer_id";

export type CampaignConditionRule = {
  promotionId: string; versionId: string; rootNodeId: string; versionNumber: number; revision: number;
  name: string; sellerPartyId: string | null; effectiveFrom: string; effectiveTo: string | null; campaignId: string;
};
export type CampaignConditionRulePage = {
  rows: CampaignConditionRule[]; totalCount: number; campaignRevision: number;
};
export type CampaignConditionRuleReceipt = { rule: CampaignConditionRule; campaignRevision: number };
export type CampaignScalarOperands = {
  fact: string; operator: string; sellerId?: string | null; value?: number | null; upperValue?: number | null;
  currency?: string | null; unit?: string | null; historyWindow?: string | null; windowDays?: number | null;
  dateFrom?: string | null; dateTo?: string | null; timeFrom?: string | null; timeTo?: string | null;
};
export type CampaignReferenceSetOperands = {
  fact: string; operator: string; codes?: string[] | null; paymentMethodIds?: string[] | null;
  sellerId?: string | null;
};
export type CampaignQualifyingQuantityOperands = {
  referenceKind: string; operator: string; value: number; upperValue?: number | null;
};
export type CampaignProductQuantityOperands = {
  rows: { productId: string; requiredQuantity: number }[];
};
export type CampaignConditionNodeInput = {
  groupOperator: string | null; targetFact: string | null; comparisonOperator: string | null;
  includeDescendants: boolean; scalar: CampaignScalarOperands | null;
  referenceSet: CampaignReferenceSetOperands | null; qualifyingQuantity: CampaignQualifyingQuantityOperands | null;
  productQuantities?: CampaignProductQuantityOperands | null;
  salePrice?: CampaignSalePriceTerm | null;
};
export type CampaignConditionReplacementNode = CampaignConditionNodeInput & {
  bundleRevisions?: CampaignBundleRevisionOperands | null;
  directReferenceIds?: string[] | null;
  children?: CampaignConditionReplacementNode[] | null;
  // A committed server-owned item-scope selection set may be adopted by reference instead of inlining
  // its ids, so a very large scope never flattens into the request body or the condition leaves.
  selectionSetId?: string | null;
  selectionSetRevision?: number | null;
  selectionSetMemberCount?: number | null;
};
export type CampaignConditionTreeSnapshot = { rootNodeId: string; nodeCount: number; revision: number };
export type CampaignConditionNode = {
  nodeId: string; parentNodeId: string | null; depth: number; sortOrder: number; nodeKind: string;
  groupOperator: string | null; predicateFact: string | null; comparisonOperator: string | null;
  includeDescendants: boolean; memberCount: number; selectionSetId: string | null; selectionSetRevision: number | null;
  scalar: CampaignScalarOperands | null; referenceSet: CampaignReferenceSetOperands | null;
  qualifyingQuantity: CampaignQualifyingQuantityOperands | null;
  adoptedItemScopeSetId?: string | null;
  bundleRevisions?: CampaignBundleRevisionOperands | null;
  productQuantities?: CampaignProductQuantityOperands | null;
  salePrice?: CampaignSalePriceTerm | null;
};
export type CampaignConditionNodeReceipt = { node: CampaignConditionNode; revision: number };
export type CampaignConditionNodePage = { rows: CampaignConditionNode[]; totalCount: number; revision: number };
export type CampaignConditionTree = { root: CampaignConditionNode; children: CampaignConditionNode[] };
export type CampaignConditionMemberPage = {
  referenceIds: string[]; totalCount: number; revision: number; nextCursor: string | null;
};
export type CampaignSelectionEditSession = {
  sessionId: string; selectionSetId: string; baseVersionRevision: number; baseSetRevision: number;
  revision: number; memberCount: number; state: string; createdAt: string; expiresAt: string; closedAt: string | null;
};
export type CampaignSelectionEditPage = {
  referenceIds: string[]; totalCount: number; sessionRevision: number; nextCursor: string | null;
};
export type CampaignConditionMembershipReceipt = {
  added: number; removed: number; totalCount: number; versionRevision: number; setRevision: number;
};

const invalid = (): never => { throw new CampaignCustomerApiError(0, "admin.invalid-response"); };
const guid = (v: unknown): v is string => typeof v === "string"
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)
  && v !== "00000000-0000-0000-0000-000000000000";
const guidOf = (v: unknown): string => guid(v) ? v.toLowerCase() : invalid();
const nullableGuid = (v: unknown): string | null => v == null ? null : guidOf(v);
const str = (v: unknown): string => typeof v === "string" ? v : invalid();
const nullableStr = (v: unknown): string | null => v == null ? null : str(v);
const int = (v: unknown): number => typeof v === "number" && Number.isSafeInteger(v) ? v : invalid();
const nullableInt = (v: unknown): number | null => v == null ? null : int(v);
const count = (v: unknown): number => typeof v === "number" && Number.isSafeInteger(v) && v >= 0 ? v : invalid();
const bool = (v: unknown): boolean => typeof v === "boolean" ? v : invalid();
const instant = (v: unknown): string => typeof v === "string" && /(?:Z|[+-]\d\d:\d\d)$/i.test(v)
  && Number.isFinite(Date.parse(v)) ? v : invalid();
const nullableInstant = (v: unknown): string | null => v == null ? null : instant(v);
const record = (v: unknown): Record<string, unknown> =>
  v && typeof v === "object" && !Array.isArray(v) ? v as Record<string, unknown> : invalid();
const array = (v: unknown): unknown[] => Array.isArray(v) ? v : invalid();

function readRule(raw: unknown): CampaignConditionRule {
  const r = record(raw);
  return {
    promotionId: guidOf(r.promotionId), versionId: guidOf(r.versionId), rootNodeId: guidOf(r.rootNodeId),
    versionNumber: int(r.versionNumber), revision: int(r.revision), name: str(r.name),
    sellerPartyId: nullableGuid(r.sellerPartyId), effectiveFrom: instant(r.effectiveFrom),
    effectiveTo: nullableInstant(r.effectiveTo), campaignId: guidOf(r.campaignId),
  };
}
function nullableNumber(v: unknown): number | null {
  return v == null ? null : typeof v === "number" && Number.isFinite(v) ? v : invalid();
}
function readScalar(raw: unknown): CampaignScalarOperands | null {
  if (raw == null) return null;
  const s = record(raw);
  return {
    fact: str(s.fact), operator: str(s.operator), sellerId: nullableGuid(s.sellerId),
    value: nullableNumber(s.value), upperValue: nullableNumber(s.upperValue), currency: nullableStr(s.currency),
    unit: nullableStr(s.unit), historyWindow: nullableStr(s.historyWindow), windowDays: nullableInt(s.windowDays),
    dateFrom: nullableStr(s.dateFrom), dateTo: nullableStr(s.dateTo), timeFrom: nullableStr(s.timeFrom),
    timeTo: nullableStr(s.timeTo),
  };
}
function readReferenceSet(raw: unknown): CampaignReferenceSetOperands | null {
  if (raw == null) return null;
  const s = record(raw);
  const codes = s.codes == null ? null : array(s.codes).map(str);
  const paymentMethodIds = s.paymentMethodIds == null ? null : array(s.paymentMethodIds).map(guidOf);
  return { fact: str(s.fact), operator: str(s.operator), codes, paymentMethodIds, sellerId: nullableGuid(s.sellerId) };
}
function readQualifyingQuantity(raw: unknown): CampaignQualifyingQuantityOperands | null {
  if (raw == null) return null;
  const q = record(raw);
  const value = nullableNumber(q.value);
  if (value === null) return invalid();
  return { referenceKind: str(q.referenceKind), operator: str(q.operator), value, upperValue: nullableNumber(q.upperValue) };
}
function readProductQuantities(raw: unknown): CampaignProductQuantityOperands {
  const rows = array(record(raw).rows);
  if (rows.length < 1 || rows.length > 40) return invalid();
  const values = rows.map(value => {
    const row = record(value);
    const requiredQuantity = int(row.requiredQuantity);
    if (requiredQuantity < 1 || requiredQuantity > 2147483647) return invalid();
    return { productId: guidOf(row.productId), requiredQuantity };
  });
  if (new Set(values.map(row => row.productId)).size !== values.length) return invalid();
  return { rows: values };
}
function readNode(raw: unknown): CampaignConditionNode {
  const n = record(raw);
  const bundleRevisions = n.bundleRevisions == null ? null : readBundleRevisionOperands(n.bundleRevisions);
  if (n.predicateFact === "bundle_revision" ? !bundleRevisions || n.nodeKind !== "predicate"
      || n.comparisonOperator !== "in" || n.groupOperator != null || n.includeDescendants !== false
      || n.memberCount !== 0 || n.selectionSetId != null || n.selectionSetRevision != null
      || n.scalar != null || n.referenceSet != null || n.qualifyingQuantity != null || n.productQuantities != null || n.salePrice != null
      : n.bundleRevisions != null) return invalid();
  return {
    nodeId: guidOf(n.nodeId), parentNodeId: nullableGuid(n.parentNodeId), depth: int(n.depth),
    sortOrder: int(n.sortOrder), nodeKind: str(n.nodeKind), groupOperator: nullableStr(n.groupOperator),
    predicateFact: nullableStr(n.predicateFact), comparisonOperator: nullableStr(n.comparisonOperator),
    includeDescendants: bool(n.includeDescendants), memberCount: int(n.memberCount),
    selectionSetId: nullableGuid(n.selectionSetId), selectionSetRevision: nullableInt(n.selectionSetRevision),
    scalar: readScalar(n.scalar), referenceSet: readReferenceSet(n.referenceSet),
    qualifyingQuantity: readQualifyingQuantity(n.qualifyingQuantity),
    ...(bundleRevisions ? { bundleRevisions } : {}),
    ...(n.productQuantities != null ? { productQuantities: readProductQuantities(n.productQuantities) } : {}),
    ...(n.salePrice != null ? { salePrice: parseCampaignSalePrice(n.salePrice) ?? invalid() } : {}),
    ...(n.adoptedItemScopeSetId != null ? { adoptedItemScopeSetId: nullableGuid(n.adoptedItemScopeSetId) } : {}),
  };
}
function readSession(raw: unknown): CampaignSelectionEditSession {
  const s = record(raw);
  return {
    sessionId: guidOf(s.sessionId), selectionSetId: guidOf(s.selectionSetId),
    baseVersionRevision: int(s.baseVersionRevision), baseSetRevision: int(s.baseSetRevision),
    revision: int(s.revision), memberCount: count(s.memberCount), state: str(s.state),
    createdAt: instant(s.createdAt), expiresAt: instant(s.expiresAt), closedAt: nullableInstant(s.closedAt),
  };
}
function readReceipt(raw: unknown): CampaignConditionMembershipReceipt {
  const r = record(raw);
  return {
    added: count(r.added), removed: count(r.removed), totalCount: count(r.totalCount),
    versionRevision: int(r.versionRevision), setRevision: int(r.setRevision),
  };
}

export type CampaignConditionOwnerPaths = {
  campaigns: string;
  promotions: string;
};

export function campaignConditionOwnerPaths(owner: CampaignCustomerOwner): CampaignConditionOwnerPaths {
  const campaigns = commercialCampaignCollectionPath(owner);
  const promotions = owner.kind === "seller" ? "/v1/seller/promotions" : "/v1/admin/promotions";
  return { campaigns, promotions };
}

/** Typed S11 campaign rule, condition-tree and selection-set client; all authority stays on the Host. */
export function createCampaignConditionApi(owner: CampaignCustomerOwner, request: (path: string, init: RequestInit) => Promise<Response>) {
  const { promotions } = campaignConditionOwnerPaths(owner);
  const campaignPath = (campaignId: string) => {
    if (!guid(campaignId)) throw new RangeError("invalid-campaign-id");
    return campaignCustomerTreePath({ campaignId: campaignId.toLowerCase(), owner }).replace(/\/customer-targeting$/, "");
  };
  const promotionPath = (promotionId: string) => {
    if (!guid(promotionId)) throw new RangeError("invalid-promotion-id");
    return promotions + "/" + promotionId.toLowerCase() + "/authoring-draft";
  };
  const sessionPath = (promotionId: string, sessionId: string) => {
    if (!guid(sessionId)) throw new RangeError("invalid-selection-session");
    return promotionPath(promotionId) + "/selection-edit-sessions/" + sessionId.toLowerCase();
  };
  const headers = { Accept: "application/json", "Content-Type": "application/json" };
  async function send(path: string, init: RequestInit) {
    let response: Response;
    try { response = await request(path, init); }
    catch { throw new CampaignCustomerApiError(0, "host-unreachable"); }
    const data: unknown = await response.json().catch(() => null);
    if (!response.ok) {
      const code = data && typeof data === "object" ? (data as Record<string, unknown>).errorCode : undefined;
      throw new CampaignCustomerApiError(response.status, typeof code === "string" ? code : "admin.http." + response.status);
    }
    if (response.status !== 200) return invalid();
    return data;
  }
  const get = (path: string) => send(path, { method: "GET", headers: { Accept: "application/json" } });
  const post = (path: string, body: unknown) => send(path, { method: "POST", headers, body: JSON.stringify(body) });
  const put = (path: string, body: unknown) => send(path, { method: "PUT", headers, body: JSON.stringify(body) });
  const validateReplacementNode = (node: CampaignConditionReplacementNode, depth: number, budget: { count: number }): void => {
    if (!node || typeof node !== "object" || depth > 9) throw new RangeError("invalid-condition-tree");
    if (++budget.count > 256 || node.bundleRevisions != null) throw new RangeError("invalid-condition-tree");
    if (node.directReferenceIds != null) {
      if (!Array.isArray(node.directReferenceIds) || node.directReferenceIds.some(id => !guid(id))
          || new Set(node.directReferenceIds).size !== node.directReferenceIds.length)
        throw new RangeError("invalid-condition-tree");
    }
    const adoptingSet = node.selectionSetId != null;
    if (adoptingSet) {
      // Adoption must be a direct-target leaf that references a committed set by id+revision+count,
      // never mixed with inline ids or children; otherwise a malformed tree could bypass the copy.
      if (!guid(node.selectionSetId) || node.directReferenceIds != null
          || (node.children != null && node.children.length > 0)
          || !Number.isSafeInteger(node.selectionSetRevision) || (node.selectionSetRevision as number) < 1
          || !Number.isSafeInteger(node.selectionSetMemberCount) || (node.selectionSetMemberCount as number) < 1)
        throw new RangeError("invalid-condition-tree");
    } else if (node.selectionSetRevision != null || node.selectionSetMemberCount != null) {
      throw new RangeError("invalid-condition-tree");
    }
    if (node.children != null) {
      if (!Array.isArray(node.children)) throw new RangeError("invalid-condition-tree");
      for (const child of node.children) validateReplacementNode(child, depth + 1, budget);
    }
  };
  const readRulePage = (raw: unknown, campaignId: string): CampaignConditionRulePage => {
    const p = record(raw);
    const rows = array(p.rows).map(readRule);
    const totalCount = count(p.totalCount);
    const campaignRevision = count(p.campaignRevision);
    if (rows.length > 20 || rows.length > totalCount
        || rows.some(rule => rule.campaignId !== campaignId.toLowerCase())
        || new Set(rows.map(rule => rule.promotionId)).size !== rows.length) return invalid();
    return { rows, totalCount, campaignRevision };
  };
  return {
    async readRules(campaignId: string, page = 1): Promise<CampaignConditionRulePage> {
      if (!Number.isSafeInteger(page) || page < 1 || page > 100000) throw new RangeError("invalid-rule-page");
      const raw = await get(campaignPath(campaignId) + "/rules?page=" + page + "&pageSize=20");
      return readRulePage(raw, campaignId);
    },
    async appendRule(campaignId: string, name: string, expectedRevision: number): Promise<CampaignConditionRuleReceipt> {
      if (!count(expectedRevision) || expectedRevision < 1 || typeof name !== "string"
          || !name.trim() || name.trim().length > 256) throw new RangeError("invalid-rule-input");
      const raw = record(await post(campaignPath(campaignId) + "/rules", {
        name: name.trim(), expectedRevision,
      }));
      const rule = readRule(raw.rule);
      const campaignRevision = count(raw.campaignRevision);
      if (rule.campaignId !== campaignId.toLowerCase()) return invalid();
      return { rule, campaignRevision };
    },
    async readChildren(promotionId: string, versionId: string, parentId: string, page = 1): Promise<CampaignConditionNodePage> {
      if (!guid(versionId) || !guid(parentId) || !Number.isSafeInteger(page) || page < 1 || page > 100000)
        throw new RangeError("invalid-condition-node-page");
      const raw = record(await get(promotionPath(promotionId) + "/nodes/" + parentId.toLowerCase()
        + "?versionId=" + versionId.toLowerCase() + "&page=" + page + "&pageSize=20"));
      const rows = array(raw.rows).map(readNode);
      const totalCount = count(raw.totalCount);
      const revision = count(raw.revision);
      if (rows.length > 20 || rows.length > totalCount) return invalid();
      return { rows, totalCount, revision };
    },
    async appendNode(promotionId: string, input: {
      versionId: string; parentId: string; expectedRevision: number; node: CampaignConditionNodeInput;
    }): Promise<CampaignConditionNodeReceipt> {
      if (!guid(input.versionId) || !guid(input.parentId) || !count(input.expectedRevision)
          || input.expectedRevision < 1) throw new RangeError("invalid-condition-node-input");
      const raw = record(await post(promotionPath(promotionId) + "/nodes", {
        versionId: input.versionId.toLowerCase(), parentId: input.parentId.toLowerCase(),
        expectedRevision: input.expectedRevision, input: input.node,
      }));
      const node = readNode(raw.node);
      const revision = count(raw.revision);
      return { node, revision };
    },
    async replaceTree(promotionId: string, input: {
      versionId: string; expectedRevision: number; locale: string; root: CampaignConditionReplacementNode;
    }): Promise<CampaignConditionTreeSnapshot> {
      if (!guid(input.versionId) || !count(input.expectedRevision) || input.expectedRevision < 1
          || typeof input.locale !== "string" || !input.locale.trim() || input.locale.length > 32
          || !input.root || input.root.groupOperator == null)
        throw new RangeError("invalid-condition-tree-input");
      const budget = { count: 0 };
      validateReplacementNode(input.root, 1, budget);
      const raw = record(await put(promotionPath(promotionId) + "/nodes", {
        versionId: input.versionId.toLowerCase(), expectedRevision: input.expectedRevision,
        locale: input.locale.trim(), root: input.root,
      }));
      const snapshot: CampaignConditionTreeSnapshot = {
        rootNodeId: guidOf(raw.rootNodeId), nodeCount: count(raw.nodeCount), revision: count(raw.revision),
      };
      if (snapshot.nodeCount < 1 || snapshot.revision < 1) return invalid();
      return snapshot;
    },
    async readNode(promotionId: string, versionId: string, nodeId: string): Promise<CampaignConditionNode> {
      if (!guid(versionId) || !guid(nodeId)) throw new RangeError("invalid-condition-node");
      const raw = await get(promotionPath(promotionId) + "/node/" + nodeId.toLowerCase()
        + "?versionId=" + versionId.toLowerCase());
      const node = readNode(raw);
      if (node.nodeId !== nodeId.toLowerCase()) return invalid();
      return node;
    },
    async readTree(promotionId: string, versionId: string, rootNodeId: string): Promise<CampaignConditionTree> {
      if (!guid(versionId) || !guid(rootNodeId)) throw new RangeError("invalid-condition-tree");
      const readPage = async (parentId: string, page: number): Promise<CampaignConditionNodePage> => {
        if (!Number.isSafeInteger(page) || page < 1 || page > 100000) throw new RangeError("invalid-condition-node-page");
        const raw = record(await get(promotionPath(promotionId) + "/nodes/" + parentId.toLowerCase()
          + "?versionId=" + versionId.toLowerCase() + "&page=" + page + "&pageSize=20"));
        const rows = array(raw.rows).map(readNode);
        const totalCount = count(raw.totalCount);
        const revision = count(raw.revision);
        if (rows.length > 20 || rows.length > totalCount) return invalid();
        return { rows, totalCount, revision };
      };
      const rawRoot = record(await get(promotionPath(promotionId) + "/node/" + rootNodeId.toLowerCase()
        + "?versionId=" + versionId.toLowerCase()));
      const root = readNode(rawRoot);
      if (!root || root.depth !== 1 || root.nodeKind !== "group") return invalid();
      const readAll = async (parentId: string): Promise<CampaignConditionNode[]> => {
        const all: CampaignConditionNode[] = [];
        let page = 1;
        for (;;) {
          const result = await readPage(parentId, page);
          all.push(...result.rows);
          if (all.length >= result.totalCount || result.rows.length === 0) break;
          if (++page > 100000) return invalid();
        }
        return all.sort((a, b) => a.sortOrder - b.sortOrder);
      };
      return { root, children: await readAll(root.nodeId) };
    },
    async readCommittedMembers(promotionId: string, versionId: string, selectionSetId: string,
      afterReferenceId: string | null = null): Promise<CampaignConditionMemberPage> {
      if (!guid(versionId) || !guid(selectionSetId)) throw new RangeError("invalid-condition-members");
      if (afterReferenceId !== null && !guid(afterReferenceId)) throw new RangeError("invalid-condition-cursor");
      const query = "?versionId=" + versionId.toLowerCase() + "&pageSize=20"
        + (afterReferenceId === null ? "" : "&afterReferenceId=" + afterReferenceId.toLowerCase());
      const raw = record(await get(promotionPath(promotionId) + "/selection-sets/"
        + selectionSetId.toLowerCase() + "/members" + query));
      const referenceIds = array(raw.referenceIds).map(guidOf);
      const totalCount = count(raw.totalCount);
      const revision = count(raw.revision);
      if (referenceIds.length > 20 || referenceIds.length > totalCount) return invalid();
      return { referenceIds, totalCount, revision, nextCursor: nullableGuid(raw.nextCursor) };
    },
    async beginSelectionEdit(promotionId: string, selectionSetId: string, input: {
      versionId: string; expectedVersionRevision: number; expectedSetRevision: number;
    }): Promise<CampaignSelectionEditSession> {
      if (!guid(selectionSetId) || !guid(input.versionId) || !count(input.expectedVersionRevision)
          || !count(input.expectedSetRevision)) throw new RangeError("invalid-selection-edit-input");
      const session = readSession(await post(promotionPath(promotionId) + "/selection-sets/"
        + selectionSetId.toLowerCase() + "/edit-sessions", {
        versionId: input.versionId.toLowerCase(),
        expectedVersionRevision: input.expectedVersionRevision, expectedSetRevision: input.expectedSetRevision,
      }));
      if (session.selectionSetId !== selectionSetId.toLowerCase()) return invalid();
      return session;
    },
    async readSessionMembers(promotionId: string, sessionId: string, afterReferenceId: string | null = null): Promise<CampaignSelectionEditPage> {
      if (afterReferenceId !== null && !guid(afterReferenceId)) throw new RangeError("invalid-selection-cursor");
      const query = afterReferenceId === null ? "?pageSize=20" : "?pageSize=20&afterReferenceId=" + afterReferenceId.toLowerCase();
      const raw = record(await get(sessionPath(promotionId, sessionId) + "/members" + query));
      const referenceIds = array(raw.referenceIds).map(guidOf);
      const totalCount = count(raw.totalCount);
      const sessionRevision = count(raw.sessionRevision);
      if (referenceIds.length > 20 || referenceIds.length > totalCount) return invalid();
      return {
        referenceIds, totalCount, sessionRevision, nextCursor: nullableGuid(raw.nextCursor),
      };
    },
    async applySelectionDelta(promotionId: string, sessionId: string, input: {
      expectedSessionRevision: number; locale: string; add: readonly string[]; remove: readonly string[];
    }): Promise<CampaignSelectionEditSession> {
      if (!count(input.expectedSessionRevision) || !Array.isArray(input.add) || !Array.isArray(input.remove)
          || input.add.length + input.remove.length < 1 || input.add.length + input.remove.length > 200
          || input.add.some(id => !guid(id)) || input.remove.some(id => !guid(id))
          || typeof input.locale !== "string" || !input.locale.trim() || input.locale.length > 32)
        throw new RangeError("invalid-selection-delta");
      const session = readSession(await post(sessionPath(promotionId, sessionId) + "/members/delta", {
        expectedSessionRevision: input.expectedSessionRevision, locale: input.locale,
        add: input.add.map(id => id.toLowerCase()), remove: input.remove.map(id => id.toLowerCase()),
      }));
      if (session.sessionId !== sessionId.toLowerCase()) return invalid();
      return session;
    },
    async confirmSelection(promotionId: string, sessionId: string, expectedSessionRevision: number): Promise<CampaignConditionMembershipReceipt> {
      if (!count(expectedSessionRevision)) throw new RangeError("invalid-selection-confirm");
      return readReceipt(await post(sessionPath(promotionId, sessionId) + "/confirm", { expectedSessionRevision }));
    },
    async cancelSelection(promotionId: string, sessionId: string, expectedSessionRevision: number): Promise<CampaignSelectionEditSession> {
      if (!count(expectedSessionRevision)) throw new RangeError("invalid-selection-cancel");
      const session = readSession(await post(sessionPath(promotionId, sessionId) + "/cancel", { expectedSessionRevision }));
      if (session.sessionId !== sessionId.toLowerCase()) return invalid();
      return session;
    },
  };
}

export type CampaignConditionApi = ReturnType<typeof createCampaignConditionApi>;

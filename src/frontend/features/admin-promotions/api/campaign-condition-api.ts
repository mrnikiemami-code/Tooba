import { CampaignCustomerApiError, type CampaignCustomerOwner } from "./campaign-customer-selection-api.ts";
import { commercialCampaignCollectionPath } from "./commercial-campaign-api.ts";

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
export type CampaignConditionNodeInput = {
  groupOperator: string | null; targetFact: string | null; comparisonOperator: string | null;
  includeDescendants: boolean; scalar: null; referenceSet: null; qualifyingQuantity: null;
};
export type CampaignConditionNode = {
  nodeId: string; parentNodeId: string | null; depth: number; sortOrder: number; nodeKind: string;
  groupOperator: string | null; predicateFact: string | null; comparisonOperator: string | null;
  includeDescendants: boolean; memberCount: number; selectionSetId: string | null; selectionSetRevision: number | null;
};
export type CampaignConditionNodeReceipt = { node: CampaignConditionNode; revision: number };
export type CampaignConditionNodePage = { rows: CampaignConditionNode[]; totalCount: number; revision: number };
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
function readNode(raw: unknown): CampaignConditionNode {
  const n = record(raw);
  return {
    nodeId: guidOf(n.nodeId), parentNodeId: nullableGuid(n.parentNodeId), depth: int(n.depth),
    sortOrder: int(n.sortOrder), nodeKind: str(n.nodeKind), groupOperator: nullableStr(n.groupOperator),
    predicateFact: nullableStr(n.predicateFact), comparisonOperator: nullableStr(n.comparisonOperator),
    includeDescendants: bool(n.includeDescendants), memberCount: int(n.memberCount),
    selectionSetId: nullableGuid(n.selectionSetId), selectionSetRevision: nullableInt(n.selectionSetRevision),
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
  const { campaigns, promotions } = campaignConditionOwnerPaths(owner);
  const campaignPath = (campaignId: string) => {
    if (!guid(campaignId)) throw new RangeError("invalid-campaign-id");
    return campaigns + "/" + campaignId.toLowerCase();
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

import {
  CampaignCustomerApiError, campaignCustomerTreePath, createCampaignCustomerSelectionApi,
  type CampaignCustomerTreeScope, type CampaignCustomerCommitted,
} from "./campaign-customer-selection-api.ts";

export type CampaignCustomerSide = "include" | "exclude";
export type CampaignCustomerTreeNode = {
  id: string;
  parentId: string | null;
  side: CampaignCustomerSide;
  sortOrder: number;
} & (
  | { kind: "group"; operator: "all" | "any" | "not" }
  | { kind: "direct_customer" | "membership_level" | "customer_group"; operator: "in" | "not_in" }
);
export type CampaignCustomerTreeDefinition = {
  mode: "all" | "selected";
  nodes: readonly CampaignCustomerTreeNode[];
};
export type CampaignCustomerTreeReceipt = {
  definition: CampaignCustomerTreeDefinition | null;
  campaignRevision: number;
};
export type CampaignCustomerTreeSnapshot = CampaignCustomerTreeReceipt & {
  committed: ReadonlyMap<string, CampaignCustomerCommitted>;
};

type Request = (path: string, init: RequestInit) => Promise<Response>;
const invalid = (): never => { throw new CampaignCustomerApiError(0, "admin.invalid-response"); };
const conflict = (): never => { throw new CampaignCustomerApiError(409, "promotion.authoring.revision_conflict"); };
const guid = (v: unknown): v is string => typeof v === "string"
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)
  && v !== "00000000-0000-0000-0000-000000000000";
const revision = (v: unknown): v is number => typeof v === "number" && Number.isSafeInteger(v) && v >= 1;
const record = (v: unknown): Record<string, unknown> =>
  v && typeof v === "object" && !Array.isArray(v) ? v as Record<string, unknown> : invalid();

function readDefinition(raw: unknown): CampaignCustomerTreeDefinition {
  const d = record(raw);
  if ((d.mode !== "all" && d.mode !== "selected") || !Array.isArray(d.nodes)
      || d.nodes.length < 2 || d.nodes.length > 256) return invalid();
  const nodes = d.nodes.map((rawNode): CampaignCustomerTreeNode => {
    const n = record(rawNode);
    const parentId = n.parentId;
    if (!guid(n.id) || (parentId != null && !guid(parentId))
        || (n.side !== "include" && n.side !== "exclude")
        || typeof n.sortOrder !== "number" || !Number.isSafeInteger(n.sortOrder)
        || n.sortOrder < 0 || n.sortOrder > 2147483647) return invalid();
    const common = { id: n.id.toLowerCase(), parentId: parentId == null ? null : (parentId as string).toLowerCase(),
      side: n.side as CampaignCustomerSide, sortOrder: n.sortOrder };
    if (n.kind === "group" && (n.operator === "all" || n.operator === "any" || n.operator === "not"))
      return { ...common, kind: n.kind, operator: n.operator };
    if ((n.kind === "direct_customer" || n.kind === "membership_level" || n.kind === "customer_group")
        && (n.operator === "in" || n.operator === "not_in"))
      return { ...common, kind: n.kind, operator: n.operator };
    return invalid();
  });
  const byId = new Map(nodes.map(n => [n.id, n]));
  const roots = nodes.filter(n => n.parentId === null);
  if (byId.size !== nodes.length || roots.length !== 2
      || roots.filter(n => n.side === "include").length !== 1
      || roots.some(n => n.kind !== "group" || n.sortOrder !== 0 || (n.side === "exclude" && n.operator !== "any")))
    return invalid();
  const orders = new Map<string, Set<number>>();
  const childCounts = new Map<string, number>();
  for (const n of nodes) {
    if (n.parentId === null) continue;
    const siblings = orders.get(n.parentId) ?? new Set<number>();
    if (siblings.has(n.sortOrder)) return invalid();
    siblings.add(n.sortOrder);
    orders.set(n.parentId, siblings);
    childCounts.set(n.parentId, (childCounts.get(n.parentId) ?? 0) + 1);
    const visited = new Set([n.id]);
    let current = n;
    while (current.parentId !== null) {
      const parent = byId.get(current.parentId);
      if (!parent || parent.kind !== "group" || parent.side !== n.side
          || visited.has(parent.id) || visited.size >= 8) return invalid();
      visited.add(parent.id);
      current = parent;
    }
  }
  for (const n of nodes) {
    const children = childCounts.get(n.id) ?? 0;
    if (n.kind === "group") {
      if ((n.operator === "not" && children > 1) || (n.side === "exclude" && n.parentId !== null)) return invalid();
    } else if (n.parentId === null || children !== 0) return invalid();
  }
  return { mode: d.mode, nodes };
}

function readReceipt(raw: unknown): CampaignCustomerTreeReceipt {
  const r = record(raw);
  if (!revision(r.campaignRevision)) return invalid();
  return { campaignRevision: r.campaignRevision, definition: r.definition == null ? null : readDefinition(r.definition) };
}

/** Actual campaign tree, not the design fixture or authoring-draft identity.
 * The current Host wire contract stores topology only. Membership and group reference values
 * require their owning contract before they can be authored; no customer IDs enter this tree.
 */
export function createCampaignCustomerTreeApi(scope: CampaignCustomerTreeScope, request: Request) {
  const base = campaignCustomerTreePath(scope);
  async function send(init: RequestInit): Promise<CampaignCustomerTreeReceipt> {
    let response: Response;
    try { response = await request(base + "/tree", init); }
    catch { throw new CampaignCustomerApiError(0, "host-unreachable"); }
    const data: unknown = await response.json().catch(() => null);
    if (!response.ok) {
      const code = data && typeof data === "object" ? (data as Record<string, unknown>).errorCode : undefined;
      throw new CampaignCustomerApiError(response.status, typeof code === "string" ? code : "admin.http." + response.status);
    }
    return readReceipt(data);
  }
  const read = () => send({ method: "GET", headers: { Accept: "application/json" } });
  return {
    read,
    async save(expectedCampaignRevision: number, definition: CampaignCustomerTreeDefinition) {
      if (!revision(expectedCampaignRevision)) throw new RangeError("invalid-campaign-revision");
      // Serialize the explicit topology shape only; never forward caller-added membership arrays or authority.
      const normalized = readDefinition(definition);
      const result = await send({ method: "PUT", headers: { Accept: "application/json", "Content-Type": "application/json" },
        body: JSON.stringify({ expectedCampaignRevision, definition: normalized }) });
      if (!result.definition || result.campaignRevision !== expectedCampaignRevision + 1) return invalid();
      return result;
    },
    /** Reject mixed revisions rather than combining stale counts with a newer campaign tree.
     * Each direct criterion returns a reference/count only; sequential reads avoid request fan-out.
     */
    async snapshot(): Promise<CampaignCustomerTreeSnapshot> {
      const tree = await read();
      const committed = new Map<string, CampaignCustomerCommitted>();
      for (const node of tree.definition?.nodes ?? []) {
        if (node.kind !== "direct_customer") continue;
        const entry = await createCampaignCustomerSelectionApi({ ...scope, side: node.side, criterionId: node.id }, request).committed();
        if (entry.campaignRevision !== tree.campaignRevision) return conflict();
        if (entry.memberCount > 0 && !entry.selectionSetId) return invalid();
        committed.set(node.id, entry);
      }
      return { ...tree, committed };
    },
  };
}

import type { AppConditionTreeGroup, AppConditionTreeNode } from "../../../design-system/app-condition-builder/condition-types.ts";
import type { CampaignCustomerSide, CampaignCustomerTreeDefinition, CampaignCustomerTreeNode, CampaignCustomerTreeSnapshot } from "../api/campaign-customer-tree-api.ts";
import type { CampaignCustomerSelectionCommit } from "../api/campaign-customer-selection-adapter.ts";

type Criterion = Extract<CampaignCustomerTreeNode, { kind: "direct_customer" | "membership_level" | "customer_group" }>;
export type CustomerCriterion = Pick<Criterion, "id" | "kind" | "operator">;
type Tree = AppConditionTreeGroup<CustomerCriterion>;

export function emptyCustomerTree(newId: () => string = () => crypto.randomUUID()): CampaignCustomerTreeDefinition {
  return { mode: "all", nodes: [
    { id: newId(), parentId: null, side: "include", sortOrder: 0, kind: "group", operator: "all" },
    { id: newId(), parentId: null, side: "exclude", sortOrder: 0, kind: "group", operator: "any" },
  ] };
}

export function customerTreeSide(definition: CampaignCustomerTreeDefinition, side: CampaignCustomerSide): Tree {
  const nodes = definition.nodes.filter(n => n.side === side);
  const build = (n: CampaignCustomerTreeNode): AppConditionTreeNode<CustomerCriterion> => n.kind === "group"
    ? { kind: "group", id: n.id, operator: n.operator, children: nodes.filter(c => c.parentId === n.id)
      .sort((a, b) => a.sortOrder - b.sortOrder).map(build) }
    : { kind: "condition", id: n.id, value: { id: n.id, kind: n.kind, operator: n.operator } };
  const root = nodes.find(n => n.parentId === null);
  if (!root || root.kind !== "group") throw new Error("missing-customer-tree-root");
  return build(root) as Tree;
}

export function replaceCustomerTreeSide(definition: CampaignCustomerTreeDefinition, side: CampaignCustomerSide, tree: Tree): CampaignCustomerTreeDefinition {
  const nodes: CampaignCustomerTreeNode[] = definition.nodes.filter(n => n.side !== side);
  const visit = (node: AppConditionTreeNode<CustomerCriterion>, parentId: string | null, sortOrder: number) => {
    const common = { id: node.id, parentId, side, sortOrder };
    if (node.kind === "group") {
      nodes.push({ ...common, kind: "group", operator: side === "exclude" && parentId === null ? "any" : node.operator });
      node.children.forEach((child, index) => visit(child, node.id, index));
    } else {
      if (node.value.id !== node.id) throw new Error("customer-criterion-identity-mismatch");
      nodes.push({ ...common, kind: node.value.kind, operator: node.value.operator });
    }
  };
  visit(tree, null, 0);
  return { ...definition, nodes };
}

export function sameCustomerTree(a: CampaignCustomerTreeDefinition | null, b: CampaignCustomerTreeDefinition | null): boolean {
  if (!a || !b) return a === b;
  const signature = (d: CampaignCustomerTreeDefinition) => JSON.stringify([d.mode, [...d.nodes]
    .sort((x, y) => x.id.localeCompare(y.id))
    .map(n => [n.id, n.parentId, n.side, n.sortOrder, n.kind, n.operator])]);
  return signature(a) === signature(b);
}

/** A populated set must be cleared through its own server selection session before the node can disappear.
 * Reference-only legacy conditions remain intact until the owning module provides actual reference values.
 */
export function canEditCustomerTree(snapshot: CampaignCustomerTreeSnapshot, next: CampaignCustomerTreeDefinition): boolean {
  if (next.nodes.length > 256) return false;
  const nextById = new Map(next.nodes.map(n => [n.id, n]));
  for (const node of snapshot.definition?.nodes ?? []) {
    const candidate = nextById.get(node.id);
    if (node.kind === "membership_level" || node.kind === "customer_group") {
      if (!candidate || candidate.kind !== node.kind || candidate.side !== node.side
          || candidate.operator !== node.operator || candidate.parentId !== node.parentId) return false;
    }
    if (candidate && (candidate.kind !== node.kind || candidate.side !== node.side)) return false;
    if (!candidate && node.kind === "direct_customer" && (snapshot.committed.get(node.id)?.memberCount ?? 0) > 0) return false;
  }
  // Do not introduce an unsupported reference criterion under a real campaign.
  const previous = new Set(snapshot.definition?.nodes.map(n => n.id) ?? []);
  return next.nodes.every(n => n.kind === "group" || n.kind === "direct_customer" || previous.has(n.id));
}

/** Receipt must describe exactly our acknowledged commit and all other criteria must stay unchanged.
 * Refuse a subsequent unrelated campaign write, even if the selected count happens to match.
 */
export function matchesCustomerCommit(before: CampaignCustomerTreeSnapshot, after: CampaignCustomerTreeSnapshot,
  criterionId: string, receipt: CampaignCustomerSelectionCommit): boolean {
  if (receipt.campaignRevision !== before.campaignRevision + 1 || after.campaignRevision !== receipt.campaignRevision
      || !sameCustomerTree(before.definition, after.definition) || before.committed.size !== after.committed.size) return false;
  const prior = before.committed.get(criterionId);
  const current = after.committed.get(criterionId);
  if (!prior || !current || receipt.setRevision <= prior.setRevision || current.setRevision !== receipt.setRevision
      || current.selectionSetId !== receipt.selectionId || current.memberCount !== receipt.selectedCount) return false;
  for (const [id, entry] of before.committed) {
    if (id === criterionId) continue;
    const next = after.committed.get(id);
    if (!next || next.setRevision !== entry.setRevision || next.memberCount !== entry.memberCount
        || next.selectionSetId !== entry.selectionSetId) return false;
  }
  return true;
}

/** A topology PUT may remove an empty direct criterion, but must not mutate any surviving set.
 * New criteria are empty until their own selection session is confirmed.
 */
export function matchesCustomerTreeSave(before: CampaignCustomerTreeSnapshot, after: CampaignCustomerTreeSnapshot,
  definition: CampaignCustomerTreeDefinition): boolean {
  if (after.campaignRevision !== before.campaignRevision + 1 || !sameCustomerTree(definition, after.definition)) return false;
  const direct = new Set(definition.nodes.filter(n => n.kind === "direct_customer").map(n => n.id));
  if (after.committed.size !== direct.size) return false;
  for (const [id, prior] of before.committed) {
    const next = after.committed.get(id);
    if (!direct.has(id)) {
      if (prior.memberCount !== 0 || next) return false;
    } else if (!next || next.side !== prior.side || next.setRevision !== prior.setRevision
        || next.memberCount !== prior.memberCount || next.selectionSetId !== prior.selectionSetId) return false;
  }
  for (const id of direct) {
    const next = after.committed.get(id);
    if (!next || next.campaignRevision !== after.campaignRevision) return false;
    if (!before.committed.has(id) && (next.memberCount !== 0 || next.setRevision !== 0 || next.selectionSetId != null)) return false;
  }
  return true;
}

/**
 * F06: every approved in-scope condition family round-trips losslessly, and owner-gated shapes
 * (dynamic selector, qualifying quantity) fail closed with an explicit code instead of being
 * silently dropped. Server node views are reconstructed from the mapped replacement tree.
 */
import assert from "node:assert/strict";
import { test } from "node:test";
import type {
  CampaignConditionNode,
  CampaignConditionReplacementNode,
} from "../api/campaign-condition-api.ts";
import type { OwnerCondition, OwnerConditionType, OwnerOperator, OwnerRef } from "../approved/preview-owner-conditions.ts";
import type { PreviewConditionGroup, PreviewConditionNode, PreviewPredicate } from "../approved/preview-model-conditions.ts";
import { fromServerConditionNodeLenient, mapPreviewConditionTree } from "./preview-condition-mapper.ts";

const OFFER_A = "11111111-1111-4111-8111-111111111111";
const OFFER_B = "22222222-2222-4222-8222-222222222222";
const ROOT = "99999999-9999-4999-8999-999999999999";

function condition(type: OwnerConditionType, overrides: Partial<OwnerCondition> = {}): OwnerCondition {
  return {
    type, operator: "any", refs: [], mode: "direct",
    selector: { id: "selector-root", kind: "group", operator: "all", children: [] },
    includeDescendants: false, scope: "store", seller: null, history: "all", days: "", dateFrom: "", dateTo: "",
    from: "", to: "", currency: null, weightUnit: "kg", itemKind: "product", startTime: "", endTime: "",
    ...overrides,
  };
}

function predicate(id: string, owner: OwnerCondition): PreviewPredicate {
  return { kind: "predicate", id, field: "offerId", operator: "in", value: { kind: "set", values: [] }, ownerCondition: owner };
}

function rootGroup(children: PreviewConditionNode[]): PreviewConditionGroup {
  return { kind: "group", id: ROOT, operator: "all", children };
}

/** Reconstruct server node views (ids/children/members) from a mapped replacement tree. */
function toServer(replacement: CampaignConditionReplacementNode): {
  root: CampaignConditionNode;
  children: Map<string, CampaignConditionNode[]>;
  members: Map<string, string[]>;
} {
  const children = new Map<string, CampaignConditionNode[]>();
  const members = new Map<string, string[]>();
  let counter = 0;
  const build = (node: CampaignConditionReplacementNode, parentId: string | null, depth: number): CampaignConditionNode => {
    const nodeId = parentId === null ? ROOT : `node-${++counter}`;
    const kids = (node.children ?? []).map(child => build(child, nodeId, depth + 1));
    if (kids.length > 0) children.set(nodeId, kids);
    if (node.directReferenceIds && node.directReferenceIds.length > 0) members.set(nodeId, [...node.directReferenceIds]);
    return {
      nodeId, parentNodeId: parentId, depth, sortOrder: 0,
      nodeKind: node.groupOperator !== null ? "group" : "predicate",
      groupOperator: node.groupOperator,
      predicateFact: node.productQuantities ? "qualifying_product_quantities" : node.qualifyingQuantity ? "qualifying_quantity" : node.scalar?.fact ?? node.referenceSet?.fact ?? node.targetFact,
      comparisonOperator: node.productQuantities ? "gte" : node.qualifyingQuantity?.operator ?? node.scalar?.operator ?? node.referenceSet?.operator ?? node.comparisonOperator,
      includeDescendants: node.includeDescendants, memberCount: node.directReferenceIds?.length ?? 0,
      selectionSetId: null, selectionSetRevision: null, scalar: node.scalar, referenceSet: node.referenceSet,
      qualifyingQuantity: node.qualifyingQuantity, productQuantities: node.productQuantities,
    };
  };
  return { root: build(replacement, null, 0), children, members };
}

function roundTrip(tree: PreviewConditionGroup): { leaves: PreviewPredicate[]; issues: string[] } {
  const mapped = mapPreviewConditionTree(tree);
  assert.equal(mapped.ok, true, JSON.stringify(mapped));
  if (!mapped.ok) return { leaves: [], issues: [] };
  const server = toServer(mapped.root);
  const reversed = fromServerConditionNodeLenient(server.root, { children: server.children, members: server.members });
  const leaves: PreviewPredicate[] = [];
  const walk = (node: PreviewConditionNode) => {
    if (node.kind === "predicate") leaves.push(node);
    else node.children.forEach(walk);
  };
  walk(reversed.tree);
  return { leaves, issues: reversed.issues.map(issue => issue.code) };
}

const ref = (id: string): OwnerRef => ({ id, label: id, source: "reference" });

test("F06: offer target set (any) round-trips back to the same offers and operator", () => {
  const { leaves, issues } = roundTrip(rootGroup([predicate("p1", condition("offer", { operator: "any", refs: [ref(OFFER_A), ref(OFFER_B)] }))]));
  assert.equal(issues.length, 0);
  assert.equal(leaves.length, 1);
  assert.equal(leaves[0]!.ownerCondition!.type, "offer");
  assert.equal(leaves[0]!.ownerCondition!.operator, "any");
  assert.deepEqual(leaves[0]!.ownerCondition!.refs.map(r => r.id).sort(), [OFFER_A, OFFER_B].sort());
});

test("F06: offer target set (all) round-trips the all_of operator", () => {
  const { leaves, issues } = roundTrip(rootGroup([predicate("p1", condition("offer", { operator: "all", refs: [ref(OFFER_A), ref(OFFER_B)] }))]));
  assert.equal(issues.length, 0);
  assert.equal(leaves[0]!.ownerCondition!.operator, "all");
});

test("F06: category target set round-trips includeDescendants", () => {
  const { leaves } = roundTrip(rootGroup([predicate("p1", condition("category", { operator: "any", includeDescendants: true, refs: [ref(OFFER_A)] }))]));
  assert.equal(leaves[0]!.ownerCondition!.type, "category");
  assert.equal(leaves[0]!.ownerCondition!.includeDescendants, true);
});

test("F06: currency reference set round-trips as an upper-case code set", () => {
  const { leaves, issues } = roundTrip(rootGroup([predicate("p1", condition("currency", { operator: "any", refs: [ref("irr"), ref("usd")] }))]));
  assert.equal(issues.length, 0);
  assert.equal(leaves[0]!.ownerCondition!.type, "currency");
  assert.deepEqual(leaves[0]!.value.kind === "set" ? leaves[0]!.value.values.sort() : [], ["IRR", "USD"]);
});

test("F06: cartAmount scalar round-trips value, operator and currency", () => {
  const { leaves, issues } = roundTrip(rootGroup([predicate("p1", condition("cartAmount", { operator: "gte", from: "100", currency: { id: "IRR", label: "IRR", source: "reference" } }))]));
  assert.equal(issues.length, 0);
  assert.equal(leaves[0]!.ownerCondition!.type, "cartAmount");
  assert.equal(leaves[0]!.ownerCondition!.from, "100");
  assert.equal(leaves[0]!.ownerCondition!.currency!.id, "IRR");
});

test("F06: firstPurchase boolean round-trips as isTrue", () => {
  const { leaves, issues } = roundTrip(rootGroup([predicate("p1", condition("firstPurchase", { operator: "eq" }))]));
  assert.equal(issues.length, 0);
  assert.equal(leaves[0]!.ownerCondition!.type, "firstPurchase");
  assert.equal(leaves[0]!.operator, "isTrue");
});

test("F06: history count window (days) round-trips", () => {
  const { leaves, issues } = roundTrip(rootGroup([predicate("p1", condition("historyCount", { operator: "gte", from: "3", history: "days", days: "30" }))]));
  assert.equal(issues.length, 0);
  assert.equal(leaves[0]!.ownerCondition!.type, "historyCount");
  assert.equal(leaves[0]!.ownerCondition!.history, "days");
  assert.equal(leaves[0]!.ownerCondition!.days, "30");
});

test("F06: dynamic offer selector fails closed with an explicit code (owner-gated shape, not dropped)", () => {
  const mapped = mapPreviewConditionTree(rootGroup([
    predicate("p1", condition("offer", { mode: "dynamic", selector: { id: "s", kind: "group", operator: "all", children: [] } })),
  ]));
  assert.equal(mapped.ok, false);
  if (mapped.ok) return;
  assert.ok(mapped.issues.some(issue => issue.code === "condition.dynamic-selector-unsupported"), JSON.stringify(mapped.issues));
});

test("F06: each of 40 distinct quantities round-trips without aggregate substitution", () => {
  const rows = Array.from({ length: 40 }, (_, i) => ({
    productId: `11111111-1111-4111-8111-${String(i + 1).padStart(12, "0")}`, productName: "Product", quantity: i + 1,
  }));
  const { leaves, issues } = roundTrip(rootGroup([
    predicate("p1", condition("qualifyingQuantity", { operator: "gte", productQuantities: rows })),
  ]));
  assert.deepEqual(issues, []);
  assert.deepEqual(leaves[0]?.ownerCondition?.productQuantities?.map(({ productId, quantity }) => ({ productId, quantity })),
    rows.map(({ productId, quantity }) => ({ productId, quantity })));
  for (const bad of [[], [...rows, { productId: OFFER_A, productName: "", quantity: 1 }],
    [rows[0]!, rows[0]!], [{ ...rows[0]!, quantity: 2147483648 }], [{ ...rows[0]!, quantity: 0 }]]) {
    const result = mapPreviewConditionTree(rootGroup([predicate("p1", condition("qualifyingQuantity", {
      operator: "gte", productQuantities: bad,
    }))]));
    assert.equal(result.ok, false);
  }
});

test("F06: historical aggregate quantity fails closed with an explicit code (not dropped)", () => {
  const mapped = mapPreviewConditionTree(rootGroup([
    predicate("p1", condition("qualifyingQuantity", { operator: "gte", from: "2" })),
  ]));
  assert.equal(mapped.ok, false);
  if (mapped.ok) return;
  assert.ok(mapped.issues.some(issue => issue.code === "condition.qualifying-quantity-unsupported"), JSON.stringify(mapped.issues));
});

test("F06: customerSegment fact is reported unsupported rather than silently omitted", () => {
  const node: PreviewPredicate = {
    kind: "predicate", id: "p1", field: "customerSegment", operator: "eq", value: { kind: "enum", value: "vip" },
  };
  const mapped = mapPreviewConditionTree(rootGroup([node]));
  assert.equal(mapped.ok, false);
  if (mapped.ok) return;
  assert.ok(mapped.issues.some(issue => issue.code === "condition.unsupported-fact"), JSON.stringify(mapped.issues));
});

test("F06: numeric operator mapping is preserved across reverse (gte stays gte)", () => {
  const { leaves } = roundTrip(rootGroup([predicate("p1", condition("cartLines", { operator: "gte", from: "1" }))]));
  assert.equal(leaves[0]!.ownerCondition!.type, "cartLines");
  assert.equal(leaves[0]!.operator, "gte");
});

test("F06: nested group operators (all/any/not) round-trip through server node views", () => {
  const tree: PreviewConditionGroup = rootGroup([
    predicate("p1", condition("offer", { operator: "any", refs: [ref(OFFER_A)] })),
    {
      kind: "group", id: "g-any", operator: "any",
      children: [
        predicate("p2", condition("offer", { operator: "any", refs: [ref(OFFER_A)] })),
        predicate("p3", condition("offer", { operator: "any", refs: [ref(OFFER_B)] })),
      ],
    },
    {
      kind: "group", id: "g-not", operator: "not",
      children: [predicate("p4", condition("offer", { operator: "any", refs: [ref(OFFER_A)] }))],
    },
  ]);
  const mapped = mapPreviewConditionTree(tree);
  assert.equal(mapped.ok, true, JSON.stringify(mapped));
  if (!mapped.ok) return;
  const server = toServer(mapped.root);
  const reversed = fromServerConditionNodeLenient(server.root, { children: server.children, members: server.members });
  assert.equal(reversed.issues.length, 0, JSON.stringify(reversed.issues));
  const root = reversed.tree;
  assert.equal(root.kind, "group");
  if (root.kind !== "group") return;
  assert.equal(root.operator, "all");
  assert.equal(root.children.length, 3);
  const anyGroup = root.children[1]!;
  assert.equal(anyGroup.kind, "group");
  if (anyGroup.kind === "group") {
    assert.equal(anyGroup.operator, "any");
    assert.equal(anyGroup.children.length, 2);
  }
  const notGroup = root.children[2]!;
  assert.equal(notGroup.kind, "group");
  if (notGroup.kind === "group") {
    assert.equal(notGroup.operator, "not");
    assert.equal(notGroup.children.length, 1);
  }
});

// F06: a persisted aggregate quantity has no per-product identities in the existing DTO.
// It may be displayed, but its owner must not receive a false, issue-free editable reconstruction.
test("F06: historical qualifying quantity is readable with a blocking mapping issue", () => {
  const leaf: CampaignConditionReplacementNode = {
    groupOperator: null, targetFact: null, comparisonOperator: null, includeDescendants: false,
    scalar: null, referenceSet: null, qualifyingQuantity: { referenceKind: "variant_id", operator: "lt", value: 2 },
  };
  const server = toServer({ ...leaf, groupOperator: "all", qualifyingQuantity: null, children: [leaf] });
  const reversed = fromServerConditionNodeLenient(server.root, server);
  assert.ok(reversed.issues.some(issue => issue.code === "condition.qualifying-quantity-unsupported"));
  assert.equal(reversed.tree.kind, "group");
  if (reversed.tree.kind !== "group") return;
  const historical = reversed.tree.children[0]!;
  assert.equal(historical.kind, "predicate");
  if (historical.kind !== "predicate") return;
  assert.equal(historical.ownerCondition?.from, "2");
  assert.equal(historical.ownerCondition?.operator, "lt");
  assert.equal(historical.ownerCondition?.itemKind, "variant");
  assert.equal(historical.ownerCondition?.productQuantities, null);
});

test("F08: a sample-tagged GUID is never admitted to the operational Offer condition", () => {
  for (const operator of ["any", "eq", "none"] as const) {
    const mapped = mapPreviewConditionTree(rootGroup([predicate("p1", condition("offer", {
      operator, refs: [{ ...ref(OFFER_A), source: "sample" }],
    }))]));
    assert.equal(mapped.ok, false);
    if (!mapped.ok) assert.ok(mapped.issues.some(issue => issue.code === "condition.invalid-target"));
  }
});

test("F06: malformed groups, leaf discriminators and operands cannot become editable defaults", () => {
  const mapped = mapPreviewConditionTree(rootGroup([predicate("p", condition("cartLines", { operator: "gte", from: "3" }))]));
  assert.ok(mapped.ok);
  if (!mapped.ok) return;
  for (const change of [
    (server: ReturnType<typeof toServer>) => { server.root.groupOperator = "future"; },
    (server: ReturnType<typeof toServer>) => { server.children.get(ROOT)![0]!.nodeKind = "future"; },
    (server: ReturnType<typeof toServer>) => { const row = server.children.get(ROOT)![0]!; row.scalar!.operator = "future"; row.comparisonOperator = "future"; },
    (server: ReturnType<typeof toServer>) => { server.children.get(ROOT)![0]!.scalar!.upperValue = 4; },
    (server: ReturnType<typeof toServer>) => { server.children.get(ROOT)![0]!.scalar!.historyWindow = "future"; },
  ]) {
    const server = toServer(structuredClone(mapped.root));
    change(server);
    assert.ok(fromServerConditionNodeLenient(server.root, server).issues.length > 0);
  }
});

test("F06: seller first purchase and minute-aligned CLR clocks preserve exact scope and time", () => {
  const mapped = mapPreviewConditionTree(rootGroup([
    predicate("seller", condition("firstPurchase", { scope: "seller", seller: ref(OFFER_A), operator: "eq" })),
    predicate("clock", condition("clock", { startTime: "08:30", endTime: "17:15", operator: "between" })),
  ]));
  assert.ok(mapped.ok);
  if (!mapped.ok) return;
  assert.equal(mapped.root.children?.[0]?.scalar?.sellerId, OFFER_A);
  const server = toServer(mapped.root);
  const clock = server.children.get(ROOT)![1]!.scalar!;
  clock.timeFrom = "08:30:00";
  clock.timeTo = "17:15:00";
  const reversed = fromServerConditionNodeLenient(server.root, server);
  assert.deepEqual(reversed.issues, []);
  const again = mapPreviewConditionTree(reversed.tree);
  assert.ok(again.ok);
  if (again.ok) {
    assert.equal(again.root.children?.[0]?.scalar?.sellerId, OFFER_A);
    assert.equal(again.root.children?.[1]?.scalar?.timeFrom, "08:30");
    assert.equal(again.root.children?.[1]?.scalar?.timeTo, "17:15");
  }
});

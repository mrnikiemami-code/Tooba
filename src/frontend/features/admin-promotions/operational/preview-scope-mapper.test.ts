/**
 * F07 item-scope scale: a server-owned committed set is preserved by reference (id+revision+count)
 * and never flattened into the browser or condition leaves. Small bounded sets round-trip inline.
 */
import assert from "node:assert/strict";
import { test } from "node:test";
import type { CampaignConditionNode } from "../api/campaign-condition-api.ts";
import { ownerSelectorFields, ownerSelectorHasAttribute, ownerSelectorSummary, type OwnerRef, type SelectorGroup } from "../approved/preview-owner-conditions.ts";
import type { PreviewItemScope } from "../approved/preview-model-item-scope.ts";
import {
  MAX_INLINE_SCOPE_SET_MEMBERS,
  fromServerScopeNode,
  mapPreviewItemScope,
  type ReverseScopeContext,
} from "./preview-scope-mapper.ts";

const LARGE_SET = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
const SMALL_SET = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb";
const OFFER_1 = "11111111-1111-4111-8111-111111111111";
const OFFER_2 = "22222222-2222-4222-8222-222222222222";
const OFFER_3 = "33333333-3333-4333-8333-333333333333";
const GROUP = "99999999-9999-4999-8999-999999999999";
const LEAF = "88888888-8888-4888-8888-888888888888";

const ref = (id: string): OwnerRef => ({ id, label: id, source: "reference" });

function directScope(overrides: Partial<PreviewItemScope["direct"]>): PreviewItemScope {
  return {
    mode: "direct",
    direct: { offers: [], products: [], variants: [], offerSet: null, productSet: null, variantSet: null, serverSelection: null, ...overrides },
    dynamic: { id: "item-scope-root", kind: "group", operator: "all", children: [] },
  };
}

function node(overrides: Partial<CampaignConditionNode> & Pick<CampaignConditionNode, "nodeId">): CampaignConditionNode {
  return {
    parentNodeId: null, depth: 1, sortOrder: 0, nodeKind: "group", groupOperator: null,
    predicateFact: null, comparisonOperator: null, includeDescendants: false, memberCount: 0,
    selectionSetId: null, selectionSetRevision: null, scalar: null, referenceSet: null,
    qualifyingQuantity: null, ...overrides,
  };
}

test("F07: a 500k committed offer set maps to exactly one adopted-by-reference leaf, not flattened", () => {
  const result = mapPreviewItemScope({
    scope: directScope({ offerSet: { selectionSetId: LARGE_SET, setRevision: 7, memberCount: 500_000 } }),
    rule: { rewards: [] },
    currency: "IRR",
  });
  assert.equal(result.ok, true, JSON.stringify(result));
  if (!result.ok) return;
  assert.equal(result.node.groupOperator, "any");
  const children = result.node.children ?? [];
  assert.equal(children.length, 1, "one server-owned leaf, never 2500 flattened leaves");
  const [leaf] = children;
  assert.equal(leaf!.targetFact, "offer_id");
  assert.equal(leaf!.comparisonOperator, "in");
  assert.equal(leaf!.selectionSetId, LARGE_SET);
  assert.equal(leaf!.selectionSetRevision, 7);
  assert.equal(leaf!.selectionSetMemberCount, 500_000);
  assert.equal(leaf!.directReferenceIds, undefined, "large set must not carry inline ids");
  assert.equal(leaf!.children, undefined);
  assert.equal(result.nodeCount, 2);
});

test("F07: reverse reads a large committed offer set by reference and never downloads members", () => {
  const group = node({ nodeId: GROUP, groupOperator: "any", nodeKind: "group" });
  const leaf = node({
    nodeId: LEAF, parentNodeId: GROUP, depth: 2, nodeKind: "leaf", predicateFact: "offer_id",
    comparisonOperator: "in", memberCount: 500_000, selectionSetId: SMALL_SET, adoptedItemScopeSetId: LARGE_SET, selectionSetRevision: 7,
  });
  const context: ReverseScopeContext = {
    children: new Map([[GROUP, [leaf]]]),
    members: new Map(), // intentionally empty — large ids are never in the browser
  };
  const { scope, issues } = fromServerScopeNode(group, context);
  assert.equal(issues.length, 0);
  assert.equal(scope.mode, "direct");
  assert.deepEqual(scope.direct.offerSet, { selectionSetId: LARGE_SET, setRevision: 7, memberCount: 500_000 });
  assert.equal(scope.direct.offers.length, 0, "no fabricated inline refs from a by-reference set");
});

test("F07: a small committed set (<= inline limit) round-trips inline from downloaded ids", () => {
  const result = mapPreviewItemScope({
    scope: directScope({ offerSet: { selectionSetId: SMALL_SET, setRevision: 1, memberCount: 3 } }),
    rule: { rewards: [] },
    currency: "IRR",
    members: { offerSet: [OFFER_1, OFFER_2, OFFER_3] },
  });
  assert.equal(result.ok, true, JSON.stringify(result));
  if (!result.ok) return;
  const children = result.node.children ?? [];
  assert.equal(children.length, 1);
  assert.equal(children[0]!.selectionSetId, undefined, "small set inlines, no adoption");
  assert.deepEqual(children[0]!.directReferenceIds, [OFFER_1, OFFER_2, OFFER_3]);
  assert.ok(3 <= MAX_INLINE_SCOPE_SET_MEMBERS);
});

test("F07: a small committed set with missing ids fails closed instead of silently dropping members", () => {
  const result = mapPreviewItemScope({
    scope: directScope({ offerSet: { selectionSetId: SMALL_SET, setRevision: 1, memberCount: 3 } }),
    rule: { rewards: [] },
    currency: "IRR",
    // members omitted -> declared count with no ids
  });
  assert.equal(result.ok, false);
  if (result.ok) return;
  assert.ok(result.issues.some(issue => issue.code === "scope.members-unresolved"), JSON.stringify(result.issues));
});

test("F07: a large set mixed with inline ids of the same kind fails closed", () => {
  const result = mapPreviewItemScope({
    scope: directScope({ offerSet: { selectionSetId: LARGE_SET, setRevision: 2, memberCount: 500_000 }, offers: [ref(OFFER_1)] }),
    rule: { rewards: [] },
    currency: "IRR",
  });
  assert.equal(result.ok, false);
  if (result.ok) return;
  assert.ok(result.issues.some(issue => issue.code === "scope.mixed-set-and-inline"), JSON.stringify(result.issues));
});

test("F07: reverse reads a small committed set inline from its members", () => {
  const group = node({ nodeId: GROUP, groupOperator: "any", nodeKind: "group" });
  const leaf = node({
    nodeId: LEAF, parentNodeId: GROUP, depth: 2, nodeKind: "leaf", predicateFact: "offer_id",
    comparisonOperator: "in", memberCount: 3, selectionSetId: SMALL_SET, selectionSetRevision: 1,
  });
  const context: ReverseScopeContext = {
    children: new Map([[GROUP, [leaf]]]),
    members: new Map([[LEAF, [OFFER_1, OFFER_2, OFFER_3]]]),
  };
  const { scope, issues } = fromServerScopeNode(group, context);
  assert.equal(issues.length, 0);
  assert.equal(scope.mode, "direct");
  assert.equal(scope.direct.offerSet ?? null, null, "small set reconstructs as inline offers, not a ref");
  assert.deepEqual(scope.direct.offers.map(offer => offer.id), [OFFER_1, OFFER_2, OFFER_3]);
});

test("F07: reverse refuses missing membership instead of silently reopening an empty direct scope", () => {
  const group = node({ nodeId: GROUP, groupOperator: "any", nodeKind: "group" });
  const leaf = node({
    nodeId: LEAF, parentNodeId: GROUP, depth: 2, nodeKind: "leaf", predicateFact: "offer_id",
    comparisonOperator: "in", memberCount: 3, selectionSetId: SMALL_SET, selectionSetRevision: 1,
  });
  const result = fromServerScopeNode(group, {
    children: new Map([[GROUP, [leaf]]]),
    members: new Map([[LEAF, [OFFER_1]]]),
  });
  assert.ok(result.issues.some(issue => issue.code === "scope.unsupported-server-scope"));
});

// F04/F06: a bundle selection must never disappear from an otherwise valid direct scope.
test("F04/F06: direct items plus bundle fails closed until bundle scope has a lossless server contract", () => {
  const result = mapPreviewItemScope({
    scope: { ...directScope({ offers: [ref(OFFER_1)] }), bundleIds: [SMALL_SET] },
    rule: { rewards: [] }, currency: "IRR",
  });
  assert.equal(result.ok, false);
  if (result.ok) return;
  assert.ok(result.issues.some(issue => issue.code === "scope.bundle-selection-unsupported"));
});

test("F04/F06: bundle-only direct scope is reported explicitly, not an empty allowed tree", () => {
  const result = mapPreviewItemScope({
    scope: { ...directScope({}), bundleIds: [SMALL_SET] },
    rule: { rewards: [] }, currency: "IRR",
  });
  assert.equal(result.ok, false);
  if (result.ok) return;
  assert.ok(result.issues.some(issue => issue.code === "scope.bundle-selection-unsupported"));
});


test("F06 B3: approved price operands round-trip without JS precision loss", () => {
  const group = node({ nodeId: GROUP, groupOperator: "all" });
  const leaf = node({ nodeId: LEAF, parentNodeId: GROUP, depth: 2, nodeKind: "predicate",
    predicateFact: "offer_sale_price", comparisonOperator: "lte",
    salePrice: { operator: "lte", threshold: "999999999999999.9999", upperThreshold: null, currency: "IRR" } });
  const result = fromServerScopeNode(group, { children: new Map([[GROUP, [leaf]]]), members: new Map() });
  assert.equal(result.issues.length, 0);
  assert.equal(result.scope.mode, "dynamic");
  const mapped = mapPreviewItemScope({ scope: result.scope, rule: { rewards: [] }, currency: "IRR" });
  assert.equal(mapped.ok, true);
  if (mapped.ok) assert.deepEqual(mapped.node.children?.[0]?.salePrice, leaf.salePrice);
  assert.equal(mapPreviewItemScope({ scope: result.scope, rule: { rewards: [] }, currency: "USD" }).ok, false);
});

test("F06 B3/B4: malformed typed price and historical unknown attribute never become editable all scope", () => {
  const group = node({ nodeId: GROUP, groupOperator: "all" });
  const leaf = node({ nodeId: LEAF, parentNodeId: GROUP, depth: 2, nodeKind: "predicate",
    predicateFact: "offer_sale_price", comparisonOperator: "eq",
    salePrice: { operator: "eq", threshold: "10", upperThreshold: "20", currency: "IRR" } });
  for (const invalid of [leaf, { ...leaf, predicateFact: "attribute", salePrice: null }]) {
    const result = fromServerScopeNode(group, { children: new Map([[GROUP, [invalid]]]), members: new Map() });
    assert.equal(result.issues[0]?.code, "scope.unsupported-server-scope");
  }
});


test("F06 B4: historical attribute retains exact source, definition and all value references", () => {
  const source = { ...ref(OFFER_1), label: "Source product" };
  const definition = { ...ref(OFFER_2), label: "Attribute definition" };
  const values = [{ ...ref(OFFER_3), label: "Value one" }, { ...ref(SMALL_SET), label: "Value two" },
    { ...ref(LARGE_SET), label: "Value three" }];
  const group: SelectorGroup = { id: GROUP, kind: "group", operator: "all", children: [
    { id: LEAF, kind: "leaf", field: "attribute", operator: "any", refs: values, from: "", to: "",
      currency: null, attributeDefinition: definition, attributeSourceProduct: source },
  ] };
  const before = structuredClone(group);
  assert.equal(ownerSelectorFields("offer").includes("attribute"), false);
  assert.equal(ownerSelectorHasAttribute(group), true);
  const summary = ownerSelectorSummary(group, "en");
  for (const label of [source.label, definition.label, ...values.map(value => value.label)]) assert.ok(summary.includes(label));
  assert.deepEqual(group, before);
  const result = mapPreviewItemScope({ scope: { ...directScope({}), mode: "dynamic", dynamic: group },
    rule: { rewards: [] }, currency: "IRR" });
  assert.equal(result.ok, false);
});

test("R04-02 exact bundle revisions round-trip as one typed Items leaf including bundle-only", () => {
  const keys = [{ bundleId: SMALL_SET, bundleRevision: 1 }, { bundleId: SMALL_SET, bundleRevision: 2 }];
  for (const direct of [{}, { offers: [ref(OFFER_1)] }]) {
    const scope = { ...directScope(direct), bundleRevisions: keys };
    const result = mapPreviewItemScope({ scope, rule: { rewards: [] }, currency: "IRR" });
    assert.equal(result.ok, true, JSON.stringify(result));
    if (!result.ok) continue;
    const leaf = result.node.children?.find(child => child.bundleRevisions);
    assert.deepEqual(leaf?.bundleRevisions, { keys });
    assert.equal(leaf?.targetFact, null);
    assert.equal(leaf?.directReferenceIds, undefined);
  }
  const group = node({ nodeId: GROUP, groupOperator: "any" });
  const bundleLeaf = node({ nodeId: LEAF, parentNodeId: GROUP, depth: 2, nodeKind: "predicate",
    predicateFact: "bundle_revision", comparisonOperator: "in", bundleRevisions: { keys } });
  const reversed = fromServerScopeNode(group, { children: new Map([[GROUP, [bundleLeaf]]]), members: new Map() });
  assert.deepEqual(reversed.issues, []);
  assert.deepEqual(reversed.scope.bundleRevisions, keys);
  assert.deepEqual(reversed.scope.direct.offers, []);
  assert.equal(mapPreviewItemScope({ scope: { ...directScope({}), bundleRevisions: [keys[0], keys[0]] },
    rule: { rewards: [] }, currency: "IRR" }).ok, false);
  assert.equal(mapPreviewItemScope({ scope: { ...directScope({}), bundleRevisions: Array.from({length: 61}, (_, i) =>
    ({ bundleId: SMALL_SET, bundleRevision: i + 1 })) }, rule: { rewards: [] }, currency: "IRR" }).ok, false);
});

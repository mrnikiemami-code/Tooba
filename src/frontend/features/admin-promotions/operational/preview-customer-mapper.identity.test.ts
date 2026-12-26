import assert from "node:assert/strict";
import test from "node:test";
import { fromServerCustomerTree, mapPreviewCustomerTarget } from "./preview-customer-mapper.ts";
import type { CampaignCustomerTreeDefinition } from "../api/campaign-customer-tree-api.ts";
import { previewEmptyCustomerTarget } from "../approved/preview-model-customers.ts";
import { parseCustomerSelectionReference } from "../approved/preview-customer-selection-reference.ts";

const id = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, "0")}`;

const stagedReference = (add: string[], remove: string[]) => ({
  kind: "operationalSelection" as const,
  campaignId: id(20),
  campaignRevision: 5,
  actorKey: "admin:test",
  ownerKey: "platform",
  side: "include" as const,
  criterionId: id(3),
  selectionSetId: id(30),
  setRevision: 2,
  memberCount: 500_000,
  loadState: "unloaded" as const,
  intentionallyEmpty: false,
  staged: { clear: false, add, remove, effectiveCount: 500_000 },
});

test("reopening a customer tree preserves persisted group and selection criterion identities", () => {
  const definition: CampaignCustomerTreeDefinition = {
    mode: "selected",
    nodes: [
      { id: id(1), parentId: null, side: "include", sortOrder: 0, kind: "group", operator: "all" },
      { id: id(2), parentId: id(1), side: "include", sortOrder: 0, kind: "group", operator: "any" },
      { id: id(3), parentId: id(2), side: "include", sortOrder: 0, kind: "direct_customer", operator: "in" },
      { id: id(4), parentId: null, side: "exclude", sortOrder: 0, kind: "group", operator: "any" },
      { id: id(5), parentId: id(4), side: "exclude", sortOrder: 0, kind: "direct_customer", operator: "in" },
    ],
  };
  const committed = new Map([
    [id(3), {
      selectionSetId: id(30), side: "include" as const, criterionId: id(3),
      memberCount: 500_000, campaignRevision: 5, setRevision: 2,
    }],
    [id(5), {
      selectionSetId: id(50), side: "exclude" as const, criterionId: id(5),
      memberCount: 250_000, campaignRevision: 5, setRevision: 3,
    }],
  ]);
  const target = fromServerCustomerTree(definition, {
    committed, campaignId: id(20), campaignRevision: 5, actorKey: "admin:test", ownerKey: "platform",
  });
  const includeGroup = target.include.rules[0] as { rules?: readonly { value?: unknown }[] };
  const includeValue = includeGroup.rules?.[0]?.value as {
    memberCount: number; selectionSetId: string; loadState: string; intentionallyEmpty: boolean;
  };
  const excludeValue = (target.exclude.rules[0] as {
    value: { memberCount: number; selectionSetId: string | null; criterionId: string; setRevision: number; loadState: string; intentionallyEmpty: boolean };
  }).value;
  assert.equal(includeValue.memberCount, 500_000);
  assert.equal(includeValue.selectionSetId, id(30));
  assert.equal(includeValue.loadState, "unloaded");
  assert.equal(includeValue.intentionallyEmpty, false);
  assert.equal(excludeValue.memberCount, 250_000);
  assert.equal(excludeValue.selectionSetId, id(50));
  assert.equal(excludeValue.criterionId, id(5));
  assert.equal(excludeValue.setRevision, 3);
  assert.equal(excludeValue.loadState, "unloaded");
  assert.equal(excludeValue.intentionallyEmpty, false);
  const mapped = mapPreviewCustomerTarget(target);
  assert.equal(mapped.ok, true);
  if (!mapped.ok) return;
  assert.deepEqual(mapped.definition, definition);
  assert.deepEqual(mapped.directCriteria.map(row => row.criterionId), [id(3), id(5)]);
  assert.equal(mapped.directCriteria[0]!.reference?.memberCount, 500_000);
  assert.equal(mapped.directCriteria[0]!.reference?.selectionSetId, id(30));
  assert.equal(mapped.directCriteria[1]!.reference?.memberCount, 250_000);
  assert.equal(mapped.directCriteria[1]!.reference?.selectionSetId, id(50));
  assert.equal(mapped.directCriteria[1]!.reference?.setRevision, 3);
  assert.equal(mapped.directCriteria[1]!.reference?.intentionallyEmpty, false);
  assert.deepEqual(mapped.directCriteria[0]!.customerIds, []);
  assert.deepEqual(mapped.directCriteria[1]!.customerIds, []);
});

test("hydrated committed empty references are intentionally empty, not unloaded", () => {
  const definition: CampaignCustomerTreeDefinition = {
    mode: "selected",
    nodes: [
      { id: id(1), parentId: null, side: "include", sortOrder: 0, kind: "group", operator: "all" },
      { id: id(3), parentId: id(1), side: "include", sortOrder: 0, kind: "direct_customer", operator: "in" },
      { id: id(4), parentId: null, side: "exclude", sortOrder: 0, kind: "group", operator: "any" },
    ],
  };
  const committed = new Map([
    [id(3), {
      side: "include" as const, criterionId: id(3),
      memberCount: 0, campaignRevision: 5, setRevision: 0,
    }],
  ]);
  const target = fromServerCustomerTree(definition, {
    committed, campaignId: id(20), campaignRevision: 5, actorKey: "admin:test", ownerKey: "platform",
  });
  const value = (target.include.rules[0] as {
    value?: unknown;
  }).value as {
    memberCount: number; selectionSetId: string | null; loadState: string; intentionallyEmpty: boolean;
  };
  assert.equal(value.memberCount, 0);
  assert.equal(value.selectionSetId, null);
  assert.equal(value.loadState, "loaded");
  assert.equal(value.intentionallyEmpty, true);
  const mapped = mapPreviewCustomerTarget(target);
  assert.equal(mapped.ok, true);
  if (!mapped.ok) return;
  assert.deepEqual(mapped.definition, definition);
  assert.equal(mapped.directCriteria[0]!.reference?.intentionallyEmpty, true);
  assert.equal(mapped.directCriteria[0]!.reference?.loadState, "loaded");
});

test("negation of a conjunction preserves the approved AND semantics", () => {
  const target = previewEmptyCustomerTarget();
  target.mode = "selected";
  target.include.not = true;
  target.include.combinator = "and";
  target.include.rules = [
    { id: id(8), field: "customerPartyId", operator: "in", value: id(9) },
    { id: id(10), field: "customerPartyId", operator: "in", value: id(11) },
  ];
  const result = mapPreviewCustomerTarget(target);
  assert.equal(result.ok, true);
  if (!result.ok) return;
  const root = result.definition.nodes.find(node => node.parentId === null && node.side === "include");
  assert.equal(root?.operator, "not");
  const inner = result.definition.nodes.find(node => node.parentId === root?.id);
  assert.equal(inner?.operator, "all");
});

test("staged mixed edits accept disjoint ids and preserve normalized order", () => {
  const addFirst = "00000000-0000-4000-8000-0000000000AA";
  const addSecond = id(61);
  const removeFirst = id(70);
  const removeSecond = "00000000-0000-4000-8000-0000000000BB".toUpperCase();
  const parsed = parseCustomerSelectionReference(
    stagedReference([addFirst, addSecond], [removeFirst, removeSecond]),
  );
  assert.equal(parsed.ok, true);
  if (!parsed.ok) return;
  assert.deepEqual(parsed.reference.staged?.add, [addFirst.toLowerCase(), addSecond]);
  assert.deepEqual(parsed.reference.staged?.remove, [removeFirst, removeSecond.toLowerCase()]);
});

test("staged edits reject duplicate ids and cross-list overlap including case variants", () => {
  const first = "00000000-0000-4000-8000-0000000000aa";
  const second = "00000000-0000-4000-8000-0000000000bb";
  const cases: readonly (readonly [string, string[], string[]])[] = [
    ["duplicate add", [first, first.toUpperCase()], [second]],
    ["duplicate remove", [second], [first, first.toUpperCase()]],
    ["cross-list case-variant overlap", [first, second], [second.toUpperCase()]],
  ];
  for (const [name, add, remove] of cases) {
    const parsed = parseCustomerSelectionReference(stagedReference(add, remove));
    assert.deepEqual(parsed, { ok: false, issue: "customer.staged-invalid" }, name);
  }
});

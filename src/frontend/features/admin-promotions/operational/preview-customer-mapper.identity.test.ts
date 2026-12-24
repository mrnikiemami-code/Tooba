import assert from "node:assert/strict";
import test from "node:test";
import { fromServerCustomerTree, mapPreviewCustomerTarget } from "./preview-customer-mapper.ts";
import type { CampaignCustomerTreeDefinition } from "../api/campaign-customer-tree-api.ts";
import { previewEmptyCustomerTarget } from "../approved/preview-model-customers.ts";

const id = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, "0")}`;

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
  const target = fromServerCustomerTree(definition, {
    directMembers: new Map([[id(3), [id(6)]], [id(5), [id(7)]]]),
  });
  const mapped = mapPreviewCustomerTarget(target);
  assert.equal(mapped.ok, true);
  if (!mapped.ok) return;
  assert.deepEqual(mapped.definition, definition);
  assert.deepEqual(mapped.directCriteria.map(row => row.criterionId), [id(3), id(5)]);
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

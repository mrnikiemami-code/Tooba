import assert from "node:assert/strict";
import { test } from "node:test";
import { canEditCustomerTree, customerTreeSide, emptyCustomerTree, matchesCustomerCommit, matchesCustomerTreeSave, replaceCustomerTreeSide, sameCustomerTree } from "./campaign-customer-tree-model.ts";
import type { CampaignCustomerTreeDefinition, CampaignCustomerTreeSnapshot } from "../api/campaign-customer-tree-api.ts";
import type { CampaignCustomerCommitted } from "../api/campaign-customer-selection-api.ts";

const id = (n: number) => "10000000-0000-0000-0000-" + String(n).padStart(12, "0");
let serial = 0;
const roots = emptyCustomerTree(() => id(++serial));
const definition: CampaignCustomerTreeDefinition = { mode: "selected", nodes: [...roots.nodes,
  { id: id(3), side: "include", parentId: id(1), sortOrder: 0, kind: "direct_customer", operator: "in" },
  { id: id(4), side: "exclude", parentId: id(2), sortOrder: 0, kind: "direct_customer", operator: "in" },
] };
function snapshot(revision: number, includeCount = 15000, excludeCount = 0): CampaignCustomerTreeSnapshot {
  const entries: CampaignCustomerCommitted[] = [
    { criterionId: id(3), side: "include", campaignRevision: revision, setRevision: 2, selectionSetId: id(5), memberCount: includeCount },
    { criterionId: id(4), side: "exclude", campaignRevision: revision, setRevision: 2, selectionSetId: id(6), memberCount: excludeCount },
  ];
  return { definition, campaignRevision: revision, committed: new Map(entries.map(e => [e.criterionId, e])) };
}

test("builder round trip preserves persisted identities, both sides and order", () => {
  const include = customerTreeSide(definition, "include");
  const exclude = customerTreeSide(definition, "exclude");
  assert.equal(include.children[0].id, id(3));
  assert.equal(exclude.children[0].id, id(4));
  assert.ok(sameCustomerTree(definition, replaceCustomerTreeSide(definition, "include", include)));
  assert.ok(sameCustomerTree(definition, replaceCustomerTreeSide(definition, "exclude", exclude)));
  assert.ok(sameCustomerTree(definition, { ...definition, nodes: [...definition.nodes].reverse() }));
  assert.ok(!sameCustomerTree(definition, { ...definition, mode: "all" }));
});

test("mode change retains exclusions; exclusion root stays any", () => {
  const tree = customerTreeSide(definition, "exclude");
  const next = replaceCustomerTreeSide({ ...definition, mode: "all" }, "exclude", { ...tree, operator: "all" });
  assert.equal(next.mode, "all");
  assert.equal(customerTreeSide(next, "exclude").operator, "any");
  assert.deepEqual(customerTreeSide(next, "include"), customerTreeSide(definition, "include"));
});

test("cannot orphan populated selections, including removal through a parent group", () => {
  const current = snapshot(4);
  const next = { ...definition, nodes: definition.nodes.filter(n => n.id !== id(3)) };
  assert.equal(canEditCustomerTree(current, next), false);
  assert.equal(canEditCustomerTree(snapshot(4, 0), next), true);
  const excluding = { ...definition, nodes: definition.nodes.filter(n => n.id !== id(4)) };
  assert.equal(canEditCustomerTree(current, excluding), true);
  assert.equal(canEditCustomerTree(snapshot(4, 15000, 500000), excluding), false);
});

test("owner reference nodes can be authored and removed without changing committed direct sets", () => {
  const next: CampaignCustomerTreeDefinition = { ...definition, nodes: [...definition.nodes,
    { id: id(7), parentId: id(1), side: "include", sortOrder: 1, kind: "membership_level", operator: "in" }] };
  assert.equal(canEditCustomerTree(snapshot(4), next), true);
  assert.equal(canEditCustomerTree({ ...snapshot(4), definition: next }, definition), true);
  assert.equal(canEditCustomerTree({ ...snapshot(4), definition: next }, next), true);
});

test("only exact independent receipt advances shared campaign revision", () => {
  const before = snapshot(4);
  const after = snapshot(5);
  const selected = { ...after.committed.get(id(4))!, memberCount: 500000, setRevision: 3 };
  const next = { ...after, committed: new Map(after.committed).set(id(4), selected) };
  const receipt = { selectionId: id(6), selectedCount: 500000, campaignRevision: 5, setRevision: 3 };
  assert.ok(matchesCustomerCommit(before, next, id(4), receipt));
  assert.equal(matchesCustomerCommit(before, { ...next, campaignRevision: 6 }, id(4), receipt), false);
  assert.equal(matchesCustomerCommit(before, next, id(4), { ...receipt, selectedCount: 1 }), false);
  assert.equal(matchesCustomerCommit(before, next, id(4), { ...receipt, selectionId: id(5) }), false);
  const other = { ...next.committed.get(id(3))!, memberCount: 1 };
  assert.equal(matchesCustomerCommit(before, { ...next, committed: new Map(next.committed).set(id(3), other) }, id(4), receipt), false);
});

test("topology saves must preserve each surviving committed reference and cannot create populated new sets", () => {
  const before = snapshot(4);
  const after = snapshot(5);
  const next = { ...definition, mode: "all" as const };
  const valid = { ...after, definition: next };
  assert.ok(matchesCustomerTreeSave(before, valid, next));
  const changed = { ...after.committed.get(id(3))!, memberCount: 1 };
  assert.equal(matchesCustomerTreeSave(before, { ...valid, committed: new Map(after.committed).set(id(3), changed) }, next), false);
  const removed = { ...definition, nodes: definition.nodes.filter(n => n.id !== id(4)) };
  const remaining = new Map(after.committed);
  remaining.delete(id(4));
  assert.ok(matchesCustomerTreeSave(before, { ...after, definition: removed, committed: remaining }, removed));
  const added: CampaignCustomerTreeDefinition = { ...definition, nodes: [...definition.nodes,
    { id: id(7), parentId: id(1), side: "include", sortOrder: 1, kind: "direct_customer", operator: "in" }] };
  const newEntry: CampaignCustomerCommitted = { side: "include", criterionId: id(7), campaignRevision: 5, setRevision: 0, memberCount: 0 };
  assert.ok(matchesCustomerTreeSave(before, { ...after, definition: added, committed: new Map(after.committed).set(id(7), newEntry) }, added));
  assert.equal(matchesCustomerTreeSave(before, { ...after, definition: added, committed: new Map(after.committed).set(id(7), { ...newEntry, memberCount: 1 }) }, added), false);
});

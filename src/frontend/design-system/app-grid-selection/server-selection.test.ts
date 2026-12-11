import assert from "node:assert/strict";
import test from "node:test";
import type { GridServerQuery } from "../data-grid/types.ts";
import {
  APP_GRID_SELECTION_MAX_DELTA_IDS,
  chunkAppGridSelectionDelta,
  createAppGridSelectionFilterSnapshot,
  createAppGridSelectionOperationKey,
  getAppGridSelectionPageDelta,
  hasAppGridSelectionFilters,
} from "./server-selection.ts";

test("bulk selection snapshot contains only predicates, never page or sort state", () => {
  const query: GridServerQuery = {
    page: 750,
    pageSize: 20,
    sorts: [{ columnId: "name", direction: "desc" }],
    search: "  ali  ",
    filters: { status: { kind: "status", values: ["Active"] } },
    advancedFilter: {
      conditions: [{ id: "c1", field: "orders", value: { kind: "number", operator: "greaterThan", value: 2 } }],
      connectors: [],
    },
  };
  const snapshot = createAppGridSelectionFilterSnapshot(query);
  assert.equal(snapshot.search, "ali");
  assert.deepEqual(Object.keys(snapshot).sort(), ["advancedFilter", "filters", "search"]);
  assert.equal(hasAppGridSelectionFilters(snapshot), true);
  assert.equal("page" in snapshot, false);
  assert.equal("pageSize" in snapshot, false);
  assert.equal("sorts" in snapshot, false);
  assert.deepEqual(snapshot.filters.status, { kind: "status", values: ["Active"] });
  assert.deepEqual(snapshot.advancedFilter?.connectors, []);
});

test("page selection delta never touches IDs outside the visible page", () => {
  const pageRows = Array.from({ length: 20 }, (_, index) => ({ id: `customer-${index + 1}` }));
  const current = pageRows.slice(0, 12).map((row) => row.id);
  const next = pageRows.slice(0, 8).concat(pageRows.slice(12, 15));
  const delta = getAppGridSelectionPageDelta(current, next, pageRows);
  assert.deepEqual(delta.add, ["customer-13", "customer-14", "customer-15"]);
  assert.deepEqual(delta.remove, ["customer-9", "customer-10", "customer-11", "customer-12"]);
});

test("15,000 selected records are represented by a session reference and count, not browser IDs", () => {
  const serverSnapshot = {
    selectionId: "selection-session-15000",
    revision: 2,
    selectedCount: 15000,
    state: "editing" as const,
  };
  assert.deepEqual(Object.keys(serverSnapshot).sort(), ["revision", "selectedCount", "selectionId", "state"]);
  assert.equal("ids" in serverSnapshot, false);

  const additions = Array.from({ length: 15000 }, (_, index) => `customer-${index + 1}`);
  const batches = chunkAppGridSelectionDelta(additions, []);
  assert.equal(batches.length, 75);
  assert.equal(batches.reduce((sum, batch) => sum + batch.add.length + batch.remove.length, 0), 15000);
  assert.ok(batches.every((batch) => batch.add.length + batch.remove.length <= APP_GRID_SELECTION_MAX_DELTA_IDS));
});

test("delta batching deduplicates IDs and removes conflicting add/remove intent", () => {
  const batches = chunkAppGridSelectionDelta(["a", "a", "b", "c"], ["b", "d", "d"], 2);
  assert.deepEqual(batches, [
    { add: ["a", "c"], remove: [] },
    { add: [], remove: ["d"] },
  ]);
});

test("delta batch size cannot exceed the shared 200-ID API limit", () => {
  assert.throws(() => chunkAppGridSelectionDelta(["a"], [], 201), /invalid-selection-delta-limit/);
});

test("all-matching operation key is stable for retries of the same predicate and revision", () => {
  const filter = createAppGridSelectionFilterSnapshot({
    page: 1,
    pageSize: 20,
    sorts: [],
    filters: {},
    search: "customer",
  });
  const first = createAppGridSelectionOperationKey("session-1", 7, filter);
  const retry = createAppGridSelectionOperationKey("session-1", 7, filter);
  const nextRevision = createAppGridSelectionOperationKey("session-1", 8, filter);
  assert.equal(first, retry);
  assert.notEqual(first, nextRevision);
});

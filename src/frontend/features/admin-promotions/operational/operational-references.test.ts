import assert from "node:assert/strict";
import test from "node:test";
import { loadReferenceRows } from "./operational-references.ts";
import type { PromotionReferenceRequest } from "../api/condition-reference-api.ts";

const ids = Array.from({ length: 21 }, (_, index) =>
  `00000000-0000-4000-8000-${String(index + 1).padStart(12, "0")}`);

test("operational reference batches are read only through the captured workspace request", async () => {
  const calls: Record<string, number[]> = { first: [], second: [] };
  const scoped = (actor: string): PromotionReferenceRequest => async path => {
    const url = new URL(path, "https://example.invalid");
    assert.equal(url.pathname, "/v1/admin/catalog/references/product");
    const requested = url.searchParams.getAll("includeId");
    calls[actor].push(requested.length);
    return new Response(JSON.stringify({
      items: requested.map(id => ({ id, label: actor + ":" + id })),
      totalCount: requested.length,
    }), { status: 200 });
  };
  const [first, second] = await Promise.all([
    loadReferenceRows("product", ids, scoped("first")),
    loadReferenceRows("product", ids, scoped("second")),
  ]);
  assert.deepEqual(calls, { first: [20, 1], second: [20, 1] });
  assert.equal(first.size, ids.length);
  assert.equal(second.size, ids.length);
  for (const id of ids) {
    assert.equal(first.get(id)?.label, "first:" + id);
    assert.equal(second.get(id)?.label, "second:" + id);
  }
});

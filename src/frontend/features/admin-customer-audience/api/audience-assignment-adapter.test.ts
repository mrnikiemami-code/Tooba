import assert from "node:assert/strict";
import test from "node:test";
import { AudienceApiError, type AudienceAction } from "./audience-api.ts";
import { createAudienceAssignmentAdapter } from "./audience-assignment-adapter.ts";
import { createAudiencePopulation, type AudienceCustomerRow } from "./audience-population.ts";
const id = (n: number) => "00000000-0000-4000-8000-" + String(n).padStart(12, "0");
const row = (n: number): AudienceCustomerRow => ({ id: id(n), customerUserId: id(n), displayName: "Same Name", orderCount: 3, lastOrderAt: null, status: "Active" });
const query = { page: 1, pageSize: 20, sorts: [], filters: {} };
const filter = { search: " ali ", filters: {} };
function harness(action: AudienceAction = "AddGroup", losePrepare = false, loseCommit = false) {
  const writes: Array<readonly { customerUserId: string; revision: number }[]> = [], calls: string[] = [], reads: string[][] = [];
  let attempts = 0, commitAttempts = 0;
  return { ...createAudienceAssignmentAdapter({
    action, referenceId: action === "ClearLevel" ? null : id(99),
    candidates: async () => ({ rows: [row(1), row(2)], total: 500000 }),
    readTargets: async ids => { reads.push([...ids]); return ids.map(key => ({ row: row(Number(key.slice(-12))), revision: key === id(1) ? 0 : 7 })); },
    writeExplicit: async targets => { writes.push(targets); return { changedCount: 1 }; },
    bulk: {
      preview: async () => { calls.push("preview"); return { matchedCount: 500000, selectionFingerprint: "A".repeat(64), queryFingerprint: "B".repeat(64), targetRevision: 3 }; },
      prepare: async selection => {
        calls.push("prepare:" + selection.operationId);
        if (losePrepare && attempts++ === 0) throw new AudienceApiError(0, "host-unreachable");
        return { operationId: selection.operationId, status: "Prepared", revision: 1, expiresAt: "2027-01-01T00:00:00Z", matchedCount: 500000 };
      },
      commit: async selection => { calls.push("commit:" + selection.operationId); if (loseCommit && commitAttempts++ === 0) throw new AudienceApiError(0, "host-unreachable"); return { operationId: selection.operationId, matchedCount: 500000, changedCount: 499999, selectionFingerprint: selection.preview.selectionFingerprint, committedAt: "2026-12-10T00:00:00Z" }; },
      cancel: async selection => { calls.push("cancel:" + selection.operationId); return { operationId: selection.operationId, status: "Cancelled", revision: 2, expiresAt: "2027-01-01T00:00:00Z", matchedCount: 500000 }; },
    },
  }), writes, calls, reads };
}
test("500K population is not enumerated; new targets use exact revisions and write only on confirm", async () => {
  const { adapter, queryAdapter, reads, writes } = harness();
  const start = await adapter.begin();
  assert.equal((await queryAdapter(query)).total, 500000);
  assert.deepEqual(await adapter.probe(start.selectionId, [id(1), id(2)]), []);
  assert.equal(reads.length, 0);
  const next = await adapter.applyDelta(start.selectionId, start.revision, [id(1), id(2)], []);
  assert.deepEqual(reads, [[id(1), id(2)]]);
  assert.deepEqual(await adapter.probe(next.selectionId, [id(1), id(2), id(3)]), [id(1), id(2)]);
  assert.equal((await adapter.readSelectedPage(next.selectionId, query)).total, 2);
  assert.equal(writes.length, 0);
  const one = await adapter.applyDelta(next.selectionId, next.revision, [], [id(2)]);
  const receipt = await adapter.commit(one.selectionId, one.revision);
  assert.deepEqual(writes, [[{ customerUserId: id(1), revision: 0 }]]);
  assert.deepEqual(await adapter.commit(one.selectionId, one.revision), receipt);
  assert.equal(writes.length, 1);
});
for (const action of ["SetLevel", "ClearLevel", "AddGroup", "RemoveGroup"] as const) {
  test(action + " cancellation does not mutate; explicit confirm uses observed revision", async () => {
    const { adapter, writes } = harness(action);
    const start = await adapter.begin(), next = await adapter.applyDelta(start.selectionId, start.revision, [id(2)], []);
    await adapter.cancel(next.selectionId, next.revision);
    assert.equal(writes.length, 0);
    const fresh = await adapter.begin(), chosen = await adapter.applyDelta(fresh.selectionId, fresh.revision, [id(2)], []);
    await adapter.commit(chosen.selectionId, chosen.revision);
    assert.deepEqual(writes, [[{ customerUserId: id(2), revision: 7 }]]);
  });
}
test("lost prepare retries same operation; immutable matching returns actual changed count", async () => {
  const { adapter, calls, reads, writes } = harness("AddGroup", true);
  const start = await adapter.begin();
  assert.equal(await adapter.previewMatching!(start.selectionId, 1, filter), 500000);
  await assert.rejects(adapter.selectAllMatching(start.selectionId, 1, filter, "stable"));
  const next = await adapter.selectAllMatching(start.selectionId, 1, filter, "stable");
  assert.equal(calls[1], calls[2]); assert.equal(next.selectedCount, 500000);
  await assert.rejects(adapter.applyDelta(next.selectionId, next.revision, [], [id(1)]));
  assert.equal((await adapter.commit(next.selectionId, next.revision)).selectedCount, 499999);
  assert.equal(reads.length + writes.length, 0);
});
test("prepared cancel uses same identity; no commit", async () => {
  const { adapter, calls } = harness(), start = await adapter.begin();
  await adapter.previewMatching!(start.selectionId, 1, filter);
  const next = await adapter.selectAllMatching(start.selectionId, 1, filter, "key");
  await adapter.cancel(next.selectionId, next.revision);
  assert.equal(calls[2], calls[1]!.replace("prepare:", "cancel:"));
});
test("stale, oversized and unsupported filter fail before write", async () => {
  const { adapter, writes, reads } = harness(), start = await adapter.begin();
  await assert.rejects(adapter.applyDelta(start.selectionId, 9, [id(1)], []));
  await assert.rejects(adapter.applyDelta(start.selectionId, 1, Array.from({ length: 201 }, (_, i) => id(i + 1)), []));
  await assert.rejects(adapter.previewMatching!(start.selectionId, 1, { filters: { status: { kind: "status", values: ["Active"] } } }));
  assert.equal(writes.length + reads.length, 0);
});
test("population uses exact customer ID not display name or member enumeration", async () => {
  const calls: string[] = [];
  const population = createAudiencePopulation({
    candidates: { page: async () => ({ rows: [row(1), row(2)], total: 500000 }), hydrate: async ids => ids.map(key => row(Number(key.slice(-12)))) },
    assignments: async key => { calls.push(key); return { rows: [], revision: key === id(1) ? 0 : 7, total: 0, page: 1, pageSize: 20 }; },
  });
  assert.equal((await population.page(query)).total, 500000); assert.deepEqual(calls, []);
  assert.deepEqual((await population.readTargets([id(1), id(2)])).map(t => [t.row.id, t.revision]), [[id(1), 0], [id(2), 7]]);
  assert.deepEqual(calls, [id(1), id(2)]);
});

test("200 explicit targets remain bounded across pages; 201st rejected without reads or writes", async () => {
  const { adapter, reads, writes } = harness(); let session = await adapter.begin();
  for (let offset = 0; offset < 200; offset += 20) {
    session = await adapter.applyDelta(session.selectionId, session.revision, Array.from({ length: 20 }, (_, i) => id(offset + i + 1)), []);
  }
  assert.equal(session.selectedCount, 200);
  assert.equal(reads.length, 10); assert.ok(reads.every(batch => batch.length === 20));
  await assert.rejects(adapter.applyDelta(session.selectionId, session.revision, [id(201)], []));
  assert.equal(reads.length, 10); assert.equal(writes.length, 0);
  assert.equal((await adapter.readSelectedPage(session.selectionId, { ...query, page: 10 })).rows.length, 20);
  await adapter.commit(session.selectionId, session.revision);
  assert.equal(writes.length, 1); assert.equal(writes[0]!.length, 200);
});
test("lost bulk commit response replays the same durable operation, not a new prepare", async () => {
  const { adapter, calls } = harness("AddGroup", false, true); const start = await adapter.begin();
  await adapter.previewMatching!(start.selectionId, start.revision, filter);
  const next = await adapter.selectAllMatching(start.selectionId, start.revision, filter, "key");
  await assert.rejects(adapter.commit(next.selectionId, next.revision));
  const receipt = await adapter.commit(next.selectionId, next.revision);
  assert.equal(calls[2], calls[3]); assert.equal(receipt.selectedCount, 499999);
  assert.equal(calls.filter(c => c.startsWith("prepare")).length, 1);
});

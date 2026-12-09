import assert from "node:assert/strict";
import test from "node:test";
import { AudienceApiError } from "./audience-api.ts";
import { createAudienceAssignmentAdapter } from "./audience-assignment-adapter.ts";
import type { AudienceCustomerRow } from "./audience-population.ts";

const id = (n: number) => "00000000-0000-4000-8000-" + String(n).padStart(12, "0");
const row = (n: number, memberRevision: number | null = null): AudienceCustomerRow => ({
  id: id(n), displayName: "Customer " + n, orderCount: 3,
  lastOrderAt: "2026-12-01T00:00:00Z", status: "Active", memberRevision,
});
// Mirrors the owner member directory: a display-name search resolves a customer to its classification row.
const ownerRows = new Map<number, { customerUserId: string; revision: number }>();

function harness(overrides: { members?: Map<string, number>; previewCount?: number } = {}) {
  const calls: string[] = [];
  const members = overrides.members ?? new Map<string, number>();
  ownerRows.clear();
  for (const [customerUserId, revision] of members) ownerRows.set(Number(customerUserId.replace(/\D/g, "").slice(-6)), { customerUserId, revision });
  let revision = 10;
  const writes: Array<Array<{ customerUserId: string; revision: number }>> = [];
  const bulk = {
    preview: async (_a: never, ref: string | null, page: number, search?: string) => {
      calls.push(`preview:${ref}:${page}:${search ?? ""}`); return { matchedCount: overrides.previewCount ?? 12,
        selectionFingerprint: "A".repeat(64), queryFingerprint: "B".repeat(64), targetRevision: 3 };
    },
    prepare: async (selection: { operationId: string }) => {
      calls.push(`prepare:${selection.operationId}`);
      return { operationId: selection.operationId, revision: 1, expiresAt: "2026-12-09T10:00:00Z", matchedCount: 12 };
    },
    commit: async (selection: { operationId: string }, expectedRevision: number, _page: number, search?: string) => {
      calls.push(`commit:${selection.operationId}:${expectedRevision}:${search ?? ""}`);
      return { operationId: selection.operationId, changedCount: 12 };
    },
    cancel: async (selection: { operationId: string }, expectedRevision: number) => {
      calls.push(`cancel:${selection.operationId}:${expectedRevision}`); return {};
    },
  };
  const pages: AudienceCustomerRow[][] = [[row(1, members.get(id(1)) ?? null), row(2, members.get(id(2)) ?? null)]];
  const adapter = createAudienceAssignmentAdapter({
    bulk, action: "AddGroup", referenceId: id(99),
    candidates: async () => ({ rows: pages[0]!, total: pages[0]!.length }),
    currentMembers: async () => [...members].map(([customerUserId, rev]) => ({ customerUserId, revision: rev })),
    resolveMembers: async rows => {
      const found = new Map<string, { revision: number }>();
      for (const candidate of rows) {
        const match = ownerRows.get(Number(candidate.displayName.replace("Customer ", "")));
        if (match) found.set(candidate.id.toLowerCase(), { revision: match.revision });
      }
      return found;
    },
    writeExplicit: async customers => {
      writes.push([...customers]); revision += 100;
      for (const customer of customers) members.set(customer.customerUserId, customer.revision + 1);
      return { changedCount: customers.length };
    },
  });
  return { adapter, calls, writes, members };
}

test("explicit delta writes real revisions and never stages ids", async () => {
  // The owner has this customer in its member directory at revision 0 (created by a first membership).
  const { adapter, writes, calls } = harness({ members: new Map([[id(1), 0]]) });
  const session = await adapter.adapter.begin();
  assert.equal(session.revision, 1);
  await adapter.queryAdapter({ page: 1, pageSize: 20, sorts: [], filters: {} });
  const next = await adapter.adapter.applyDelta(session.selectionId, 1, [id(1)], []);
  assert.deepEqual(writes, [[{ customerUserId: id(1), revision: 0 }]]);
  assert.equal(next.revision, 2);
  assert.equal(next.selectedCount, 1);
  assert.deepEqual(await adapter.adapter.probe(next.selectionId, [id(1), id(2)]), [id(1)]);
  const receipt = await adapter.adapter.commit(next.selectionId, 2);
  assert.equal(receipt.selectedCount, 1);
  assert.equal(calls.filter(call => call.startsWith("prepare") || call.startsWith("commit")).length, 0);
});

test("stale revision is rejected before any write", async () => {
  const { adapter, writes } = harness();
  const session = await adapter.adapter.begin();
  await assert.rejects(adapter.adapter.applyDelta(session.selectionId, 7, [id(1)], []),
    (error: unknown) => error instanceof AudienceApiError && error.status === 409);
  assert.equal(writes.length, 0);
});

test("all matching reuses one prepared operation identity and its filter", async () => {
  const { adapter, calls } = harness();
  const session = await adapter.adapter.begin();
  const filter = { search: "  ali  ", filters: {} };
  assert.equal(await adapter.adapter.previewMatching!(session.selectionId, 1, filter), 12);
  const next = await adapter.adapter.selectAllMatching(session.selectionId, 1, filter, "key");
  assert.equal(next.selectedCount, 12);
  assert.match(calls[0]!, /^preview:00000000-0000-4000-8000-000000000099:1:ali$/);
  assert.match(calls[1]!, /^preview:00000000-0000-4000-8000-000000000099:1:ali$/);
  assert.match(calls[2]!, /^prepare:/);
  const prepared = calls[2]!.split(":")[1]!;
  const receipt = await adapter.adapter.commit(next.selectionId, next.revision);
  assert.equal(receipt.selectedCount, 12);
  assert.equal(calls[3], `commit:${prepared}:1:ali`);
});

test("unsupported bulk predicates are refused, not approximated", async () => {
  const { adapter, calls } = harness();
  const session = await adapter.adapter.begin();
  await assert.rejects(adapter.adapter.previewMatching!(session.selectionId, 1,
    { search: "", filters: { status: { kind: "status", values: ["Active"] } } }), RangeError);
  await assert.rejects(adapter.adapter.selectAllMatching(session.selectionId, 1,
    { search: "", filters: {}, advancedFilter: { conditions: [{ id: "c1", field: "status", value: { kind: "status", values: ["Active"] } }], connectors: [] } }, "key"), RangeError);
  await adapter.adapter.cancel(session.selectionId, 1);
  assert.equal(calls.length, 0);
});

import assert from "node:assert/strict";
import test from "node:test";
import { createCampaignCustomerSelectionApi, CampaignCustomerApiError, campaignCustomerPath } from "./campaign-customer-selection-api.ts";
import { createCampaignCustomerSelectionAdapter } from "./campaign-customer-selection-adapter.ts";

const id = (n: number) => "00000000-0000-4000-8000-" + String(n).padStart(12, "0");
const scope = { campaignId: id(1), owner: { kind: "platform" as const }, side: "include" as const, criterionId: id(2) };
const initial = { sessionId: id(3), selectionSetId: id(4), criterionId: id(2), side: "include",
  baseCampaignRevision: 2, baseSetRevision: 1, revision: 1, memberCount: 0, state: "editing" };
const query = { page: 1, pageSize: 20, sorts: [], filters: {}, search: "sample" };
const filter = { search: "sample", filters: {} };
const row = { customerUserId: id(5), displayName: "Test", orderCount: 1, status: "Active", isSelected: false };
const response = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

test("scoped routes and bounded HTTP payload, no injected authority", async () => {
  const calls: { path: string; body: unknown }[] = [];
  const api = createCampaignCustomerSelectionApi(scope, async (path, init) => {
    calls.push({ path, body: init.body ? JSON.parse(String(init.body)) : null });
    if (path.endsWith("/candidates/query")) return response({ rows: [row], totalCount: 500000, page: 1, pageSize: 20, sessionRevision: 1 });
    return response(initial);
  });
  assert.match(campaignCustomerPath(scope), /^\/v1\/admin\/promotion-campaigns\//);
  assert.match(campaignCustomerPath({ ...scope, owner: { kind: "seller" } }), /^\/v1\/seller\//);
  assert.match(campaignCustomerPath({ ...scope, owner: { kind: "admin-seller", sellerPartyId: id(6) } }), /\/seller\//);
  await api.begin(id(10), 2, 1);
  assert.deepEqual(calls[0]!.body, { requestId: id(10), side: "include", criterionId: id(2), expectedCampaignRevision: 2, expectedSetRevision: 1 });
  const page = await api.page(id(3), 1, query, false);
  assert.equal(page.total, 500000);
  assert.equal(page.rows.length, 1);
  assert.equal(page.rows[0]!.id, id(5));
  await assert.rejects(api.page(id(3), 1, { ...query, pageSize: 21 }, false), RangeError);
  await assert.rejects(api.delta(id(3), 1, id(11), Array.from({ length: 201 }, (_, i) => id(i + 20)), []), RangeError);
  await assert.rejects(api.probe(id(3), 1, Array.from({ length: 21 }, (_, i) => id(i + 20))), RangeError);
  assert.equal(calls.length, 2);
});

test("confirmed matching predicate, durable receipt, and bounded selection reference", async () => {
  let current = initial;
  let op = 10;
  const api = createCampaignCustomerSelectionApi(scope, async (path, init) => {
    const body = init.body ? JSON.parse(String(init.body)) : null;
    if (path.endsWith("/edit-sessions")) return response(current);
    if (path.endsWith("/matching/preview")) return response({ matchingCount: 15000, fingerprint: "a".repeat(64) });
    if (path.endsWith("/select-all")) {
      assert.equal(body.expectedMatchingCount, 15000);
      assert.equal(body.confirmedFingerprint, "a".repeat(64));
      assert.equal(body.query.search, "sample");
      current = { ...current, revision: 2, memberCount: 15000 };
      return response({ session: current });
    }
    if (path.endsWith("/confirm")) return response({ ...current, revision: 3, state: "confirmed", committedCampaignRevision: 3, committedSetRevision: 2 });
    throw new Error("unexpected route");
  });
  const { adapter, previewMatching } = createCampaignCustomerSelectionAdapter(api, () => ({ campaignRevision: 2, setRevision: 1 }), () => id(op++));
  assert.equal((await adapter.begin()).selectionId, id(3));
  await assert.rejects(adapter.selectAllMatching(id(3), 1, filter, "key"), CampaignCustomerApiError);
  assert.equal(await previewMatching(id(3), 1, filter), 15000);
  await assert.rejects(adapter.selectAllMatching(id(3), 1, { ...filter, search: "different" }, "key"), CampaignCustomerApiError);
  assert.equal((await adapter.selectAllMatching(id(3), 1, filter, "key")).selectedCount, 15000);
  assert.deepEqual(await adapter.commit(id(3), 2), { selectionId: id(4), selectedCount: 15000, campaignRevision: 3, setRevision: 2 });
});

test("ambiguous delta retry reuses UUID and rejects different operation", async () => {
  let previous: string | undefined;
  let op = 10;
  const api = createCampaignCustomerSelectionApi(scope, async (path, init) => {
    if (path.endsWith("/edit-sessions")) return response(initial);
    const body = JSON.parse(String(init.body));
    if (path.endsWith("/delta")) {
      if (!previous) { previous = body.operationId; throw new Error("response lost"); }
      assert.equal(body.operationId, previous);
      return response({ session: { ...initial, revision: 2, memberCount: 1 } });
    }
    throw new Error("unexpected route");
  });
  const { adapter } = createCampaignCustomerSelectionAdapter(api, () => ({ campaignRevision: 2, setRevision: 1 }), () => id(op++));
  await adapter.begin();
  await assert.rejects(adapter.applyDelta(id(3), 1, [id(5)], []), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);
  await assert.rejects(adapter.clear(id(3), 1), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 409);
  assert.equal((await adapter.applyDelta(id(3), 1, [id(5)], [])).revision, 2);
});

test("typed authorization failure is not an empty page or successful selection", async () => {
  const api = createCampaignCustomerSelectionApi(scope, async () => response({ errorCode: "admin.authorization.denied" }, 403));
  await assert.rejects(api.begin(id(10), 2, 1), (e: unknown) =>
    e instanceof CampaignCustomerApiError && e.status === 403 && e.code === "admin.authorization.denied");
});


test("lost confirm is recovered from the same session, not a second commit", async () => {
  let confirms = 0;
  const terminal = { ...initial, revision: 2, memberCount: 1, state: "confirmed", committedCampaignRevision: 3, committedSetRevision: 2 };
  const api = createCampaignCustomerSelectionApi(scope, async (path, init) => {
    if (path.endsWith("/edit-sessions")) return response(initial);
    if (path.endsWith("/confirm")) { confirms++; throw new Error("lost response"); }
    if (init.method === "GET") return response(terminal);
    throw new Error("unexpected route");
  });
  const { adapter } = createCampaignCustomerSelectionAdapter(api, () => ({ campaignRevision: 2, setRevision: 1 }), () => id(10));
  await adapter.begin();
  await assert.rejects(adapter.commit(id(3), 1), CampaignCustomerApiError);
  await assert.rejects(adapter.cancel(id(3), 1), CampaignCustomerApiError);
  assert.deepEqual(await adapter.commit(id(3), 1), { selectionId: id(4), selectedCount: 1, campaignRevision: 3, setRevision: 2 });
  assert.equal(confirms, 1);
});

test("cancel resolves ambiguous staged delta using authoritative session revision", async () => {
  const staged = { ...initial, revision: 2, memberCount: 1 };
  let cancels = 0;
  const api = createCampaignCustomerSelectionApi(scope, async (path, init) => {
    if (path.endsWith("/edit-sessions")) return response(initial);
    if (path.endsWith("/delta")) throw new Error("lost response");
    if (path.endsWith("/cancel")) {
      cancels++;
      assert.equal(JSON.parse(String(init.body)).expectedRevision, 2);
      return response({ ...staged, revision: 3, state: "cancelled" });
    }
    if (init.method === "GET") return response(staged);
    throw new Error("unexpected route");
  });
  let op = 10;
  const { adapter } = createCampaignCustomerSelectionAdapter(api, () => ({ campaignRevision: 2, setRevision: 1 }), () => id(op++));
  await adapter.begin();
  await assert.rejects(adapter.applyDelta(id(3), 1, [id(5)], []), CampaignCustomerApiError);
  await adapter.cancel(id(3), 1);
  assert.equal(cancels, 1);
  assert.equal((await adapter.begin()).revision, 1);
});

test("selected paging rejects unsupported sort and foreign probe IDs", async () => {
  const api = createCampaignCustomerSelectionApi(scope, async (path) => {
    if (path.endsWith("/edit-sessions")) return response(initial);
    if (path.endsWith("/probe")) return response({ selectedIds: [id(9)], sessionRevision: 1 });
    throw new Error("unexpected route");
  });
  const { adapter } = createCampaignCustomerSelectionAdapter(api, () => ({ campaignRevision: 2, setRevision: 1 }), () => id(10));
  await adapter.begin();
  assert.equal(adapter.selectedSortSupported, false);
  await assert.rejects(adapter.readSelectedPage(id(3), { ...query, sorts: [{ columnId: "name", direction: "asc" }] }), RangeError);
  await assert.rejects(adapter.probe(id(3), [id(5)]), CampaignCustomerApiError);
});

test("invalid matching fingerprint and oversized request are rejected", async () => {
  const api = createCampaignCustomerSelectionApi(scope, async () => response({ matchingCount: 10, fingerprint: "invalid" }));
  await assert.rejects(api.preview(query), CampaignCustomerApiError);
  await assert.rejects(api.delta(id(3), 1, id(10), [], []), RangeError);
});

import assert from "node:assert/strict";
import { test } from "node:test";
import { createCampaignCustomerTreeApi, type CampaignCustomerTreeDefinition } from "./campaign-customer-tree-api.ts";
import { CampaignCustomerApiError } from "./campaign-customer-selection-api.ts";

const campaignId = "10000000-0000-0000-0000-000000000001";
const includeId = "10000000-0000-0000-0000-000000000002";
const excludeId = "10000000-0000-0000-0000-000000000003";
const criterionId = "10000000-0000-0000-0000-000000000004";
const excludedCriterionId = "10000000-0000-0000-0000-000000000005";
const selectionSetId = "10000000-0000-0000-0000-000000000006";
const sellerPartyId = "10000000-0000-0000-0000-000000000007";
const definition: CampaignCustomerTreeDefinition = {
  mode: "selected", nodes: [
    { id: includeId, parentId: null, side: "include", sortOrder: 0, kind: "group", operator: "all" },
    { id: excludeId, parentId: null, side: "exclude", sortOrder: 0, kind: "group", operator: "any" },
    { id: criterionId, parentId: includeId, side: "include", sortOrder: 0, kind: "direct_customer", operator: "in" },
    { id: excludedCriterionId, parentId: excludeId, side: "exclude", sortOrder: 0, kind: "direct_customer", operator: "in" },
  ],
};
const scope = { campaignId, owner: { kind: "platform" as const } };
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
const receipt = (campaignRevision: number) => ({ campaignRevision, definition });
const committed = (side: "include" | "exclude", campaignRevision: number) => ({
  side, criterionId: side === "include" ? criterionId : excludedCriterionId,
  campaignRevision, setRevision: side === "include" ? 7 : 0,
  memberCount: side === "include" ? 500000 : 0,
  ...(side === "include" ? { selectionSetId } : {}),
});

test("tree save uses actual owner route, revision and topology only; reopen preserves stable identities", async () => {
  const calls: { path: string; init: RequestInit }[] = [];
  const api = createCampaignCustomerTreeApi({ campaignId, owner: { kind: "admin-seller", sellerPartyId } }, async (path, init) => {
    calls.push({ path, init });
    return json(receipt(3));
  });
  const maliciousExtras = { ...definition, nodes: definition.nodes.map(n => ({ ...n, customerIds: ["not-a-topology-field"] })), actor: "not-an-authority" };
  assert.deepEqual(await api.save(2, maliciousExtras), receipt(3));
  assert.deepEqual(await api.read(), receipt(3));
  assert.equal(calls[0].path, "/v1/admin/promotion-campaigns/" + campaignId + "/seller/" + sellerPartyId + "/customer-targeting/tree");
  assert.equal(calls[0].init.method, "PUT");
  assert.deepEqual(JSON.parse(String(calls[0].init.body)), { expectedCampaignRevision: 2, definition });
  assert.equal(calls[1].init.method, "GET");
  assert.equal(calls[1].init.body, undefined);
});

test("empty persisted tree is distinct from a saved all-customers definition", async () => {
  const api = createCampaignCustomerTreeApi(scope, async () => json({ campaignRevision: 1 }));
  const snapshot = await api.snapshot();
  assert.equal(snapshot.definition, null);
  assert.equal(snapshot.campaignRevision, 1);
  assert.equal(snapshot.committed.size, 0);
});

test("snapshot returns count and reference per side without reading membership arrays", async () => {
  const paths: string[] = [];
  const api = createCampaignCustomerTreeApi(scope, async path => {
    paths.push(path);
    if (path.endsWith("/tree")) return json(receipt(4));
    return json(committed(path.includes("/committed/include/") ? "include" : "exclude", 4));
  });
  const snapshot = await api.snapshot();
  assert.equal(snapshot.committed.size, 2);
  assert.equal(snapshot.committed.get(criterionId)?.memberCount, 500000);
  assert.equal(snapshot.committed.get(excludedCriterionId)?.memberCount, 0);
  assert.equal(paths.length, 3);
  assert.ok(paths.every(path => path.endsWith("/tree") || path.includes("/committed/")));
});

test("mixed revisions are a conflict; no implicit save or rebase", async () => {
  const methods: (string | undefined)[] = [];
  const api = createCampaignCustomerTreeApi(scope, async (path, init) => {
    methods.push(init.method);
    return json(path.endsWith("/tree") ? receipt(4) : committed("include", 5));
  });
  await assert.rejects(api.snapshot(), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 409);
  assert.deepEqual(methods, ["GET", "GET"]);
});

test("invalid topology and non-real campaign identity fail closed", async () => {
  let calls = 0;
  const api = createCampaignCustomerTreeApi(scope, async () => { calls++; return json(receipt(3)); });
  const invalidDefinition = { ...definition, nodes: definition.nodes.map(n => n.id === criterionId ? { ...n, parentId: excludeId } : n) };
  await assert.rejects(api.save(2, invalidDefinition));
  assert.equal(calls, 0);
  assert.throws(() => createCampaignCustomerTreeApi({ ...scope, campaignId: "campaign-preview-1" }, async () => json(receipt(3))));
});

test("server conflict remains typed and save is never silently replayed", async () => {
  let calls = 0;
  const api = createCampaignCustomerTreeApi(scope, async () => {
    calls++;
    return json({ errorCode: "promotion.authoring.revision_conflict" }, 409);
  });
  await assert.rejects(api.save(2, definition), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 409);
  assert.equal(calls, 1);
});

import assert from "node:assert/strict";
import { test } from "node:test";
import { adminCommercialCampaignOwner, createCommercialCampaignApi, readAdminCampaignEdition } from "./commercial-campaign-api.ts";
import { CampaignCustomerApiError } from "./campaign-customer-selection-api.ts";

const id = "10000000-0000-0000-0000-000000000001";
const seller = "10000000-0000-0000-0000-000000000002";
const draft = { campaignId: id, sellerPartyId: seller, name: "Campaign", effectiveFrom: "2026-12-08T12:00:00Z", effectiveTo: null, revision: 1 };
const json = (data: unknown, status = 200) => new Response(JSON.stringify(data), { status });

test("commercial create sends only opaque creation identity and no owner or fixture identity", async () => {
  const calls: { path: string; init: RequestInit }[] = [];
  const api = createCommercialCampaignApi({ kind: "admin-seller", sellerPartyId: seller }, async (path, init) => {
    calls.push({ path, init });
    return json(draft, init.method === "POST" ? 201 : 200);
  });
  const input = { name: " Campaign ", effectiveFrom: "2026-12-08T15:30:00+03:30", effectiveTo: null, sellerPartyId: "ignored", campaignId: "fixture" };
  assert.deepEqual(await api.create(input, id), draft);
  assert.deepEqual(await api.read(id), draft);
  assert.equal(calls[0].path, "/v1/admin/promotion-campaigns/seller/" + seller);
  assert.deepEqual(JSON.parse(String(calls[0].init.body)), { creationId: id, name: "Campaign", effectiveFrom: "2026-12-08T12:00:00.000Z", effectiveTo: null });
  assert.equal(calls[1].path, "/v1/admin/promotion-campaigns/" + id + "/seller/" + seller);
});

test("seller list binds authenticated owner and page size; no body authority", async () => {
  let path = "";
  const api = createCommercialCampaignApi({ kind: "seller" }, async url => {
    path = url; return json({ rows: [draft], totalCount: 21, page: 2, pageSize: 20 });
  }, seller);
  assert.equal((await api.list(2)).rows[0].campaignId, id);
  assert.equal(path, "/v1/seller/promotion-campaigns?page=2&pageSize=20");
  assert.throws(() => createCommercialCampaignApi({ kind: "seller" }, async () => json(draft)));
});

test("owner mismatches, oversized rows and fixture identity fail closed", async () => {
  const platform = createCommercialCampaignApi({ kind: "platform" }, async () => json(draft));
  await assert.rejects(platform.read(id), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);
  await assert.rejects(platform.read("campaign-preview-1"));
  const api = createCommercialCampaignApi({ kind: "seller" }, async () => json({ rows: Array(21).fill(draft), totalCount: 21, page: 1, pageSize: 20 }), seller);
  await assert.rejects(api.list());
});

test("ambiguous create never automatically retries; input must be an offset-bearing instant", async () => {
  let writes = 0;
  const api = createCommercialCampaignApi({ kind: "seller" }, async () => { writes++; throw new Error("lost response"); }, seller);
  await assert.rejects(api.create({ name: "Campaign", effectiveFrom: "2026-12-08T12:00:00", effectiveTo: null }, id));
  assert.equal(writes, 0);
  await assert.rejects(api.create(draft, id), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);
  assert.equal(writes, 1);
});

test("explicit creation retry preserves exact identity and accepts current revision; wrong receipt fails closed", async () => {
  const bodies: string[] = [];
  const api = createCommercialCampaignApi({ kind: "seller" }, async (_path, init) => {
    bodies.push(String(init.body));
    if (bodies.length === 1) throw new Error("lost response");
    return json({ ...draft, revision: 2 }, 201);
  }, seller);
  await assert.rejects(api.create(draft, id));
  assert.equal((await api.create(draft, id)).revision, 2);
  assert.equal(bodies[0], bodies[1]);
  const mismatch = createCommercialCampaignApi({ kind: "seller" }, async () => json(draft, 201), seller);
  await assert.rejects(mismatch.create(draft, seller));
});

test("admin owner selection binds create, list and reopen to the selected resource scope", async () => {
  const owner = adminCommercialCampaignOwner(seller.toUpperCase());
  assert.deepEqual(owner, { kind: "admin-seller", sellerPartyId: seller });
  assert.deepEqual(adminCommercialCampaignOwner(null), { kind: "platform" });
  assert.throws(() => adminCommercialCampaignOwner("fixture-seller"));
  const calls: string[] = [];
  const api = createCommercialCampaignApi(owner, async (path, init) => {
    calls.push(path);
    if (init.method === "POST") {
      assert.equal(JSON.parse(String(init.body)).sellerPartyId, undefined);
      return json(draft, 201);
    }
    return path.includes("?") ? json({ rows: [draft], totalCount: 1, page: 1, pageSize: 20 }) : json(draft);
  });
  await api.create(draft, id);
  await api.list();
  await api.read(id);
  assert.deepEqual(calls, [
    "/v1/admin/promotion-campaigns/seller/" + seller,
    "/v1/admin/promotion-campaigns/seller/" + seller + "?page=1&pageSize=20",
    "/v1/admin/promotion-campaigns/" + id + "/seller/" + seller,
  ]);
});

test("platform seller-owned list uses the aggregate scope query and rejects non-seller rows", async () => {
  const calls: string[] = [];
  const summary = { lifecycle: "draft", name: "Campaign", localizedNames: null,
    effectiveFrom: draft.effectiveFrom, effectiveTo: null, budgetMode: null, budgetCapMinor: null };
  const sellerRow = { ...draft, sellerPartyId: seller.toUpperCase(), summary };
  const api = createCommercialCampaignApi({ kind: "platform" }, async path => {
    calls.push(path);
    return json({ rows: [sellerRow], totalCount: 21, page: 2, pageSize: 20 });
  });
  const list = await api.listSellerOwned(2, true);
  assert.deepEqual(calls, ["/v1/admin/promotion-campaigns?ownerScope=seller&page=2&pageSize=20"]);
  assert.equal(list.rows[0].sellerPartyId, seller);
  assert.equal(list.rows[0].summary!.lifecycle, "draft");
  const respond = (row: unknown) => createCommercialCampaignApi({ kind: "platform" }, async () =>
    json({ rows: [row], totalCount: 1, page: 1, pageSize: 20 }));
  await assert.rejects(respond({ ...sellerRow, sellerPartyId: null }).listSellerOwned(1, true));
  await assert.rejects(respond({ ...sellerRow, sellerPartyId: "fixture-seller" }).listSellerOwned(1, true));
  await assert.rejects(createCommercialCampaignApi({ kind: "admin-seller", sellerPartyId: seller }, async () =>
    json({ rows: [sellerRow], totalCount: 1, page: 1, pageSize: 20 })).listSellerOwned());
  let requested = 0;
  const invalid = createCommercialCampaignApi({ kind: "platform" }, async () => { requested++; return json({}); });
  await assert.rejects(invalid.listSellerOwned(0));
  assert.equal(requested, 0);
});

test("admin campaign owner capabilities follow the authoritative edition and reject an invalid response", async () => {
  const calls: string[] = [];
  assert.equal(await readAdminCampaignEdition(async (path, init) => {
    calls.push(path + ":" + init.method);
    return json({ sellerOwnershipAvailable: false });
  }), "single-store");
  assert.deepEqual(calls, ["/v1/admin/promotion-campaigns/owner-capabilities:GET"]);
  assert.equal(await readAdminCampaignEdition(async () => json({ sellerOwnershipAvailable: true })), "marketplace");
  await assert.rejects(readAdminCampaignEdition(async () => json({ sellerOwnershipAvailable: "false" })));
  await assert.rejects(readAdminCampaignEdition(async () => json({ errorCode: "access.denied" }, 403)),
    (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 403);
});

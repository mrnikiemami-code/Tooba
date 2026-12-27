import assert from "node:assert/strict";
import { test } from "node:test";
import type { GridServerQuery } from "../../../design-system/data-grid/types.ts";
import { createCommercialCampaignApi } from "./commercial-campaign-api.ts";

const seller = "10000000-0000-4000-8000-000000000001";
const campaign = "10000000-0000-4000-8000-000000000002";
const summary = {
  lifecycle: "confirmed", name: "Canonical", localizedNames: { "fa-IR": "نام فارسی" }, displayName: "نام فارسی",
  effectiveFrom: "2026-12-26T00:00:00Z", effectiveTo: null, budgetMode: "limited", budgetCapMinor: 1000000,
};
const row = { campaignId: campaign, sellerPartyId: seller, name: "Draft", revision: 2,
  effectiveFrom: "2026-12-25T00:00:00Z", effectiveTo: null, summary };
const query: GridServerQuery = {
  page: 2, pageSize: 20, search: "نام",
  sorts: [{ columnId: "validFrom", direction: "desc" }],
  filters: { status: { kind: "status", values: ["scheduled"], operator: "equals" } },
  advancedFilter: { conditions: [
    { id: "1", field: "budget", value: { kind: "number", operator: "greaterThan", value: 0 } },
    { id: "2", field: "name", value: { kind: "text", operator: "contains", query: "فارسی" } },
  ], connectors: ["and"] },
};

test("campaign grid forwards search, sort and advanced predicates in the canonical server protocol", async () => {
  let calls = 0;
  const api = createCommercialCampaignApi({ kind: "platform" }, async (path, init) => {
    calls++;
    assert.equal(path, "/v1/admin/promotion-campaigns/query?ownerScope=seller");
    assert.equal(init.method, "POST");
    const body = JSON.parse(String(init.body));
    assert.equal(body.culture, "fa-IR");
    assert.deepEqual(body.query, {
      page: 2, pageSize: 20, search: "نام",
      sort: [{ field: "validFrom", direction: "desc" }],
      filters: [{ field: "status", operator: "equals", value: "scheduled" }],
      advancedFilter: { conditions: [
        { id: "1", field: "budget", operator: "greaterThan", value: "0" },
        { id: "2", field: "name", operator: "contains", value: "فارسی" },
      ], connectors: ["and"] },
    });
    return new Response(JSON.stringify({ rows: [row], totalCount: 21, page: 2, pageSize: 20 }), { status: 200 });
  });
  const result = await api.queryGrid(query, "fa-IR", true);
  assert.equal(calls, 1);
  assert.equal(result.totalCount, 21);
  assert.equal(result.rows[0]?.summary?.displayName, "نام فارسی");
  assert.equal(result.rows[0]?.sellerPartyId, seller);
});

test("campaign grid fails closed for foreign owners, missing authoritative names or incomplete pages", async () => {
  for (const rows of [[{ ...row, sellerPartyId: campaign }], [{ ...row, summary: { ...summary, displayName: null } }], []]) {
    let calls = 0;
    const api = createCommercialCampaignApi({ kind: "admin-seller", sellerPartyId: seller }, async (path, init) => {
      calls++;
      assert.equal(path, "/v1/admin/promotion-campaigns/seller/" + seller + "/query");
      assert.equal(init.method, "POST");
      return new Response(JSON.stringify({ rows, totalCount: 21, page: 2, pageSize: 20 }), { status: 200 });
    });
    await assert.rejects(api.queryGrid(query, "fa-IR"));
    assert.equal(calls, 1);
    await assert.rejects(api.queryGrid(query, "fa-IR", true), /invalid-seller-scope/);
    assert.equal(calls, 1);
  }
});

test("campaign grid preserves genuine filtered empty results without falling back to a different request", async () => {
  let calls = 0;
  const api = createCommercialCampaignApi({ kind: "platform" }, async () => {
    calls++;
    return new Response(JSON.stringify({ rows: [], totalCount: 0, page: 2, pageSize: 20 }), { status: 200 });
  });
  assert.deepEqual(await api.queryGrid(query, "fa-IR"), { rows: [], totalCount: 0, page: 2, pageSize: 20 });
  assert.equal(calls, 1);
});

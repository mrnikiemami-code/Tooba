import assert from "node:assert/strict";
import { test } from "node:test";
import { createOperationalCampaign, listOperationalCampaigns, type OperationalRuntime } from "./operational-controller.ts";

const seller = "10000000-0000-4000-8000-000000000001";
const campaign = "10000000-0000-4000-8000-000000000002";
const row = {
  campaignId: campaign, sellerPartyId: seller, name: "old header",
  effectiveFrom: "2026-12-25T00:00:00Z", effectiveTo: null, revision: 2,
  summary: { lifecycle: "confirmed", name: "authoritative name", localizedNames: { "lang-en": "Latest name" },
    effectiveFrom: "2026-12-26T00:00:00Z", effectiveTo: null, budgetMode: "limited", budgetCapMinor: 0 },
};

function runtime(rows: unknown[], totalCount = 21) {
  const calls: string[] = [];
  const rt: OperationalRuntime = {
    owner: { kind: "admin-seller", sellerPartyId: seller }, locale: "en",
    request: async (path, init) => {
      calls.push(path);
      assert.equal(init.method, "GET");
      assert.equal(path, "/v1/admin/promotion-campaigns/seller/" + seller + "?page=2&pageSize=20");
      return new Response(JSON.stringify({ rows, totalCount, page: 2, pageSize: 20 }), { status: 200 });
    },
  };
  return { rt, calls };
}

test("F07 list reads exactly one requested page and no contract/member endpoints", async () => {
  const { rt, calls } = runtime([row]);
  const result = await listOperationalCampaigns(rt, 2);
  assert.equal(calls.length, 1);
  assert.equal(result.totalCount, 21);
  assert.deepEqual(result.campaigns, [{
    id: campaign, names: { "lang-en": "Latest name" }, ownerSellerId: seller, status: "scheduled",
    validFrom: "2026-12-26T00:00:00Z", validTo: "", limits: { budgetMinor: 0 },
  }]);
});

test("F07 list rejects absent summaries, wrong owner and omitted rows without fallback", async () => {
  for (const rows of [
    [{ ...row, summary: null }],
    [{ ...row, sellerPartyId: campaign }],
    [{ ...row, summary: { ...row.summary, lifecycle: "bad" } }],
    [],
  ]) {
    const { rt, calls } = runtime(rows);
    await assert.rejects(listOperationalCampaigns(rt, 2));
    assert.equal(calls.length, 1);
  }
});

test("Marketplace seller-owned scope reads the aggregate platform collection and keeps seller rows", async () => {
  const calls: string[] = [];
  const rt: OperationalRuntime = {
    owner: { kind: "platform" }, listScope: "seller-owned", locale: "en",
    request: async (path, init) => {
      calls.push(path);
      assert.equal(init.method, "GET");
      assert.equal(path, "/v1/admin/promotion-campaigns?ownerScope=seller&page=2&pageSize=20");
      return new Response(JSON.stringify({ rows: [row], totalCount: 21, page: 2, pageSize: 20 }), { status: 200 });
    },
  };
  const result = await listOperationalCampaigns(rt, 2);
  assert.equal(calls.length, 1);
  assert.equal(result.campaigns[0].ownerSellerId, seller);
  await assert.rejects(listOperationalCampaigns({ ...rt, owner: { kind: "admin-seller", sellerPartyId: seller } }, 2),
    /campaign\.owner-required/);
});

test("seller-owned aggregate cannot create a campaign before an owner scope is chosen", async () => {
  let calls = 0;
  const rt: OperationalRuntime = {
    owner: { kind: "platform" }, listScope: "seller-owned", locale: "en",
    request: async () => { calls += 1; return new Response(null, { status: 500 }); },
  };
  const result = await createOperationalCampaign(rt, "Seller campaign");
  assert.equal(result.campaign, null);
  assert.deepEqual(result.issues, ["campaign.owner-required"]);
  assert.equal(calls, 0);
});

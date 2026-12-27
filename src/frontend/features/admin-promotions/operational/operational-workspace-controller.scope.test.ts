import assert from "node:assert/strict";
import { test } from "node:test";
import { createPromotionWorkspaceController, type OperationalRuntime } from "./operational-controller.ts";

const seller = "10000000-0000-4000-8000-000000000001";
const campaign = "10000000-0000-4000-8000-000000000002";
const row = {
  campaignId: campaign, sellerPartyId: seller, name: "Seller campaign",
  effectiveFrom: "2026-12-25T00:00:00Z", effectiveTo: null, revision: 2,
  summary: { lifecycle: "draft", name: "Seller campaign", localizedNames: null,
    effectiveFrom: "2026-12-25T00:00:00Z", effectiveTo: null, budgetMode: null, budgetCapMinor: null },
};

function sellerOwnedRuntime(recorded: string[]) {
  const rt: OperationalRuntime = {
    owner: { kind: "platform" }, listScope: "seller-owned", locale: "en", edition: "marketplace-platform",
    request: async (path, init) => {
      recorded.push(`${init.method ?? "GET"} ${path}`);
      if (path.startsWith("/v1/admin/promotion-campaigns?ownerScope=seller&")) {
        return new Response(JSON.stringify({ rows: [row], totalCount: 1, page: 1, pageSize: 20 }), { status: 200 });
      }
      return new Response(JSON.stringify({ errorCode: "test.stop" }), { status: 500 });
    },
  };
  return rt;
}

test("seller-owned controller offers creation but requires an explicit owner and refuses unknown ids", async () => {
  const recorded: string[] = [];
  const controller = createPromotionWorkspaceController(sellerOwnedRuntime(recorded));
  assert.equal(controller.canCreate, true);
  const created = await controller.createCampaign("New");
  assert.equal(created.campaign, null);
  assert.deepEqual(created.issues, ["campaign.owner-required"]);
  const unknown = await controller.openCampaign("10000000-0000-4000-8000-000000000099");
  assert.equal(unknown.campaign, null);
  assert.deepEqual(unknown.issues, ["campaign.owner-required"]);
  assert.deepEqual(recorded, []);
});

test("seller-owned controller binds an opened aggregate row to its seller-owned route scope", async () => {
  const recorded: string[] = [];
  const controller = createPromotionWorkspaceController(sellerOwnedRuntime(recorded));
  const page = await controller.readListPage(1);
  assert.equal(page.rows[0].ownerSellerId, seller);
  const opened = await controller.openCampaign(campaign);
  assert.equal(opened.campaign, null);
  assert.ok(recorded.some(call => /\/promotion-campaigns\/[0-9a-f-]+\/seller\//.test(call)),
    `expected seller-scoped contract read: ${JSON.stringify(recorded)}`);
});

test("platform controller keeps creation and the platform collection path", async () => {
  const recorded: string[] = [];
  const controller = createPromotionWorkspaceController({
    owner: { kind: "platform" }, locale: "en", edition: "marketplace-platform",
    request: async (path, init) => {
      recorded.push(`${init.method ?? "GET"} ${path}`);
      return new Response(JSON.stringify({ rows: [], totalCount: 0, page: 1, pageSize: 20 }), { status: 200 });
    },
  });
  assert.equal(controller.canCreate, true);
  const page = await controller.readListPage(1);
  assert.deepEqual(page, { rows: [], total: 0 });
  assert.deepEqual(recorded, ["GET /v1/admin/promotion-campaigns?page=1&pageSize=20"]);
});

test("Marketplace creation selects an explicit seller before POST, while SingleStore cannot", async () => {
  const recorded: string[] = [];
  const runtime = sellerOwnedRuntime(recorded);
  const controller = createPromotionWorkspaceController(runtime);
  await controller.createCampaign("New", seller);
  assert.deepEqual(recorded, ["POST /v1/admin/promotion-campaigns/seller/" + seller]);
  recorded.length = 0;
  const single = createPromotionWorkspaceController({ ...runtime, edition: "single-store", listScope: "platform" });
  assert.deepEqual((await single.createCampaign("New", seller)).issues, ["campaign.owner-required"]);
  assert.deepEqual(recorded, []);
});

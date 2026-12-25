import assert from "node:assert/strict";
import { test } from "node:test";
import { createApprovedCatalogSnapshot } from "../approved/catalog-snapshot.ts";
import { previewShippingMethodEntries, operationalShippingSelectionValid } from "../approved/preview-shipping-methods.ts";
import { createGiftDesignSampleAdapter } from "../approved/preview-gift-design-samples.ts";
import { createOperationalGiftSelectionAdapter } from "./operational-gift-adapter.ts";
import { previewParticipationConsequence, previewMaterialTermsFingerprint } from "../approved/preview-model-participation.ts";
import { previewCampaignFromTemplate, previewEmptyLimits } from "../approved/preview-model-templates.ts";
import { previewNewGroup } from "../approved/preview-model-conditions.ts";
import { buildParticipationRosterQuery } from "../approved/preview-participation-roster-query.ts";
import type { PreviewReward } from "../approved/preview-model-rewards.ts";

test("F08: shipping options use only actual directory entries and unresolved selections are blocked", () => {
  const sample = createApprovedCatalogSnapshot({});
  const unavailable = createApprovedCatalogSnapshot({ operational: true });
  const live = createApprovedCatalogSnapshot({ operational: true, fieldOptions: { shippingMethod: [{ id: "live-code", labels: { "lang-en": "Live method" } }] } });
  assert.deepEqual(previewShippingMethodEntries(sample).map(row => row.id), ["express", "standard", "pickup"]);
  assert.deepEqual(previewShippingMethodEntries(unavailable), []);
  assert.deepEqual(previewShippingMethodEntries(live).map(row => row.id), ["live-code"]);
  const shipping: Extract<PreviewReward, { kind: "shipping" }> = {
    kind: "shipping", id: "shipping", funding: { platformBps: 10000, sellerBps: 0, partnerBps: 0 }, mode: "free",
    percentageBps: null, amountMinor: null, targetMethods: ["express"], design: { methodMode: "selected" },
  };
  assert.equal(operationalShippingSelectionValid(shipping, live), false);
  assert.equal(operationalShippingSelectionValid({ ...shipping, targetMethods: ["live-code"] }, live), true);
  assert.equal(operationalShippingSelectionValid({ ...shipping, targetMethods: ["live-code"] }, unavailable), false);
  assert.equal(operationalShippingSelectionValid({ ...shipping, targetMethods: [], design: { methodMode: "all" } }, unavailable), true);
});

test("F08: operational gift adapter refuses fixture opt-in and absent authenticated request", async () => {
  const query = { source: "offer" as const, page: 1, pageSize: 20, search: "" };
  const preview = createGiftDesignSampleAdapter("en-US");
  const page = await preview.readPage(query);
  assert.equal(page.status, "ready");
  assert.ok(page.rows.length > 0);
  assert.equal(preview.validateSelection(page.rows.slice(0, 1), { fixtureAllowed: true }).ok, true);
  const actual = createOperationalGiftSelectionAdapter();
  assert.deepEqual(actual.validateSelection(page.rows.slice(0, 1), { fixtureAllowed: true }), { ok: false, code: "gift-fixture-not-allowed" });
  await assert.rejects(actual.readPage(query), /reference-unavailable/);
  assert.equal((await actual.resolveSelected([page.rows[0]!.key])).status, "unavailable");
});

test("F08: simulated seller responses and sample clock never appear in an operational campaign", () => {
  const actualSellerId = "11111111-1111-4111-8111-111111111111";
  const campaign = previewCampaignFromTemplate("test", {}, "custom", {
    condition: previewNewGroup("root"), rewards: [], stacking: "stackable", priority: 0, exclusiveGroup: null,
    limits: previewEmptyLimits(), claimPolicy: "auto", couponCode: null,
  });
  campaign.validFrom = "2026-12-30T00:00:00Z";
  campaign.participation = { responseDeadline: "2026-12-25T00:00:00Z" };
  const resolved = { sellerIds: [actualSellerId] };
  campaign.participation.responses = { [actualSellerId]: { response: "accepted", acceptedTermsFingerprint: previewMaterialTermsFingerprint(campaign) } };
  const simulated = previewParticipationConsequence(campaign, "marketplace-platform", resolved, "2026-12-24T00:00:00Z", createApprovedCatalogSnapshot({}));
  assert.deepEqual(simulated.accepted, [actualSellerId]);
  const actual = previewParticipationConsequence(campaign, "marketplace-platform", resolved, "2026-12-26T00:00:00Z", createApprovedCatalogSnapshot({ operational: true }));
  assert.equal(actual.candidates[0]?.sellerId, actualSellerId);
  assert.deepEqual(actual.accepted, []);
  assert.deepEqual(actual.noResponse, []);
  assert.deepEqual(actual.excluded, []);
});

test("F08: participation roster reads through the captured request, never the ambient actor", async () => {
  const id = "11111111-1111-4111-8111-111111111111";
  const seen: string[] = [];
  const query = buildParticipationRosterQuery({ mode: "all" }, "IRR", "fa-IR", null, async path => {
    seen.push(path);
    return new Response(JSON.stringify({ status: "valid", rows: [{ sellerId: id, displayName: "Actual seller", roles: ["selling"] }], totalCount: 1, page: 1, pageSize: 8 }));
  });
  assert.ok(query);
  const page = await query({ search: "", page: 1, pageSize: 8 });
  assert.deepEqual(seen, ["/v1/admin/promotion-item-scopes/seller-roster"]);
  assert.equal(page.rows[0]?.sellerId, id);
  const unavailable = buildParticipationRosterQuery({ mode: "all" }, "IRR", "fa-IR", null, null);
  assert.ok(unavailable);
  await assert.rejects(unavailable({ search: "", page: 1, pageSize: 8 }));
});

test("F02/F08: seller roster uses authenticated seller lane and refuses missing seller transport", async () => {
  const seller = "11111111-1111-4111-8111-111111111111";
  const seen: string[] = [];
  const query = buildParticipationRosterQuery({ mode: "all" }, "IRR", "fa-IR", seller, async path => {
    seen.push(path);
    return new Response(JSON.stringify({ status: "valid", rows: [{ sellerId: seller, displayName: "Actual seller", roles: ["selling"] }], totalCount: 1, page: 1, pageSize: 8 }));
  }, "seller");
  assert.ok(query);
  await query({ search: "", page: 1, pageSize: 8 });
  assert.deepEqual(seen, ["/v1/seller/promotion-item-scopes/seller-roster"]);
  for (const request of [null, undefined]) {
    const unavailable = buildParticipationRosterQuery({ mode: "all" }, "IRR", "fa-IR", seller, request, "seller");
    assert.ok(unavailable);
    await assert.rejects(unavailable({ search: "", page: 1, pageSize: 8 }), /scope-unavailable/);
  }
});

import assert from "node:assert/strict";
import { test } from "node:test";
import { simulateCampaignCart, type SimulatorCartInput } from "./campaign-simulator-api.ts";
import type { CampaignContractSnapshot } from "./campaign-contract-api.ts";

const id = (n: string) => "10000000-0000-0000-0000-" + n.padStart(12, "0");
const revision = { campaignId: id("1"), revisionId: id("2"), campaignRevision: 3, termsFingerprint: "a".repeat(64), currency: "IRR" } as CampaignContractSnapshot;
const cart: SimulatorCartInput = { cartId: id("4"), expectedCartVersion: 2, shippingSelectionRevision: 3, payment: null, protectedCouponReference: null, giftSelections: [] };
const result = { mode: "actual-cart", status: "incomplete-facts", campaignId: revision.campaignId,
  revisionId: revision.revisionId, campaignRevision: revision.campaignRevision, termsFingerprint: revision.termsFingerprint };
const json = (value: unknown) => new Response(JSON.stringify(value), { status: 200 });

test("simulator uses only the authorized admin owner route and opened revision, never a write contract", async () => {
  const seller = id("5");
  const read = await simulateCampaignCart({ kind: "admin-seller", sellerPartyId: seller }, async (path, init) => {
    assert.equal(path, "/v1/admin/promotion-campaigns/" + revision.campaignId + "/seller/" + seller + "/simulate");
    assert.equal(init.method, "POST");
    assert.deepEqual(JSON.parse(init.body as string), { mode: "actual-cart", revisionId: revision.revisionId,
      campaignRevision: revision.campaignRevision, termsFingerprint: revision.termsFingerprint, cart });
    return json(result);
  }, revision, cart);
  assert.equal(read.status, "incomplete-facts");
  await assert.rejects(simulateCampaignCart({ kind: "seller" }, async () => { throw new Error("not-called"); }, revision, cart), RangeError);
});

test("simulator rejects mismatched revision, acceptance identity and amounts on an incomplete response", async () => {
  for (const invalid of [{ ...result, revisionId: id("8") }, { ...result, identity: {} }, { ...result, economics: {} }, { ...result, shadow: {} }]) {
    await assert.rejects(simulateCampaignCart({ kind: "platform" }, async () => json(invalid), revision, cart));
  }
});

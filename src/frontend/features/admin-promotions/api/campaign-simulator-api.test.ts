import assert from "node:assert/strict";
import { test } from "node:test";
import { canSimulateActualCampaign, canonicalScenarioTime, simulateCampaignCart, simulateCampaignScenario, type SimulatorCartInput, type SimulatorScenarioInput } from "./campaign-simulator-api.ts";
import type { CampaignContractSnapshot } from "./campaign-contract-api.ts";

const id = (n: string) => "10000000-0000-0000-0000-" + n.padStart(12, "0");
const revision = { campaignId: id("1"), revisionId: id("2"), campaignRevision: 3, termsFingerprint: "a".repeat(64), currency: "IRR", lifecycle: "active" } as CampaignContractSnapshot;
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

test("actual simulator uses exact persisted lifecycle and permits a cart before shipping selection", async () => {
  const unselected = { ...cart, shippingSelectionRevision: null };
  const read = await simulateCampaignCart({ kind: "platform" }, async (_path, init) => {
    assert.equal(JSON.parse(init.body as string).cart.shippingSelectionRevision, null);
    return json(result);
  }, revision, unselected);
  assert.equal(read.status, "incomplete-facts");
  assert.equal(canSimulateActualCampaign({ ...revision, lifecycle: "published" }), true);
  for (const lifecycle of ["draft", "confirmed", "expired", "withdrawn", "superseded"] as const) {
    const snapshot = { ...revision, lifecycle };
    assert.equal(canSimulateActualCampaign(snapshot), false);
    await assert.rejects(simulateCampaignCart({ kind: "platform" }, async () => { throw new Error("not-called"); }, snapshot, cart), RangeError);
  }
  await assert.rejects(simulateCampaignCart({ kind: "platform" }, async () => { throw new Error("not-called"); },
    revision, { ...cart, shippingSelectionRevision: 0 }), RangeError);
});

test("simulator rejects mismatched revision, acceptance identity and amounts on an incomplete response", async () => {
  for (const invalid of [{ ...result, revisionId: id("8") }, { ...result, identity: {} }, { ...result, economics: {} }, { ...result, shadow: {} }]) {
    await assert.rejects(simulateCampaignCart({ kind: "platform" }, async () => json(invalid), revision, cart));
  }
});

test("evaluated simulator lines expose one exact offer or bundle reference for presentation", async () => {
  const line = { lineId: id("11"), sellerId: id("12"), quantity: 1, quantityPrecision: 0,
    originalMinor: "100", remainingMinor: "90", awards: [], referenceOfferId: id("13"), bundleId: null, bundleRevision: null };
  const economics = { currency: "IRR", currencyScale: 0, merchandiseOriginalMinor: "100", merchandiseNetMinor: "90",
    shippingOriginalMinor: "0", shippingNetMinor: "0", lines: [line], shippingGroups: [], gifts: [], deferredAwards: [] };
  const positive = { ...result, status: "evaluated", economics,
    shadow: { status: "not-comparable", reason: "MissingVerifiedFacts", differences: 0, fundingParityProved: false } };
  const read = await simulateCampaignCart({ kind: "platform" }, async () => json(positive), revision, cart);
  assert.equal(read.economics?.lines[0]?.referenceOfferId, line.referenceOfferId);
  for (const invalidLine of [{ ...line, referenceOfferId: null }, { ...line, bundleId: id("14"), bundleRevision: 2 },
    { ...line, referenceOfferId: null, bundleId: id("14"), bundleRevision: 0 }]) {
    await assert.rejects(simulateCampaignCart({ kind: "platform" }, async () =>
      json({ ...positive, economics: { ...economics, lines: [invalidLine] } }), revision, cart));
  }
});

test("hypothetical simulator binds the exact owner scenario and UTC microseconds", async () => {
  const scenario: SimulatorScenarioInput = { scenarioId: id("9"), evaluatedAt: "2027-01-02T03:04:05.123456Z" };
  const hypothetical = { ...result, mode: "hypothetical", scenarioId: scenario.scenarioId,
    scenarioEvaluatedAt: "2027-01-02T03:04:05.123456+00:00" };
  const read = await simulateCampaignScenario({ kind: "platform" }, async (path, init) => {
    assert.equal(path, "/v1/admin/promotion-campaigns/" + revision.campaignId + "/simulate");
    assert.deepEqual(JSON.parse(init.body as string), { mode: "hypothetical", revisionId: revision.revisionId,
      campaignRevision: revision.campaignRevision, termsFingerprint: revision.termsFingerprint, scenario });
    return json(hypothetical);
  }, revision, scenario);
  assert.equal(read.mode, "hypothetical");
  for (const rejected of [{ ...hypothetical, scenarioId: id("10") },
    { ...hypothetical, scenarioEvaluatedAt: "2027-01-02T03:04:05.123457Z" },
    { ...hypothetical, shadow: {} }, { ...hypothetical, giftChoices: [] }, { ...hypothetical, proposalId: "x" },
    { ...hypothetical, mode: "actual-cart" }]) {
    await assert.rejects(simulateCampaignScenario({ kind: "platform" }, async () => json(rejected), revision, scenario));
  }
  assert.equal(canonicalScenarioTime("2027-01-02T03:04:05.1234560+00:00"), scenario.evaluatedAt);
  assert.equal(canonicalScenarioTime("2027-01-02T03:04:05.1234567Z"), null);
  assert.equal(canonicalScenarioTime("2027-02-30T03:04:05Z"), null);
  assert.equal(canonicalScenarioTime("2027-01-02T03:04:05+03:30"), null);
});

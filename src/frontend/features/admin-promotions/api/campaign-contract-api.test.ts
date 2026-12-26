import assert from "node:assert/strict";
import { test } from "node:test";
import { createCampaignContractApi, type CampaignContractDocument } from "./campaign-contract-api.ts";
import { CampaignCustomerApiError } from "./campaign-customer-selection-api.ts";

const campaignId = "10000000-0000-0000-0000-000000000011";
const seller = "10000000-0000-0000-0000-000000000012";
const revisionId = "10000000-0000-0000-0000-000000000013";
const benefitId = "10000000-0000-0000-0000-000000000014";
const planId = "10000000-0000-0000-0000-000000000015";
const allocationId = "10000000-0000-0000-0000-000000000016";
const transitionId = "10000000-0000-0000-0000-000000000017";
const json = (data: unknown, status = 200) => new Response(JSON.stringify(data), { status });

function benefit() {
  return {
    benefitId, form: "single", family: "percentage_off", tierBasis: null, tierMode: null,
    quantityPrecision: null, receiptMode: "once", repeatStep: null, repeatCap: null, percentageBps: 1000,
    amountMinor: null, fixedMode: null, setPriceVariant: null, bundleId: null, bundleRevision: null,
    bundleCompositionMode: null, chooseNCount: null, bundlePriceMinor: null, chooseCount: null,
    shippingDiscountKind: null, shippingMethodScope: null, shippingPercentageBps: null,
    shippingAmountMinor: null, creditVersion: null, creditKind: null, creditPercentageBps: null,
    creditAmountMinor: null, creditExpiryKind: null, creditExpiryDays: null, loyaltyVersion: null,
    loyaltyAwardMode: null, loyaltyFixedPoints: null, loyaltyIncrementMinor: null,
    loyaltyPointsPerIncrement: null, giftItems: [], setPriceTargets: [], combinationItems: [],
    shippingMethods: [], tiers: [], caps: [],
  };
}
function document(): CampaignContractDocument {
  return {
    currency: "IRR", participationDeadline: null, benefits: [benefit()],
    fundingPlans: [{
      planId, planScope: "campaign_default", benefitId: null, mode: "platform",
      allocations: [{ allocationId, partyType: "platform", partyId: null, shareBps: null }],
    }],
    limits: {
      budgetMode: "limited", budgetCapMinor: 1_000_000, maxCampaignOrders: 100, maxUsesPerCustomer: 2,
      perCustomerPeriod: "campaign", maxMonetaryPerOrderMinor: 500_000, claimPolicy: "auto",
      couponCode: null, funderLimits: [],
    },
  };
}
function snapshot(overrides: Record<string, unknown> = {}) {
  return {
    campaignId, sellerPartyId: seller, name: "Campaign", effectiveFrom: "2026-12-22T10:00:00+00:00",
    effectiveTo: null, campaignRevision: 2, revisionId, revisionNumber: 1, contractVersion: 1,
    lifecycle: "draft", market: "IR", currency: "IRR", participationDeadline: null,
    termsFingerprint: "a".repeat(64), createdAt: "2026-12-21T10:00:00+00:00", confirmedAt: null,
    publishedAt: null, activatedAt: null, endedAt: null, withdrawnAt: null, supersededAt: null,
    document: document(), publishBlockers: [], activationBlockers: [], ...overrides,
  };
}

test("F04: campaign gift-replacement permission defaults off and round-trips through profile and snapshot", async () => {
  const calls: { path: string; init: RequestInit }[] = [];
  const api = createCampaignContractApi({ kind: "platform" }, async (path, init) => {
    calls.push({ path, init });
    return json(snapshot({ campaignRevision: 3, allowSellerGiftReplacement: true }));
  });
  const legacy = await createCampaignContractApi({ kind: "platform" }, async () => json(snapshot())).read(campaignId);
  assert.equal(legacy.allowSellerGiftReplacement, false);
  await assert.rejects(createCampaignContractApi({ kind: "platform" }, async () =>
    json(snapshot({ allowSellerGiftReplacement: "yes" }))).read(campaignId),
    (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);

  const saved = await api.save(campaignId, {
    expectedRevision: 2, name: "Campaign", effectiveFrom: "2026-12-22T10:00:00Z", effectiveTo: null,
    market: null, document: document(),
    profile: { names: null, description: null, combinableWithCampaigns: false, allowSellerGiftReplacement: true },
  });
  assert.equal(saved.allowSellerGiftReplacement, true);
  assert.deepEqual(JSON.parse(String(calls[0].init.body)).profile, {
    names: null, description: null, combinableWithCampaigns: false, allowSellerGiftReplacement: true,
  });
  await assert.rejects(api.save(campaignId, {
    expectedRevision: 2, name: "Campaign", effectiveFrom: "2026-12-22T10:00:00Z", effectiveTo: null,
    market: null, document: document(),
    profile: { names: null, description: null, combinableWithCampaigns: false, allowSellerGiftReplacement: "yes" as never },
  }), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);
});

test("contract paths bind each owner scope and roundtrip explicit document shapes", async () => {
  const calls: { path: string; init: RequestInit }[] = [];
  const api = createCampaignContractApi({ kind: "admin-seller", sellerPartyId: seller }, async (path, init) => {
    calls.push({ path, init });
    if (init.method === "PUT") {
      return json(snapshot({ campaignRevision: 3, name: "Campaign v2" }));
    }
    return json(snapshot());
  });
  const read = await api.read(campaignId);
  assert.equal(read.revisionId, revisionId);
  assert.equal(read.document!.benefits[0].percentageBps, 1000);
  assert.equal(calls[0].path, "/v1/admin/promotion-campaigns/" + campaignId + "/seller/" + seller + "/contract");

  const saved = await api.save(campaignId, {
    expectedRevision: 2, name: " Campaign v2 ", effectiveFrom: "2026-12-22T13:30:00+03:30",
    effectiveTo: null, market: " IR ", document: document(),
  });
  assert.equal(saved.campaignRevision, 3);
  const body = JSON.parse(String(calls[1].init.body));
  assert.equal(body.name, "Campaign v2");
  assert.equal(body.effectiveFrom, "2026-12-22T10:00:00.000Z");
  assert.equal(body.market, "IR");
  assert.deepEqual(Object.keys(body.document.benefits[0]).length, 42);
  assert.equal(calls[1].path, "/v1/admin/promotion-campaigns/" + campaignId + "/seller/" + seller + "/contract");

  const platform = createCampaignContractApi({ kind: "platform" }, async () => json(snapshot()));
  await platform.read(campaignId);
  const sellerApi = createCampaignContractApi({ kind: "seller" }, async () => json(snapshot()));
  await sellerApi.read(campaignId);
});

test("contract transition posts the frozen status and verifies the refreshed snapshot", async () => {
  const calls: { path: string; init: RequestInit }[] = [];
  const api = createCampaignContractApi({ kind: "platform" }, async (path, init) => {
    calls.push({ path, init });
    return json({ transitionId, snapshot: snapshot({ lifecycle: "confirmed", campaignRevision: 3,
      confirmedAt: "2026-12-21T10:05:00+00:00" }) });
  });
  const result = await api.transition(campaignId, {
    expectedRevision: 2, revisionId, nextStatus: "confirmed", reason: " approved ",
  });
  assert.equal(result.transitionId, transitionId);
  assert.equal(result.snapshot.lifecycle, "confirmed");
  assert.equal(calls[0].path, "/v1/admin/promotion-campaigns/" + campaignId + "/contract/transitions");
  assert.deepEqual(JSON.parse(String(calls[0].init.body)),
    { expectedRevision: 2, revisionId, nextStatus: "confirmed", reason: "approved" });
  await assert.rejects(api.transition(campaignId, {
    expectedRevision: 2, revisionId, nextStatus: "active", reason: null,
  }), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);
  await assert.rejects(api.transition(campaignId, {
    expectedRevision: 2, revisionId, nextStatus: "unknown" as never, reason: null,
  }), RangeError);
});

test("contract client fails closed on mismatched revision receipts, foreign campaign and bad input", async () => {
  const foreign = createCampaignContractApi({ kind: "platform" }, async () => json(snapshot({
    campaignId: "10000000-0000-0000-0000-000000000099",
  })));
  await assert.rejects(foreign.read(campaignId), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);

  const stale = createCampaignContractApi({ kind: "platform" }, async () => json(snapshot()));
  await assert.rejects(stale.save(campaignId, {
    expectedRevision: 2, name: "Campaign", effectiveFrom: "2026-12-22T10:00:00Z", effectiveTo: null,
    market: null, document: document(),
  }), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);

  const api = createCampaignContractApi({ kind: "platform" }, async () => json(snapshot()));
  await assert.rejects(api.read("campaign-preview-1"), RangeError);
  await assert.rejects(api.save(campaignId, {
    expectedRevision: 0, name: "Campaign", effectiveFrom: "2026-12-22T10:00:00Z", effectiveTo: null,
    market: null, document: document(),
  }), RangeError);
  await assert.rejects(api.save(campaignId, {
    expectedRevision: 2, name: "Campaign", effectiveFrom: "2026-12-22T10:00:00Z",
    effectiveTo: "2026-12-22T09:00:00Z", market: null, document: document(),
  }), RangeError);
  const broken = createCampaignContractApi({ kind: "platform" }, async () => json(snapshot({ revisionId: null })));
  await assert.rejects(broken.read(campaignId), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);
});

test("workspace sends one owning PUT with opened rule and customer revisions on the canonical admin-seller path", async () => {
  const calls: { path: string; init: RequestInit }[] = [];
  const api = createCampaignContractApi({ kind: "admin-seller", sellerPartyId: seller }, async (path, init) => {
    calls.push({ path, init });
    return json(snapshot({ campaignRevision: 5 }));
  });
  const rule = {
    promotionId: benefitId, versionId: revisionId, expectedVersionRevision: 7, name: "Rule",
    locale: "fa-IR", root: { groupOperator: "all", targetFact: null, comparisonOperator: null, includeDescendants: false,
      scalar: null, referenceSet: null, qualifyingQuantity: null },
  };
  const customerTree = { mode: "all" as const, nodes: [
    { id: "10000000-0000-0000-0000-000000000021", parentId: null, side: "include" as const, sortOrder: 0, kind: "group" as const, operator: "all" as const },
    { id: "10000000-0000-0000-0000-000000000022", parentId: null, side: "exclude" as const, sortOrder: 0, kind: "group" as const, operator: "any" as const },
  ] };
  const saved = await api.saveWorkspace(campaignId, {
    expectedRevision: 2, openedRevisionId: revisionId, name: "Campaign",
    effectiveFrom: "2026-12-22T10:00:00Z", effectiveTo: null, market: "IR", document: document(),
    customerTree, openedCustomerSets: [], customerSelections: [], rule,
  });
  assert.equal(saved.campaignRevision, 5);
  assert.equal(calls.length, 1);
  assert.equal(calls[0].init.method, "PUT");
  assert.equal(calls[0].path, "/v1/admin/promotion-campaigns/" + campaignId + "/seller/" + seller + "/contract/workspace");
  const body = JSON.parse(String(calls[0].init.body));
  assert.equal(body.expectedRevision, 2);
  assert.equal(body.openedRevisionId, revisionId);
  assert.deepEqual(body.rule, rule);
});

/**
 * F03: funding allocations resolve genuine registered partner identities (a server-issued GUID), never a
 * fabricated partner. A registry alias resolves to the real GUID; an unknown partner fails closed instead
 * of persisting a placeholder, and shared plans keep every partner's identity and share.
 * F06: the participation deadline maps losslessly (a malformed deadline fails closed rather than dropped).
 */
import assert from "node:assert/strict";
import { test } from "node:test";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";
import type { PreviewReward } from "../approved/preview-model-rewards.ts";
import type { PreviewFundingPlanV2 } from "../approved/preview-funding-model.ts";
import { previewDefaultLimitsV2 } from "../approved/preview-limits-model.ts";
import { mapPreviewCampaignToContractDocument } from "./preview-contract-mapper.ts";
import type { ContractMapperOptions } from "./preview-contract-core.ts";

const CAMPAIGN = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
const REWARD = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb";
const PARTNER = "dddddddd-dddd-4ddd-8ddd-dddddddddddd";
const PARTNER2 = "dddddddd-dddd-4ddd-8ddd-ddddddddddee";
const funding = { platformBps: 10000, sellerBps: 0, partnerBps: 0 };

function reward(): PreviewReward {
  return { kind: "line-percentage", id: REWARD, funding, percentageBps: 1000, capMinor: null, target: { kind: "all" } } as unknown as PreviewReward;
}

function campaign(fundingPlan: PreviewFundingPlanV2, overrides: Partial<PreviewCampaign> = {}): PreviewCampaign {
  return {
    id: CAMPAIGN,
    names: { "lang-en": "Funding campaign" },
    description: null,
    currencyCode: "IRR",
    ownerSellerId: null,
    validFrom: "2026-01-01T00:00:00Z",
    validTo: "2026-12-31T00:00:00Z",
    rewards: [reward()],
    fundingPlanV2: fundingPlan,
    combinableWithCampaigns: false,
    // The full mapper resolves limits; an unlimited budget with empty caps emits no limit issue.
    limits: { budgetMinor: null, consumedMinor: 0, totalRedemptionsCap: null, perCustomerCap: null, usedTotal: 0, usedByCustomer: {}, minPriceFloorMinor: null },
    limitsV2: { ...previewDefaultLimitsV2(), budget: { mode: "unlimited", capMinor: null } },
    ...overrides,
  } as unknown as PreviewCampaign;
}

function sharedPlan(allocations: PreviewFundingPlanV2["allocations"]): PreviewFundingPlanV2 {
  return { version: 2, mode: "shared", allocations };
}

function codes(result: ReturnType<typeof mapPreviewCampaignToContractDocument>): string[] {
  return result.issues.map(issue => issue.code);
}

test("F03: a registry alias resolves to the genuine registered partner GUID when persisted", () => {
  const options: ContractMapperOptions = { currency: "IRR", partnerIdOf: (id: string) => (id === "acc-partner-1" ? PARTNER : null) };
  const result = mapPreviewCampaignToContractDocument(
    campaign(sharedPlan([
      { id: "a1", partyType: "platform", partyId: "platform", shareBps: 5000, shareRaw: "50" },
      { id: "a2", partyType: "partner", partyId: "acc-partner-1", shareBps: 5000, shareRaw: "50" },
    ])),
    options,
  );
  assert.ok(result.ok, JSON.stringify(codes(result)));
  const plan = result.document.fundingPlans.find(entry => entry.planScope === "campaign_default")!;
  const partner = plan.allocations.find(allocation => allocation.partyType === "partner")!;
  assert.equal(partner.partyId, PARTNER, "partner identity is the real registered GUID, not the client alias");
  assert.equal(partner.shareBps, 5000);
});

test("F03: two distinct eligible partners keep their own GUID identities and shares", () => {
  const result = mapPreviewCampaignToContractDocument(
    campaign(sharedPlan([
      { id: "a1", partyType: "partner", partyId: PARTNER, shareBps: 6000, shareRaw: "60" },
      { id: "a2", partyType: "partner", partyId: PARTNER2, shareBps: 4000, shareRaw: "40" },
    ])),
    { currency: "IRR" },
  );
  assert.ok(result.ok, JSON.stringify(codes(result)));
  const plan = result.document.fundingPlans.find(entry => entry.planScope === "campaign_default")!;
  const byId = new Map(plan.allocations.map(allocation => [allocation.partyId, allocation.shareBps]));
  assert.equal(byId.get(PARTNER), 6000);
  assert.equal(byId.get(PARTNER2), 4000);
});

test("F03: an unknown/unregistered partner fails closed — no fabricated partner persisted", () => {
  const result = mapPreviewCampaignToContractDocument(
    campaign(sharedPlan([
      { id: "a1", partyType: "platform", partyId: "platform", shareBps: 5000, shareRaw: "50" },
      { id: "a2", partyType: "partner", partyId: "partner-not-registered", shareBps: 5000, shareRaw: "50" },
    ])),
    { currency: "IRR", partnerIdOf: () => null },
  );
  assert.equal(result.ok, false);
  assert.ok(codes(result).includes("funding.partner-reference-unresolved"), JSON.stringify(codes(result)));
});

test("F06: participation deadline maps losslessly (a malformed deadline fails closed, never dropped)", () => {
  const deadline = "2026-06-01T00:00:00Z";
  const platformPlan: PreviewFundingPlanV2 = {
    version: 2, mode: "platform",
    allocations: [{ id: "a1", partyType: "platform", partyId: "platform", shareBps: 10000, shareRaw: "100" }],
  };
  const ok = mapPreviewCampaignToContractDocument(
    campaign(platformPlan, { participation: { responseDeadline: deadline } } as unknown as Partial<PreviewCampaign>),
    { currency: "IRR" },
  );
  assert.ok(ok.ok, JSON.stringify(codes(ok)));
  assert.equal(ok.document.participationDeadline, deadline);

  const bad = mapPreviewCampaignToContractDocument(
    campaign(platformPlan, { participation: { responseDeadline: "not-a-date" } } as unknown as Partial<PreviewCampaign>),
    { currency: "IRR" },
  );
  assert.equal(bad.ok, false);
  assert.ok(codes(bad).includes("participation.deadline-invalid"), JSON.stringify(codes(bad)));
});

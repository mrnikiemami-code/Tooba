import assert from "node:assert/strict";
import { test } from "node:test";
import {
  createContractDraftFromSnapshot, defaultContractDocument, newContractBenefit, nextCampaignContractStatuses,
  normalizeContractDocumentForSave, validateContractDraftInput, isEditableSingleBenefit,
} from "./contract-draft.ts";
import type { CampaignContractDocument, CampaignContractSnapshot } from "./campaign-contract-api.ts";

const partyId = "20000000-0000-0000-0000-000000000001";
const base = () => {
  const document = defaultContractDocument("IRR");
  return {
    name: "S11 contract", effectiveFrom: "2026-12-21T10:00:00.000Z", effectiveTo: null as string | null,
    market: "", document,
  };
};
const valid = (document: CampaignContractDocument, patch: Record<string, unknown> = {}) =>
  validateContractDraftInput({ ...base(), document, ...patch });

test("default contract document is valid and editable single benefits round-trip", () => {
  const input = base();
  assert.equal(validateContractDraftInput(input), true);
  const benefit = input.document.benefits[0];
  assert.equal(isEditableSingleBenefit(benefit), true);
  const snapshot = {
    campaignId: partyId, revisionId: null, revisionNumber: 0, campaignRevision: 0, lifecycle: "draft",
    name: input.name, effectiveFrom: input.effectiveFrom, effectiveTo: null, market: null, currency: "IRR",
    document: input.document, publishBlockers: [], activationBlockers: [],
  } as unknown as CampaignContractSnapshot;
  const draft = createContractDraftFromSnapshot(snapshot);
  assert.equal(draft.market, "");
  assert.equal(draft.document.benefits.length, 1);
  assert.equal(validateContractDraftInput(draft), true);
});

test("draft validation mirrors limits, plan and benefit rules", () => {
  const unlimitedWithCap = base();
  unlimitedWithCap.document.limits!.budgetMode = "unlimited";
  assert.equal(validateContractDraftInput(unlimitedWithCap), false);
  unlimitedWithCap.document.limits!.budgetCapMinor = null;
  assert.equal(validateContractDraftInput(unlimitedWithCap), true);

  const shared = base();
  const plan = shared.document.fundingPlans[0];
  plan.mode = "shared";
  plan.allocations = [
    { allocationId: "30000000-0000-0000-0000-000000000001", partyType: "platform", partyId: null, shareBps: 6000 },
    { allocationId: "30000000-0000-0000-0000-000000000002", partyType: "partner", partyId, shareBps: 3000 },
  ];
  assert.equal(validateContractDraftInput(shared), false);
  plan.allocations[1]!.shareBps = 4000;
  assert.equal(validateContractDraftInput(shared), true);
  plan.allocations[1]!.partyId = null;
  assert.equal(validateContractDraftInput(shared), false);
  plan.allocations[1]!.partyType = "platform";
  plan.allocations[1]!.partyId = null;
  assert.equal(validateContractDraftInput(shared), false);

  const partnerMode = base();
  partnerMode.document.fundingPlans[0]!.mode = "partner";
  partnerMode.document.fundingPlans[0]!.allocations = [
    { allocationId: "30000000-0000-0000-0000-000000000003", partyType: "partner", partyId: null, shareBps: null },
  ];
  assert.equal(validateContractDraftInput(partnerMode), false);
  partnerMode.document.fundingPlans[0]!.allocations[0]!.partyId = partyId;
  assert.equal(validateContractDraftInput(partnerMode), true);

  const coupon = base();
  coupon.document.limits!.couponCode = "SPRING";
  assert.equal(validateContractDraftInput(coupon), false);
  coupon.document.limits!.claimPolicy = "code";
  coupon.document.limits!.couponCode = "SPRING 1";
  assert.equal(validateContractDraftInput(coupon), false);
  coupon.document.limits!.couponCode = "spring";
  assert.equal(validateContractDraftInput(coupon), true);

  const percentage = base();
  percentage.document.benefits[0]!.percentageBps = 10001;
  assert.equal(validateContractDraftInput(percentage), false);
  percentage.document.benefits[0]!.percentageBps = 10000;
  assert.equal(validateContractDraftInput(percentage), true);

  const fixed = base();
  fixed.document.benefits = [newContractBenefit("fixed_amount_off")];
  fixed.document.fundingPlans[0]!.benefitId = null;
  assert.equal(validateContractDraftInput(fixed), true);
  fixed.document.benefits[0]!.fixedMode = "repeating_combination";
  assert.equal(validateContractDraftInput(fixed), false);
  fixed.document.benefits[0]!.combinationItems = [{
    combinationItemId: "50000000-0000-0000-0000-000000000001",
    productId: "50000000-0000-0000-0000-000000000002", requiredQuantity: 1,
  }];
  assert.equal(validateContractDraftInput(fixed), false);
  fixed.document.benefits[0]!.receiptMode = "repeating";
  assert.equal(validateContractDraftInput(fixed), true);

  const noDefault = base();
  noDefault.document.fundingPlans = [];
  assert.equal(validateContractDraftInput(noDefault), false);

  const overrideMissing = base();
  overrideMissing.document.fundingPlans.push({
    planId: "40000000-0000-0000-0000-000000000001", planScope: "benefit_override",
    benefitId: "40000000-0000-0000-0000-000000000002", mode: "platform",
    allocations: [{ allocationId: "40000000-0000-0000-0000-000000000003", partyType: "platform", partyId: null, shareBps: null }],
  });
  assert.equal(validateContractDraftInput(overrideMissing), false);
  overrideMissing.document.fundingPlans[1]!.benefitId = overrideMissing.document.benefits[0]!.benefitId;
  assert.equal(validateContractDraftInput(overrideMissing), true);
});

test("normalization uppercases currency and coupon and clears auto coupon", () => {
  const document = base().document;
  document.currency = " irr ";
  document.limits!.claimPolicy = "code";
  document.limits!.couponCode = " spring ";
  const normalized = normalizeContractDocumentForSave(document);
  assert.equal(normalized.currency, "IRR");
  assert.equal(normalized.limits!.couponCode, "SPRING");
  document.limits!.claimPolicy = "auto";
  const cleared = normalizeContractDocumentForSave(document);
  assert.equal(cleared.limits!.couponCode, null);
  assert.equal(valid(cleared), true);
  assert.equal(valid(document), false);
});

test("transition matrix matches the frozen lifecycle rules", () => {
  assert.deepEqual(nextCampaignContractStatuses("draft"), ["confirmed", "withdrawn"]);
  assert.deepEqual(nextCampaignContractStatuses("confirmed"), ["published", "superseded", "withdrawn"]);
  assert.deepEqual(nextCampaignContractStatuses("published"), ["active", "expired", "withdrawn", "superseded"]);
  assert.deepEqual(nextCampaignContractStatuses("active"), ["expired", "withdrawn", "superseded"]);
  assert.deepEqual(nextCampaignContractStatuses("expired"), []);
  assert.deepEqual(nextCampaignContractStatuses("withdrawn"), []);
  assert.deepEqual(nextCampaignContractStatuses("superseded"), []);
});

test("bundle gift rows require a reference offer", () => {
  const document = defaultContractDocument("IRR");
  const built = newContractBenefit("gift_bundle");
  const row = built.giftItems[0]!;
  assert.equal(row.rowKind, "bundle");
  assert.equal(row.offerId, "");
  assert.equal(valid({ ...document, benefits: [built] }), false);
  built.giftItems[0] = {
    ...row, offerId: "60000000-0000-0000-0000-000000000001",
    bundleId: "60000000-0000-0000-0000-000000000002", bundleRevision: 1,
  };
  assert.equal(valid({ ...document, benefits: [built] }), true);
  const normalized = normalizeContractDocumentForSave({ ...document, benefits: [built] });
  assert.equal(normalized.benefits[0]!.giftItems[0]!.offerId, "60000000-0000-0000-0000-000000000001");
});

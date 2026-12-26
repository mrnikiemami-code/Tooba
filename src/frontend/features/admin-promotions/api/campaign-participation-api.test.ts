import assert from "node:assert/strict";
import { test } from "node:test";
import { CampaignCustomerApiError } from "./campaign-customer-selection-api.ts";
import { decideCampaignGiftReplacement, excludeCampaignParticipant, readCampaignParticipationRoster, readCampaignParticipationSummary } from "./campaign-participation-api.ts";

const campaignId = "10000000-0000-0000-0000-000000000001";
const sellerId = "10000000-0000-0000-0000-000000000002";
const scope = { campaignId, owner: { kind: "platform" } as const };
const summary = {
  campaignId, status: "confirmed", confirmedRevision: 7,
  responseDeadline: "2026-12-28T12:00:00+03:30",
  totalRecipients: 502, pending: 480, accepted: 10, declined: 3, expired: 4, excluded: 5, superseded: 600,
};
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status });

test("F05: reads the exact owning campaign with verified current counts and separate historical count", async () => {
  const signal = new AbortController().signal;
  const result = await readCampaignParticipationSummary(scope, async (path, init) => {
    assert.equal(path, "/v1/admin/promotion-campaigns/" + campaignId + "/participation");
    assert.equal(init.method, "GET");
    assert.equal(init.body, undefined);
    assert.equal(init.signal, signal);
    return json(summary);
  }, signal);
  assert.deepEqual(result, { ...summary, pendingGiftReplacements: 0, approvedGiftReplacements: 0 });
});

test("F05: admin seller scope uses the existing owner-specific item route", async () => {
  await readCampaignParticipationSummary({ campaignId, owner: { kind: "admin-seller", sellerPartyId: sellerId } }, async path => {
    assert.equal(path, "/v1/admin/promotion-campaigns/" + campaignId + "/seller/" + sellerId + "/participation");
    return json({ ...summary, status: "draft", confirmedRevision: null, responseDeadline: null, totalRecipients: 0,
      pending: 0, accepted: 0, declined: 0, expired: 0, excluded: 0 });
  });
});

test("F05: invalid or stale current confirmation may retain history without pretending to have recipients", async () => {
  const result = await readCampaignParticipationSummary(scope, async () => json({
    ...summary, confirmedRevision: null, responseDeadline: null, totalRecipients: 0,
    pending: 0, accepted: 0, declined: 0, expired: 0, excluded: 0,
  }));
  assert.equal(result.confirmedRevision, null);
  assert.equal(result.totalRecipients, 0);
  assert.equal(result.superseded, 600);
});

test("F05: inconsistent counts, foreign identity, invalid deadline and draft current revision fail closed", async () => {
  for (const invalid of [
    { ...summary, campaignId: sellerId },
    { ...summary, totalRecipients: 501 },
    { ...summary, accepted: -1 },
    { ...summary, responseDeadline: "2026-12-28T12:00:00" },
    { ...summary, status: "draft" },
    { ...summary, confirmedRevision: null },
    { ...summary, confirmedRevision: 0 },
  ]) {
    await assert.rejects(readCampaignParticipationSummary(scope, async () => json(invalid)),
      (error: unknown) => error instanceof CampaignCustomerApiError && error.code === "admin.invalid-response");
  }
});

test("F05: authorization and network failures never synthesize counts or retry", async () => {
  let calls = 0;
  await assert.rejects(readCampaignParticipationSummary(scope, async () => {
    calls++; return json({ errorCode: "promotion.campaign.missing" }, 403);
  }), (error: unknown) => error instanceof CampaignCustomerApiError && error.status === 403);
  await assert.rejects(readCampaignParticipationSummary(scope, async () => {
    calls++; throw new Error("offline");
  }), (error: unknown) => error instanceof CampaignCustomerApiError && error.code === "host-unreachable");
  assert.equal(calls, 2);
});

const rosterRow = { sellerPartyId: sellerId, displayName: "Seller", roles: ["selling"], status: "pending", canExclude: true };
const rosterPage = { campaignId, confirmedRevision: 7, page: 2, pageSize: 20, totalCount: 21, rows: [rosterRow] };

test("F05: roster reads exact confirmed revision, page and search; exclusions use terms revision", async () => {
  const result = await readCampaignParticipationRoster(scope, 7, 2, "Seller", async (path, init) => {
    assert.equal(path, "/v1/admin/promotion-campaigns/" + campaignId + "/participation/recipients?revision=7&page=2&search=Seller");
    assert.equal(init.method, "GET");
    return json(rosterPage);
  });
  assert.deepEqual(result, { ...rosterPage, rows: [{ ...rosterRow, requestId: null, allowSellerGiftReplacement: false,
    pendingGiftReplacement: null, giftReplacementHistory: [], effectiveGiftReplacement: null }] });
  await excludeCampaignParticipant(scope, 7, sellerId, async (path, init) => {
    assert.equal(path, "/v1/admin/promotion-campaigns/" + campaignId + "/participation/exclude");
    assert.equal(init.method, "POST");
    assert.deepEqual(JSON.parse(String(init.body)), { campaignRevision: 7, sellerPartyId: sellerId });
    return json({ campaignId, campaignRevision: 7, sellerPartyId: sellerId, status: "excluded" });
  });
});

test("F05: stale revision, mismatched page size, inconsistent status and foreign exclusion receipt fail closed", async () => {
  for (const candidate of [
    { ...rosterPage, confirmedRevision: 8 },
    { ...rosterPage, pageSize: 8 },
    { ...rosterPage, rows: [{ ...rosterRow, status: "expired" }] },
    { ...rosterPage, rows: [] },
  ]) {
    await assert.rejects(readCampaignParticipationRoster(scope, 7, 2, "", async () => json(candidate)),
      (error: unknown) => error instanceof CampaignCustomerApiError && error.code === "admin.invalid-response");
  }
  await assert.rejects(excludeCampaignParticipant(scope, 7, sellerId, async () =>
    json({ campaignId, campaignRevision: 8, sellerPartyId: sellerId, status: "excluded" })),
    (error: unknown) => error instanceof CampaignCustomerApiError && error.code === "admin.invalid-response");
});

const requestId = "10000000-0000-4000-8000-000000000011";
const proposalId = "10000000-0000-4000-8000-000000000012";
const revisionId = "10000000-0000-4000-8000-000000000013";
const benefitId = "10000000-0000-4000-8000-000000000014";
const giftRowId = "10000000-0000-4000-8000-000000000015";
const planId = "10000000-0000-4000-8000-000000000016";
const priceId = "10000000-0000-4000-8000-000000000017";
const offerA = "10000000-0000-4000-8000-000000000018";
const offerB = "10000000-0000-4000-8000-000000000019";
const agreementId = "10000000-0000-4000-8000-000000000020";
const actorId = "10000000-0000-4000-8000-000000000021";
const allocationId = "10000000-0000-4000-8000-000000000022";
const fpA = "a".repeat(64), fpB = "b".repeat(64), fpC = "c".repeat(64);

const giftSide = (rowKind: "offer" | "bundle", referenceOfferId: string, overrides: Record<string, unknown> = {}) => ({
  revisionId, benefitId, tierId: null, giftRowId, rowKind, referenceOfferId,
  bundleId: null, bundleRevision: null, quantity: 1, authority: "platform", planId,
  market: "ir", currency: "IRR", currencyDecimalPlaces: 0, salesChannel: 1, priceId,
  unitPriceMinor: 200000, totalMinor: 200000, customerChargeMinor: 200000,
  shares: [{ allocationId, allocationOrder: 0, partyType: "platform", partyId: null, shareBps: 10000, shareAmountMinor: 200000 }],
  ...overrides,
});

const proposal = (overrides: Record<string, unknown> = {}) => ({
  proposalId, requestId, campaignId, campaignRevision: 7, revisionId, proposalVersion: 1, status: "pending",
  termsFingerprint: fpA, originalTermsFingerprint: fpB, proposedTermsFingerprint: fpC,
  benefitId, tierId: null, giftRowId,
  originalRowKind: "offer", originalReferenceOfferId: offerA, originalBundleId: null, originalBundleRevision: null,
  proposedRowKind: "offer", proposedReferenceOfferId: offerB, proposedBundleId: null, proposedBundleRevision: null,
  quantity: 1, authority: "platform", planId, market: "ir", currency: "IRR", currencyDecimalPlaces: 0, salesChannel: 1,
  proposedPriceId: priceId, proposedUnitPriceMinor: 200000, proposedTotalMinor: 200000, customerChargeMinor: 200000,
  original: giftSide("offer", offerA, { unitPriceMinor: 150000, totalMinor: 150000, customerChargeMinor: 150000 }),
  proposed: giftSide("offer", offerB),
  responseDeadline: "2026-12-28T12:00:00Z", submittedByPartyId: sellerId,
  submittedAt: "2026-12-26T10:00:00Z", decidedByActorId: null, decidedAt: null,
  ...overrides,
});

const agreement = (overrides: Record<string, unknown> = {}) => ({
  agreementId, proposalId, requestId, campaignId, campaignRevision: 7, revisionId, termsFingerprint: fpA,
  sellerPartyId: sellerId, proposalVersion: 1, benefitId, tierId: null, giftRowId,
  original: proposal().original, proposed: proposal().proposed, approvedByActorId: actorId,
  approvedAt: "2026-12-26T11:00:00Z", ...overrides,
});

const decisionInput = { requestId, proposalId, proposalVersion: 1, termsFingerprint: fpA };
const receipt = (overrides: Record<string, unknown> = {}) => ({
  campaignId, campaignRevision: 7, requestId, sellerPartyId: sellerId, proposalId, proposalVersion: 1,
  proposalStatus: "approved", requestStatus: "accepted", termsFingerprint: fpA,
  originalTermsFingerprint: fpB, proposedTermsFingerprint: fpC, agreement: agreement(), ...overrides,
});

test("F04: summary reads optional gift-replacement counts strictly and defaults legacy payloads to zero", async () => {
  const counted = await readCampaignParticipationSummary(scope, async () =>
    json({ ...summary, pendingGiftReplacements: 2, approvedGiftReplacements: 1 }));
  assert.equal(counted.pendingGiftReplacements, 2);
  assert.equal(counted.approvedGiftReplacements, 1);
  for (const invalid of [{ ...summary, pendingGiftReplacements: -1 },
    { ...summary, approvedGiftReplacements: 1.5 }, { ...summary, pendingGiftReplacements: "2" }]) {
    await assert.rejects(readCampaignParticipationSummary(scope, async () => json(invalid)),
      (error: unknown) => error instanceof CampaignCustomerApiError && error.code === "admin.invalid-response");
  }
});

test("F04: roster maps pending proposal, history, effective agreement and request bound to the seller", async () => {
  const approved = proposal({ status: "approved", proposalVersion: 1, proposalId: "10000000-0000-4000-8000-000000000031",
    termsFingerprint: fpA, decidedByActorId: actorId, decidedAt: "2026-12-26T11:00:00Z" });
  const pending = proposal({ proposalVersion: 2, proposalId: "10000000-0000-4000-8000-000000000032",
    termsFingerprint: fpB, proposedTermsFingerprint: fpC });
  const page = await readCampaignParticipationRoster(scope, 7, 2, "", async (path, init) => {
    assert.equal(init.method, "GET");
    return json({ ...rosterPage, rows: [{ ...rosterRow, requestId, allowSellerGiftReplacement: true,
      pendingGiftReplacement: pending, giftReplacementHistory: [approved], effectiveGiftReplacement: null }] });
  });
  assert.equal(page.rows[0].requestId, requestId);
  assert.equal(page.rows[0].allowSellerGiftReplacement, true);
  assert.equal(page.rows[0].pendingGiftReplacement?.proposalVersion, 2);
  assert.equal(page.rows[0].pendingGiftReplacement?.proposed.currency, "IRR");
  assert.equal(page.rows[0].pendingGiftReplacement?.proposed.shares[0].shareAmountMinor, 200000);
  assert.equal(page.rows[0].giftReplacementHistory[0].status, "approved");
  assert.equal(page.rows[0].effectiveGiftReplacement, null);

  const effectivePage = await readCampaignParticipationRoster(scope, 7, 2, "", async () =>
    json({ ...rosterPage, rows: [{ ...rosterRow, requestId, allowSellerGiftReplacement: true,
      pendingGiftReplacement: null, giftReplacementHistory: [approved], effectiveGiftReplacement: agreement() }] }));
  assert.equal(effectivePage.rows[0].effectiveGiftReplacement?.proposed?.referenceOfferId, offerB);

  for (const invalidRow of [
    { ...rosterRow, requestId, pendingGiftReplacement: proposal({ status: "bogus" }) },
    { ...rosterRow, requestId, pendingGiftReplacement: proposal({ campaignId: sellerId }) },
    { ...rosterRow, requestId, pendingGiftReplacement: proposal({ proposalVersion: 0 }) },
    { ...rosterRow, requestId, pendingGiftReplacement: proposal({ proposed: giftSide("offer", offerA) }) },
    { ...rosterRow, requestId, pendingGiftReplacement: proposal({ proposed: { ...giftSide("offer", offerB), shares: [] } }) },
    { ...rosterRow, requestId, effectiveGiftReplacement: agreement({ sellerPartyId: offerA }) },
    { ...rosterRow, requestId, effectiveGiftReplacement: agreement({ agreementId: "not-a-guid" }) },
    { ...rosterRow, requestId, giftReplacementHistory: "bad" },
    { ...rosterRow, allowSellerGiftReplacement: "yes" },
    { ...rosterRow, requestId: "bad" },
  ]) {
    await assert.rejects(readCampaignParticipationRoster(scope, 7, 2, "", async () =>
      json({ ...rosterPage, rows: [invalidRow] })),
      (error: unknown) => error instanceof CampaignCustomerApiError && error.code === "admin.invalid-response");
  }
});

test("F04: admin approve and reject bind exact proposal version, fingerprint and expected receipt", async () => {
  const approved = await decideCampaignGiftReplacement(scope, decisionInput, true, async (path, init) => {
    assert.equal(path, "/v1/admin/promotion-campaigns/" + campaignId + "/participation/gift-replacement/approve");
    assert.equal(init.method, "POST");
    assert.deepEqual(JSON.parse(String(init.body)), {
      requestId, proposalId, proposalVersion: 1, termsFingerprint: fpA,
    });
    return json(receipt());
  });
  assert.equal(approved.proposalStatus, "approved");
  assert.equal(approved.requestStatus, "accepted");
  assert.equal(approved.agreement?.proposalId, proposalId);

  const rejected = await decideCampaignGiftReplacement(scope, decisionInput, false, async (path, init) => {
    assert.equal(path, "/v1/admin/promotion-campaigns/" + campaignId + "/participation/gift-replacement/reject");
    assert.equal(init.method, "POST");
    assert.deepEqual(JSON.parse(String(init.body)), {
      requestId, proposalId, proposalVersion: 1, termsFingerprint: fpA,
    });
    return json(receipt({ proposalStatus: "rejected", requestStatus: "pending", agreement: null }));
  });
  assert.equal(rejected.proposalStatus, "rejected");
  assert.equal(rejected.requestStatus, "pending");
  assert.equal(rejected.agreement, null);

  for (const badReceipt of [
    receipt({ proposalStatus: "rejected" }),
    receipt({ requestStatus: "pending" }),
    receipt({ proposalVersion: 2 }),
    receipt({ termsFingerprint: fpB }),
    receipt({ proposalId: offerA }),
    receipt({ agreement: null }),
    receipt({ agreement: agreement({ proposalVersion: 2 }) }),
    receipt({ agreement: agreement({ sellerPartyId: offerA }) }),
    receipt({ agreement: agreement({ termsFingerprint: fpB }) }),
    receipt({ agreement: agreement({ campaignId: sellerId }) }),
  ]) {
    await assert.rejects(decideCampaignGiftReplacement(scope, decisionInput, true, async () => json(badReceipt)),
      (error: unknown) => error instanceof CampaignCustomerApiError && error.code === "admin.invalid-response");
  }
  await assert.rejects(decideCampaignGiftReplacement(scope, decisionInput, false, async () =>
    json(receipt({ proposalStatus: "rejected", requestStatus: "pending", agreement: agreement() }))),
    (error: unknown) => error instanceof CampaignCustomerApiError && error.code === "admin.invalid-response");
  await assert.rejects(decideCampaignGiftReplacement(scope, { ...decisionInput, proposalVersion: 0 }, true, async () => json(receipt())),
    RangeError);
  await assert.rejects(decideCampaignGiftReplacement(scope, { ...decisionInput, termsFingerprint: "short" }, true, async () => json(receipt())),
    RangeError);
});

import "../../order-carrier-execution/install-jsdom-globals.ts";
import assert from "node:assert/strict";
import { createElement } from "react";
import test from "node:test";
import { click, mount, q, waitFor } from "../../order-carrier-execution/test-dom-harness.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import type { CampaignParticipationRequest } from "../api/campaign-participation-api.ts";
import { OperationalParticipationMonitor } from "./operational-participation-monitor.tsx";
import { PromotionPartnerRuntimeContext } from "./partner-runtime-context.tsx";

const campaignId = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
const sellerPartyId = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb";
const revision = 7;
const json = (data: unknown) => new Response(JSON.stringify(data), { status: 200 });
const campaign = { id: campaignId, version: revision };

function Workspace({ request }: { request: CampaignParticipationRequest }) {
  const registry = useRegistryLocale();
  const messages = promotionPreviewMessagesFor(registry.locale.culture);
  return createElement(PromotionPartnerRuntimeContext.Provider, { value: { kind: "operational", request, lane: "admin" } },
    createElement(OperationalParticipationMonitor, {
      campaign, messages, registry, fmt: new Intl.NumberFormat(registry.locale.culture),
    }));
}

const giftRequestId = "cccccccc-cccc-4ccc-8ccc-cccccccccccc";
const giftProposalId = "dddddddd-dddd-4ddd-8ddd-dddddddddddd";
const giftRevisionId = "eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee";
const giftBenefitId = "ffffffff-ffff-4fff-8fff-ffffffffffff";
const giftRowId = "12121212-1212-4121-8121-121212121212";
const giftPlanId = "13131313-1313-4131-8131-131313131313";
const giftPriceId = "14141414-1414-4141-8141-141414141414";
const giftOfferA = "15151515-1515-4151-8151-151515151515";
const giftOfferB = "16161616-1616-4161-8161-161616161616";
const giftAgreementId = "17171717-1717-4171-8171-171717171717";
const giftActorId = "18181818-1818-4181-8181-181818181818";
const giftAllocationId = "19191919-1919-4191-8191-191919191919";
const giftFpA = "a".repeat(64), giftFpB = "b".repeat(64), giftFpC = "c".repeat(64);

function giftSide(kind: "offer" | "bundle", referenceOfferId: string, total: number) {
  return {
    revisionId: giftRevisionId, benefitId: giftBenefitId, tierId: null, giftRowId, rowKind: kind, referenceOfferId,
    bundleId: null, bundleRevision: null, quantity: 1, authority: "platform", planId: giftPlanId, market: "ir",
    currency: "IRR", currencyDecimalPlaces: 0, salesChannel: 1, priceId: giftPriceId,
    unitPriceMinor: total, totalMinor: total, customerChargeMinor: total,
    shares: [{ allocationId: giftAllocationId, allocationOrder: 0, partyType: "platform", partyId: null,
      shareBps: 10000, shareAmountMinor: total }],
  };
}

const giftProposal = {
  proposalId: giftProposalId, requestId: giftRequestId, campaignId, campaignRevision: revision, revisionId: giftRevisionId,
  proposalVersion: 2, status: "pending", termsFingerprint: giftFpA, originalTermsFingerprint: giftFpB,
  proposedTermsFingerprint: giftFpC, benefitId: giftBenefitId, tierId: null, giftRowId,
  originalRowKind: "offer", originalReferenceOfferId: giftOfferA, originalBundleId: null, originalBundleRevision: null,
  proposedRowKind: "offer", proposedReferenceOfferId: giftOfferB, proposedBundleId: null, proposedBundleRevision: null,
  quantity: 1, authority: "platform", planId: giftPlanId, market: "ir", currency: "IRR", currencyDecimalPlaces: 0,
  salesChannel: 1, proposedPriceId: giftPriceId, proposedUnitPriceMinor: 250000, proposedTotalMinor: 250000,
  customerChargeMinor: 250000, original: giftSide("offer", giftOfferA, 200000), proposed: giftSide("offer", giftOfferB, 250000),
  responseDeadline: "2030-01-01T00:00:00Z", submittedByPartyId: sellerPartyId, submittedAt: "2026-12-26T10:00:00Z",
  decidedByActorId: null, decidedAt: null,
};

async function runGiftDecision(approve: boolean) {
  let decided: string | null = null;
  let summaries = 0;
  let pages = 0;
  const request: CampaignParticipationRequest = async (path, init) => {
    const url = new URL(path, "https://test.invalid");
    assert.ok(url.pathname.includes(campaignId));
    if (init.method === "POST") {
      const action = approve ? "approve" : "reject";
      assert.ok(url.pathname.endsWith(`/participation/gift-replacement/${action}`));
      assert.deepEqual(JSON.parse(String(init.body)), {
        requestId: giftRequestId, proposalId: giftProposalId, proposalVersion: 2, termsFingerprint: giftFpA,
      });
      decided = action;
      return json({
        campaignId, campaignRevision: revision, requestId: giftRequestId, sellerPartyId,
        proposalId: giftProposalId, proposalVersion: 2,
        proposalStatus: approve ? "approved" : "rejected", requestStatus: approve ? "accepted" : "pending",
        termsFingerprint: giftFpA, originalTermsFingerprint: giftFpB, proposedTermsFingerprint: giftFpC,
        agreement: approve ? {
          agreementId: giftAgreementId, proposalId: giftProposalId, requestId: giftRequestId, campaignId,
          campaignRevision: revision, revisionId: giftRevisionId, termsFingerprint: giftFpA, sellerPartyId,
          proposalVersion: 2, benefitId: giftBenefitId, tierId: null, giftRowId,
          original: giftSide("offer", giftOfferA, 200000), proposed: giftSide("offer", giftOfferB, 250000),
          approvedByActorId: giftActorId, approvedAt: "2026-12-26T11:00:00Z",
        } : null,
      });
    }
    if (url.pathname.endsWith("/participation/recipients")) {
      pages++;
      const history = decided ? [{ ...giftProposal, status: approve ? "approved" : "rejected" }] : [];
      const effective = decided && approve ? {
        agreementId: giftAgreementId, proposalId: giftProposalId, requestId: giftRequestId, campaignId,
        campaignRevision: revision, revisionId: giftRevisionId, termsFingerprint: giftFpA, sellerPartyId,
        proposalVersion: 2, benefitId: giftBenefitId, tierId: null, giftRowId,
        original: giftSide("offer", giftOfferA, 200000), proposed: giftSide("offer", giftOfferB, 250000),
        approvedByActorId: giftActorId, approvedAt: "2026-12-26T11:00:00Z",
      } : null;
      return json({ campaignId, confirmedRevision: revision, page: 1, pageSize: 20, totalCount: 1,
        rows: [{ sellerPartyId, displayName: "Seller A", roles: ["gift-supplier"], status: approve && decided ? "accepted" : "pending",
          canExclude: !decided, requestId: giftRequestId, allowSellerGiftReplacement: true,
          pendingGiftReplacement: decided ? null : giftProposal, giftReplacementHistory: history,
          effectiveGiftReplacement: effective }] });
    }
    assert.ok(url.pathname.endsWith("/participation"));
    summaries++;
    return json({ campaignId, status: "confirmed", confirmedRevision: revision,
      responseDeadline: "2030-01-01T00:00:00Z", totalRecipients: 1, pending: 1, accepted: 0, declined: 0,
      expired: 0, excluded: 0, superseded: 0,
      pendingGiftReplacements: decided ? 0 : 1, approvedGiftReplacements: approve && decided ? 1 : 0 });
  };
  const mounted = await mount(createElement(Workspace, { request }));
  try {
    await waitFor(() => !!mounted.container.querySelector('[data-testid="participation-gift-totals"]'));
    await click(q(mounted.container, '[data-testid="participation-view-sellers"]'));
    const review = '[data-testid="participation-gift-review"]';
    await waitFor(() => {
      const button = document.querySelector<HTMLButtonElement>(review);
      return !!button && !button.disabled;
    });
    await click(q(document, review));
    const dialog = q(document, '[data-testid="participation-gift-review-dialog"]');
    assert.match(dialog.textContent ?? "", /Seller A/);
    assert.match(q(dialog, '[data-testid="participation-gift-original"]').textContent ?? "", new RegExp(giftOfferA));
    assert.match(q(dialog, '[data-testid="participation-gift-proposed"]').textContent ?? "", new RegExp(giftOfferB));
    assert.equal(decided, null);
    await click(q(dialog, `[data-testid="participation-gift-${approve ? "approve" : "reject"}"]`));
    await waitFor(() => decided !== null && summaries >= 2 && pages >= 2
      && !document.querySelector(review));
    assert.equal(decided, approve ? "approve" : "reject");
    await waitFor(() => !!document.querySelector('[data-testid="participation-seller-list"]')?.textContent?.includes("Seller A"));
  } finally {
    await mounted.unmount();
  }
}

test("F04: admin approves an exact seller gift-replacement proposal only after explicit action", async () => {
  await runGiftDecision(true);
});

test("F04: admin rejection returns the request without applying the proposed replacement", async () => {
  await runGiftDecision(false);
});

test("F05: the approved seller dialog excludes only after confirmation and rereads the current revision", async () => {
  let excluded = false;
  let summaries = 0;
  let pages = 0;
  let writes = 0;
  const request: CampaignParticipationRequest = async (path, init) => {
    const url = new URL(path, "https://test.invalid");
    assert.ok(url.pathname.includes(campaignId));
    if (init.method === "POST") {
      assert.ok(url.pathname.endsWith("/participation/exclude"));
      assert.deepEqual(JSON.parse(String(init.body)), { campaignRevision: revision, sellerPartyId });
      writes++;
      excluded = true;
      return json({ campaignId, campaignRevision: revision, sellerPartyId, status: "excluded" });
    }
    if (url.pathname.endsWith("/participation/recipients")) {
      pages++;
      assert.equal(url.searchParams.get("revision"), String(revision));
      assert.equal(url.searchParams.get("page"), "1");
      return json({ campaignId, confirmedRevision: revision, page: 1, pageSize: 20, totalCount: 1,
        rows: [{ sellerPartyId, displayName: "Seller A", roles: ["selling"],
          status: excluded ? "excluded" : "pending", canExclude: !excluded }] });
    }
    assert.ok(url.pathname.endsWith("/participation"));
    summaries++;
    return json({ campaignId, status: "confirmed", confirmedRevision: revision,
      responseDeadline: "2030-01-01T00:00:00Z", totalRecipients: 1, pending: excluded ? 0 : 1,
      accepted: 0, declined: 0, expired: 0, excluded: excluded ? 1 : 0, superseded: 0 });
  };
  const mounted = await mount(createElement(Workspace, { request }));
  try {
    await waitFor(() => !!mounted.container.querySelector('[data-testid="participation-eligible-count"]'));
    await click(q(mounted.container, '[data-testid="participation-view-sellers"]'));
    const action = '[data-testid="participation-exclude-seller"]';
    await waitFor(() => {
      const button = document.querySelector<HTMLButtonElement>(action);
      return !!button && !button.disabled;
    });
    await click(q(document, action));
    const confirmation = q(document, '[data-testid="participation-exclude-confirmation"]');
    assert.match(confirmation.textContent ?? "", /Seller A/);
    assert.equal(writes, 0);
    await click(q(confirmation, "button:last-child"));
    await waitFor(() => writes === 1 && summaries >= 2 && pages >= 2
      && !document.querySelector(action));
    assert.equal(writes, 1);
    await waitFor(() => !!document.querySelector('[data-testid="participation-seller-list"]')?.textContent?.includes("Seller A"));
  } finally {
    await mounted.unmount();
  }
});

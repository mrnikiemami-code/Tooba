/**
 * S11 F03-FINAL — the four remaining business-partner invariants.
 *
 * 1. Operational mode is explicit and fails closed: the sample directory (and its sample-labels
 *    fallback) is never consulted while the server transport is loading or unreachable.
 * 2. Every distinct selected partner GUID is resolved, in API batches of at most 20 — never
 *    truncated to the first page.
 * 3. A partner already selected in another row of the same plan is excluded from this row's picker.
 * 4. An invalid/inactive/unavailable partner is reported explicitly (localized), never silently
 *    dropped, and never replaced by a stale label from a prior request.
 */
import assert from "node:assert/strict";
import test from "node:test";

import { configureApprovedCatalog } from "./catalog.ts";
import { partnerLabel } from "./preview-funding-labels.ts";
import { currentPartnerSnapshot, partnerResolveBatches } from "../api/partner-reference-api.ts";
import { previewFundingContextOf, previewPartnerIdsExcept, previewValidateFundingPlan, type PreviewFundingAllocationV2, type PreviewFundingPlanV2 } from "./preview-funding-model.ts";
import { partnerReferenceMessagesFor } from "../../../lib/i18n/partner-reference-messages.ts";

const PARTNER_A = "01a030d1-40cb-7000-8abe-6d3173995a01";
const PARTNER_B = "01a030d1-40cb-7000-8abe-6d3173995b02";
const guid = (n: number) => "01a030d1-40cb-7000-8abe-6d3173" + String(900000 + n).slice(-6);

function row(id: string, partyType: "partner" | "platform" | "seller", partyId: string | null): PreviewFundingAllocationV2 {
  return { id, partyType, partyId, shareBps: null, shareRaw: null };
}

/* 1 — operational mode fails closed, no sample fallback */
test("explicit operational scope rejects a known design sample before the catalog is initialized", () => {
  configureApprovedCatalog({ operational: false, giftSelectionAdapter: undefined });
  const messages = { fundingIssueUnknownParty: "unknown party" } as never;
  assert.equal(partnerLabel("partner-alpha", {} as never, messages, {}, true), "unknown party");
  const context = previewFundingContextOf("marketplace-platform", null, false, true);
  const makePlan = (partyId: string): PreviewFundingPlanV2 => ({
    version: 2, mode: "partner",
    allocations: [{ ...row("r1", "partner", partyId), shareBps: 10_000, shareRaw: "100" }],
  });
  assert.ok(previewValidateFundingPlan(makePlan("partner-alpha"), context).issues.some(issue => issue.code === "funding-unknown-party"));
  assert.equal(previewValidateFundingPlan(makePlan(PARTNER_A), context).ok, true);
});

test("partnerLabel still resolves the sample directory in the design preview", () => {
  configureApprovedCatalog({ operational: false, giftSelectionAdapter: undefined });
  const messages = { fundingIssueUnknownParty: "unknown party" } as never;
  const registry = { locale: { languageId: "lang-en", language: "en" }, languages: [] } as never;
  // partner-alpha is a real design sample; the preview path resolves it, the operational path does not.
  assert.notEqual(partnerLabel("partner-alpha", registry, messages, {}, false), "unknown party");
});

/* 2 — resolve every distinct id in batches of at most 20 */
test("partnerResolveBatches splits all ids into API pages of at most 20", () => {
  assert.deepEqual(partnerResolveBatches([]), []);
  assert.equal(partnerResolveBatches([PARTNER_A]).length, 1);
  const twenty = Array.from({ length: 20 }, (_, i) => guid(i));
  assert.equal(partnerResolveBatches(twenty).length, 1);
  const fortyFive = Array.from({ length: 45 }, (_, i) => guid(i));
  const batches = partnerResolveBatches(fortyFive);
  assert.equal(batches.length, 3, "45 ids must need 3 requests, not 1 truncated page");
  assert.equal(batches.flat().length, 45, "every id is present — nothing is dropped");
  assert.ok(batches.every(batch => batch.length <= 20), "no batch exceeds the endpoint cap");
});

/* 3 — exclude already-selected partners, keep the current row's own value */
test("previewPartnerIdsExcept excludes other rows but never the current row", () => {
  const allocations = [row("r1", "partner", PARTNER_A), row("r2", "partner", PARTNER_B), row("r3", "platform", "platform")];
  const usedForR1 = previewPartnerIdsExcept(allocations, "r1");
  assert.deepEqual([...usedForR1], [PARTNER_B], "r1 must exclude r2's partner, and see neither itself nor the platform row");
  const usedForR2 = previewPartnerIdsExcept(allocations, "r2");
  assert.deepEqual([...usedForR2], [PARTNER_A]);
  // A new partner row excludes both existing partners.
  assert.deepEqual([...previewPartnerIdsExcept(allocations, "r4")].sort(), [PARTNER_A, PARTNER_B].sort());
});

/* 4 — explicit localized invalid/unavailable copy exists in every supported culture */
test("invalid and unavailable partner feedback is localized for fa/en/ru", () => {
  for (const culture of ["fa-IR", "en-US", "ru-RU"]) {
    const copy = partnerReferenceMessagesFor(culture);
    assert.equal(typeof copy.partnerInvalid, "string");
    assert.ok(copy.partnerInvalid.trim().length > 0, `${culture} partnerInvalid`);
    assert.equal(typeof copy.partnerUnavailable, "string");
    assert.ok(copy.partnerUnavailable.trim().length > 0, `${culture} partnerUnavailable`);
    // The two messages must be distinct — "invalid" is not conflated with "unavailable".
    assert.notEqual(copy.partnerInvalid, copy.partnerUnavailable);
  }
});

/* Actor and query identity are checked during render, before a new request effect can run. */
test("partner snapshots never expose labels or rows from an earlier transport or query", () => {
  const requestA = async () => new Response(null);
  const requestB = async () => new Response(null);
  const snapshot = { request: requestA, key: PARTNER_A, value: { [PARTNER_A]: "old label" } };
  assert.equal(currentPartnerSnapshot(snapshot, requestA, PARTNER_A)?.[PARTNER_A], "old label");
  assert.equal(currentPartnerSnapshot(snapshot, requestB, PARTNER_A), undefined);
  assert.equal(currentPartnerSnapshot(snapshot, requestA, PARTNER_B), undefined);
  assert.equal(currentPartnerSnapshot(snapshot, null, PARTNER_A), undefined);
});

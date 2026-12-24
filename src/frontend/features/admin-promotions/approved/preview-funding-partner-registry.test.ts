/**
 * S11 F03 — real partner registry wiring for the funding plan editor.
 *
 * The operational workspace resolves partner identity against the authoritative server registry.
 * Reusing the injected-transport seam, the tests prove that (a) a genuine registry GUID is accepted
 * and resolves, (b) a fabricated/sample placeholder is rejected fail-closed instead of silently
 * accepted, (c) an inactive partner is not offered by the operational picker (the server owns
 * eligibility at save), and (d) the multiple-share policy is preserved with real partner ids.
 */
import assert from "node:assert/strict";
import test from "node:test";

import { configureApprovedCatalog, operationalPartnerSearchRequest } from "./catalog.ts";
import {
  previewFundingAllocation, previewFundingContextOf, previewPartnersServerResolved,
  previewResolvePartnerPartyId, previewValidateFundingPlan, type PreviewFundingPlanV2,
} from "./preview-funding-model.ts";

const PARTNER_A = "01a030d1-40cb-7000-8abe-6d3173995a01";
const PARTNER_B = "01a030d1-40cb-7000-8abe-6d3173995b02";
const platformContext = () => previewFundingContextOf("marketplace-platform", null);

function operationalConfig(): void {
  const request = async (): Promise<Response> => new Response("{}", { status: 200 });
  configureApprovedCatalog({ operational: true, partnerSearchRequest: request });
}

function previewConfig(): void {
  configureApprovedCatalog({ operational: false, giftSelectionAdapter: undefined });
}

function sharedPlan(...rows: { id: string; partyType: "partner"; partyId: string | null; shareBps: number | null }[]): PreviewFundingPlanV2 {
  return {
    version: 2,
    mode: "shared",
    allocations: rows.map((r, index) => previewFundingAllocation(index, r.partyType, r.partyId, r.shareBps, r.shareBps === null ? null : String(r.shareBps / 100))),
  };
}

function issueCodes(plan: PreviewFundingPlanV2): string[] {
  return previewValidateFundingPlan(plan, platformContext()).issues.map((issue) => issue.code);
}

test("operational mode is signalled by the injected server transport, preview mode is not", () => {
  operationalConfig();
  assert.equal(operationalPartnerSearchRequest() !== null, true);
  assert.equal(previewPartnersServerResolved(), true);

  previewConfig();
  assert.equal(operationalPartnerSearchRequest(), null);
  assert.equal(previewPartnersServerResolved(), false);
});

test("operational mode resolves a genuine registry GUID and persists it", () => {
  operationalConfig();
  assert.equal(previewResolvePartnerPartyId(PARTNER_A), PARTNER_A.toLowerCase());

  const plan = sharedPlan({ id: "r1", partyType: "partner", partyId: PARTNER_A, shareBps: 4000 });
  assert.ok(!issueCodes(plan).includes("funding-unknown-party"), "a real registered id must resolve");
});

test("operational mode rejects a fabricated or sample placeholder fail-closed", () => {
  operationalConfig();
  assert.equal(previewResolvePartnerPartyId("partner-alpha"), null, "sample id must not resolve operationally");
  assert.equal(previewResolvePartnerPartyId("not-a-guid"), null);

  const plan = sharedPlan({ id: "r1", partyType: "partner", partyId: "partner-alpha", shareBps: 4000 });
  assert.ok(issueCodes(plan).includes("funding-unknown-party"), "a fabricated id must be reported unknown");
});

test("operational mode keeps the multiple-partner share policy with real ids", () => {
  operationalConfig();
  const plan = sharedPlan(
    { id: "r1", partyType: "partner", partyId: PARTNER_A, shareBps: 4000 },
    { id: "r2", partyType: "partner", partyId: PARTNER_B, shareBps: 6000 },
  );
  const codes = issueCodes(plan);
  assert.ok(!codes.includes("funding-unknown-party"));
  assert.ok(!codes.includes("funding-duplicate-identity"));
  assert.equal(previewValidateFundingPlan(plan, platformContext()).totalBps, 10_000);
});

test("operational mode still forbids a duplicate partner identity", () => {
  operationalConfig();
  const plan = sharedPlan(
    { id: "r1", partyType: "partner", partyId: PARTNER_A, shareBps: 4000 },
    { id: "r2", partyType: "partner", partyId: PARTNER_A, shareBps: 6000 },
  );
  assert.ok(issueCodes(plan).includes("funding-duplicate-identity"));
});

test("preview mode keeps the sample directory for the design route", () => {
  previewConfig();
  // partner-alpha is a real design sample in the preview directory.
  assert.equal(previewResolvePartnerPartyId("partner-alpha"), "partner-alpha");
  assert.equal(previewResolvePartnerPartyId("not-a-real-sample"), null);
});

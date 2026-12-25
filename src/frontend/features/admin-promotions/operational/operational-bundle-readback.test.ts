import assert from "node:assert/strict";
import { test } from "node:test";
import { matchesOperationalBundleReadback } from "./operational-bundle-readback.ts";
import type { CampaignContractDocument, CampaignContractSetPriceTargetInput } from "../api/campaign-contract-api.ts";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";

const bundleId = "11111111-1111-4111-8111-111111111111";
const target = (revision: number, price = 1200): CampaignContractSetPriceTargetInput => ({
  targetKind: "bundle", offerId: null, bundleId, bundleRevision: revision,
  targetId: revision === 1 ? "22222222-2222-4222-8222-222222222222" : "33333333-3333-4333-8333-333333333333",
  specialPriceMinor: price, currency: "USD",
});
const campaign = (...revisions: number[]) => ({
  rules: [{ itemScope: { mode: "direct", bundleRevisions: revisions.map(bundleRevision => ({ bundleId, bundleRevision })) } }],
}) as unknown as PreviewCampaign;
const document = (rows: CampaignContractSetPriceTargetInput[], binding: string | null = "a".repeat(64)) => ({
  currency: "USD", benefits: [{ benefitId: "benefit", setPriceScopeMode: "items", setPriceTargets: rows, setPriceScopeBinding: binding }],
}) as unknown as CampaignContractDocument;

test("R04-02: independently read exact bundle revisions, row IDs, price and binding", () => {
  const submitted = document([target(1), target(2)], null);
  assert.equal(matchesOperationalBundleReadback(campaign(1, 2), submitted, campaign(2, 1), document([target(2), target(1)])), true);
  assert.equal(matchesOperationalBundleReadback(campaign(1, 2), submitted, campaign(1, 3), document([target(1), target(2)])), false);
  assert.equal(matchesOperationalBundleReadback(campaign(1, 2), submitted, campaign(1, 2), document([target(1, 1201), target(2)])), false);
  assert.equal(matchesOperationalBundleReadback(campaign(1, 2), submitted, campaign(1, 2), document([target(1), target(2)], null)), false);
  assert.equal(matchesOperationalBundleReadback(campaign(1, 2), submitted, campaign(1, 2), document([target(1)])), false);
  assert.equal(matchesOperationalBundleReadback(campaign(1, 2), submitted, campaign(1, 2), document([{ ...target(1), targetId: target(2).targetId }, target(2)])), false);
  assert.equal(matchesOperationalBundleReadback(campaign(1, 2), submitted, null, null), false);
});

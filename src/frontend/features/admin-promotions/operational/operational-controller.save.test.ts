import assert from "node:assert/strict";
import test from "node:test";
import { saveOperationalCampaign } from "./operational-controller.ts";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";
import type { CampaignContractSnapshot } from "../api/campaign-contract-api.ts";
import { emptyContractBenefitBase } from "../api/contract-draft.ts";
import { assembleOperationalCampaign } from "./preview-campaign-assembler.ts";

const CAMPAIGN = "01a030d1-40cb-7000-8abe-6d3173995701";
const REVISION_ID = "01a030d1-40cb-7000-8abe-6d3173995702";

function contractBody(revision: number): CampaignContractSnapshot {
  return {
    campaignId: CAMPAIGN, sellerPartyId: null, name: "Draft campaign",
    effectiveFrom: "2026-12-21T10:00:00.000Z", effectiveTo: "2027-01-21T10:00:00.000Z",
    campaignRevision: revision, revisionId: REVISION_ID, revisionNumber: 1, contractVersion: 1,
    lifecycle: "draft", market: null, currency: "IRR", participationDeadline: null, termsFingerprint: null,
    createdAt: "2026-12-21T10:00:00.000Z", confirmedAt: null, publishedAt: null, activatedAt: null,
    endedAt: null, withdrawnAt: null, supersededAt: null, document: null,
    publishBlockers: [], activationBlockers: [], localizedNames: null, description: null,
    combinableWithCampaigns: false,
  };
}

// Records every transport call; the stale-draft guard must run before the first mutation.
function recordingTransport(snapshot: unknown, rejectWorkspace = false) {
  const calls: { method: string; path: string; body?: string }[] = [];
  const request = async (requestPath: string, init: RequestInit): Promise<Response> => {
    calls.push({ method: init.method ?? "GET", path: requestPath, body: typeof init.body === "string" ? init.body : undefined });
    if (rejectWorkspace && init.method === "PUT") return new Response(JSON.stringify({ errorCode: "promotion.authoring.revision_conflict" }), { status: 409 });
    return new Response(JSON.stringify(snapshot), { status: 200 });
  };
  const mutations = () => calls.filter(call => call.method !== "GET");
  return { request, calls, mutations };
}

const opened = (contract: CampaignContractSnapshot) => ({ contract, rules: [], customerSets: [], directMembers: new Map<string, string[]>() });

test("save fails closed when the supplied opened revision does not belong to the draft", async () => {
  // Draft was opened at revision 5, but the server has since advanced to 7.
  const transport = recordingTransport(contractBody(7));
  const campaign = { id: CAMPAIGN, version: 5 } as unknown as PreviewCampaign;
  const runtime = { owner: { kind: "platform" as const }, request: transport.request, locale: "fa" };

  const result = await saveOperationalCampaign(runtime, campaign, undefined, opened(contractBody(7)));

  assert.equal(result.campaign, null);
  assert.ok(result.issues.includes("contract.stale"), `issues: ${result.issues.join(",")}`);
  assert.deepEqual(transport.mutations(), [], "a stale draft must never mutate server state");
});

test("save rejects an unsupported owner change instead of silently dropping it", async () => {
  // Platform-owned record (contract.sellerPartyId === null); the draft tried to set a seller owner.
  const transport = recordingTransport(contractBody(5));
  const campaign = {
    id: CAMPAIGN, version: 5,
    ownerSellerId: "01a030d1-40cb-7000-8abe-6d3173995799",
  } as unknown as PreviewCampaign;
  const runtime = { owner: { kind: "platform" as const }, request: transport.request, locale: "fa" };

  const result = await saveOperationalCampaign(runtime, campaign, undefined, opened(contractBody(5)));

  assert.equal(result.campaign, null);
  assert.ok(result.issues.includes("campaign.owner-change-unsupported"), `issues: ${result.issues.join(",")}`);
  assert.deepEqual(transport.mutations(), [], "an unsupported owner change must never write");
});

test("server conflict receives only one atomic save, bound to the exact opened rule and campaign versions", async () => {
  const contract = contractBody(5);
  const benefitId = "01a030d1-40cb-7000-8abe-6d3173995710";
  contract.document = {
    currency: "IRR", participationDeadline: null,
    benefits: [{ ...emptyContractBenefitBase(benefitId), form: "single", family: "percentage_off", receiptMode: "once", percentageBps: 1000 }],
    fundingPlans: [{ planId: "01a030d1-40cb-7000-8abe-6d3173995711", planScope: "campaign_default", benefitId: null,
      mode: "platform", allocations: [{ allocationId: "01a030d1-40cb-7000-8abe-6d3173995712", partyType: "platform", partyId: null, shareBps: null }] }],
    limits: { budgetMode: "unlimited", budgetCapMinor: null, maxCampaignOrders: null, maxUsesPerCustomer: null,
      perCustomerPeriod: null, maxMonetaryPerOrderMinor: null, claimPolicy: "auto", couponCode: null, funderLimits: [] },
  };
  const rule = { promotionId: "01a030d1-40cb-7000-8abe-6d3173995713", versionId: "01a030d1-40cb-7000-8abe-6d3173995714",
    rootNodeId: "01a030d1-40cb-7000-8abe-6d3173995715", versionNumber: 1, revision: 3, name: "Rule", sellerPartyId: null,
    effectiveFrom: contract.effectiveFrom, effectiveTo: contract.effectiveTo, campaignId: CAMPAIGN };
  const { campaign } = assembleOperationalCampaign({
    commercial: { campaignId: CAMPAIGN, sellerPartyId: null, name: contract.name, effectiveFrom: contract.effectiveFrom,
      effectiveTo: contract.effectiveTo, revision: 5 }, contract, rules: [{ rule, tree: null }], customerTree: null,
  });
  campaign.rules![0]!.itemScope = { ...campaign.rules![0]!.itemScope!, mode: "all" };
  const transport = recordingTransport(contractBody(7), true);
  const result = await saveOperationalCampaign({ owner: { kind: "platform" }, request: transport.request, locale: "fa" },
    campaign, undefined, { ...opened(contract), rules: [rule] });
  assert.equal(result.campaign, null);
  assert.ok(result.issues.includes("promotion.authoring.revision_conflict"), result.issues.join(","));
  assert.equal(transport.calls.length, 1, "save cannot read a newer version to authorize the old edit");
  assert.equal(transport.calls[0].method, "PUT");
  assert.equal(transport.calls[0].path, "/v1/admin/promotion-campaigns/" + CAMPAIGN + "/contract/workspace");
  const body = JSON.parse(transport.calls[0].body!);
  assert.equal(body.expectedRevision, 5);
  assert.equal(body.openedRevisionId, REVISION_ID);
  assert.equal(body.rule.promotionId, rule.promotionId);
  assert.equal(body.rule.versionId, rule.versionId);
  assert.equal(body.rule.expectedVersionRevision, 3);
});

import assert from "node:assert/strict";
import test from "node:test";
import { saveOperationalCampaign } from "./operational-controller.ts";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";
import type { CampaignContractSnapshot } from "../api/campaign-contract-api.ts";
import { emptyContractBenefitBase } from "../api/contract-draft.ts";
import { assembleOperationalCampaign } from "./preview-campaign-assembler.ts";
import type { OperationalCustomerSelectionReference } from "../approved/preview-customer-selection-reference.ts";

const CAMPAIGN = "01a030d1-40cb-7000-8abe-6d3173995701";
const REVISION_ID = "01a030d1-40cb-7000-8abe-6d3173995702";
const id = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, "0")}`;

function contractBody(revision: number): CampaignContractSnapshot {
  return {
    campaignId: CAMPAIGN, sellerPartyId: null, name: "Draft campaign",
    effectiveFrom: "2026-12-21T10:00:00.000Z", effectiveTo: "2027-01-21T10:00:00.000Z",
    campaignRevision: revision, revisionId: REVISION_ID, revisionNumber: 1, contractVersion: 1,
    lifecycle: "draft", market: null, currency: "IRR", participationDeadline: null, termsFingerprint: null,
    createdAt: "2026-12-21T10:00:00.000Z", confirmedAt: null, publishedAt: null, activatedAt: null,
    endedAt: null, withdrawnAt: null, supersededAt: null, document: null,
    publishBlockers: [], activationBlockers: [], localizedNames: { "lang-en": "Draft campaign" }, description: null,
    combinableWithCampaigns: false,
  };
}

// Records every transport call; the stale-draft guard must run before the first mutation.
function recordingTransport(snapshot: unknown, rejectWorkspace = false, preview?: { matchingCount: number; fingerprint: string }) {
  const calls: { method: string; path: string; body?: string }[] = [];
  const request = async (requestPath: string, init: RequestInit): Promise<Response> => {
    calls.push({ method: init.method ?? "GET", path: requestPath, body: typeof init.body === "string" ? init.body : undefined });
    if (preview && requestPath.endsWith("/matching/preview")) {
      return new Response(JSON.stringify(preview), { status: 200 });
    }
    if (rejectWorkspace && init.method === "PUT") return new Response(JSON.stringify({ errorCode: "promotion.authoring.revision_conflict" }), { status: 409 });
    return new Response(JSON.stringify(snapshot), { status: 200 });
  };
  const mutations = () => calls.filter(call => call.method !== "GET");
  return { request, calls, mutations };
}

const opened = (contract: CampaignContractSnapshot) => ({
  contract, rules: [], customerSets: [], actorKey: "actor:default", ownerKey: "platform",
});

function savableCampaign() {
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
  return { contract, rule, campaign };
}

function hydratedReference(
  criterionId: string,
  side: "include" | "exclude",
  selectionSetId: string | null,
  setRevision: number,
  memberCount: number,
  staged?: OperationalCustomerSelectionReference["staged"],
): OperationalCustomerSelectionReference {
  const intentionallyEmpty = memberCount === 0;
  return {
    kind: "operationalSelection", campaignId: CAMPAIGN, campaignRevision: 5,
    actorKey: "actor:default", ownerKey: "platform", side, criterionId,
    selectionSetId, setRevision, memberCount,
    loadState: intentionallyEmpty ? "loaded" : "unloaded", intentionallyEmpty,
    ...(staged ? { staged } : {}),
  };
}

function directTarget(
  include: { criterionId: string; value: unknown },
  exclude?: { criterionId: string; value: unknown },
): NonNullable<PreviewCampaign["targetCustomers"]> {
  return {
    mode: "selected",
    include: { id: id(100), combinator: "and", not: false,
      rules: [{ id: include.criterionId, field: "customerPartyId", operator: "in", value: include.value }] },
    exclude: { id: id(101), combinator: "or", not: false,
      rules: exclude ? [{ id: exclude.criterionId, field: "customerPartyId", operator: "in", value: exclude.value }] : [] },
  };
}

function openedSave(
  contract: CampaignContractSnapshot,
  rule: ReturnType<typeof savableCampaign>["rule"],
  customerSets: readonly {
    side: "include" | "exclude"; criterionId: string; selectionSetId: string | null;
    setRevision: number; memberCount: number;
  }[],
) {
  return { contract, rules: [rule], customerSets, actorKey: "actor:default", ownerKey: "platform" };
}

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
  const { contract, rule, campaign } = savableCampaign();
  const transport = recordingTransport(contractBody(7), true);
  const result = await saveOperationalCampaign({ owner: { kind: "platform" }, request: transport.request, locale: "fa" },
    campaign, undefined, openedSave(contract, rule, []));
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

test("unrelated save preserves large include and exclude references without fetching members", async () => {
  const { contract, rule, campaign } = savableCampaign();
  const includeCriterion = id(31);
  const excludeCriterion = id(32);
  campaign.targetCustomers = directTarget(
    { criterionId: includeCriterion, value: hydratedReference(includeCriterion, "include", id(301), 2, 500_000) },
    { criterionId: excludeCriterion, value: hydratedReference(excludeCriterion, "exclude", id(302), 3, 250_000) },
  );
  const customerSets = [
    { side: "include" as const, criterionId: includeCriterion, selectionSetId: id(301), setRevision: 2, memberCount: 500_000 },
    { side: "exclude" as const, criterionId: excludeCriterion, selectionSetId: id(302), setRevision: 3, memberCount: 250_000 },
  ];
  const transport = recordingTransport(contract, true);
  const result = await saveOperationalCampaign({ owner: { kind: "platform" }, request: transport.request, locale: "fa" },
    campaign, undefined, openedSave(contract, rule, customerSets));
  assert.equal(result.campaign, null);
  assert.ok(result.issues.includes("promotion.authoring.revision_conflict"), result.issues.join(","));
  assert.equal(transport.calls.length, 1, "unchanged references must not trigger preview or member reads");
  assert.equal(transport.calls[0].method, "PUT");
  const body = JSON.parse(transport.calls[0].body!);
  assert.deepEqual(body.openedCustomerSets, customerSets);
  assert.deepEqual(body.customerSelections, [
    { criterionId: includeCriterion, side: "include", preserve: true, customerIds: [] },
    { criterionId: excludeCriterion, side: "exclude", preserve: true, customerIds: [] },
  ]);
});

test("staged edit and explicit criterion deletion travel in the same atomic workspace payload", async () => {
  const { contract, rule, campaign } = savableCampaign();
  const includeCriterion = id(33);
  const deletedCriterion = id(34);
  const includeSetId = id(303);
  const deletedSetId = id(304);
  campaign.targetCustomers = directTarget({
    criterionId: includeCriterion,
    value: hydratedReference(includeCriterion, "include", includeSetId, 4, 500_000, {
      clear: false, add: [id(35)], remove: [id(36)], effectiveCount: 500_000,
    }),
  });
  const customerSets = [
    { side: "include" as const, criterionId: includeCriterion, selectionSetId: includeSetId, setRevision: 4, memberCount: 500_000 },
    { side: "exclude" as const, criterionId: deletedCriterion, selectionSetId: deletedSetId, setRevision: 2, memberCount: 5 },
  ];
  const transport = recordingTransport(contract, true);
  const result = await saveOperationalCampaign({ owner: { kind: "platform" }, request: transport.request, locale: "fa" },
    campaign, undefined, openedSave(contract, rule, customerSets));
  assert.equal(result.campaign, null);
  assert.ok(result.issues.includes("promotion.authoring.revision_conflict"), result.issues.join(","));
  assert.equal(transport.calls.length, 1);
  const body = JSON.parse(transport.calls[0].body!);
  assert.deepEqual(body.openedCustomerSets, customerSets);
  assert.deepEqual(body.customerSelections, [{
    criterionId: includeCriterion, side: "include", preserve: false, customerIds: [],
    staged: { clear: false, add: [id(35)], remove: [id(36)] },
  }]);
  assert.deepEqual(
    body.customerTree.nodes.filter((node: { kind: string }) => node.kind === "direct_customer").map((node: { id: string }) => node.id),
    [includeCriterion],
  );
});

test("same-count matching fingerprint change rejects before any workspace write", async () => {
  const { contract, rule, campaign } = savableCampaign();
  const includeCriterion = id(37);
  const includeSetId = id(307);
  campaign.targetCustomers = directTarget({
    criterionId: includeCriterion,
    value: hydratedReference(includeCriterion, "include", includeSetId, 2, 12, {
      clear: false, add: [], remove: [], effectiveCount: 12,
      matching: { filterSnapshot: { search: "sample", filters: {} }, expectedMatchingCount: 12, fingerprint: "A".repeat(64) },
    }),
  });
  const customerSets = [
    { side: "include" as const, criterionId: includeCriterion, selectionSetId: includeSetId, setRevision: 2, memberCount: 12 },
  ];
  const transport = recordingTransport(contract, true, { matchingCount: 12, fingerprint: "B".repeat(64) });
  const result = await saveOperationalCampaign({ owner: { kind: "platform" }, request: transport.request, locale: "fa" },
    campaign, undefined, openedSave(contract, rule, customerSets));
  assert.equal(result.campaign, null);
  assert.ok(result.issues.includes("customer.matching-changed"), result.issues.join(","));
  assert.equal(transport.calls.length, 1);
  assert.equal(transport.calls[0].method, "POST");
  assert.ok(transport.calls[0].path.endsWith("/matching/preview"));
  assert.equal(transport.calls.filter(call => call.method === "PUT").length, 0);
});

test("confirmed matching selection keeps the original fingerprint case and page size 20 in the save payload", async () => {
  const { contract, rule, campaign } = savableCampaign();
  const includeCriterion = id(38);
  const includeSetId = id(308);
  const fingerprint = "A".repeat(64);
  campaign.targetCustomers = directTarget({
    criterionId: includeCriterion,
    value: hydratedReference(includeCriterion, "include", includeSetId, 2, 12, {
      clear: false, add: [], remove: [], effectiveCount: 12,
      matching: { filterSnapshot: { search: "sample", filters: {} }, expectedMatchingCount: 12, fingerprint },
    }),
  });
  const customerSets = [
    { side: "include" as const, criterionId: includeCriterion, selectionSetId: includeSetId, setRevision: 2, memberCount: 12 },
  ];
  const transport = recordingTransport(contract, true, { matchingCount: 12, fingerprint });
  const result = await saveOperationalCampaign({ owner: { kind: "platform" }, request: transport.request, locale: "fa" },
    campaign, undefined, openedSave(contract, rule, customerSets));
  assert.equal(result.campaign, null);
  assert.ok(result.issues.includes("promotion.authoring.revision_conflict"), result.issues.join(","));
  assert.equal(transport.calls.length, 2);
  assert.equal(transport.calls[0].method, "POST");
  assert.ok(transport.calls[0].path.endsWith("/matching/preview"));
  const previewRequest = JSON.parse(transport.calls[0].body!);
  assert.deepEqual(previewRequest, { page: 1, pageSize: 20, search: "sample", sort: [], filters: [] });
  assert.equal(transport.calls[1].method, "PUT");
  const body = JSON.parse(transport.calls[1].body!);
  assert.deepEqual(body.customerSelections, [{
    criterionId: includeCriterion, side: "include", preserve: false, customerIds: [],
    staged: {
      clear: false, add: [], remove: [],
      matching: {
        query: { page: 1, pageSize: 20, search: "sample", sort: [], filters: [] },
        expectedMatchingCount: 12,
        fingerprint,
      },
    },
  }]);
});

test("stale actor or opened revision references reject before any transport request", async () => {
  for (const mutation of ["actor", "revision"] as const) {
    const { contract, rule, campaign } = savableCampaign();
    const includeCriterion = id(39);
    const includeSetId = id(309);
    const reference = hydratedReference(includeCriterion, "include", includeSetId, 2, 5);
    if (mutation === "actor") reference.actorKey = "actor:other";
    else reference.campaignRevision = 4;
    campaign.targetCustomers = directTarget({ criterionId: includeCriterion, value: reference });
    const customerSets = [
      { side: "include" as const, criterionId: includeCriterion, selectionSetId: includeSetId, setRevision: 2, memberCount: 5 },
    ];
    const transport = recordingTransport(contract, true);
    const result = await saveOperationalCampaign({ owner: { kind: "platform" }, request: transport.request, locale: "fa" },
      campaign, undefined, openedSave(contract, rule, customerSets));
    assert.equal(result.campaign, null);
    assert.ok(result.issues.includes("customer.reference-stale"), `${mutation}: ${result.issues.join(",")}`);
    assert.equal(transport.calls.length, 0, `${mutation} reference must not reach transport`);
  }
});

/**
 * F05: authorized review/confirmation is wired through the real server contract, not simulated.
 * A draft campaign is confirmed via the versioned transition endpoint (draft → confirmed); the request
 * carries the live revisionId and campaignRevision read from the server, not client-invented values.
 * Still-gated transitions (publish/activation) are never performed, and invalid transitions are blocked
 * by the contract client without touching the Host.
 */
import assert from "node:assert/strict";
import { test } from "node:test";
import type { CampaignCustomerCommitted } from "../api/campaign-customer-selection-api.ts";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";
import { confirmOperationalCampaign } from "./operational-controller.ts";

const CAMPAIGN = "10000000-0000-0000-0000-000000000011";
const SELLER = "10000000-0000-0000-0000-000000000012";
const REVISION = "10000000-0000-0000-0000-000000000013";
const BENEFIT = "10000000-0000-0000-0000-000000000014";
const PLAN = "10000000-0000-0000-0000-000000000015";
const ALLOC = "10000000-0000-0000-0000-000000000016";
const TRANSITION = "10000000-0000-0000-0000-000000000017";

type Sample = { method: string | undefined; path: string; body: string | null };

function benefit() {
  return {
    benefitId: BENEFIT, form: "single", family: "percentage_off", tierBasis: null, tierMode: null,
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

/**
 * A faithful in-memory Host: it serves every read the controller performs (commercial campaign,
 * contract, rules, customer tree, references) and only advances lifecycle on a real transition POST.
 */
function host(lifecycle: { value: string }) {
  const calls: Sample[] = [];
  const revision = { value: 2 };
  const respond = (data: unknown, status = 200) => new Response(JSON.stringify(data), { status });
  const handle = (method: string | undefined, path: string, body: string | null): Response => {
    calls.push({ method, path, body });
    const contract = /\/promotion-campaigns\/([0-9a-f-]+)\/contract(\/transitions)?$/.exec(path);
    if (contract && contract[2]) {
      // Only the real transition endpoint mutates lifecycle, and only draft → confirmed.
      const input = JSON.parse(body ?? "{}");
      if (lifecycle.value !== "draft" || input.nextStatus !== "confirmed" || input.revisionId !== REVISION
          || input.expectedRevision !== revision.value) return respond({ errorCode: "promotion.authoring.illegal_transition" }, 409);
      lifecycle.value = "confirmed";
      revision.value += 1;
      return respond({ transitionId: TRANSITION, snapshot: snapshot("confirmed", revision.value) });
    }
    if (contract && !contract[2] && (method === "GET" || method === undefined)) {
      return respond(snapshot(lifecycle.value, revision.value));
    }
    if (/\/customer-targeting\/tree$/.test(path)) return respond(treeDefinition());
    const rule = /\/promotion-campaigns\/[0-9a-f-]+\/rules\?/.test(path);
    if (rule) return respond({ rows: [], totalCount: 0, campaignRevision: revision.value });
    // Single commercial campaign draft (contract read strips the /customer-targeting suffix).
    if (new RegExp("/promotion-campaigns/" + CAMPAIGN + "$").test(path) && (method === "GET" || method === undefined)) {
      // Platform-owner scope: the commercial draft carries no seller party (matches the authorized route).
      return respond({ campaignId: CAMPAIGN, sellerPartyId: null, name: "Campaign",
        effectiveFrom: "2026-01-01T00:00:00Z", effectiveTo: null, revision: revision.value });
    }
    // Collection list.
    if (/\/promotion-campaigns\/?$/.test(path) && (method === "GET" || method === undefined)) {
      return respond({ rows: [], totalCount: 0, page: 1, pageSize: 20 });
    }
    if (/\/reference/.test(path)) return respond({ rows: [], totalCount: 0, page: 1, pageSize: 20 });
    return respond({ errorCode: "unexpected" }, 500);
  };
  return {
    calls,
    request: async (path: string, init: RequestInit) => {
      let text: string | null = null;
      if (typeof init.body === "string") text = init.body;
      return handle(init.method, path, text);
    },
  };
}

function snapshot(lifecycle: string, campaignRevision: number) {
  return {
    campaignId: CAMPAIGN, sellerPartyId: SELLER, name: "Campaign", effectiveFrom: "2026-01-01T00:00:00Z",
    effectiveTo: null, campaignRevision, revisionId: REVISION, revisionNumber: 1, contractVersion: 1,
    lifecycle, market: null, currency: "IRR", participationDeadline: null,
    termsFingerprint: "a".repeat(64), createdAt: "2026-01-01T00:00:00Z",
    confirmedAt: lifecycle === "confirmed" ? "2026-01-01T00:05:00Z" : null,
    publishedAt: null, activatedAt: null, endedAt: null, withdrawnAt: null, supersededAt: null,
    document: {
      currency: "IRR", participationDeadline: null, benefits: [benefit()],
      fundingPlans: [{ planId: PLAN, planScope: "campaign_default", benefitId: null, mode: "platform",
        allocations: [{ allocationId: ALLOC, partyType: "platform", partyId: null, shareBps: null }] }],
      limits: { budgetMode: "limited", budgetCapMinor: 1_000_000, maxCampaignOrders: 100, maxUsesPerCustomer: 2,
        perCustomerPeriod: "campaign", maxMonetaryPerOrderMinor: 500_000, claimPolicy: "auto",
        couponCode: null, funderLimits: [] },
    },
    publishBlockers: [], activationBlockers: [], localizedNames: null, description: null,
    combinableWithCampaigns: false,
  };
}

function treeDefinition() {
  const includeRoot = "20000000-0000-0000-0000-000000000001";
  const excludeRoot = "20000000-0000-0000-0000-000000000002";
  return {
    mode: "all",
    campaignRevision: 2,
    definition: {
      mode: "all",
      nodes: [
        { id: includeRoot, parentId: null, side: "include", sortOrder: 0, kind: "group", operator: "all" },
        { id: excludeRoot, parentId: null, side: "exclude", sortOrder: 0, kind: "group", operator: "any" },
      ],
    },
  };
}

function runtime(hosted: ReturnType<typeof host>) {
  return {
    owner: { kind: "platform" as const },
    request: hosted.request,
    locale: "fa-IR",
    edition: "marketplace-platform" as const,
  };
}

const committed = (): Map<string, CampaignCustomerCommitted> => new Map();

test("F05: confirmed draft is persisted through the real versioned transition, not simulated", async () => {
  void committed();
  const hosted = host({ value: "draft" });
  const campaign = { id: CAMPAIGN, version: 2 } as unknown as PreviewCampaign;
  const result = await confirmOperationalCampaign(runtime(hosted), campaign);

  const transition = hosted.calls.find(call => call.method === "POST" && /\/transitions$/.test(call.path));
  assert.ok(transition, `no transition POST sent: ${JSON.stringify(hosted.calls.map(c => c.path))}`);
  assert.equal(transition!.path, "/v1/admin/promotion-campaigns/" + CAMPAIGN + "/contract/transitions");
  assert.deepEqual(JSON.parse(transition!.body!), {
    expectedRevision: 2, revisionId: REVISION, nextStatus: "confirmed", reason: null,
  });
  // The transition request is bound to the live server revisionId/campaignRevision, not client values.
  assert.ok(result.campaign, `confirmation failed: ${JSON.stringify(result.issues)}`);
  assert.equal(result.campaign!.status, "scheduled", "confirmed maps to scheduled, not active/published");
  // No publish/activation transition was ever attempted.
  assert.equal(hosted.calls.some(call => call.method === "POST" && /nextStatus/.test(call.body ?? "")
    && !/"confirmed"/.test(call.body ?? "")), false);
});

test("F05: a non-draft campaign cannot be confirmed (blocked before any transition)", async () => {
  const hosted = host({ value: "confirmed" });
  const campaign = { id: CAMPAIGN, version: 2 } as unknown as PreviewCampaign;
  const result = await confirmOperationalCampaign(runtime(hosted), campaign);
  assert.equal(result.campaign, null);
  assert.ok(result.issues.includes("contract.not-draft"), JSON.stringify(result.issues));
  assert.equal(hosted.calls.some(call => call.method === "POST" && /\/transitions$/.test(call.path)), false);
});

test("F05: a stale draft revision is rejected before the transition (no overwrite of newer server state)", async () => {
  const hosted = host({ value: "draft" });
  const staleCampaign = { id: CAMPAIGN, version: 1 } as unknown as PreviewCampaign;
  const result = await confirmOperationalCampaign(runtime(hosted), staleCampaign);
  assert.equal(result.campaign, null);
  assert.ok(result.issues.includes("contract.stale"), JSON.stringify(result.issues));
  assert.equal(hosted.calls.some(call => call.method === "POST" && /\/transitions$/.test(call.path)), false);
});

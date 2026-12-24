import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";
import { saveOperationalCampaign } from "./operational-controller.ts";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";

const CAMPAIGN = "01a030d1-40cb-7000-8abe-6d3173995701";
const REVISION_ID = "01a030d1-40cb-7000-8abe-6d3173995702";

function contractBody(revision: number) {
  return {
    campaignId: CAMPAIGN, sellerPartyId: null, name: "Draft campaign",
    effectiveFrom: "2026-12-21T10:00:00.000Z", effectiveTo: null,
    campaignRevision: revision, revisionId: REVISION_ID, revisionNumber: 1, contractVersion: 1,
    lifecycle: "draft", market: null, currency: "IRR", participationDeadline: null, termsFingerprint: null,
    createdAt: "2026-12-21T10:00:00.000Z", confirmedAt: null, publishedAt: null, activatedAt: null,
    endedAt: null, withdrawnAt: null, supersededAt: null, document: null,
    publishBlockers: [], activationBlockers: [], localizedNames: null, description: null,
    combinableWithCampaigns: false,
  };
}

// Records every transport call; the stale-draft guard must run before the first mutation.
function recordingTransport(snapshot: unknown) {
  const calls: { method: string; path: string }[] = [];
  const request = async (requestPath: string, init: RequestInit): Promise<Response> => {
    calls.push({ method: init.method ?? "GET", path: requestPath });
    return new Response(JSON.stringify(snapshot), { status: 200 });
  };
  const mutations = () => calls.filter(call => call.method !== "GET");
  return { request, calls, mutations };
}

test("save fails closed on a stale opened revision before any write", async () => {
  // Draft was opened at revision 5, but the server has since advanced to 7.
  const transport = recordingTransport(contractBody(7));
  const campaign = { id: CAMPAIGN, version: 5 } as unknown as PreviewCampaign;
  const runtime = { owner: { kind: "platform" as const }, request: transport.request, locale: "fa" };

  const result = await saveOperationalCampaign(runtime, campaign, undefined);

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

  const result = await saveOperationalCampaign(runtime, campaign, undefined);

  assert.equal(result.campaign, null);
  assert.ok(result.issues.includes("campaign.owner-change-unsupported"), `issues: ${result.issues.join(",")}`);
  assert.deepEqual(transport.mutations(), [], "an unsupported owner change must never write");
});

test("save binds writes to the opened revision and never re-reads current server revisions", () => {
  const source = fs.readFileSync(
    path.join(path.dirname(fileURLToPath(import.meta.url)), "operational-controller.ts"), "utf8");

  // Every downstream write is anchored to the opened draft revision, not a fresh server read.
  assert.match(source, /const openedRevision = campaign\.version/);
  assert.match(source, /if \(contract\.campaignRevision !== openedRevision\)/);
  assert.doesNotMatch(source, /freshContract/, "must not re-read current server revision before save");
  assert.doesNotMatch(source, /expectedRevision: freshContract\.campaignRevision/);

  // All mapping/preflight is staged before the first write so a later mapping failure cannot
  // follow an already-committed customer/rule change.
  const preflight = source.indexOf("const rulePlan = await planRuleTrees");
  const firstWrite = source.indexOf("await treeApi.save(");
  assert.ok(preflight > 0 && firstWrite > 0 && preflight < firstWrite,
    "rule-tree preflight must precede the first commit step");
  assert.match(source, /campaignRevision = await commitRuleTrees/);
});

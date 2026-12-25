import assert from "node:assert/strict";
import { test } from "node:test";
import { CampaignCustomerApiError } from "./campaign-customer-selection-api.ts";
import { excludeCampaignParticipant, readCampaignParticipationRoster, readCampaignParticipationSummary } from "./campaign-participation-api.ts";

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
  assert.deepEqual(result, summary);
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
  assert.deepEqual(result, rosterPage);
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

import assert from "node:assert/strict";
import { test } from "node:test";
import { createPartnerReferenceApi, partnerReferenceLabel } from "./partner-reference-api.ts";
import { CampaignCustomerApiError } from "./campaign-customer-selection-api.ts";

const id = (n: number) => "10000000-0000-0000-0000-" + String(n).padStart(12, "0");
const row = (n: number, overrides: Record<string, unknown> = {}) => ({
  partyId: id(n), displayName: "Partner " + n, partyKind: "organization", partyStatus: "active",
  isEligible: true, code: "P-" + n, ...overrides,
});
const json = (data: unknown, status = 200) => new Response(JSON.stringify(data), { status });

test("partner reference search pages 20 at a time with encoded search and never shows raw ids", async () => {
  const calls: string[] = [];
  const api = createPartnerReferenceApi(async path => {
    calls.push(path);
    if (path.includes("search=")) {
      return json({ items: [row(3)], page: 1, pageSize: 20, totalCount: 1 });
    }
    const page = path.includes("page=2") ? 2 : 1;
    const items = Array.from({ length: 20 }, (_, i) => row((page - 1) * 20 + i + 1));
    return json({ items, page, pageSize: 20, totalCount: 41 });
  });
  const first = await api.search({ page: 1 });
  assert.equal(calls[0], "/v1/admin/partners/references?page=1&pageSize=20");
  assert.equal(first.items.length, 20);
  assert.equal(first.totalCount, 41);
  assert.equal(partnerReferenceLabel(first.items[0]), "P-1 — Partner 1");
  assert.ok(!partnerReferenceLabel(first.items[0]).includes(first.items[0].partyId));
  assert.equal(partnerReferenceLabel({ ...first.items[0], code: null }), "Partner 1");

  const second = await api.search({ page: 2 });
  assert.equal(calls[1], "/v1/admin/partners/references?page=2&pageSize=20");
  assert.equal(second.page, 2);
  assert.equal(second.items[19].partyId, id(40));

  const searched = await api.search({ search: "  Partner 3 ", page: 1 });
  assert.equal(calls[2], "/v1/admin/partners/references?page=1&pageSize=20&search=Partner%203");
  assert.equal(searched.items.length, 1);
});

test("partner reference resolve keeps a selection by includeId and fails closed on invalid facts", async () => {
  const calls: string[] = [];
  const api = createPartnerReferenceApi(async path => {
    calls.push(path);
    return json({ items: [row(5)], page: 1, pageSize: 20, totalCount: 1 });
  });
  const resolved = await api.resolve([id(5)]);
  assert.equal(calls[0], "/v1/admin/partners/references?page=1&pageSize=20&includeId=" + id(5));
  assert.equal(resolved[0].displayName, "Partner 5");

  await assert.rejects(api.resolve([id(5), id(5)]), RangeError);
  await assert.rejects(api.resolve(["not-a-guid"]), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);
  await assert.rejects(api.resolve(Array.from({ length: 21 }, (_, i) => id(i + 1))), RangeError);

  const foreign = createPartnerReferenceApi(async () =>
    json({ items: [row(6)], page: 1, pageSize: 20, totalCount: 1 }));
  await assert.rejects(foreign.resolve([id(5)]), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);

  const ineligible = createPartnerReferenceApi(async () =>
    json({ items: [row(5, { isEligible: false })], page: 1, pageSize: 20, totalCount: 1 }));
  await assert.rejects(ineligible.search({ page: 1 }), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);

  const oversized = createPartnerReferenceApi(async () =>
    json({ items: Array.from({ length: 21 }, (_, i) => row(i + 1)), page: 1, pageSize: 20, totalCount: 21 }));
  await assert.rejects(oversized.search({ page: 1 }), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);

  const wrongPage = createPartnerReferenceApi(async () =>
    json({ items: [row(1)], page: 3, pageSize: 20, totalCount: 50 }));
  await assert.rejects(wrongPage.search({ page: 1 }), (e: unknown) => e instanceof CampaignCustomerApiError && e.status === 0);
  await assert.rejects(wrongPage.search({ page: 0 }), RangeError);
  await assert.rejects(wrongPage.search({ search: "x".repeat(201), page: 1 }), RangeError);
});

test("partner reference errors surface the server status and error code", async () => {
  const denied = createPartnerReferenceApi(async () => json({ errorCode: "auth.denied" }, 403));
  await assert.rejects(denied.search({ page: 1 }), (e: unknown) =>
    e instanceof CampaignCustomerApiError && e.status === 403 && e.code === "auth.denied");
  const invalidRequest = createPartnerReferenceApi(async () => json({ errorCode: "party.reference.request_invalid" }, 400));
  await assert.rejects(invalidRequest.search({ page: 1 }), (e: unknown) =>
    e instanceof CampaignCustomerApiError && e.status === 400 && e.code === "party.reference.request_invalid");
});

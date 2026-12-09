import assert from "node:assert/strict";
import { test } from "node:test";
import { createCampaignAudienceReferenceApi } from "./campaign-audience-reference-api.ts";

const id = (n: number) => "10000000-0000-0000-0000-" + String(n).padStart(12, "0");
const row = { id: id(2), kind: 1, code: "GOLD", isActive: true, revision: 1,
  labels: [{ languageId: id(3), text: "Gold" }] };
test("uses exact owner routes, bounded pages and registry labels", async () => {
  const calls: { path: string; init: RequestInit }[] = [];
  const api = createCampaignAudienceReferenceApi({ campaignId: id(1), owner: { kind: "admin-seller", sellerPartyId: id(4) } },
    async (path, init) => {
      calls.push({ path, init });
      return new Response(JSON.stringify(init.method === "POST" ? [row] : { rows: [row], totalCount: 1, page: 1, pageSize: 20 }));
    }, id(3));
  assert.equal((await api.page("membership_level", 1)).rows[0].label, "Gold");
  assert.equal((await api.resolve("membership_level", [id(2)]))[0].id, id(2));
  assert.ok(calls[0].path.startsWith("/v1/admin/customer-audience/seller/" + id(4) + "/references/MembershipLevel?"));
  assert.match(calls[0].path, /pageSize=20/);
  assert.deepEqual(JSON.parse(String(calls[1].init.body)), { ids: [id(2)] });
  await assert.rejects(api.resolve("membership_level", Array.from({length: 201}, (_, i) => id(i + 100))));
  assert.equal(calls.length, 2);
});

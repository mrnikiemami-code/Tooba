/**
 * S11 F03 — real partner code/name display resolution.
 *
 * Subtask #11 requires a real partner's code and name (never a raw GUID) in the funding summary,
 * gift valuation, limits and simulator. The display surfaces resolve a selected partner GUID through
 * `createPartnerReferenceApi().resolve()` and render `partnerReferenceLabel`; `partnerLabel` prefers
 * that server-resolved label and only falls back to the sample directory / unknown-party copy when
 * none is supplied. These tests cover both seams without a browser.
 */
import assert from "node:assert/strict";
import test from "node:test";

import { createPartnerReferenceApi, partnerReferenceLabel } from "../api/partner-reference-api.ts";
import { partnerLabel } from "./preview-funding-labels.ts";

const PARTNER_A = "01a030d1-40cb-7000-8abe-6d3173995a01";
const PARTNER_B = "01a030d1-40cb-7000-8abe-6d3173995b02";

function registryTransport(rows: Array<{ partyId: string; code: string | null; displayName: string }>) {
  return async (path: string): Promise<Response> => {
    const includeIds = new URLSearchParams(path.split("?")[1] ?? "").getAll("includeId");
    const items = rows
      .filter((row) => includeIds.includes(row.partyId))
      .map((row) => ({ partyId: row.partyId, displayName: row.displayName, partyKind: "partner", partyStatus: "active", isEligible: true, code: row.code }));
    return new Response(JSON.stringify({ items, page: 1, pageSize: 20, totalCount: items.length }), { status: 200 });
  };
}

test("resolve returns the registry code — name label, never the raw GUID", async () => {
  const api = createPartnerReferenceApi(registryTransport([
    { partyId: PARTNER_A, code: "ACME-01", displayName: "Acme Trading" },
    { partyId: PARTNER_B, code: null, displayName: "Beta Industries" },
  ]));
  const rows = await api.resolve([PARTNER_A, PARTNER_B]);
  const byId = new Map(rows.map((row) => [row.partyId, partnerReferenceLabel(row)]));
  assert.equal(byId.get(PARTNER_A), "ACME-01 — Acme Trading");
  // A partner with no code falls back to just the display name, still not the GUID.
  assert.equal(byId.get(PARTNER_B), "Beta Industries");
});

test("partnerLabel prefers a server-resolved code — name over the sample directory", () => {
  const registry = {} as never;
  const messages = { fundingIssueUnknownParty: "unknown party" } as never;
  assert.equal(partnerLabel(PARTNER_A, registry, messages, { [PARTNER_A]: "ACME-01 — Acme Trading" }), "ACME-01 — Acme Trading");
});

test("partnerLabel falls back to unknown-party when no resolved label exists for a real GUID", () => {
  const registry = {} as never;
  const messages = { fundingIssueUnknownParty: "unknown party" } as never;
  // A real GUID absent from the sample directory and from the resolved map is reported unknown,
  // never rendered as the raw GUID.
  assert.equal(partnerLabel(PARTNER_A, registry, messages, {}), "unknown party");
});

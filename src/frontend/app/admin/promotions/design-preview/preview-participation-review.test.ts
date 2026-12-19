import { test } from "node:test";
import assert from "node:assert/strict";
import { previewPrepareParticipationRequest as prepare } from "./preview-participation-review.ts";
import type { PreviewParticipationConsequence, PreviewParticipationState } from "./preview-model-participation.ts";

const now = "2026-11-30T12:00:00Z";
const deadline = "2026-12-02T12:00:00Z";
const validFrom = "2026-12-03T12:00:00Z";
const scope = { candidates: [{ sellerId: "seller-a", roles: ["selling" as const] }], candidatesPending: false, candidateTotal: 1 } satisfies Pick<PreviewParticipationConsequence, "candidates" | "candidatesPending" | "candidateTotal">;
const campaign = { validFrom, participation: { responseDeadline: deadline } };

test("first approval registers a preview request without prior seller consent", () => {
  const r = prepare(campaign, scope, "revision-a", now);
  assert.equal(r.ok, true);
  if (r.ok) { assert.equal(r.changed, true); assert.equal(r.participation.requestSentAt, now); assert.equal(r.participation.requestFingerprint, "revision-a"); }
});
test("repeated approval does not register another request", () => {
  const r = prepare(campaign, scope, "revision-a", now);
  assert.ok(r.ok);
  const replay = prepare({ ...campaign, participation: r.participation }, scope, "revision-a", "2026-12-03T13:00:00Z");
  assert.deepEqual(replay, { ok: true, changed: false, participation: r.participation });
});
test("material change creates a new revision; obsolete declines are not reused", () => {
  const participation: PreviewParticipationState = { ...campaign.participation, requestSentAt: now, requestFingerprint: "revision-a", responses: { "seller-a": { response: "accepted", acceptedTermsFingerprint: "revision-a" }, "seller-b": { response: "declined" } } };
  const r = prepare({ ...campaign, participation }, scope, "revision-b", now);
  assert.ok(r.ok && r.changed);
  assert.equal(r.participation.requestFingerprint, "revision-b");
  assert.deepEqual(r.participation.responses, { "seller-a": { response: "accepted", acceptedTermsFingerprint: "revision-a" } });
});
test("truncated, unavailable, empty or unresolved scopes cannot register a request", () => {
  for (const s of [{ ...scope, candidateTotal: 500 }, { ...scope, candidatesPending: true }, { ...scope, scopeFailed: true }, { ...scope, scopeLoading: true }, { ...scope, scopeUnconfigured: true }, { ...scope, candidates: [] }]) {
    assert.deepEqual(prepare(campaign, s, "revision-a", now), { ok: false, reason: "scope" });
  }
});
test("missing, malformed, expired or after-start deadlines cannot register", () => {
  for (const d of ["", "invalid", validFrom, "2026-12-04T12:00:00Z"]) {
    assert.deepEqual(prepare({ ...campaign, participation: { responseDeadline: d } }, scope, "revision-a", now), { ok: false, reason: "deadline" });
  }
  assert.deepEqual(prepare({ ...campaign, participation: { responseDeadline: now } }, scope, "revision-a", now), { ok: false, reason: "future" });
});

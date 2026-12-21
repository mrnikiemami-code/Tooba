import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { pathToFileURL } from "node:url";

// `guards.eightArchitectureGates` in configuration named AQ-01..08 but nothing read it, so a
// functional PASS could be accepted with no architecture review. These tests hold the acceptance
// path to the declaration: a subject cannot be accepted on its AQ controls unless the architect
// recorded all eight outcomes for exactly the candidate being accepted.

const sandbox = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-aq-"));
const home = path.join(sandbox, ".tooba-orch");
const repo = process.cwd();
const CONFIG = path.join(repo, "scripts", "orchestration", "tooba-orch.six-worker.config.json");

process.env.TOOBA_ORCH_HOME = home;
process.env.TOOBA_ORCH_CONFIG = CONFIG;

const mod = await import(pathToFileURL(path.join(repo, "scripts", "orchestration", "tooba-orch.mjs")).href);

const cfg = JSON.parse(fs.readFileSync(CONFIG, "utf8"));
const ARCHITECT = cfg.architect.agentId;
const WORKER = cfg.workers[0].agentId;
const CANDIDATE = "a".repeat(40);

test.after(() => fs.rmSync(sandbox, { recursive: true, force: true }));

const allPass = () =>
  Object.fromEntries(mod.AQ_GATES.map((g) => [g, { status: "PASS", reason: "inspected source" }]));

// Builds the registry shape the pure functions read. Written directly because the point under test
// is the gate logic, not the job runner.
function seed({ withReceipt = true, review = null, kind = "product" } = {}) {
  fs.mkdirSync(home, { recursive: true });
  const state = {
    leases: {},
    jobs: {
      "JOB-1": {
        id: "JOB-1",
        kind,
        status: "VERIFIED",
        receipt: withReceipt ? { baseSha: CANDIDATE, packetSha: "p".repeat(64) } : null,
      },
    },
    receipts: {},
    architectReviews: review ? { "JOB-1": review } : {},
  };
  fs.writeFileSync(path.join(home, "state.json"), JSON.stringify(state));
  return state;
}

const review = (over = {}) => ({
  subject: "JOB-1",
  candidateSha: CANDIDATE,
  packetSha: "p".repeat(64),
  gates: allPass(),
  reviewedBy: ARCHITECT,
  ...over,
});

const check = () => mod.architectureGateReceipt(mod.loadStateForTest?.() ?? JSON.parse(fs.readFileSync(path.join(home, "state.json"), "utf8")), "JOB-1");

test("all eight AQ gates passing admits the subject", () => {
  seed({ review: review() });
  const r = check();
  assert.equal(r.ok, true, JSON.stringify(r));
  assert.equal(r.gates, 8);
});

test("a subject with no architecture review is not accepted", () => {
  seed({ review: null });
  const r = check();
  assert.equal(r.ok, false);
  assert.equal(r.reason, "architecture_review_missing");
});

test("a review of a different candidate commit cannot be reused", () => {
  seed({ review: review({ candidateSha: "b".repeat(40) }) });
  const r = check();
  assert.equal(r.ok, false);
  assert.equal(r.reason, "architecture_review_stale");
});

test("a review bound to a different packet is rejected", () => {
  seed({ review: review({ packetSha: "q".repeat(64) }) });
  const r = check();
  assert.equal(r.ok, false);
  assert.equal(r.reason, "architecture_review_packet_mismatch");
});

test("any missing AQ gate blocks acceptance and names it", () => {
  const gates = allPass();
  delete gates["AQ-05"];
  seed({ review: review({ gates }) });
  const r = check();
  assert.equal(r.ok, false);
  assert.equal(r.reason, "architecture_gates_missing");
  assert.deepEqual(r.missing, ["AQ-05"]);
});

test("NOT_RUN and FAIL block acceptance", () => {
  for (const status of ["NOT_RUN", "FAIL"]) {
    const gates = allPass();
    gates["AQ-07"] = { status, reason: "guard not executed" };
    seed({ review: review({ gates }) });
    const r = check();
    assert.equal(r.ok, false, `${status} must not pass`);
    assert.equal(r.reason, "architecture_gates_failed");
    assert.ok(r.blocking.some((b) => b.startsWith("AQ-07")), JSON.stringify(r.blocking));
  }
});

test("a gate waived as NOT_APPLICABLE needs a stated reason", () => {
  const gates = allPass();
  gates["AQ-03"] = { status: "NOT_APPLICABLE" };
  seed({ review: review({ gates }) });
  const r = check();
  assert.equal(r.ok, false, "a silent waiver is not a waiver");

  gates["AQ-03"] = { status: "NOT_APPLICABLE", reason: "no frontend change in this diff" };
  seed({ review: review({ gates }) });
  assert.equal(check().ok, true, "a reasoned waiver is allowed for a genuinely inapplicable gate");
});

test("a worker cannot issue its own AQ review", () => {
  seed({});
  assert.throws(
    () => mod.recordArchitectReview({ subject: "JOB-1", candidateSha: CANDIDATE, gates: allPass(), reviewedBy: WORKER }),
    /architect_required/,
  );
});

test("recording a review with an incomplete gate set is refused", () => {
  seed({});
  const gates = allPass();
  delete gates["AQ-02"];
  assert.throws(
    () => mod.recordArchitectReview({ subject: "JOB-1", candidateSha: CANDIDATE, gates, reviewedBy: ARCHITECT }),
    /architecture_gates_missing/,
  );
});

test("the architect can record a complete review and the gate then admits it", () => {
  const state = seed({});
  state.architectReviews = {};
  fs.writeFileSync(path.join(home, "state.json"), JSON.stringify(state));
  mod.recordArchitectReview({ subject: "JOB-1", candidateSha: CANDIDATE, packetSha: "p".repeat(64), gates: allPass(), reviewedBy: ARCHITECT });
  const r = check();
  assert.equal(r.ok, true, JSON.stringify(r));
});

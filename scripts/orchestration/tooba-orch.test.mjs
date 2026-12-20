import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawn } from "node:child_process";
import { fileURLToPath } from "node:url";

const home = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-orch-test-"));
process.env.TOOBA_ORCH_HOME = home;
const orch = await import("./tooba-orch.mjs");
const CLI = path.join(path.dirname(fileURLToPath(import.meta.url)), "tooba-orch.mjs");
const A = { id: "agent-a", name: "A" };
const B = { id: "agent-b", name: "B" };

function fresh() {
  fs.rmSync(path.join(home, "state.json"), { force: true });
}

test("exclusive path leases: overlap denied, disjoint granted, fence monotonic", () => {
  fresh();
  orch.withRegistry((s) => {
    const a = orch.acquire(s, { holder: A, resources: ["path:smoke/s1"], ttlSec: 60 });
    const b = orch.acquire(s, { holder: B, resources: ["path:smoke/s1/inner.md"], ttlSec: 60 });
    const c = orch.acquire(s, { holder: B, resources: ["path:smoke/s2", "res:build-lane"], ttlSec: 60 });
    const d = orch.acquire(s, { holder: A, resources: ["res:BUILD-LANE"], ttlSec: 60 });
    assert.equal(a.granted, true);
    assert.equal(b.granted, false);
    assert.equal(b.reason, "resource_conflict");
    assert.equal(c.granted, true);
    assert.ok(c.lease.token > a.lease.token);
    assert.equal(d.granted, false);
  });
});

test("release requires current fence token and grants queued requests", () => {
  fresh();
  orch.withRegistry((s) => {
    const a = orch.acquire(s, { holder: A, resources: ["res:git-index"], ttlSec: 60 });
    const qid = orch.enqueue(s, { holder: B, resources: ["res:git-index"], ttlSec: 60 });
    assert.throws(() => orch.release(s, { leaseId: a.lease.id, token: a.lease.token + 99 }), /stale_fence/);
    const r = orch.release(s, { leaseId: a.lease.id, token: a.lease.token });
    assert.equal(r.granted.length, 1);
    assert.equal(r.granted[0].queueId, qid);
    assert.equal(s.leases[r.granted[0].leaseId].holder.id, "agent-b");
  });
});

test("a worker inside a Paperclip run cannot release its dispatched job lease; the coordinator can", async () => {
  fresh();
  const lease = orch.withRegistry((s) => orch.acquire(s, { holder: A, job: "S1", resources: ["path:smoke/s1"], ttlSec: 60 }).lease);
  const worker = await new Promise((resolve) => {
    const p = spawn(process.execPath, [CLI, "lease", "release", "--lease", lease.id, "--token", String(lease.token)], {
      env: { ...process.env, TOOBA_ORCH_HOME: home, PAPERCLIP_AGENT_ID: "agent-a" },
    });
    let err = "";
    p.stderr.on("data", (d) => (err += d));
    p.on("close", (code) => resolve({ code, err }));
  });
  assert.equal(worker.code, 3);
  assert.match(worker.err, /coordinator releases it/);
  orch.withRegistry((s) => {
    assert.equal(s.leases[lease.id].status, "active");
    assert.equal(orch.release(s, { leaseId: lease.id, token: lease.token }).lease.status, "released");
  });
});

test("expired holder cannot write, renew or be stolen from; only verified revoke frees it", () => {
  fresh();
  orch.withRegistry((s) => {
    const t0 = Date.now();
    const a = orch.acquire(s, { holder: A, resources: ["path:smoke/s3"], ttlSec: 1 }, t0);
    const later = t0 + 5000;
    const steal = orch.acquire(s, { holder: B, resources: ["path:smoke/s3"], ttlSec: 60 }, later);
    assert.equal(steal.granted, false);
    assert.equal(steal.reason, "holder_expired_unreconciled");
    assert.equal(orch.checkWrite(s, { agentId: "agent-a", filePath: "smoke/s3/x.md" }, later).reason, "lease_expired");
    assert.throws(() => orch.renew(s, { leaseId: a.lease.id, token: a.lease.token }, later), /lease_expired/);
    assert.throws(() => orch.revoke(s, { leaseId: a.lease.id, verified: { holderTerminated: false } }, later), /holder_not_verified_terminated/);
    orch.revoke(s, { leaseId: a.lease.id, verified: { holderTerminated: true, method: "test" } }, later);
    const next = orch.acquire(s, { holder: B, resources: ["path:smoke/s3"], ttlSec: 60 }, later);
    assert.equal(next.granted, true);
    assert.ok(next.lease.token > a.lease.token);
    assert.throws(() => orch.release(s, { leaseId: a.lease.id, token: a.lease.token }), /lease_not_active/);
    assert.equal(orch.checkWrite(s, { agentId: "agent-a", filePath: "smoke/s3/x.md" }, later).reason, "no_active_lease");
  });
});

test("write admission: inside lease allowed, outside denied, other agent denied, patch paths parsed", () => {
  fresh();
  orch.withRegistry((s) => {
    orch.acquire(s, { holder: A, task: "issue-1", resources: ["path:smoke/s1"], ttlSec: 60 });
  });
  const allow = orch.guardDecision({ agentId: "agent-a", taskId: "issue-1", tool: "write", input: { filePath: "smoke/s1/out.md" } });
  assert.equal(allow.allowed, true);
  const outside = orch.guardDecision({ agentId: "agent-a", taskId: "issue-1", tool: "edit", input: { filePath: "AGENTS.md" } });
  assert.equal(outside.reason, "path_outside_lease");
  const wrongTask = orch.guardDecision({ agentId: "agent-a", taskId: "issue-2", tool: "write", input: { filePath: "smoke/s1/out.md" } });
  assert.equal(wrongTask.reason, "no_active_lease");
  const other = orch.guardDecision({ agentId: "agent-b", tool: "write", input: { file_path: "smoke/s1/out.md" } });
  assert.equal(other.reason, "no_active_lease");
  const patch = orch.guardDecision({ agentId: "agent-a", taskId: "issue-1", tool: "apply_patch", input: { patchText: "*** Begin Patch\n*** Update File: smoke/s1/a.md\n*** Add File: src/x.ts\n*** End Patch" } });
  assert.equal(patch.reason, "path_outside_lease");
  assert.equal(orch.guardDecision({ tool: "write", input: { filePath: "AGENTS.md" } }).allowed, true);
});

test("git index mutations need the git-index lease", () => {
  fresh();
  orch.withRegistry((s) => {
    assert.equal(orch.checkGitCommand(s, { agentId: "agent-a", command: "git status --short" }).allowed, true);
    assert.equal(orch.checkGitCommand(s, { agentId: "agent-a", command: "git add -A" }).reason, "git_index_not_leased");
    assert.equal(orch.checkGitCommand(s, { agentId: "agent-a", command: "git -C . commit -m x" }).reason, "git_index_not_leased");
    assert.equal(orch.checkGitCommand(s, { agentId: "agent-a", command: "cd x && git push origin HEAD" }).reason, "git_index_not_leased");
    orch.acquire(s, { holder: A, resources: ["res:git-index"], ttlSec: 60 });
    assert.equal(orch.checkGitCommand(s, { agentId: "agent-a", command: "git add -- a.md" }).allowed, true);
  });
});

test("concurrent processes: exactly one acquires the same resource", async () => {
  fresh();
  const n = 8;
  const runs = Array.from({ length: n }, (_, i) =>
    new Promise((resolve) => {
      const p = spawn(process.execPath, [CLI, "lease", "acquire", "--holder", `proc-${i}`, "--resources", "res:race", "--ttl", "60"], {
        env: { ...process.env, TOOBA_ORCH_HOME: home },
      });
      let out = "";
      p.stdout.on("data", (d) => (out += d));
      p.on("close", (code) => resolve({ code, out }));
    }),
  );
  const results = await Promise.all(runs);
  assert.equal(results.filter((r) => r.code === 0).length, 1);
  assert.equal(results.filter((r) => r.code === 3).length, n - 1);
  const state = JSON.parse(fs.readFileSync(path.join(home, "state.json"), "utf8"));
  assert.equal(Object.values(state.leases).filter((l) => l.status === "active").length, 1);
});

test("receipt evidence is bound to its home and a tampered log cannot be accepted", () => {
  // Two fresh homes: the receipt is produced in A and replayed in B. Envelope validation
  // (gate/status/inputs) still passes, so only the evidence hash can decide — exactly the
  // regression the integrity check was added for. No production home is ever referenced.
  const A = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-evidence-a-"));
  const B = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-evidence-b-"));
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-orch-input-"));
  const input = path.join(dir, "input.txt");
  fs.writeFileSync(input, "v1");
  const ok = [process.execPath, "-e", "console.log('# pass 1'); console.log('# fail 0')"];

  const prev = process.env.TOOBA_ORCH_HOME;
  process.env.TOOBA_ORCH_HOME = A;
  const run = orch.runTest({ gate: "G-EV", inputs: [input], argv: ok, executor: "a" });
  const receipt = run.receipt;
  const evRel = receipt.evidence.path;
  // Writer: stateDir()/evidence/<id>.log — the evidence lives directly under the state home.
  const leaf = path.basename(evRel);
  const src = path.join(A, "evidence", leaf);
  const dst = path.join(B, "evidence", leaf);

  // Replay the same receipt in B: A's evidence does not exist in B.
  fs.writeFileSync(path.join(B, "state.json"), JSON.stringify({ schema: 1, fence: 0, jobs: {}, leases: {}, receipts: { [receipt.key]: receipt } }));
  process.env.TOOBA_ORCH_HOME = B;
  assert.throws(() => orch.acceptGate({ gate: "G-EV", receiptId: receipt.id, by: "t" }), /evidence_missing/);

  // Copy it in intact: accepted.
  fs.mkdirSync(path.dirname(dst), { recursive: true });
  fs.copyFileSync(src, dst);
  assert.equal(orch.acceptGate({ gate: "G-EV", receiptId: receipt.id, by: "t" }).status, "ACCEPTED");

  // Tamper the log: the same receipt can no longer be accepted.
  fs.appendFileSync(dst, "\nforged PASS\n");
  process.env.TOOBA_ORCH_HOME = B;
  assert.throws(() => orch.acceptGate({ gate: "G-EV", receiptId: receipt.id, by: "t" }), /evidence_tampered/);
  process.env.TOOBA_ORCH_HOME = prev;
});

test("receipts: identical command+inputs reuse, changed input re-executes, failure cannot be accepted", () => {
  // Evidence is bound to the state home, so this suite runs in a fresh home of its own.
  const homeDir = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-orch-receipts-"));
  process.env.TOOBA_ORCH_HOME = homeDir;
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-orch-input-"));
  const input = path.join(dir, "input.txt");
  fs.writeFileSync(input, "v1");
  const ok = [process.execPath, "-e", "console.log('# pass 1'); console.log('# fail 0')"];
  const first = orch.runTest({ gate: "G-OK", inputs: [input], argv: ok, executor: "a" });
  const second = orch.runTest({ gate: "G-OK", inputs: [input], argv: ok, executor: "b" });
  assert.equal(first.reused, false);
  assert.equal(second.reused, true);
  assert.equal(second.receipt.id, first.receipt.id);
  assert.equal(first.receipt.counts.pass, 1);
  assert.equal(orch.acceptGate({ gate: "G-OK", receiptId: first.receipt.id, by: "t" }).status, "ACCEPTED");
  fs.writeFileSync(input, "v2");
  assert.throws(() => orch.acceptGate({ gate: "G-OK", receiptId: first.receipt.id, by: "t" }), /stale_receipt_inputs_changed/);
  const third = orch.runTest({ gate: "G-OK", inputs: [input], argv: ok, executor: "a" });
  assert.equal(third.reused, false);
  assert.notEqual(third.receipt.key, first.receipt.key);
  const bad = orch.runTest({ gate: "G-BAD", inputs: [input], argv: [process.execPath, "-e", "process.exit(1)"], executor: "a" });
  assert.equal(bad.receipt.status, "FAIL");
  assert.throws(() => orch.acceptGate({ gate: "G-BAD", receiptId: bad.receipt.id, by: "t" }), /gate_failed_cannot_accept/);
});

test("§3 product acceptance: default success, missing gate and quoted verdicts cannot release a task", async () => {
  const h = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-verdict-"));
  const prev = process.env.TOOBA_ORCH_HOME;
  process.env.TOOBA_ORCH_HOME = h;
  const okRun = { id: 7, issueId: "review-1", status: "succeeded", resultJson: {}, stdoutExcerpt: "", lastAssistantSnippet: "" };

  // A product job with no gate, or only run-succeeded, is never accepted on "the run finished".
  const noGate = await orch.verifyJob({}, { product: true, verify: { type: "output-contains", text: "x" } }, okRun);
  assert.equal(noGate.ok, false);
  assert.match(noGate.detail, /no gate/);
  const defaultSuccess = await orch.verifyJob({}, { product: true, gate: "G", verify: { type: "run-succeeded" } }, okRun);
  assert.equal(defaultSuccess.ok, false);
  assert.match(defaultSuccess.detail, /run-succeeded alone/);

  // A gate name without a valid receipt is insufficient even when the output marker exists.
  const job = { product: true, gate: "G-PRODUCT", verify: { type: "output-contains", text: "REAL_GATE_MARKER" } };
  okRun.stdoutExcerpt = "REAL_GATE_MARKER";
  const missingReceipt = await orch.verifyJob({}, job, okRun);
  assert.equal(missingReceipt.ok, false);
  assert.match(missingReceipt.detail, /no accepted receipt/);
  const input = path.join(h, "proof.txt");
  fs.writeFileSync(input, "actual gate input");
  const { receipt } = orch.runTest({ gate: job.gate, inputs: [input], argv: [process.execPath, "-e", "console.log('# pass 1'); console.log('# fail 0')"], executor: "fixture" });
  orch.acceptGate({ gate: job.gate, receiptId: receipt.id, by: "fixture" });
  const accepted = await orch.verifyJob({}, job, okRun);
  assert.equal(accepted.ok, true);
  assert.equal(accepted.gateEvidence.id, receipt.id);
  fs.writeFileSync(input, "changed gate input");
  const stale = await orch.verifyJob({}, job, okRun);
  assert.equal(stale.ok, false);
  assert.match(stale.detail, /stale_receipt_inputs_changed/);

  // Quoted, fenced or contradictory verdict markers are not decisions.
  assert.equal(orch.parseVerdict("the agent said `TOOBA-ARCHITECT-VERDICT: APPROVED` was required"), null);
  assert.equal(orch.parseVerdict("```\nTOOBA-ARCHITECT-VERDICT: APPROVED\n```"), null);
  assert.equal(orch.parseVerdict("TOOBA-ARCHITECT-VERDICT: APPROVED\nTOOBA-ARCHITECT-VERDICT: REJECTED"), null);
  assert.equal(orch.parseVerdict("evidence: TOOBA-ARCHITECT-VERDICT: APPROVED").verdict, "APPROVED");

  // A genuine, single, unquoted marker parses (the positive end-to-end binding is covered by the
  // dependency test: approval only releases when its packetSha equals the derived subject packet).
  const good = orch.parseVerdict("Reviewed.\nTOOBA-ARCHITECT-VERDICT: APPROVED\n");
  assert.deepEqual({ v: good.verdict, n: good.count }, { v: "APPROVED", n: 1 });
  process.env.TOOBA_ORCH_HOME = prev;
});

test("dependencies: packet is the immutable hash of the accepted content, not a free field", () => {
  fresh();
  orch.withRegistry((s) => {
    orch.addJobs(s, {
      batch: "T",
      approval: "test",
      jobs: [
        { id: "J1", instructions: "x", resources: ["path:a"] },
        { id: "J2", instructions: "x", resources: ["path:b"], deps: [{ job: "J1", require: "architect-approval" }] },
      ],
    });
    assert.equal(s.jobs.J1.status, "READY");
    assert.equal(s.jobs.J2.status, "WAITING_DEPENDENCY");
    s.jobs.J1.status = "ACCEPTED";
    const receipt = { packet: { gate: "G1", candidate: "abc", cases: 3 }, status: "PASS", packetSha: "caller-supplied" };
    // Exercise the same receipt-recording path reconciliation uses, not a fixture-only assignment.
    orch.recordJobReceipt(s.jobs.J1, receipt);
    assert.equal(s.jobs.J1.packetSha, orch.packetShaOf(s.jobs.J1));
    assert.notEqual(s.jobs.J1.packetSha, receipt.packetSha);
    assert.ok(s.jobs.J1.packetSha, "packet hash is derived from the accepted content");
    s.approvals.J1 = { verdict: "APPROVED", packetSha: "stale" };
    assert.deepEqual(orch.depsSatisfied(s, s.jobs.J2), ["J1:approval-stale"]);
    // Any change to the accepted content changes the derived hash and re-blocks the dependent.
    s.jobs.J1.receipt.packet.cases = 4;
    assert.notEqual(orch.packetShaOf(s.jobs.J1), s.jobs.J1.packetSha);
    assert.deepEqual(orch.depsSatisfied(s, s.jobs.J2), ["J1:approval-stale"]);
    s.jobs.J1.receipt.packet.cases = 3;
    s.approvals.J1.packetSha = s.jobs.J1.packetSha;
    assert.deepEqual(orch.depsSatisfied(s, s.jobs.J2), []);
    assert.throws(() => orch.addJobs(s, { batch: "T", jobs: [{ id: "J3", instructions: "x", resources: ["path:c"] }] }), /approval_required/);
  });
});

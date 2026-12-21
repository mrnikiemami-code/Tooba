#!/usr/bin/env node
// Tooba Paperclip orchestration enforcement (docs/architecture/TOOBA-AI-ORCHESTRATION-STANDARD.md).
// Durable lease registry with fencing, path/resource admission, Git integration lane,
// build/runtime lane, test receipt ledger and an event-driven READY-queue dispatcher.
// No dependencies, no port, no database: state lives in <repo>/.tooba-orch (gitignored).
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import crypto from "node:crypto";
import { spawnSync } from "node:child_process";
import { fileURLToPath, pathToFileURL } from "node:url";
import { classifyShell, splitCommands } from "./tooba-orch.guards.mjs";
import { contextFor, renderContext } from "./tooba-context.mjs";

const HERE = path.dirname(fileURLToPath(import.meta.url));
export const REPO_ROOT = path.resolve(HERE, "..", "..");
const CONFIG_PATH = path.join(HERE, "tooba-orch.config.json");
const GIT = process.env.TOOBA_ORCH_GIT || "git";
const TERMINAL_JOB = new Set(["ACCEPTED", "BLOCKED"]);
const GIT_MUTATION = /\bgit(?:\.exe)?(?:\s+-[^\s]+(?:\s+[^\s-][^\s]*)?)*\s+(add|commit|push|stash|reset|clean|checkout|switch|restore|rebase|merge|cherry-pick|revert|am|apply|rm|mv|tag|update-index|update-ref|worktree|branch\s+-[dDmMfc])\b/;
// Tools that change files. A payload that mutates but whose target cannot be resolved is denied.
const MUTATING_TOOL = /^(Write|Edit|MultiEdit|NotebookEdit|StrReplace|WriteFile)$/;
// Tools that execute code or network calls are never admitted: the guard classifies shell text, and
// it cannot prove what a code payload does. They are blocked before any classification runs.
const CODE_TOOLS = new Set(["execute_code", "run_code", "eval", "browser_exec", "browser_eval", "web_exec", "python", "ipython"]);

// Does this tool call name a file it intends to change? Used for the architect's read-only role.
// Deliberately broader than MUTATING_TOOL: any tool whose payload carries a resolvable write target
// counts, so a not-yet-known mutating tool cannot slip past by having an unfamiliar name.
function resolvesWriteTarget(input, tool) {
  if (!input || typeof input !== "object") return false;
  if (!MUTATING_TOOL.test(String(tool ?? ""))) return false;
  for (const k of ["file_path", "filePath", "notebook_path", "path"]) if (typeof input[k] === "string" && input[k]) return true;
  if (Array.isArray(input.edits)) {
    for (const e of input.edits) {
      for (const k of ["file_path", "filePath", "path"]) if (typeof e?.[k] === "string" && e[k]) return true;
    }
  }
  if (typeof input.patchText === "string" && /\*\*\* (Add|Update|Delete) File:/.test(input.patchText)) return true;
  return false;
}

// The architect ids are read from configuration, and a missing configuration is not an excuse to
// let an unknown agent write: the caller decides how to read the failure.
function architectAgentIds() {
  try {
    const cfg = loadConfig();
    const ids = new Set();
    if (cfg?.architect?.agentId) ids.add(String(cfg.architect.agentId));
    return ids;
  } catch {
    return new Set();
  }
}

export class OrchError extends Error {
  constructor(code, message, details) {
    super(`${code}: ${message}`);
    this.code = code;
    this.details = details;
  }
}

export const iso = (ms = Date.now()) => new Date(ms).toISOString();
const sha256 = (buf) => crypto.createHash("sha256").update(buf).digest("hex");

const LEGACY_CONFIG_PATH = path.join(HERE, "tooba-orch.config.json");
const CANDIDATE_CONFIG_PATH = path.join(HERE, "tooba-orch.six-worker.config.json");

// Explicit, validated runtime-configuration selection. The legacy file stays usable while the
// candidate runtime is prepared; selecting a mode never silently falls back to the other one.
export function configPath() {
  const selected = process.env.TOOBA_ORCH_CONFIG;
  if (!selected) return LEGACY_CONFIG_PATH;
  const resolved = path.resolve(selected);
  if (!fs.existsSync(resolved)) throw new OrchError("config_missing", `TOOBA_ORCH_CONFIG=${selected} does not exist`);
  return resolved;
}

export function loadConfig() {
  const raw = JSON.parse(fs.readFileSync(configPath(), "utf8"));
  return validateConfig(raw);
}

// A configuration is only usable when every field the runtime actually consumes is present and
// internally consistent. Declared-but-inert strings are rejected rather than accepted as policy.
export function validateConfig(cfg) {
  const fail = (msg) => {
    throw new OrchError("config_invalid", msg);
  };

  if (!cfg || typeof cfg !== "object") fail("configuration is not an object");
  if (!cfg.paperclip || typeof cfg.paperclip !== "object") {
    fail("missing paperclip connection object (apiUrl/companyId/projectId); a declaration without it cannot dispatch");
  }
  for (const k of ["apiUrl", "companyId", "projectId"]) {
    if (!cfg.paperclip[k] || typeof cfg.paperclip[k] !== "string") fail(`paperclip.${k} is required`);
  }
  if (!cfg.branch) fail("branch is required");
  if (!Array.isArray(cfg.workers) || cfg.workers.length === 0) fail("at least one worker is required");
  if (!cfg.architect) fail("architect is required");
  if (!cfg.defaults) fail("defaults is required");

  const roles = [
    { ...cfg.architect, role: "architect" },
    ...cfg.workers.map((w) => ({ ...w, role: "worker" })),
  ];
  if (cfg.coordinator) roles.push({ ...cfg.coordinator, role: "coordinator" });

  const seenKeys = new Set();
  const seenAgents = new Set();
  for (const r of roles) {
    if (!r.key) fail(`role entry without key: ${JSON.stringify(r).slice(0, 80)}`);
    if (seenKeys.has(r.key)) fail(`duplicate role key ${r.key}`);
    seenKeys.add(r.key);

    // The coordinator is a deterministic local service: it must NOT have an agent identity,
    // because any agent identity would make it a model caller. The legacy config still names
    // Hermes as coordinator; that is a known pre-migration state and is reported, not rejected,
    // so the legacy runtime stays usable until the candidate is activated.
    if (r.role === "coordinator") {
      if (r.agentId) {
        cfg.__coordinatorIsLegacyAgent = true;
        cfg.__coordinatorWarning = `coordinator ${r.key} still has agent ${r.agentId}; this is the pre-migration state and the candidate config replaces it`;
      }
      continue;
    }

    if (!r.agentId || typeof r.agentId !== "string") {
      // Only a worker slot may legitimately lack an identity, and only when it declared that state.
      if (r.role !== "worker") fail(`${r.role} ${r.key} has no agentId`);
      continue;
    }
    if (seenAgents.has(r.agentId)) fail(`agentId ${r.agentId} assigned to more than one slot`);
    seenAgents.add(r.agentId);
  }

  // A slot may be declared before its agent record exists. That is honest only when the entry says
  // so explicitly, and such a slot is never a dispatch candidate (see allAgents/eligiblePool).
  const declareableStatus = /^(SLOT_TO_CREATE|EXISTING|MIGRATION_REQUIRED|OPTIONAL_UNAVAILABLE)/;
  for (const w of cfg.workers) {
    if (!w.agentId) {
      const declared = w.status && declareableStatus.test(String(w.status));
      // Legacy configs describe an unavailable optional worker by `availability` alone.
      const legacyOptional = w.optional === true && !!w.availability;
      if (!declared && !legacyOptional) {
        fail(`worker ${w.key} has no agentId and does not declare a recognised status`);
      }
    }
  }

  return cfg;
}

export function stateDir() {
  return process.env.TOOBA_ORCH_HOME ? path.resolve(process.env.TOOBA_ORCH_HOME) : path.join(REPO_ROOT, ".tooba-orch");
}

function sleepSync(ms) {
  Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms);
}

function pidAlive(pid) {
  if (!pid) return false;
  try {
    process.kill(pid, 0);
    return true;
  } catch (e) {
    return e.code === "EPERM";
  }
}

export function appendEvent(event) {
  const dir = stateDir();
  fs.mkdirSync(dir, { recursive: true });
  fs.appendFileSync(path.join(dir, "events.jsonl"), JSON.stringify({ at: iso(), pid: process.pid, ...event }) + "\n");
}

function emptyState() {
  return {
    schema: 1,
    fence: 0,
    leases: {},
    waitQueue: [],
    queueGrants: {},
    jobs: {},
    receipts: {},
    inflight: {},
    approvals: {},
    acceptances: {},
    counters: { testsExecuted: 0, testsReused: 0, builds: 0, laneDryRuns: 0, dispatches: 0 },
  };
}

function loadState() {
  const file = path.join(stateDir(), "state.json");
  if (!fs.existsSync(file)) return emptyState();
  return { ...emptyState(), ...JSON.parse(fs.readFileSync(file, "utf8")) };
}

function saveState(state) {
  const file = path.join(stateDir(), "state.json");
  const tmp = `${file}.tmp-${process.pid}`;
  fs.writeFileSync(tmp, JSON.stringify(state, null, 2));
  fs.renameSync(tmp, file);
}

// Serialized read-modify-write of the registry. The lock is an atomic mkdir; a lock left by a
// dead process is recovered (the registry itself is only ever replaced by atomic rename).
export function withRegistry(fn, { readOnly = false, timeoutMs = 20000 } = {}) {
  const dir = stateDir();
  fs.mkdirSync(dir, { recursive: true });
  const lock = path.join(dir, "registry.lock");
  const deadline = Date.now() + timeoutMs;
  for (;;) {
    try {
      fs.mkdirSync(lock);
      fs.writeFileSync(path.join(lock, "owner.json"), JSON.stringify({ pid: process.pid, at: Date.now() }));
      break;
    } catch (e) {
      if (e.code !== "EEXIST") throw e;
      let owner = null;
      try {
        owner = JSON.parse(fs.readFileSync(path.join(lock, "owner.json"), "utf8"));
      } catch {}
      const stale = owner
        ? !pidAlive(owner.pid) && Date.now() - owner.at > 1000
        : (() => {
            try {
              return Date.now() - fs.statSync(lock).mtimeMs > 30000;
            } catch {
              return false;
            }
          })();
      if (stale) {
        fs.rmSync(lock, { recursive: true, force: true });
        appendEvent({ type: "registry.lock_recovered", deadPid: owner?.pid ?? null });
        continue;
      }
      if (Date.now() > deadline) throw new OrchError("registry_lock_timeout", `registry busy (owner pid ${owner?.pid})`);
      sleepSync(20 + Math.floor(Math.random() * 40));
    }
  }
  try {
    const state = loadState();
    const result = fn(state);
    if (!readOnly) saveState(state);
    return result;
  } finally {
    fs.rmSync(lock, { recursive: true, force: true });
  }
}

// ---------- resources and leases ----------

export function normPath(p) {
  let abs = path.isAbsolute(p) ? p : path.resolve(REPO_ROOT, p);
  abs = path.normalize(abs).replace(/\\/g, "/").replace(/\/+$/, "");
  return process.platform === "win32" ? abs.toLowerCase() : abs;
}

export function normResource(r) {
  if (typeof r !== "string" || !r.includes(":")) throw new OrchError("bad_resource", `resource must be path:<p>, res:<name> or sem:<name>: ${r}`);
  if (r.startsWith("path:")) return `path:${normPath(r.slice(5))}`;
  if (/^(res|sem):[\w.\-/]+$/i.test(r)) return r.toLowerCase();
  throw new OrchError("bad_resource", `unsupported resource ${r}`);
}

export function overlaps(a, b) {
  if (a === b) return true;
  if (a.startsWith("path:") && b.startsWith("path:")) {
    const x = a.slice(5);
    const y = b.slice(5);
    return x.startsWith(`${y}/`) || y.startsWith(`${x}/`);
  }
  return false;
}

const isExpired = (lease, now) => now > Date.parse(lease.expiresAt);

function conflictsFor(state, resources, now) {
  const out = [];
  for (const lease of Object.values(state.leases)) {
    if (lease.status !== "active") continue;
    for (const requested of resources) {
      for (const held of lease.resources) {
        if (overlaps(requested, held)) {
          out.push({ leaseId: lease.id, holder: lease.holder, held, requested, expired: isExpired(lease, now) });
        }
      }
    }
  }
  return out;
}

export function acquire(state, req, now = Date.now()) {
  const resources = [...new Set(req.resources.map(normResource))];
  if (!resources.length) throw new OrchError("bad_request", "no resources requested");
  if (!req.holder?.id) throw new OrchError("bad_request", "holder.id required");
  const conflicts = conflictsFor(state, resources, now);
  if (conflicts.length) {
    return {
      granted: false,
      reason: conflicts.some((c) => c.expired) ? "holder_expired_unreconciled" : "resource_conflict",
      conflicts,
    };
  }
  state.fence += 1;
  const token = state.fence;
  const lease = {
    id: `L${String(token).padStart(5, "0")}`,
    token,
    holder: req.holder,
    task: req.task ?? null,
    job: req.job ?? null,
    purpose: req.purpose ?? null,
    resources,
    status: "active",
    acquiredAt: iso(now),
    renewedAt: null,
    expiresAt: iso(now + (req.ttlSec ?? 1800) * 1000),
    releasedAt: null,
    endReason: null,
  };
  state.leases[lease.id] = lease;
  return { granted: true, lease };
}

function requireLease(state, leaseId, token, now) {
  const lease = state.leases[leaseId];
  if (!lease) throw new OrchError("lease_unknown", leaseId);
  if (lease.status !== "active") throw new OrchError("lease_not_active", `${leaseId} is ${lease.status}`);
  if (Number(token) !== lease.token) throw new OrchError("stale_fence", `token ${token} does not match ${leaseId} token ${lease.token}`);
  if (isExpired(lease, now)) throw new OrchError("lease_expired", `${leaseId} expired at ${lease.expiresAt}; coordinator must reconcile`);
  return lease;
}

export function renew(state, { leaseId, token, ttlSec }, now = Date.now()) {
  const lease = requireLease(state, leaseId, token, now);
  lease.renewedAt = iso(now);
  lease.expiresAt = iso(now + (ttlSec ?? 1800) * 1000);
  return lease;
}

// A dispatched job's lease outlives the worker's own judgement of "done": only the
// coordinator releases it, after verification (callerAgentId = a Paperclip run's agent).
export function release(state, { leaseId, token, reason, callerAgentId }, now = Date.now()) {
  const lease = state.leases[leaseId];
  if (!lease) throw new OrchError("lease_unknown", leaseId);
  if (lease.status !== "active") throw new OrchError("lease_not_active", `${leaseId} is ${lease.status}`);
  if (Number(token) !== lease.token) throw new OrchError("stale_fence", `token ${token} does not match ${leaseId} token ${lease.token}`);
  if (callerAgentId && lease.job) throw new OrchError("lease_release_coordinator_only", `${leaseId} belongs to dispatched job ${lease.job}; the coordinator releases it after verification`);
  lease.status = "released";
  lease.releasedAt = iso(now);
  lease.endReason = reason ?? "released";
  return { lease, granted: grantQueued(state, now) };
}

// Expiry is not permission to steal: only the coordinator revokes, after verifying the holder ended.
export function revoke(state, { leaseId, reason, verified }, now = Date.now()) {
  const lease = state.leases[leaseId];
  if (!lease) throw new OrchError("lease_unknown", leaseId);
  if (lease.status !== "active") throw new OrchError("lease_not_active", `${leaseId} is ${lease.status}`);
  if (!verified?.holderTerminated) throw new OrchError("holder_not_verified_terminated", "revocation requires verified holder termination or handoff");
  lease.status = "revoked";
  lease.releasedAt = iso(now);
  lease.endReason = reason ?? "revoked";
  lease.revocation = verified;
  return { lease, granted: grantQueued(state, now) };
}

export function enqueue(state, req, now = Date.now()) {
  const id = `Q${crypto.randomBytes(4).toString("hex")}`;
  state.waitQueue.push({ id, ...req, resources: req.resources.map(normResource), requestedAt: iso(now) });
  return id;
}

export function grantQueued(state, now = Date.now()) {
  const granted = [];
  const remaining = [];
  for (const q of state.waitQueue) {
    const r = acquire(state, q, now);
    if (r.granted) {
      state.queueGrants[q.id] = r.lease.id;
      granted.push({ queueId: q.id, leaseId: r.lease.id });
    } else {
      remaining.push(q);
    }
  }
  state.waitQueue = remaining;
  return granted;
}

export function checkWrite(state, { agentId, taskId, filePath }, now = Date.now()) {
  const target = `path:${normPath(filePath)}`;
  const leases = Object.values(state.leases).filter(
    (l) => l.status === "active" && l.holder.id === agentId && (!taskId || !l.task || l.task === taskId),
  );
  if (!leases.length) return { allowed: false, reason: "no_active_lease", target };
  // Resources are compared normalized on both sides. Acquire() normalizes on write, but the registry
  // is a file that can be edited or restored from an older layout, and a case/separator difference
  // between a stored `path:src/...` and a resolved `path:d:/...` must not silently deny a valid lease
  // — or, worse, be "fixed" by loosening the comparison in a way that admits a prefix neighbour.
  const covers = (r) => {
    if (!r.startsWith("path:")) return false;
    const n = normResource(r).slice(5);
    return target === `path:${n}` || target.startsWith(`path:${n}/`);
  };
  const cover = leases.find((l) => l.resources.some(covers));
  if (!cover) return { allowed: false, reason: "path_outside_lease", target, leases: leases.map((l) => l.id) };
  if (isExpired(cover, now)) return { allowed: false, reason: "lease_expired", target, leaseId: cover.id };
  return { allowed: true, leaseId: cover.id, token: cover.token, target };
}

export function checkGitCommand(state, { agentId, command }, now = Date.now()) {
  if (!GIT_MUTATION.test(command)) return { allowed: true, mutating: false };
  const lease = Object.values(state.leases).find(
    (l) => l.status === "active" && l.holder.id === agentId && l.resources.includes("res:git-index"),
  );
  if (!lease) return { allowed: false, mutating: true, reason: "git_index_not_leased" };
  if (isExpired(lease, now)) return { allowed: false, mutating: true, reason: "lease_expired", leaseId: lease.id };
  return { allowed: true, mutating: true, leaseId: lease.id };
}

// ---------- test receipts ----------

function listFiles(abs, out) {
  const st = fs.statSync(abs);
  if (st.isDirectory()) {
    for (const name of fs.readdirSync(abs).sort()) {
      if (name === ".git" || name === "node_modules") continue;
      listFiles(path.join(abs, name), out);
    }
  } else {
    out.push(abs);
  }
}

export function hashInputs(inputs) {
  const files = [];
  for (const p of inputs) {
    const abs = path.resolve(REPO_ROOT, p);
    if (!fs.existsSync(abs)) throw new OrchError("input_missing", p);
    listFiles(abs, files);
  }
  const entries = [...new Set(files)]
    .map((f) => ({ p: path.relative(REPO_ROOT, f).replace(/\\/g, "/"), h: sha256(fs.readFileSync(f)) }))
    .sort((a, b) => a.p.localeCompare(b.p));
  return { digest: sha256(JSON.stringify(entries)), files: entries };
}

export function receiptKey({ argv, inputsDigest }) {
  return sha256(JSON.stringify({ argv, cwd: ".", inputs: inputsDigest, runtime: { node: process.version, platform: process.platform } }));
}

function parseCounts(text) {
  const num = (re) => {
    const m = text.match(re);
    return m ? Number(m[1]) : null;
  };
  const counts = {
    pass: num(/^(?:#|ℹ) pass (\d+)/m) ?? num(/\bPassed:\s*(\d+)/),
    fail: num(/^(?:#|ℹ) fail (\d+)/m) ?? num(/\bFailed:\s*(\d+)/),
    skipped: num(/^(?:#|ℹ) skipped (\d+)/m) ?? num(/\bSkipped:\s*(\d+)/),
  };
  return counts;
}

export function runTest({ gate, inputs, argv, executor, retryReason, waitTimeoutMs = 600000 }) {
  if (!gate) throw new OrchError("bad_request", "--gate required");
  if (!argv.length) throw new OrchError("bad_request", "command required after --");
  const hashed = hashInputs(inputs);
  const key = receiptKey({ argv, inputsDigest: hashed.digest });
  const deadline = Date.now() + waitTimeoutMs;
  for (;;) {
    const phase = withRegistry((s) => {
      const existing = s.receipts[key];
      if (existing && !retryReason) {
        existing.reuseCount += 1;
        existing.reusedBy.push({ executor, gate, at: iso() });
        if (!existing.gates.includes(gate)) existing.gates.push(gate);
        s.counters.testsReused += 1;
        return { kind: "reuse", receipt: existing };
      }
      const inflight = s.inflight[key];
      if (inflight && pidAlive(inflight.pid) && inflight.pid !== process.pid) return { kind: "wait", inflight };
      s.inflight[key] = { pid: process.pid, executor, gate, at: iso() };
      return { kind: "run", retryOf: existing?.id ?? null };
    });
    if (phase.kind === "reuse") {
      appendEvent({ type: "test.reused", key, receiptId: phase.receipt.id, gate, executor });
      return { reused: true, receipt: phase.receipt };
    }
    if (phase.kind === "wait") {
      if (Date.now() > deadline) throw new OrchError("inflight_wait_timeout", key);
      sleepSync(250);
      continue;
    }
    appendEvent({ type: "test.started", key, gate, executor, argv });
    const started = Date.now();
    const r = spawnSync(argv[0], argv.slice(1), { cwd: REPO_ROOT, encoding: "utf8", maxBuffer: 64 * 1024 * 1024, windowsHide: true });
    const finished = Date.now();
    const output = `${r.stdout ?? ""}\n${r.stderr ?? ""}${r.error ? `\n${r.error.message}` : ""}`;
    const exitCode = r.status ?? (r.error ? 127 : 1);
    const counts = parseCounts(output);
    const id = `R${iso(finished).replace(/[-:.TZ]/g, "").slice(0, 14)}-${key.slice(0, 8)}`;
    const evidenceRel = `.tooba-orch/evidence/${id}.log`;
    const evidenceAbs = path.join(stateDir(), "evidence", `${id}.log`);
    fs.mkdirSync(path.dirname(evidenceAbs), { recursive: true });
    fs.writeFileSync(evidenceAbs, output);
    const receipt = {
      id,
      key,
      gates: [gate],
      argv,
      inputs: { digest: hashed.digest, fileCount: hashed.files.length, files: hashed.files },
      runtime: { node: process.version, platform: process.platform },
      exitCode,
      status: exitCode === 0 && !counts.fail ? "PASS" : "FAIL",
      counts,
      startedAt: iso(started),
      finishedAt: iso(finished),
      elapsedMs: finished - started,
      executor,
      evidence: { path: evidenceRel, sha256: sha256(output) },
      retryOf: phase.retryOf,
      retryReason: retryReason ?? null,
      reuseCount: 0,
      reusedBy: [],
    };
    withRegistry((s) => {
      s.receipts[key] = receipt;
      delete s.inflight[key];
      s.counters.testsExecuted += 1;
    });
    appendEvent({ type: "test.executed", key, receiptId: id, gate, executor, status: receipt.status, exitCode, elapsedMs: receipt.elapsedMs });
    return { reused: false, receipt };
  }
}

function validateGateReceipt({ gate, receiptId, requireEvidence = false }) {
  const receipt = withRegistry((s) => Object.values(s.receipts).find((r) => r.id === receiptId), { readOnly: true });
  if (!receipt) throw new OrchError("receipt_unknown", receiptId);
  if (!receipt.gates.includes(gate)) throw new OrchError("gate_mismatch", `${receiptId} was not produced for ${gate}`);
  if (receipt.status !== "PASS") throw new OrchError("gate_failed_cannot_accept", `${receiptId} status ${receipt.status} exit ${receipt.exitCode}`);
  if (requireEvidence && (!receipt.evidence?.path || !receipt.evidence?.sha256 || receipt.exitCode !== 0 || !receipt.inputs?.files?.length)) {
    throw new OrchError("product_gate_evidence_incomplete", receiptId);
  }
  // Evidence integrity: the stored gate log must still hash to what the receipt recorded, so a
  // receipt cannot outlive an edited/tampered log (no PASS from a rewritten evidence file).
  if (receipt.evidence?.path && receipt.evidence?.sha256) {
    // Evidence lives under the state home the run used; never resolve it against the repo root,
    // or a home-scoped run would look for (and miss) a different file.
    const evAbs = path.join(stateDir(), receipt.evidence.path.replace(/^\.tooba-orch[\\/]/, ""));
    if (!fs.existsSync(evAbs)) throw new OrchError("evidence_missing", receipt.evidence.path);
    if (sha256(fs.readFileSync(evAbs)) !== receipt.evidence.sha256) throw new OrchError("evidence_tampered", receipt.evidence.path);
  }
  const current = hashInputs([...new Set(receipt.inputs.files.map((f) => f.p))]);
  if (current.digest !== receipt.inputs.digest) throw new OrchError("stale_receipt_inputs_changed", `${receiptId} inputs changed since execution`);
  return receipt;
}

// ---------- architecture gate receipt (AQ-01..08) ----------
//
// `docs/opencode/test-infra/architect-review-gate.cjs` has always been able to check all eight AQ
// controls, but nothing in admission or acceptance ever called it: `guards.eightArchitectureGates`
// in configuration was a string, so a worker's functional PASS could be accepted with no
// architecture review at all. This closes that seam.
//
// The receipt must be produced by the architect's own review run, bound to a specific candidate
// commit and to the subject packet. A worker cannot issue one, and a review of a different commit
// cannot be reused.

export const AQ_GATES = ["AQ-01", "AQ-02", "AQ-03", "AQ-04", "AQ-05", "AQ-06", "AQ-07", "AQ-08"];

export function architectureGateReceipt(state, subjectId) {
  const subject = state.jobs?.[subjectId];
  if (!subject) return { ok: false, reason: "subject_unknown" };
  const receipt = subject.receipt;
  if (!receipt) return { ok: false, reason: "no_candidate_receipt" };

  const ar = state.architectReviews?.[subjectId];
  if (!ar) return { ok: false, reason: "architecture_review_missing" };

  // The review must target exactly the candidate being accepted. A review of an earlier commit is
  // not evidence about this one, and a moved HEAD invalidates it.
  if (!ar.candidateSha || ar.candidateSha !== receipt.baseSha) {
    return { ok: false, reason: "architecture_review_stale", expected: receipt.baseSha, actual: ar.candidateSha ?? null };
  }
  if (ar.packetSha && receipt.packetSha && ar.packetSha !== receipt.packetSha) {
    return { ok: false, reason: "architecture_review_packet_mismatch" };
  }

  const gates = ar.gates ?? {};
  const missing = AQ_GATES.filter((g) => !gates[g]);
  if (missing.length) return { ok: false, reason: "architecture_gates_missing", missing };

  // An applicable FAIL, NOT_RUN or an unresolved gate blocks acceptance. Only a gate the architect
  // explicitly marked NOT_APPLICABLE with a reason is waived, and it must still carry the reason.
  const blocking = AQ_GATES.filter((g) => {
    const v = gates[g];
    if (v.status === "PASS") return false;
    if (v.status === "NOT_APPLICABLE") return !v.reason;
    return true;
  });
  if (blocking.length) {
    return { ok: false, reason: "architecture_gates_failed", blocking: blocking.map((g) => `${g}:${gates[g].status}`) };
  }
  return { ok: true, gates: AQ_GATES.length, candidateSha: ar.candidateSha, reviewedBy: ar.reviewedBy ?? null };
}

// Records an architect review. Only the architect may call this; the gate receipt is what the
// acceptance path reads, and it refuses to fill absent gates in.
export function recordArchitectReview({ subject, candidateSha, packetSha, gates, reviewedBy, evidencePath }) {
  if (!subject) throw new OrchError("bad_request", "subject required");
  if (!/^[0-9a-f]{40}$/i.test(String(candidateSha ?? ""))) throw new OrchError("bad_request", "candidateSha must be a full commit sha");
  if (!gates || typeof gates !== "object") throw new OrchError("bad_request", "gates required");
  for (const g of AQ_GATES) if (!gates[g]?.status) throw new OrchError("architecture_gates_missing", g);
  const archIds = architectAgentIds();
  if (archIds.size && !archIds.has(String(reviewedBy))) {
    throw new OrchError("architect_required", `${reviewedBy} is not the architect; a worker cannot issue its own AQ review`);
  }
  return withRegistry((s) => {
    s.architectReviews ??= {};
    s.architectReviews[subject] = { subject, candidateSha, packetSha: packetSha ?? null, gates, reviewedBy, evidencePath: evidencePath ?? null, at: iso() };
    return s.architectReviews[subject];
  });
}

export function acceptGate({ gate, receiptId, by }) {
  const receipt = validateGateReceipt({ gate, receiptId });
  // An audit gate proves the tests ran; it says nothing about architecture. Accepting a subject
  // that is also under architecture review requires the eight AQ outcomes for this exact candidate,
  // so a functional PASS can never be mistaken for architecture ACCEPT.
  const subjectId = receipt.job ?? null;
  if (subjectId) {
    const subject = withRegistry((s) => s.jobs?.[subjectId] ?? null, { readOnly: true });
    if (subject?.kind !== "architect-review") withRegistry((s) => {
      const aq = architectureGateReceipt(s, subjectId);
      if (!aq.ok) throw new OrchError("architecture_gate_unsatisfied", `${subjectId}: ${aq.reason} ${JSON.stringify(aq.blocking ?? aq.missing ?? "")}`);
    }, { readOnly: true });
  }
  withRegistry((s) => {
    s.acceptances[gate] = { receiptId, by, at: iso() };
  });
  appendEvent({ type: "gate.accepted", gate, receiptId, by });
  return { gate, receiptId, status: "ACCEPTED" };
}

// ---------- git integration lane ----------

function git(args, opts = {}) {
  const r = spawnSync(GIT, args, { cwd: REPO_ROOT, encoding: "utf8", maxBuffer: 64 * 1024 * 1024, windowsHide: true, ...opts });
  if (r.error) throw new OrchError("git_unavailable", r.error.message);
  return { code: r.status, out: r.stdout ?? "", err: r.stderr ?? "" };
}

function gitStatusMap() {
  const r = git(["status", "--porcelain=v1", "-z", "--untracked-files=all"]);
  if (r.code !== 0) throw new OrchError("git_status_failed", r.err.trim());
  const map = new Map();
  const parts = r.out.split("\0");
  for (let i = 0; i < parts.length; i++) {
    const entry = parts[i];
    if (!entry) continue;
    const xy = entry.slice(0, 2);
    map.set(entry.slice(3), xy);
    if (xy[0] === "R" || xy[0] === "C") i++;
  }
  return map;
}

export function integrate({ leaseId, token, paths, message, dryRun, push }) {
  const cfg = loadConfig();
  if (!paths.length) throw new OrchError("bad_request", "--paths required");
  const rel = paths.map((p) => path.relative(REPO_ROOT, path.resolve(REPO_ROOT, p)).replace(/\\/g, "/"));
  if (rel.some((p) => p.startsWith(".."))) throw new OrchError("path_outside_repo", rel.join(","));
  const lease = withRegistry((s) => requireLease(s, leaseId, token, Date.now()), { readOnly: true });
  if (!lease.resources.includes("res:git-index")) throw new OrchError("git_index_not_leased", `${leaseId} does not hold res:git-index`);
  const outOfLease = rel.filter((p) => {
    const t = `path:${normPath(p)}`;
    return !lease.resources.some((r) => r.startsWith("path:") && (r === t || t.startsWith(`${r}/`)));
  });
  if (outOfLease.length) {
    appendEvent({ type: "integrate.rejected", reason: "path_outside_lease", leaseId, paths: outOfLease });
    throw new OrchError("path_outside_lease", outOfLease.join(", "), { outOfLease });
  }
  const branch = git(["rev-parse", "--abbrev-ref", "HEAD"]).out.trim();
  if (branch !== cfg.branch || cfg.protectedBranches.includes(branch)) throw new OrchError("branch_not_allowed", branch);
  const staged = git(["diff", "--cached", "--name-only"]).out.trim();
  if (staged) throw new OrchError("foreign_staged_changes", staged.split(/\r?\n/).join(", "));
  const before = gitStatusMap();
  const requestedSet = new Set(rel);
  for (const p of rel) {
    if (git(["check-ignore", "-q", "--", p]).code === 0) throw new OrchError("path_ignored", p);
    const changed = [...before.keys()].some((k) => k === p || k.startsWith(`${p}/`));
    if (!changed) throw new OrchError("path_unchanged", p);
  }
  const protectedDirty = [...before.keys()].filter((k) => ![...requestedSet].some((p) => k === p || k.startsWith(`${p}/`)));
  const head = git(["rev-parse", "HEAD"]).out.trim();
  const dry = git(["add", "--dry-run", "--", ...rel]);
  if (dry.code !== 0) throw new OrchError("git_add_dry_run_failed", dry.err.trim());
  const wouldStage = dry.out.split(/\r?\n/).map((l) => l.match(/^add '(.+)'$/)?.[1]).filter(Boolean);
  const stray = wouldStage.filter((p) => ![...requestedSet].some((r) => p === r || p.startsWith(`${r}/`)));
  if (stray.length) throw new OrchError("scope_mismatch", stray.join(", "));
  const report = { leaseId, token: lease.token, branch, head, wouldStage, protectedDirtyCount: protectedDirty.length, dryRun: !!dryRun };
  if (dryRun) {
    appendEvent({ type: "integrate.dry_run_ok", ...report });
    return report;
  }
  const add = git(["add", "--", ...rel]);
  if (add.code !== 0) throw new OrchError("git_add_failed", add.err.trim());
  const nowStaged = git(["diff", "--cached", "--name-only"]).out.trim().split(/\r?\n/).filter(Boolean);
  const bad = nowStaged.filter((p) => !wouldStage.includes(p));
  if (bad.length || nowStaged.length !== wouldStage.length) {
    git(["restore", "--staged", "--", ...rel]);
    throw new OrchError("staged_set_mismatch", `staged ${nowStaged.join(",")} expected ${wouldStage.join(",")}`);
  }
  const commit = git(["commit", "-m", message || `chore(orchestration): integrate ${rel.join(", ")}`]);
  if (commit.code !== 0) throw new OrchError("git_commit_failed", commit.err.trim() || commit.out.trim());
  const after = gitStatusMap();
  const disturbed = protectedDirty.filter((k) => after.get(k) !== before.get(k));
  const commitSha = git(["rev-parse", "HEAD"]).out.trim();
  let remoteSha = null;
  if (push) {
    const p = git(["push", "origin", `HEAD:refs/heads/${branch}`]);
    if (p.code !== 0) throw new OrchError("git_push_failed", p.err.trim());
    remoteSha = git(["ls-remote", "origin", `refs/heads/${branch}`]).out.split(/\s/)[0];
  }
  const result = { ...report, commitSha, remoteSha, protectedDisturbed: disturbed };
  appendEvent({ type: "integrate.committed", ...result });
  return result;
}

// ---------- build/runtime lane ----------

export function lane({ holder, resources, ttlSec, holdMs, dryRun, argv, waitTimeoutMs = 600000 }) {
  const req = { holder, resources, ttlSec: ttlSec ?? 900, purpose: dryRun ? "lane-dry-run" : "lane" };
  let res = withRegistry((s) => {
    const r = acquire(s, req);
    if (r.granted) return { leaseId: r.lease.id, token: r.lease.token };
    return { queueId: enqueue(s, req), reason: r.reason, conflicts: r.conflicts };
  });
  if (res.queueId) {
    appendEvent({ type: "lane.queued", queueId: res.queueId, holder: holder.id, reason: res.reason, blockedBy: [...new Set(res.conflicts.map((c) => c.leaseId))] });
    const deadline = Date.now() + waitTimeoutMs;
    for (;;) {
      const granted = withRegistry((s) => {
        const leaseId = s.queueGrants[res.queueId];
        if (!leaseId) return null;
        delete s.queueGrants[res.queueId];
        return { leaseId, token: s.leases[leaseId].token };
      });
      if (granted) {
        res = { ...granted, queuedFor: res.queueId };
        break;
      }
      if (Date.now() > deadline) throw new OrchError("lane_wait_timeout", res.queueId);
      sleepSync(200);
    }
  }
  appendEvent({ type: "lane.acquired", holder: holder.id, leaseId: res.leaseId, token: res.token, queuedFor: res.queuedFor ?? null, dryRun: !!dryRun });
  let exitCode = 0;
  try {
    if (dryRun) {
      sleepSync(holdMs ?? 1500);
      withRegistry((s) => {
        s.counters.laneDryRuns += 1;
      });
    } else {
      const r = spawnSync(argv[0], argv.slice(1), { cwd: REPO_ROOT, stdio: "inherit", windowsHide: true });
      exitCode = r.status ?? 1;
      withRegistry((s) => {
        s.counters.builds += 1;
      });
    }
  } finally {
    withRegistry((s) => release(s, { leaseId: res.leaseId, token: res.token, reason: dryRun ? "lane dry-run complete" : "lane complete" }));
    appendEvent({ type: "lane.released", holder: holder.id, leaseId: res.leaseId });
  }
  return { ...res, exitCode, dryRun: !!dryRun };
}

// ---------- Paperclip client ----------

function apiBase(cfg) {
  const env = process.env.PAPERCLIP_API_URL;
  if (env) return env.replace(/\/+$/, "").endsWith("/api") ? env.replace(/\/+$/, "") : `${env.replace(/\/+$/, "")}/api`;
  return cfg.paperclip.apiUrl;
}

async function pc(cfg, method, p, body) {
  const headers = { "content-type": "application/json" };
  if (process.env.PAPERCLIP_API_KEY) headers.authorization = `Bearer ${process.env.PAPERCLIP_API_KEY}`;
  if (process.env.PAPERCLIP_RUN_ID) headers["x-paperclip-run-id"] = process.env.PAPERCLIP_RUN_ID;
  const res = await fetch(`${apiBase(cfg)}${p}`, { method, headers, body: body ? JSON.stringify(body) : undefined });
  const text = await res.text();
  let json = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {}
  if (!res.ok) throw new OrchError("paperclip_http", `${method} ${p} -> ${res.status} ${text.slice(0, 300)}`);
  return json;
}

// ---------- READY queue / DAG dispatcher ----------

// Dispatch pool. A deterministic coordinator has no agent identity and no model, so it is never a
// dispatch candidate. Review/plan jobs go only to the architect; product jobs only to workers that
// actually have an agent identity.
export function allAgents(cfg) {
  const pool = cfg.workers.filter((w) => w.agentId).map((w) => ({ ...w, role: "worker" }));
  if (cfg.architect?.agentId) pool.push({ ...cfg.architect, role: "architect" });
  return pool;
}

// Which pool may take this job. Role is decided by job kind, never by arrival order, so a product
// slice can never be handed to the architect and a review can never be handed to a worker.
export function eligiblePool(cfg, job) {
  const wantsArchitect = job.kind === "architect-review";
  return allAgents(cfg).filter((w) => (wantsArchitect ? w.role === "architect" : w.role === "worker"));
}

// A job's packet identity is the hash of what was actually accepted (its receipt packet plus the
// receipt id/gates/counts), never a caller-supplied field. A downstream dependency may only be
// released by an architect approval whose packetSha equals this derived value.
export function packetShaOf(job) {
  if (!job?.receipt) return null;
  const r = job.receipt;
  const body = { id: r.id ?? null, gates: r.gates ?? null, status: r.status ?? null, counts: r.counts ?? null, packet: r.packet ?? null };
  return sha256(JSON.stringify(body));
}

// Store the same derived identity that dependency and architect checks consume.
export function recordJobReceipt(job, receipt) {
  job.receipt = receipt;
  job.packetSha = packetShaOf(job);
  return job.packetSha;
}

export function depsSatisfied(state, job) {
  const missing = [];
  for (const dep of job.deps ?? []) {
    const other = state.jobs[dep.job];
    if (dep.require === "receipt") {
      // A receipt that binds no packet proves no deliverable exists. Accepting it would let a
      // contract-only "receipt" release downstream product work, which is exactly the failure mode
      // the dependency rule exists to prevent.
      if (!other || other.status !== "ACCEPTED" || !other.receipt) missing.push(`${dep.job}:receipt`);
      else if (!other.receipt.packet) missing.push(`${dep.job}:receipt-without-packet`);
      else if (packetShaOf(other) !== other.packetSha) missing.push(`${dep.job}:receipt-packet-mismatch`);
    } else if (dep.require === "architect-approval") {
      const approval = state.approvals[dep.job];
      if (!approval || approval.verdict !== "APPROVED") missing.push(`${dep.job}:architect-approval`);
      else if (!other?.receipt || !other.packetSha || approval.packetSha !== packetShaOf(other) || other.packetSha !== packetShaOf(other)) missing.push(`${dep.job}:approval-stale`);
    } else {
      missing.push(`${dep.job}:${dep.require}:unknown-requirement`);
    }
  }
  return missing;
}

export function addJobs(state, { jobs, approval, batch }) {
  if (!approval) throw new OrchError("approval_required", "a preapproval reference is required to admit jobs");
  const added = [];
  for (const j of jobs) {
    if (state.jobs[j.id]) throw new OrchError("job_exists", j.id);
    state.jobs[j.id] = {
      ...j,
      batch,
      approval,
      status: "PLANNED",
      waitReason: null,
      history: [{ at: iso(), status: "PLANNED" }],
      issueId: null,
      issueIdentifier: null,
      assignee: null,
      leaseId: null,
      receipt: null,
    };
    added.push(j.id);
  }
  for (const id of added) refreshJob(state, state.jobs[id]);
  return added;
}

function setStatus(job, status, reason) {
  if (job.status === status && job.waitReason === (reason ?? null)) return;
  job.status = status;
  job.waitReason = reason ?? null;
  job.history.push({ at: iso(), status, reason: reason ?? null });
  appendEvent({ type: "job.status", job: job.id, status, reason: reason ?? null });
}

function refreshJob(state, job) {
  if (!["PLANNED", "READY", "WAITING_DEPENDENCY"].includes(job.status)) return;
  const missing = depsSatisfied(state, job);
  if (missing.length) setStatus(job, "WAITING_DEPENDENCY", missing.join(","));
  else if (job.status !== "READY") setStatus(job, "READY", null);
}

async function workerAvailability(cfg, state, worker, job) {
  if (!worker.agentId) return { ok: false, reason: worker.availability ?? "UNAVAILABLE", detail: worker.reason };
  const missingCaps = (job.requires ?? []).filter((c) => !(worker.capabilities ?? []).includes(c));
  if (missingCaps.length) return { ok: false, reason: "capability", detail: missingCaps.join(",") };
  const busy = Object.values(state.jobs).find((j) => j.assignee === worker.agentId && ["RUNNING", "VERIFYING"].includes(j.status));
  if (busy) return { ok: false, reason: "busy", detail: busy.id };
  const agent = await pc(cfg, "GET", `/agents/${worker.agentId}`);
  if (["paused", "terminated", "pending_approval", "error"].includes(agent.status)) return { ok: false, reason: "UNAVAILABLE/PAUSED", detail: agent.status };
  if (agent.status === "running") return { ok: false, reason: "busy", detail: "paperclip status running" };
  const remaining = (agent.budgetMonthlyCents ?? 0) - (agent.spentMonthlyCents ?? 0);
  const need = job.estimateCents ?? cfg.defaults.jobEstimateCents;
  if (agent.budgetMonthlyCents && remaining < need) return { ok: false, reason: "budget", detail: `remaining ${remaining}c < ${need}c` };
  return { ok: true, agent };
}

// Dependency briefing for the paths a job leases, produced from the local Graphify graph.
// Deliberately a subprocess: graphify owns its graph format, and re-implementing traversal here
// would drift from the tool that builds it. Offline by construction (GRAPHIFY_BACKEND=none).
function buildGraphBrief({ paths, budget, repoRoot }) {
  const r = spawnSync(process.execPath, [path.join(import.meta.dirname, "tooba-graph-brief.mjs"), `--paths=${paths.join(",")}`, `--budget=${budget}`, "--json"], {
    cwd: repoRoot,
    encoding: "utf8",
    env: { ...process.env, GRAPHIFY_BACKEND: "none" },
    timeout: 180000,
  });
  if (r.status !== 0) throw new OrchError("graph_brief_failed", (r.stderr || r.stdout || "graphify failed").slice(0, 200));
  return JSON.parse(r.stdout);
}

function envelope(cfg, job, lease, packet, ctx, graphBrief) {
  const graphExcerpt = graphBrief ? graphBrief.briefings.map((b) => ({ path: b.path, header: b.header, nodes: (b.nodes ?? []).slice(0, 6) })) : null;
  const lines = [
    `Tooba Paperclip job ${job.id} (batch ${job.batch}). Normative policy: ${cfg.policy} (read it first). Task authority: ${job.approval}.`,
    `Lease ${lease.id} token ${lease.token}; exclusive resources: ${lease.resources.join(" ; ")}; expires ${lease.expiresAt}.`,
    "Write ONLY inside the leased paths. Writes outside the lease and git add/commit/push/stash/reset/checkout are blocked by the lease guard; do not try to bypass it.",
    "Do not release, renew or revoke this lease yourself; the coordinator releases it after verifying your result.",
    "Do not touch other issues, other dirty files, ports :3000/:5088, proxy, models or budgets. Do not create subtasks or reassign.",
  ];
  if (job.skills?.length) {
    // A skill name alone is a promise; a path is an instruction. Emit the file each skill resolves
    // to, and mark any that the repository registry does not contain instead of letting the worker
    // silently discover there was nothing to load.
    const lines2 = job.skills.map((name) => {
      const file = path.join(cfg.repoRoot ?? process.cwd(), ".cursor", "skills", name, "SKILL.md");
      return fs.existsSync(file)
        ? `- ${name}: read ${path.relative(cfg.repoRoot ?? process.cwd(), file)}`
        : `- ${name}: NOT PRESENT in the repository registry (report this, do not invent its contents)`;
    });
    lines.push("Required skill(s):", ...lines2);
  }
  if (job.graph) lines.push(`Required local Graphify orientation (offline, GRAPHIFY_BACKEND=none): ${job.graph}`);
  // A dependency briefing is produced from the graph for the paths this job actually leases, so the
  // worker does not spend tokens rediscovering its own surroundings.
  if (job.graphBrief) {
    lines.push("", `Dependency briefing (graph ${graphBrief?.trust ?? "unknown"}, offline):`, "```json", JSON.stringify(graphExcerpt, null, 1).slice(0, 6000), "```");
  }
  // The shared brief is written once per batch by the architect and sliced per job. A worker must
  // not re-derive what a sibling already established, so the slice is placed before the task text.
  if (ctx) {
    lines.push("", "Scope of work — do NOT re-analyse the whole repository, this slice is authoritative:", renderContext(ctx));
  }
  lines.push("", job.instructions.trim());
  if (packet) lines.push("", "Compact review packet (JSON):", "```json", JSON.stringify(packet, null, 1), "```");
  return lines.join("\n");
}

export async function dispatch({ only, log = console.log } = {}) {
  const cfg = loadConfig();
  const plan = withRegistry((s) => {
    for (const j of Object.values(s.jobs)) refreshJob(s, j);
    return Object.values(s.jobs)
      .filter((j) => j.status === "READY" && (!only || j.id === only))
      .sort((a, b) => (a.priority ?? 9) - (b.priority ?? 9));
  });
  const pool = eligiblePool(cfg, { kind: null });
  const decisions = [];
  for (const job of plan) {
    const candidates = eligiblePool(cfg, job).filter((w) => !job.assignTo || w.key === job.assignTo);
    const skips = [];
    let chosen = null;
    const fresh = withRegistry((s) => s, { readOnly: true });
    for (const w of candidates) {
      const av = await workerAvailability(cfg, fresh, w, job);
      if (av.ok && !chosen) chosen = w;
      else if (!av.ok) skips.push({ worker: w.key, reason: av.reason, detail: av.detail ?? null });
    }
    if (!chosen) {
      withRegistry((s) => setStatus(s.jobs[job.id], "READY", `no_eligible_worker`));
      decisions.push({ job: job.id, dispatched: false, skips });
      appendEvent({ type: "dispatch.skipped", job: job.id, skips });
      continue;
    }
    const leaseRes = withRegistry((s) => {
      const r = acquire(s, {
        holder: { id: chosen.agentId, name: chosen.name, key: chosen.key },
        job: job.id,
        resources: job.resources,
        ttlSec: job.leaseTtlSec ?? cfg.defaults.leaseTtlSec,
        purpose: `job ${job.id}`,
      });
      if (!r.granted) setStatus(s.jobs[job.id], "READY", `${r.reason}:${[...new Set(r.conflicts.map((c) => c.leaseId))].join(",")}`);
      return r;
    });
    if (!leaseRes.granted) {
      decisions.push({ job: job.id, dispatched: false, lease: leaseRes.reason, conflicts: leaseRes.conflicts, skips });
      appendEvent({ type: "dispatch.lease_denied", job: job.id, reason: leaseRes.reason, conflicts: leaseRes.conflicts });
      continue;
    }
    const lease = leaseRes.lease;
    appendEvent({ type: "lease.granted", leaseId: lease.id, token: lease.token, holder: lease.holder, job: job.id, resources: lease.resources });
    let packet = null;
    if (job.kind === "architect-review") {
      const subject = withRegistry((s) => s.jobs[job.subject], { readOnly: true });
      packet = subject?.receipt?.packet ?? null;
      if (!packet) throw new OrchError("packet_missing", `no receipt packet for ${job.subject}`);
    }
    // Context is mandatory for workers: a job without its slice would force the worker to derive
    // the brief itself, which is exactly the duplicated analysis this layer exists to prevent.
    // Architect and review jobs are scoped by audience rather than by job slice.
    const audience = job.kind === "architect-review" ? "review" : "worker";
    const ctx = contextFor(job.batch, { audience, jobId: job.id });
    if (!ctx && audience === "worker") {
      withRegistry((s) => release(s, { leaseId: lease.id, token: lease.token, reason: "missing shared context" }));
      appendEvent({ type: "dispatch.context_missing", job: job.id, batch: job.batch });
      decisions.push({ job: job.id, dispatched: false, reason: "context_missing", batch: job.batch });
      continue;
    }
    // Dependency briefing for the leased paths. Cheap (offline graph traversal), and it removes the
    // most common duplicated work: each worker re-reading the tree to learn its own surroundings.
    let graphBrief = null;
    if (cfg.graphBriefing?.enabled !== false && Array.isArray(job.resources)) {
      const leasedPaths = job.resources.filter((r) => typeof r === "string" && r.startsWith("path:")).map((r) => r.slice(5));
      if (leasedPaths.length) {
        try {
          graphBrief = buildGraphBrief({ paths: leasedPaths, budget: cfg.graphBriefing?.budget ?? 250, repoRoot: cfg.repoRoot ?? process.cwd() });
        } catch (e) {
          appendEvent({ type: "dispatch.graph_brief_failed", job: job.id, error: e.message });
          graphBrief = null;
        }
      }
    }
    try {
      const parentId = await ensureBatchParent(cfg, job.batch);
      const issue = await pc(cfg, "POST", `/companies/${cfg.paperclip.companyId}/issues`, {
        title: `[${job.batch}] ${job.id} ${job.title}`.slice(0, 240),
        description: envelope(cfg, job, lease, packet, ctx, graphBrief),
        projectId: cfg.paperclip.projectId,
        parentId,
        assigneeAgentId: chosen.agentId,
        status: "todo",
        priority: "medium",
      });
      withRegistry((s) => {
        const j = s.jobs[job.id];
        j.issueId = issue.id;
        j.issueIdentifier = issue.identifier;
        j.assignee = chosen.agentId;
        j.assigneeKey = chosen.key;
        j.leaseId = lease.id;
        j.dispatchedAt = iso();
        // Record the brief digest this job was dispatched against, so a later edit to the shared
        // context is detectable rather than silently grading a worker against text it never saw.
        j.contextDigest = ctx?.digest ?? null;
        s.leases[lease.id].task = issue.id;
        s.counters.dispatches += 1;
        setStatus(j, "RUNNING", null);
      });
      appendEvent({ type: "dispatch.assigned", job: job.id, worker: chosen.key, agentId: chosen.agentId, issue: issue.identifier, issueId: issue.id, leaseId: lease.id, skips });
      decisions.push({ job: job.id, dispatched: true, worker: chosen.key, issue: issue.identifier, leaseId: lease.id, token: lease.token, skips });
      log(`dispatched ${job.id} -> ${chosen.key} ${issue.identifier} lease ${lease.id}/${lease.token}`);
    } catch (e) {
      withRegistry((s) => release(s, { leaseId: lease.id, token: lease.token, reason: `dispatch failed: ${e.message}` }));
      appendEvent({ type: "dispatch.failed", job: job.id, error: e.message });
      throw e;
    }
  }
  return decisions;
}

async function ensureBatchParent(cfg, batch) {
  const existing = withRegistry((s) => s.batches?.[batch]?.parentIssueId ?? null, { readOnly: true });
  if (existing) return existing;
  const issue = await pc(cfg, "POST", `/companies/${cfg.paperclip.companyId}/issues`, {
    title: `[${batch}] orchestration batch (coordinator-owned; Hermes dispatcher)`,
    description: `Coordinator-owned grouping issue for batch ${batch}. Policy: ${cfg.policy}. Not assigned; children are dispatched by scripts/orchestration/tooba-orch.mjs.`,
    projectId: cfg.paperclip.projectId,
    status: "todo",
    priority: "low",
  });
  withRegistry((s) => {
    s.batches = s.batches ?? {};
    s.batches[batch] = { parentIssueId: issue.id, parentIdentifier: issue.identifier, createdAt: iso() };
  });
  appendEvent({ type: "batch.parent_created", batch, issue: issue.identifier, issueId: issue.id });
  return issue.id;
}

async function runText(cfg, run) {
  const parts = [JSON.stringify(run.resultJson ?? {}), run.stdoutExcerpt ?? "", run.lastAssistantSnippet ?? ""];
  return parts.join("\n");
}

export async function verifyJob(cfg, job, run) {
  if (run.status !== "succeeded") return { ok: false, detail: `run ${run.id} ${run.status}` };
  // Product acceptance may not be inferred from "the run finished". A product job must declare a
  // real gate/anchor and a deterministic verify type; bare success is smoke-only, and any
  // marker-based check ignores markers that appear inside quoted evidence blocks.
  if (job.product === true) {
    if (!job.gate) return { ok: false, detail: "product job has no gate/anchor" };
    if (!job.verify || job.verify.type === "run-succeeded") return { ok: false, detail: "product job cannot be accepted on run-succeeded alone" };
  }
  let gateEvidence = null;
  if (job.product === true) {
    // A gate label or a success marker is not evidence. Require a recorded, still-valid
    // acceptance of the issued gate before producing a product receipt.
    const accepted = withRegistry((s) => s.acceptances[job.gate], { readOnly: true });
    if (!accepted?.receiptId) return { ok: false, detail: "product gate has no accepted receipt" };
    try {
      const receipt = validateGateReceipt({ gate: job.gate, receiptId: accepted.receiptId, requireEvidence: true });
      gateEvidence = { id: receipt.id, gate: job.gate, inputDigest: receipt.inputs.digest, evidenceSha: receipt.evidence.sha256 };
    } catch (e) {
      return { ok: false, detail: `product gate receipt rejected: ${e.message}` };
    }
  }
  const v = job.verify ?? { type: "run-succeeded" };
  if (v.type === "run-succeeded") return { ok: true, detail: "run succeeded" };
  if (v.type === "file-contains") {
    const abs = path.resolve(REPO_ROOT, v.path);
    if (!fs.existsSync(abs)) return { ok: false, detail: `missing ${v.path}` };
    const body = fs.readFileSync(abs, "utf8");
    const missing = (v.all ?? [v.text]).filter((t) => !body.includes(t));
    if (missing.length) return { ok: false, detail: `missing markers ${missing.join(",")}` };
    const present = (v.absent ?? []).filter((p) => fs.existsSync(path.resolve(REPO_ROOT, p)));
    if (present.length) return { ok: false, detail: `must not exist: ${present.join(",")}` };
    return { ok: true, detail: `${v.path} sha256 ${sha256(body)}`, artifactSha: sha256(body), ...(gateEvidence ? { gateEvidence } : {}) };
  }
  if (v.type === "output-contains") {
    const comments = job.issueId ? await pc(cfg, "GET", `/issues/${job.issueId}/comments`) : [];
    const text = `${await runText(cfg, run)}\n${JSON.stringify(comments ?? [])}`;
    const missing = (v.all ?? [v.text]).filter((t) => !text.includes(t));
    return missing.length ? { ok: false, detail: `missing markers ${missing.join(",")}` } : { ok: true, detail: `markers present in run/comments`, artifactSha: sha256(text), ...(gateEvidence ? { gateEvidence } : {}) };
  }
  return { ok: false, detail: `unknown verify type ${v.type}` };
}

// Strip fenced code blocks and inline code from free text before reading any verdict marker:
// a quoted or pasted "TOOBA-ARCHITECT-VERDICT: APPROVED" inside evidence is not a decision.
export function unquoted(text) {
  return String(text ?? "")
    .replace(/```[\s\S]*?```/g, "")
    .replace(/`[^`]*`/g, "")
    .replace(/>.*$/gm, "");
}

export function parseVerdict(text) {
  const body = unquoted(text);
  const approved = /TOOBA-ARCHITECT-VERDICT:\s*APPROVED/.test(body);
  const rejected = /TOOBA-ARCHITECT-VERDICT:\s*REJECTED/.test(body);
  if (approved === rejected) return null; // neither, or contradictory
  return { verdict: approved ? "APPROVED" : "REJECTED", count: (body.match(/TOOBA-ARCHITECT-VERDICT:\s*(APPROVED|REJECTED)/g) ?? []).length };
}

export async function reconcile({ log = console.log } = {}) {
  const cfg = loadConfig();
  const running = withRegistry((s) => Object.values(s.jobs).filter((j) => j.status === "RUNNING"), { readOnly: true });
  for (const job of running) {
    const runs = (await pc(cfg, "GET", `/issues/${job.issueId}/runs`)) ?? [];
    const mine = runs.filter((r) => Date.parse(r.createdAt) >= Date.parse(job.dispatchedAt) - 5000);
    if (!mine.length) continue;
    if (mine.some((r) => !r.finishedAt)) continue;
    const latest = mine.sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt))[0];
    if (latest.status !== "succeeded" && latest.scheduledRetryAt && Date.parse(latest.scheduledRetryAt) > Date.now()) continue;
    const run = await pc(cfg, "GET", `/heartbeat-runs/${latest.runId ?? latest.id}`);
    withRegistry((s) => setStatus(s.jobs[job.id], "VERIFYING", null));
    const v = await verifyJob(cfg, job, run);
    const head = git(["rev-parse", "HEAD"]).out.trim();
    const receipt = {
      job: job.id,
      issue: job.issueIdentifier,
      issueId: job.issueId,
      runId: run.id,
      runStatus: run.status,
      agentId: job.assignee,
      verify: v,
      baseSha: head,
      at: iso(),
    };
    receipt.packet = { task: job.id, issue: job.issueIdentifier, baseSha: head, resources: job.resources, run: run.id, runStatus: run.status, verify: v.detail, artifactSha: v.artifactSha ?? null, ...(v.gateEvidence ? { gateEvidence: v.gateEvidence } : {}) };
    receipt.packetSha = packetShaOf({ receipt });
    let approval = null;
    if (v.ok && job.kind === "architect-review") {
      const text = `${await runText(cfg, run)}\n${JSON.stringify((await pc(cfg, "GET", `/issues/${job.issueId}/comments`)) ?? [])}`;
      const parsed = parseVerdict(text);
      const subject = withRegistry((s) => s.jobs[job.subject], { readOnly: true });
      const expected = subject?.receipt ? packetShaOf(subject) : null;
      // An architect decision counts only when it is one unambiguous, unquoted verdict, issued by
      // the review issue's own run, against the exact current candidate packet.
      const authentic = !!(parsed && parsed.count === 1 && expected && subject.packetSha === expected && run.issueId === job.issueId);
      if (authentic) {
        approval = { subject: job.subject, verdict: parsed.verdict, by: job.assignee, issue: job.issueIdentifier, runId: run.id, packetSha: expected, at: iso() };
      } else {
        appendEvent({
          type: "architect.verdict_rejected",
          job: job.id,
          subject: job.subject,
          reason: !parsed ? "no_unambiguous_verdict" : parsed.count > 1 ? "ambiguous_verdict" : !expected ? "subject_packet_missing" : subject.packetSha !== expected ? "packet_mismatch" : "run_not_bound_to_review_issue",
        });
      }
    }
    withRegistry((s) => {
      const j = s.jobs[job.id];
      recordJobReceipt(j, receipt);
      const lease = s.leases[j.leaseId];
      if (lease?.status === "active") release(s, { leaseId: lease.id, token: lease.token, reason: `job ${j.id} ${v.ok ? "verified" : "failed verification"}` });
      if (approval) s.approvals[job.subject] = approval;
      if (!v.ok) setStatus(j, "BLOCKED", `verification_failed: ${v.detail}`);
      else if (job.kind === "architect-review" && !approval) setStatus(j, "BLOCKED", "architect verdict marker missing");
      else setStatus(j, "ACCEPTED", job.acceptance ?? "deterministic-smoke");
      for (const other of Object.values(s.jobs)) refreshJob(s, other);
    });
    appendEvent({ type: "job.receipt", job: job.id, ok: v.ok, detail: v.detail, runId: run.id, packetSha: receipt.packetSha, approval });
    if (approval) appendEvent({ type: "architect.approval", ...approval });
    try {
      const issue = await pc(cfg, "GET", `/issues/${job.issueId}`);
      if (!["done", "cancelled"].includes(issue.status)) {
        await pc(cfg, "PATCH", `/issues/${job.issueId}`, {
          status: v.ok ? "done" : "blocked",
          comment: `Coordinator verification ${v.ok ? "PASS" : "FAIL"} for ${job.id}: ${v.detail}. Run ${run.id} (${run.status}). Lease ${job.leaseId} released. Packet sha256 ${receipt.packetSha}.`,
        });
      }
    } catch (e) {
      appendEvent({ type: "issue.close_failed", job: job.id, error: e.message });
    }
    log(`reconciled ${job.id}: ${v.ok ? "ACCEPTED" : "BLOCKED"} (${v.detail})`);
  }
}

export async function watch({ maxMinutes = 30, untilIdle = true, log = console.log } = {}) {
  const cfg = loadConfig();
  const deadline = Date.now() + maxMinutes * 60000;
  let busy = false;
  let again = false;
  let wakeups = 0;
  let done;
  const finished = new Promise((r) => (done = r));
  const settled = () =>
    withRegistry(
      (s) => {
        const jobs = Object.values(s.jobs);
        return jobs.length > 0 && !jobs.some((j) => ["RUNNING", "VERIFYING"].includes(j.status));
      },
      { readOnly: true },
    );
  const cycle = async (source) => {
    if (busy) {
      again = true;
      return;
    }
    busy = true;
    try {
      do {
        again = false;
        wakeups += 1;
        appendEvent({ type: "watch.cycle", source });
        await reconcile({ log });
        await dispatch({ log });
      } while (again);
    } catch (e) {
      appendEvent({ type: "watch.error", error: e.message });
      log(`watch error: ${e.message}`);
    } finally {
      busy = false;
    }
    if (untilIdle && settled()) done("settled");
    if (Date.now() > deadline) done("deadline");
  };
  let ws = null;
  let debounce = null;
  const connect = () => {
    const url = `${apiBase(cfg).replace(/^http/, "ws")}/companies/${cfg.paperclip.companyId}/events/ws`;
    ws = new WebSocket(url);
    ws.onopen = () => appendEvent({ type: "watch.ws_open" });
    ws.onmessage = (m) => {
      let type = "message";
      try {
        type = JSON.parse(m.data).type ?? type;
      } catch {}
      clearTimeout(debounce);
      debounce = setTimeout(() => cycle(`event:${type}`), 1500);
    };
    ws.onclose = () => {
      if (Date.now() < deadline) setTimeout(connect, 3000);
    };
    ws.onerror = () => {};
  };
  connect();
  const safety = setInterval(() => cycle("safety-reconcile"), (cfg.defaults.safetyReconcileSec ?? 20) * 1000);
  const hard = setTimeout(() => done("deadline"), maxMinutes * 60000);
  await cycle("start");
  const reason = await finished;
  clearInterval(safety);
  clearTimeout(hard);
  clearTimeout(debounce);
  try {
    ws.onclose = null;
    ws.close();
  } catch {}
  appendEvent({ type: "watch.stopped", reason, cycles: wakeups });
  return { reason, cycles: wakeups };
}

// ---------- hooks (only active inside Paperclip runs) ----------

export function guardDecision({ agentId, taskId, tool, input, payload, strict = false }) {
  // A Paperclip run always carries its agent id in the environment. If a runtime that does
  // carry the id (Hermes) reports it absent, the guard has no identity to check against: fail
  // closed instead of silently allowing an unguarded write.
  if (!agentId) {
    if (payload?.hook_event_name || process.env.PAPERCLIP_RUN_ID) return { allowed: false, reason: "unguarded_runtime" };
    return { allowed: true, skipped: "not a Paperclip run" };
  }
  // Code-executing tools bypass shell classification entirely, so they are refused here rather
  // than in one adapter's hook only. Every runtime goes through guardDecision.
  if (CODE_TOOLS.has(String(tool ?? "").toLowerCase())) {
    return { allowed: false, reason: "code_tool_forbidden", target: String(tool ?? "") };
  }
  // The architect reviews; it does not write. `writeEnforcement: "read-only-review"` used to be a
  // config declaration that no code read, so an architect run holding a repo-wide lease could edit
  // the very diff it was meant to judge. The check keys off the architect's agent id — never its
  // adapter type, because workers share the same adapter.
  //
  // Shell is delegated rather than special-cased: classifyShell already refuses every mutating
  // command and only admits read-only ones, which is exactly the architect's contract. Duplicating
  // that logic here would create a second rule set to drift out of sync.
  if (architectAgentIds().has(String(agentId))) {
    const toolName = String(tool ?? "");
    const command = input?.command ?? input?.cmd;
    if (typeof command === "string") {
      const shell = classifyShell({ command, strict });
      if (!shell.allowed) return shell;
      return { allowed: true, skipped: "architect read-only shell" };
    }
    if (resolvesWriteTarget(input, toolName)) {
      return { allowed: false, reason: "architect_read_only", target: toolName };
    }
  }
  return withRegistry(
    (s) => {
      const command = input?.command ?? input?.cmd;
      if (typeof command === "string") {
        const readonly = /^\s*(\$env:)?TOOBA_READONLY\s*=/.test(command) || /\$env:TOOBA_READONLY\s*=/.test(command);
        const shell = classifyShell({ command, strict });
        if (!shell.allowed) return shell;
        if (readonly) return { allowed: true, reason: "readonly_mode", skipped: "read-only agent" };
        return checkGitCommand(s, { agentId, command });
      }
      const files = [];
      for (const k of ["file_path", "filePath", "notebook_path", "path"]) if (typeof input?.[k] === "string") files.push(input[k]);
      // MultiEdit carries an array of edits, each with its own target. Reading only the scalar path
      // keys let a batched edit reach a file outside the lease with no path ever being checked.
      if (Array.isArray(input?.edits)) {
        for (const e of input.edits) {
          for (const k of ["file_path", "filePath", "path"]) if (typeof e?.[k] === "string") files.push(e[k]);
        }
      }
      const patch = input?.patchText ?? input?.patch;
      if (typeof patch === "string") for (const m of patch.matchAll(/^\*\*\* (?:Add|Update|Delete) File: (.+)$/gm)) files.push(m[1].trim());
      // A mutating tool with no resolvable target is refused, not waved through: an empty path list
      // is exactly what an unrecognised payload shape produces.
      if (!files.length) {
        if (MUTATING_TOOL.test(String(tool ?? ""))) return { allowed: false, reason: "unresolved_write_target", target: String(tool ?? "") };
        return { allowed: true, skipped: `no path in ${tool}` };
      }
      for (const f of files) {
        const d = checkWrite(s, { agentId, taskId, filePath: f });
        if (!d.allowed) return d;
      }
      return { allowed: true, files };
    },
    { readOnly: true },
  );
}

function hookClaude() {
  const agentId = process.env.PAPERCLIP_AGENT_ID;
  const raw = fs.readFileSync(0, "utf8");
  let evt = {};
  try {
    evt = JSON.parse(raw || "{}");
  } catch {
    // A payload we cannot parse is a payload we cannot vet.
    process.stderr.write("Tooba lease guard: unparseable_hook_payload\n");
    return 2;
  }
  if (!agentId) {
    // A Paperclip CLI run always carries its agent id. An event that arrives without one is not a
    // Paperclip run, so it must not inherit a worker's lease. It may still be the repository owner
    // working directly, which is a distinct, separately authorised path.
    return hookOwnerOrFailClosed(evt);
  }
  const d = guardDecision({ agentId, taskId: process.env.PAPERCLIP_TASK_ID, tool: evt.tool_name, input: evt.tool_input, payload: evt });
  appendEvent({ type: d.allowed ? "guard.allow" : "guard.deny", runtime: "claude", agentId, tool: evt.tool_name, reason: d.reason ?? d.skipped ?? null, target: d.target ?? null });
  if (d.allowed) return 0;
  process.stderr.write(`Tooba lease guard: ${d.reason} ${d.target ?? ""}. Write only inside your leased paths (docs/architecture/TOOBA-AI-ORCHESTRATION-STANDARD.md).\n`);
  return 2;
}

// ---- owner path -----------------------------------------------------------------------------
// The repository owner works directly in Desktop, which carries no PAPERCLIP_AGENT_ID. That must
// not be treated as a worker (no identity to bind a lease to) but it also must not be an open
// door (any unknown agent would then be "the owner"). It is admitted only through a recorded,
// expiring, path-scoped owner grant whose token lives in a file the owner created themselves.
const OWNER_RE = /^owner:[a-z0-9][a-z0-9._-]{2,63}$/;

// The owner identity is derived from the machine account, not supplied by the caller, so a session
// that passes no flag cannot pick a name to impersonate someone else.
function deriveOwnerId() {
  const raw = (process.env.USERNAME || process.env.USER || os.userInfo().username || "unknown").toLowerCase();
  const safe = raw.replace(/[^a-z0-9._-]/g, "-").replace(/^[^a-z0-9]+/, "").slice(0, 40) || "unknown";
  return `owner:${safe}`;
}

function repoRevision() {
  const r = spawnSync(GIT, ["-C", REPO_ROOT, "rev-parse", "--abbrev-ref", "HEAD"], { encoding: "utf8" });
  const h = spawnSync(GIT, ["-C", REPO_ROOT, "rev-parse", "HEAD"], { encoding: "utf8" });
  return { branch: (r.stdout || "").trim() || null, head: (h.stdout || "").trim() || null };
}

export function ownerGrantPath() {
  return process.env.TOOBA_OWNER_GRANT || path.join(stateDir(), "owner-grant.json");
}

export function readOwnerGrant(now = Date.now(), sessionIdForDecision = undefined) {
  const file = ownerGrantPath();
  if (!fs.existsSync(file)) return { present: false };
  let g;
  try {
    g = JSON.parse(fs.readFileSync(file, "utf8"));
  } catch {
    return { present: true, valid: false, reason: "owner_grant_unparseable" };
  }
  if (!OWNER_RE.test(String(g.ownerId ?? ""))) return { present: true, valid: false, reason: "owner_grant_bad_identity" };
  if (!g.token) return { present: true, valid: false, reason: "owner_grant_missing_token" };
  if (!Array.isArray(g.resources) || !g.resources.length) return { present: true, valid: false, reason: "owner_grant_no_scope" };
  if (g.revokedAt) return { present: true, valid: false, reason: "owner_grant_revoked" };
  // A pinned grant requires the session id to be present AND to match. Treating absence as consent
  // let any payload that simply omitted session_id bypass the pin entirely (found by the architect).
  if (g.sessionId) {
    if (sessionIdForDecision === undefined || sessionIdForDecision === null || String(sessionIdForDecision) === "") {
      return { present: true, valid: false, reason: "owner_grant_session_required" };
    }
    if (String(g.sessionId) !== String(sessionIdForDecision)) {
      return { present: true, valid: false, reason: "owner_grant_other_session" };
    }
  }
  if (now > Date.parse(g.expiresAt)) return { present: true, valid: false, reason: "owner_grant_expired" };
  // Normalise on read so a hand-written relative scope and a generated absolute scope are compared
  // in the same canonical form. Without this a grant written as `src/x` never covers `src/x/file`.
  try {
    g.resources = g.resources.map((r) => normResource(String(r)));
  } catch {
    return { present: true, valid: false, reason: "owner_grant_bad_scope" };
  }
  return { present: true, valid: true, grant: g };
}

// Every admitted owner write goes to the same event log workers use, tagged so the two are never
// confused. An owner action is auditable exactly like a worker action.
export function ownerDecision({ evt, now = Date.now() }) {
  const file = path.join(stateDir(), "owner-grant.json");
  if (!fs.existsSync(file)) {
    return {
      allowed: false,
      reason: "owner_grant_missing",
      target: file,
      hint: "run: node scripts/orchestration/tooba-orch.mjs owner grant --paths <dir> --ttl 120",
    };
  }
  const state = readOwnerGrant(now, evt.session_id ?? undefined);
  if (!state.valid) return { allowed: false, reason: state.reason, target: file };

  const g = state.grant;
  const tool = String(evt.tool_name ?? "");
  if (CODE_TOOLS.has(tool.toLowerCase())) return { allowed: false, reason: "code_tool_forbidden", target: tool };

  // A shell command is never admitted on the owner grant: the guard cannot prove what an arbitrary
  // shell does, and the owner path exists for edits, not for escaping the lease model. Read-only
  // inspection is still permitted because it changes nothing.
  const command = evt.tool_input?.command ?? evt.tool_input?.cmd;
  if (typeof command === "string") {
    const shell = classifyShell({ command, strict: false });
    if (!shell.allowed) return { allowed: false, reason: `${shell.reason}_on_owner_path`, target: tool };
    return { allowed: true, reason: "owner_readonly", ownerId: g.ownerId, readonly: true };
  }

  const files = [];
  for (const k of ["file_path", "filePath", "notebook_path", "path"]) {
    if (typeof evt.tool_input?.[k] === "string") files.push(evt.tool_input[k]);
  }
  if (Array.isArray(evt.tool_input?.edits)) {
    for (const e of evt.tool_input.edits) {
      for (const k of ["file_path", "filePath", "path"]) if (typeof e?.[k] === "string") files.push(e[k]);
    }
  }
  if (!files.length) {
    return { allowed: false, reason: MUTATING_TOOL.test(tool) ? "unresolved_write_target" : "no_path_on_owner_path", target: tool };
  }

  for (const f of files) {
    // Compare in the same namespace. `target` carries the `path:` prefix; the grant base must too,
    // otherwise an exact match can never succeed and only prefix tests would ever run.
    const target = `path:${normPath(f)}`;
    const covered = g.resources.some((r) => {
      const n = normResource(r);
      if (!n.startsWith("path:")) return false;
      return target === n || target.startsWith(`${n}/`);
    });
    if (!covered) return { allowed: false, reason: "owner_path_outside_grant", target, ownerId: g.ownerId };
  }
  return { allowed: true, reason: "owner_write", ownerId: g.ownerId, files };
}

function hookOwnerOrFailClosed(evt) {
  const isHookEvent = Boolean(evt.hook_event_name) || Boolean(process.env.PAPERCLIP_RUN_ID);
  if (!isHookEvent) return 0;

  // A run that identifies itself as a managed Paperclip run but lost its agent id is a broken
  // managed runtime, not the owner. Downgrading it to the owner path would hand a worker the
  // owner's scope, so it fails closed before the grant is even consulted.
  if (process.env.PAPERCLIP_RUN_ID) {
    appendEvent({ type: "guard.deny", runtime: "claude", reason: "unguarded_runtime", tool: evt.tool_name ?? null });
    process.stderr.write("Tooba lease guard: unguarded_runtime (managed run with no agent identity; not the owner path)\n");
    return 2;
  }

  const d = ownerDecision({ evt });
  appendEvent({
    type: d.allowed ? "owner.allow" : "owner.deny",
    runtime: "claude-owner",
    ownerId: d.ownerId ?? null,
    tool: evt.tool_name ?? null,
    reason: d.reason ?? null,
    target: d.target ?? null,
  });
  if (d.allowed) return 0;

  if (d.reason === "owner_grant_missing") {
    process.stderr.write(
      `Tooba owner path (owner_grant_missing): no owner grant is active, and this run carries no\n` +
        `Paperclip identity, so it is not a worker either. Open the owner path explicitly:\n` +
        `    node scripts/orchestration/tooba-orch.mjs owner grant --paths <dir> --ttl 120\n` +
        `  ${d.hint ?? ""}\n`,
    );
    return 2;
  }
  process.stderr.write(`Tooba owner path refused: ${d.reason} ${d.target ?? ""}\n`);
  return 2;
}

// Hermes shell hook (`hooks.pre_tool_call`, fail_closed). Hermes passes the run env to the hook
// process; a run it does not identify is refused rather than allowed.
// Hermes shell hook (`hooks.pre_tool_call`, fail_closed).
// Identity comes from the real Paperclip run env: PAPERCLIP_AGENT_ID names the agent and
// PAPERCLIP_RUN_ID names the run. A run that identifies its agent authoritatively can never be
// downgraded to a `local:<os-user>:<pid>` holder, because the lease registry would then never see
// the agent the job was dispatched to and write admission would silently target the wrong holder.
function hermesIdentity(env = process.env) {
  const agentId = env.PAPERCLIP_AGENT_ID || null;
  const runId = env.PAPERCLIP_RUN_ID || null;
  const agentName = env.PAPERCLIP_AGENT_NAME || null;
  return { agentId, runId, agentName };
}

// The holder this Hermes session acts as. `--holder` may only *narrow* the identity to the same
// agent; it may never claim another agent's lease or invent a local holder inside an identified run.
function hermesHolder(opts, identity) {
  const explicit = opts.holder || null;
  if (explicit && identity.agentId && explicit !== identity.agentId) {
    throw new OrchError("holder_mismatch", `${explicit} is not the run's agent ${identity.agentId}`);
  }
  if (!identity.agentId) {
    // Fail closed: a Paperclip run that did not export its agent cannot act under a local identity,
    // because write admission would then never match the dispatched agent's lease.
    if (identity.runId) throw new OrchError("identity_required", `run ${identity.runId} did not export PAPERCLIP_AGENT_ID`);
    return { id: `local:${process.env.USERNAME || "operator"}:${process.pid}`, name: "unidentified-local", runId: null, identified: false };
  }
  return { id: identity.agentId, name: identity.agentName || identity.agentId, runId: identity.runId, identified: true };
}

function hookHermes() {
  const raw = fs.readFileSync(0, "utf8");
  let evt = {};
  try {
    evt = JSON.parse(raw || "{}");
  } catch {
    appendEvent({ type: "guard.deny", runtime: "hermes", reason: "unparseable_hook_payload" });
    process.stdout.write(JSON.stringify({ action: "block", message: "Tooba lease guard: unparseable hook payload" }));
    return 0;
  }
  const identity = hermesIdentity(process.env);
  const agentId = identity.agentId;
  const taskId = process.env.PAPERCLIP_TASK_ID || null;
  // Fail closed on code-executing tools: they bypass shell classification entirely.
  const toolName = String(evt.tool_name ?? "");
  if (CODE_TOOLS.has(toolName.toLowerCase())) {
    appendEvent({ type: "hermes.hook.block", agentId, tool: toolName, reason: "code_tool_forbidden" });
    process.stdout.write(JSON.stringify({ action: "block", message: `Tooba lease guard: code_tool_forbidden ${toolName}. Use the Write/Edit tools inside your leased paths and the fenced runner (tooba-orch.mjs test|integrate) for builds and git; code execution tools are not admitted.` }));
    return 0;
  }
  // Real Hermes identity must reach the registry: an identified run whose agent has no active
  // lease cannot be treated as an anonymous local operator. Record the holder on every decision.
  let holder = null;
  try {
    holder = hermesHolder({}, identity);
  } catch (e) {
    appendEvent({ type: "guard.deny", runtime: "hermes", reason: e.code ?? "holder_unresolved" });
    process.stdout.write(JSON.stringify({ action: "block", message: `Tooba lease guard: ${e.code ?? "holder_unresolved"} ${e.message ?? ""}` }));
    return 0;
  }
  const d = guardDecision({ agentId, taskId, tool: evt.tool_name, input: evt.tool_input ?? evt.args, payload: evt, strict: process.env.TOOBA_READONLY === "1" });
  appendEvent({ type: d.allowed ? "guard.allow" : "guard.deny", runtime: "hermes", agentId, holder: holder.id, identified: holder.identified, runId: holder.runId, tool: evt.tool_name, reason: d.reason ?? d.skipped ?? null, target: d.target ?? d.detail ?? null });
  if (d.allowed) return 0;
  process.stdout.write(JSON.stringify({ action: "block", message: `Tooba lease guard: ${d.reason} ${d.target ?? d.detail ?? ""}. Writes go only to your leased paths via the Write/Edit tools; git, builds and tests go through the fenced runner (docs/architecture/TOOBA-AI-ORCHESTRATION-STANDARD.md).` }));
  appendEvent({ type: "hermes.hook.block", tool: evt.tool_name, reason: d.reason });
  return 0;
}

// ---------- CLI ----------

function parseArgs(argv) {
  const opts = { _: [] };
  const dd = argv.indexOf("--");
  const head = dd >= 0 ? argv.slice(0, dd) : argv;
  opts.command = dd >= 0 ? argv.slice(dd + 1) : [];
  for (let i = 0; i < head.length; i++) {
    const a = head[i];
    if (a.startsWith("--")) {
      const key = a.slice(2);
      const next = head[i + 1];
      if (next === undefined || next.startsWith("--")) opts[key] = true;
      else {
        opts[key] = next;
        i++;
      }
    } else opts._.push(a);
  }
  return opts;
}

const list = (v) => (typeof v === "string" ? v.split(",").map((x) => x.trim()).filter(Boolean) : []);

function holderFrom(opts) {
  const env = process.env;
  const identity = hermesIdentity(env);
  const explicit = opts.holder || null;
  // An identified Paperclip run may not claim a foreign holder: the lease must name the dispatched
  // agent or write admission will target a holder the registry never granted.
  if (identity.agentId) {
    if (explicit && explicit !== identity.agentId) {
      throw new OrchError("holder_mismatch", `${explicit} is not this run's agent ${identity.agentId}`);
    }
    return { id: identity.agentId, name: identity.agentName || identity.agentId, runId: identity.runId };
  }
  const id = explicit || `local:${env.USERNAME || "operator"}:${process.pid}`;
  return { id, name: opts["holder-name"] || id, runId: env.PAPERCLIP_RUN_ID || null };
}

function out(obj) {
  process.stdout.write(`${JSON.stringify(obj, null, 2)}\n`);
}

async function main(argv) {
  const opts = parseArgs(argv);
  const [cmd, sub] = opts._;
  switch (cmd) {
    case "lease": {
      if (sub === "acquire") {
        const req = { holder: holderFrom(opts), task: opts.task || null, job: opts.job || null, resources: list(opts.resources), ttlSec: Number(opts.ttl || 1800), purpose: opts.purpose || null };
        const r = withRegistry((s) => {
          const g = acquire(s, req);
          if (!g.granted && opts.queue) return { ...g, queueId: enqueue(s, req) };
          return g;
        });
        appendEvent({ type: r.granted ? "lease.granted" : r.queueId ? "lease.queued" : "lease.denied", leaseId: r.lease?.id ?? null, token: r.lease?.token ?? null, holder: req.holder, resources: req.resources, reason: r.reason ?? null, queueId: r.queueId ?? null });
        out(r);
        return r.granted ? 0 : 3;
      }
      if (sub === "renew") {
        const l = withRegistry((s) => renew(s, { leaseId: opts.lease, token: opts.token, ttlSec: Number(opts.ttl || 1800) }));
        appendEvent({ type: "lease.renewed", leaseId: l.id, expiresAt: l.expiresAt });
        out(l);
        return 0;
      }
      if (sub === "release") {
        const r = withRegistry((s) => release(s, { leaseId: opts.lease, token: opts.token, reason: opts.reason, callerAgentId: process.env.PAPERCLIP_AGENT_ID || null }));
        appendEvent({ type: "lease.released", leaseId: r.lease.id, token: r.lease.token, grantedFromQueue: r.granted });
        out(r);
        return 0;
      }
      if (sub === "revoke") {
        const lease = withRegistry((s) => s.leases[opts.lease], { readOnly: true });
        if (!lease) throw new OrchError("lease_unknown", opts.lease);
        const verified = await verifyHolderTerminated(lease, opts);
        const r = withRegistry((s) => revoke(s, { leaseId: opts.lease, reason: opts.reason, verified }));
        appendEvent({ type: "lease.revoked", leaseId: r.lease.id, token: r.lease.token, verified, grantedFromQueue: r.granted });
        out(r);
        return 0;
      }
      if (sub === "check-write") {
        const d = withRegistry((s) => checkWrite(s, { agentId: opts.holder, taskId: opts.task, filePath: opts.path }), { readOnly: true });
        appendEvent({ type: d.allowed ? "guard.allow" : "guard.deny", runtime: "cli", agentId: opts.holder, reason: d.reason ?? null, target: d.target });
        out(d);
        return d.allowed ? 0 : 3;
      }
      break;
    }
    case "test": {
      const r = runTest({ gate: opts.gate, inputs: list(opts.inputs), argv: opts.command, executor: opts.executor || holderFrom(opts).id, retryReason: opts["retry-reason"] });
      const { files, ...inputs } = r.receipt.inputs;
      out({ reused: r.reused, receipt: { ...r.receipt, inputs } });
      return r.receipt.status === "PASS" ? 0 : 1;
    }
    case "accept": {
      out(acceptGate({ gate: opts.gate, receiptId: opts.receipt, by: opts.by || holderFrom(opts).id }));
      return 0;
    }
    case "architecture": {
      if (sub === "record") {
        const gates = JSON.parse(fs.readFileSync(path.resolve(opts.file), "utf8"));
        out(
          recordArchitectReview({
            subject: opts.subject,
            candidateSha: opts.candidate,
            packetSha: opts.packet || null,
            gates,
            reviewedBy: opts.by || holderFrom(opts).id,
            evidencePath: opts.evidence || null,
          }),
        );
        return 0;
      }
      if (sub === "check") {
        const r = withRegistry((s) => architectureGateReceipt(s, opts.subject), { readOnly: true });
        out(r);
        return r.ok ? 0 : 1;
      }
      throw new OrchError("bad_request", "architecture record|check");
    }
    case "integrate": {
      out(integrate({ leaseId: opts.lease, token: opts.token, paths: list(opts.paths), message: opts.message, dryRun: !!opts["dry-run"], push: !!opts.push }));
      return 0;
    }
    case "lane": {
      out(lane({ holder: holderFrom(opts), resources: list(opts.resources), ttlSec: Number(opts.ttl || 900), holdMs: Number(opts["hold-ms"] || 1500), dryRun: !!opts["dry-run"], argv: opts.command }));
      return 0;
    }
    case "job": {
      if (sub === "add") {
        const file = JSON.parse(fs.readFileSync(path.resolve(opts.file), "utf8"));
        const added = withRegistry((s) => addJobs(s, { jobs: file.jobs, approval: opts.approval || file.approval, batch: opts.batch || file.batch }));
        appendEvent({ type: "jobs.added", batch: opts.batch || file.batch, jobs: added, approval: opts.approval || file.approval });
        out({ added });
        return 0;
      }
      break;
    }
    case "dispatch":
      out(await dispatch({ only: opts.job }));
      return 0;
    case "reconcile":
      await reconcile();
      return 0;
    case "watch":
      out(await watch({ maxMinutes: Number(opts["max-minutes"] || 30), untilIdle: !opts.forever }));
      return 0;
    case "status": {
      const s = withRegistry((st) => st, { readOnly: true });
      out({
        counters: s.counters,
        activeLeases: Object.values(s.leases).filter((l) => l.status === "active").map((l) => ({ id: l.id, token: l.token, holder: l.holder.name ?? l.holder.id, job: l.job, resources: l.resources, expiresAt: l.expiresAt })),
        waitQueue: s.waitQueue.map((q) => ({ id: q.id, holder: q.holder.id, resources: q.resources })),
        jobs: Object.values(s.jobs).map((j) => ({ id: j.id, status: j.status, waitReason: j.waitReason, worker: j.assigneeKey ?? null, issue: j.issueIdentifier, leaseId: j.leaseId })),
        approvals: s.approvals,
        acceptances: s.acceptances,
        receipts: Object.values(s.receipts).map((r) => ({ id: r.id, gates: r.gates, status: r.status, counts: r.counts, reuseCount: r.reuseCount, executor: r.executor, elapsedMs: r.elapsedMs })),
      });
      return 0;
    }
    case "whoami": {
      const agentId = process.env.PAPERCLIP_AGENT_ID || null;
      const leases = withRegistry((s) => Object.values(s.leases).filter((l) => l.status === "active" && l.holder.id === agentId), { readOnly: true });
      out({ agentId, taskId: process.env.PAPERCLIP_TASK_ID || null, runId: process.env.PAPERCLIP_RUN_ID || null, leases });
      return 0;
    }
    case "owner": {
      const sub2 = argv[1];
      if (sub2 === "grant") {
        const g2 = parseArgs(argv.slice(2));
        const paths = String(g2.paths ?? "").split(",").map((p) => p.trim()).filter(Boolean);
        if (!paths.length) throw new OrchError("bad_request", "owner grant needs --paths <a,b>");
        const ttl = Math.min(Math.max(Number(g2.ttl ?? 120), 30), 7200);
        // Default identity is derived from the repository, not from the caller, so an unfamiliar
        // session cannot claim to be a different owner by passing a flag it chose itself.
        const actorId = g2.owner ? String(g2.owner) : deriveOwnerId();
        if (!OWNER_RE.test(String(actorId ?? ""))) {
          throw new OrchError("bad_request", `owner identity must look like owner:<name>, got ${actorId}`);
        }
        // The scope is validated against the repository before it is written: a grant outside the
        // worktree could never be honoured by a Desktop session rooted here.
        const resolved = paths.map((p) => {
          const norm = normResource(p.startsWith("path:") ? p : `path:${p}`);
          return norm.slice(5);
        });
        for (const r of resolved) {
          const rel = path.relative(normPath(REPO_ROOT), r);
          if (rel.startsWith("..") || path.isAbsolute(rel)) {
            throw new OrchError("bad_request", `${r} is outside the repository; a grant cannot cover it`);
          }
        }
        const now2 = Date.now();
        const previous = readOwnerGrant(now2);
        const rev2 = repoRevision();
        const grant = {
          ownerId: actorId,
          token: sha256(`${actorId}|${now2}|${Math.random()}`).slice(0, 32),
          resources: paths.map((p) => normResource(p.startsWith("path:") ? p : `path:${p}`)),
          grantedAt: iso(now2),
          expiresAt: iso(now2 + ttl * 1000),
          ttlSec: ttl,
          revokedAt: null,
          branch: rev2.branch,
          head: rev2.head,
          // A grant can be pinned to one Claude session. When it is, an event from a different
          // session is refused even inside the granted paths, so the window cannot be reused by
          // whatever else happens to run in this worktree.
          sessionId: g2.session ? String(g2.session) : null,
        };
        fs.mkdirSync(stateDir(), { recursive: true });
        fs.writeFileSync(ownerGrantPath(), JSON.stringify(grant, null, 2));
        appendEvent({
          type: "owner.grant",
          ownerId: actorId,
          resources: grant.resources,
          expiresAt: grant.expiresAt,
          previous: previous.valid ? previous.grant.token : null,
        });
        out({ granted: true, ownerId: actorId, file: ownerGrantPath(), resources: grant.resources, expiresAt: grant.expiresAt, ttlSec: ttl });
        return 0;
      }
      if (sub2 === "status") {
        // `readOwnerGrant` without a session id reports a pinned grant as `session_required`, which
        // is correct for a decision but actively misleading as a status read: an operator checking
        // the grant sees "invalid" while Desktop is being admitted normally. Status therefore
        // reports validity apart from the pin and states the pin separately.
        const file = ownerGrantPath();
        if (!fs.existsSync(file)) return out({ file, present: false }), 0;
        const g = JSON.parse(fs.readFileSync(file, "utf8"));
        const ttlExpired = Date.now() > Date.parse(g.expiresAt);
        out({
          file,
          present: true,
          valid: !g.revokedAt && !ttlExpired,
          reason: g.revokedAt ? "owner_grant_revoked" : ttlExpired ? "owner_grant_expired" : "owner_grant_valid",
          ownerId: g.ownerId ?? null,
          resources: (g.resources ?? []).map((r) => normResource(String(r))),
          grantedAt: g.grantedAt ?? null,
          expiresAt: g.expiresAt ?? null,
          ttlSec: g.ttlSec ?? null,
          sessionPinned: !!g.sessionId,
        });
        return 0;
      }
      if (sub2 === "revoke") {
        const file = ownerGrantPath();
        if (!fs.existsSync(file)) return out({ revoked: false, reason: "owner_grant_missing" }), 0;
        const g = JSON.parse(fs.readFileSync(file, "utf8"));
        g.revokedAt = iso();
        fs.writeFileSync(file, JSON.stringify(g, null, 2));
        appendEvent({ type: "owner.revoke", ownerId: g.ownerId ?? null });
        out({ revoked: true, ownerId: g.ownerId ?? null });
        return 0;
      }
      throw new OrchError("bad_request", "usage: owner grant --paths a,b --ttl 120 | owner status | owner revoke");
    }
    case "hook":
      if (sub === "claude") return hookClaude();
      if (sub === "hermes") return hookHermes();
      break;
    case "cost": {
      const rep = await import("./tooba-orch.report.mjs");
      const data = await rep.collect();
      const report = rep.buildReport(data);
      if (sub === "json") return out(report), 0;
      const md = rep.renderMarkdown(report);
      const target = path.join(stateDir(), "runtime", "cost-report.md");
      fs.mkdirSync(path.dirname(target), { recursive: true });
      fs.writeFileSync(target, md);
      fs.writeFileSync(path.join(stateDir(), "runtime", "cost-report.json"), JSON.stringify(report, null, 2));
      process.stdout.write(md + "\n");
      process.stderr.write(`written: ${target}\n`);
      return 0;
    }
    case "supervise": {
      const sup = await import("./tooba-orch.supervisor.mjs");
      if (sub === "start") {
        const r = await sup.start({ startedBy: process.env.USERNAME || "operator" });
        out(r);
        return r.started || r.reason === "already_running" ? 0 : 3;
      }
      if (sub === "stop") {
        const r = await sup.stop();
        out(r);
        return r.stopped || r.reason === "already_stopped" || r.reason === "already_stopping" ? 0 : 3;
      }
      if (sub === "status") {
        out(sup.statusSummary());
        return 0;
      }
      if (sub === "__run") {
        const ledger = await sup.runLoop();
        out(ledger);
        // A runtime that could not adopt the supervisor record was refused; otherwise the loop
        // has ended after an operator stop or a crash, so release ownership durably. Durable
        // queue/receipts/jobs live in state.json and survive; the lock must not outlive us.
        if (!ledger?.refused) {
          const fsx = await import("node:fs");
          const px = await import("node:path");
          const rt = sup.runtimeDir();
          fsx.rmSync(px.join(rt, "supervisor.json"), { force: true });
          fsx.rmSync(px.join(rt, "supervisor.lock"), { recursive: true, force: true });
          const st = JSON.parse(fsx.existsSync(px.join(rt, "status.json")) ? fsx.readFileSync(px.join(rt, "status.json"), "utf8") : "{}");
          if (st.state !== "STOPPED") {
            fsx.writeFileSync(px.join(rt, "last-exit.json"), JSON.stringify({ at: new Date().toISOString(), state: st.state, pid: process.pid, cause: st.cause ?? null }, null, 2));
            fsx.writeFileSync(px.join(rt, "status.json"), JSON.stringify({ ...st, state: st.state === "DRAINING" ? "DRAINING" : "BLOCKED", cause: st.state === "DRAINING" ? st.cause : `supervisor exited unexpectedly: ${st.cause ?? "unknown"}`, pid: null, updatedAt: new Date().toISOString() }, null, 2));
          }
        }
        return 0;
      }
      if (sub === "probe") {
        const pre = await sup.preflight(loadConfig(), { probe: true });
        out(pre);
        return pre.ok ? 0 : 3;
      }
      if (sub === "preflight") {
        const pre = await sup.preflight(loadConfig(), { probe: false });
        out(pre);
        return pre.ok ? 0 : 3;
      }
      break;
    }
    default:
      break;
  }
  process.stderr.write(
    "usage: tooba-orch <lease acquire|renew|release|revoke|check-write> | test --gate G --inputs a,b -- cmd | accept --gate G --receipt R | integrate --lease L --token T --paths a,b [--dry-run] | lane --resources r1,r2 [--dry-run] | job add --file F --approval REF | dispatch | reconcile | watch | status | whoami | hook claude|hermes | supervise start|stop|status\n",
  );
  return 64;
}

async function verifyHolderTerminated(lease, opts) {
  if (opts["holder-pid"]) {
    const pid = Number(opts["holder-pid"]);
    return pidAlive(pid) ? { holderTerminated: false } : { holderTerminated: true, method: "pid-dead", pid };
  }
  if (lease.task) {
    const cfg = loadConfig();
    const runs = (await pc(cfg, "GET", `/issues/${lease.task}/runs`)) ?? [];
    const active = runs.filter((r) => !r.finishedAt);
    return active.length ? { holderTerminated: false, activeRuns: active.map((r) => r.id ?? r.runId) } : { holderTerminated: true, method: "paperclip-runs-terminal", runs: runs.length };
  }
  return { holderTerminated: false, reason: "no verifiable holder (pass --holder-pid or lease must reference a Paperclip issue)" };
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) {
  main(process.argv.slice(2))
    .then((code) => process.exit(code ?? 0))
    .catch((e) => {
      appendEvent({ type: "cli.error", code: e.code ?? null, message: e.message });
      process.stderr.write(`${e.message}\n`);
      process.exit(e instanceof OrchError ? 3 : 1);
    });
}

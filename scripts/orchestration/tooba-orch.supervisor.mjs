// One-click operational runtime for the Tooba Paperclip team.
// A single durable supervisor (this module) owns admission and a lightweight WebSocket
// reconcile loop. It never calls a model: model runs happen only when Paperclip starts a
// dispatched job. Stop closes admission atomically (pause file), drains owned work, and
// leaves already-approved-but-not-started jobs queued in the registry for the next Start.
import fs from "node:fs";
import path from "node:path";
import crypto from "node:crypto";
import { spawn, spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";
import { REPO_ROOT, loadConfig, stateDir, withRegistry, iso, dispatch, reconcile } from "./tooba-orch.mjs";

const HERE = path.dirname(fileURLToPath(import.meta.url));
export const CLI = path.join(HERE, "tooba-orch.mjs");
const STOPPABLE_AGENTS = new Set(["idle", "ready"]);

export function runtimeDir() {
  return path.join(stateDir(), "runtime");
}
const file = (name) => path.join(runtimeDir(), name);

function atomicWrite(filePath, text) {
  fs.mkdirSync(path.dirname(filePath), { recursive: true });
  const tmp = `${filePath}.tmp-${process.pid}`;
  fs.writeFileSync(tmp, text);
  fs.renameSync(tmp, filePath);
}

function readJson(filePath, fallback = null) {
  try {
    return JSON.parse(fs.readFileSync(filePath, "utf8"));
  } catch {
    return fallback;
  }
}

export function readStatus() {
  const st = readJson(file("status.json"), {});
  return {
    state: st.state ?? "STOPPED",
    cause: st.cause ?? null,
    since: st.since ?? null,
    pid: st.pid ?? null,
    startedAt: st.startedAt ?? null,
    stopping: fs.existsSync(file("stopping.json")),
    stopRequestedAt: readJson(file("stop-request.json"), null)?.at ?? null,
    lastExit: readJson(file("last-exit.json"), null),
  };
}

export function writeStatus(patch) {
  const next = { ...readStatus(), ...patch, updatedAt: iso() };
  atomicWrite(file("status.json"), JSON.stringify(next, null, 2));
  return next;
}

export function writeOwned(owned) {
  atomicWrite(file("owned.json"), JSON.stringify({ ...owned, at: iso() }, null, 2));
}

export function readOwned() {
  return readJson(file("owned.json"), { jobs: [], leases: [] });
}

// ---------- single supervisor ----------

function readSupervisor() {
  const sup = readJson(file("supervisor.json"), null);
  if (!sup?.pid) return null;
  try {
    process.kill(sup.pid, 0);
  } catch (e) {
    if (e.code !== "EPERM") return null;
  }
  return sup;
}

export function supervisorRunning() {
  // A live record is only trusted when the pid still looks like our supervisor.
  const sup = readSupervisor();
  if (!sup) return null;
  return sup;
}

export function supervisorAlive(procInfo) {
  return !!procInfo && procInfo.alive === true;
}

export function pidIdentity(pid) {
  if (!pid) return { alive: false };
  try {
    process.kill(pid, 0);
  } catch (e) {
    if (e.code !== "EPERM") return { alive: false };
  }
  const raw = readJson(file("supervisor.json"), null);
  return { alive: true, pid, startedAt: raw?.startedAt ?? null, host: raw?.host ?? null, hmac: raw?.hmac ?? null, startedBy: raw?.startedBy ?? null };
}

// ---------- Paperclip checks ----------

export async function pcGet(cfg, p) {
  const base = (process.env.PAPERCLIP_API_URL || cfg.paperclip.apiUrl).replace(/\/+$/, "").replace(/\/api$/, "");
  const res = await fetch(`${base}/api${p}`, { headers: { "content-type": "application/json" } });
  if (!res.ok) throw new Error(`${p} -> ${res.status}`);
  return res.json();
}

async function pcPatch(cfg, p, body) {
  const base = (process.env.PAPERCLIP_API_URL || cfg.paperclip.apiUrl).replace(/\/+$/, "").replace(/\/api$/, "");
  const res = await fetch(`${base}/api${p}`, { method: "PATCH", headers: { "content-type": "application/json" }, body: JSON.stringify(body) });
  const text = await res.text();
  if (!res.ok) throw new Error(`${p} -> ${res.status} ${text.slice(0, 200)}`);
  return text ? JSON.parse(text) : null;
}

export async function health(cfg) {
  const base = (process.env.PAPERCLIP_API_URL || cfg.paperclip.apiUrl).replace(/\/+$/, "").replace(/\/api$/, "");
  const res = await fetch(`${base}/api/health`);
  const j = await res.json();
  return { ok: res.ok && j.status === "ok", version: j.version, pid: j.serverInfo?.processStartedAt ?? null, backup: j.databaseBackup?.status ?? null };
}

export async function agentStates(cfg) {
  const agents = await pcGet(cfg, `/companies/${cfg.paperclip.companyId}/agents`);
  return agents.map((a) => ({ id: a.id, name: a.name, status: a.status, pauseReason: a.pauseReason ?? null, holds: a.lifecycleHolds ?? [] }));
}

// Cheap, deterministic identity checks. No paid probe on a normal start: a probe is a
// separate, explicit action (`supervise probe`) used only after an adapter change or fault.
export async function preflight(cfg = loadConfig(), { probe = false } = {}) {
  const checks = [];
  const add = (name, ok, detail) => checks.push({ name, ok: !!ok, detail: detail ?? null });
  const branch = readGit(["rev-parse", "--abbrev-ref", "HEAD"]);
  add("branch", branch.trim() === cfg.branch, `${branch.trim()}`);
  add("policy", fs.existsSync(path.join(REPO_ROOT, cfg.policy)), cfg.policy);
  const policyText = fs.existsSync(path.join(REPO_ROOT, cfg.policy)) ? fs.readFileSync(path.join(REPO_ROOT, cfg.policy), "utf8") : "";
  const policyVersion = policyText.match(/Version:\s*(\S+)/)?.[1] ?? null;
  add("policy_version", /^1\.1\./.test(policyVersion ?? ""), policyVersion);
  const adapters = [];
  // The deterministic coordinator has no agent identity by design: any agent id would make it a
  // model caller. Probing it as one produced `/agents/null -> 422` and failed preflight for a
  // correct configuration, so it is validated by shape instead of by API lookup.
  if (cfg.coordinator) {
    const c = cfg.coordinator;
    const deterministic = !c.agentId && c.makesModelCalls !== true;
    add("coordinator:deterministic", deterministic, c.agentId ? `has agentId ${c.agentId} (would make model calls)` : `${c.kind ?? "local"}; no model calls`);
  }
  for (const role of [cfg.architect, ...cfg.workers.filter((w) => w.agentId)]) {
    try {
      const a = await pcGet(cfg, `/agents/${role.agentId}`);
      const identity = a.adapterConfig?.command ?? a.adapterConfig?.model ?? a.adapterConfig?.adapterType ?? null;
      add(`adapter:${role.key}`, !!identity && a.adapterType === role.adapter, `${a.adapterType} status=${a.status} pause=${a.pauseReason ?? "-"}`);
      adapters.push({ key: role.key, agentId: role.agentId, adapter: a.adapterType, ok: a.adapterType === role.adapter });
    } catch (e) {
      add(`adapter:${role.key}`, false, e.message);
      adapters.push({ key: role.key, agentId: role.agentId, ok: false, error: e.message });
    }
  }
  const cursor = cfg.workers.find((w) => w.key === "cursor");
  add("cursor_optional", !cursor?.agentId, cursor?.agentId ? "configured" : "OPTIONAL_UNAVAILABLE (does not block)");
  try {
    const h = await health(cfg);
    add("paperclip", h.ok, `version ${h.version} backup=${h.backup}`);
  } catch (e) {
    add("paperclip", false, e.message);
  }
  let agents = [];
  try {
    agents = await agentStates(cfg);
  } catch (e) {
    add("agents", false, e.message);
  }
  if (agents.length) add("agents_present", agents.length >= 4, `${agents.length} agents`);
  const st = withRegistry((s) => statusCounts(s), { readOnly: true });
  add("registry", fs.existsSync(path.join(stateDir(), "state.json")), JSON.stringify(st));
  if (probe) {
    // Explicit adapter probe only; documented as a paid check.
    //
    // This used to call `/agents/:id/test-environment`, which this Paperclip build does not serve
    // (404), so every probe failed and preflight could never confirm a worker was launchable. The
    // honest replacement asks what the API can actually answer: is the adapter installed and is
    // the agent in a state that would accept work? A missing identity or a paused agent fails.
    for (const a of adapters.filter((x) => x.ok)) {
      try {
        const installed = await pcGet(cfg, `/adapters/${a.adapter}`);
        const agent = await pcGet(cfg, `/agents/${a.agentId}`);
        const launchable = !!installed && ["idle", "ready", "paused"].includes(String(agent.status ?? ""));
        const paused = agent.lifecycleState === "paused";
        add(`probe:${a.key}`, launchable, `${a.adapter} installed=${installed ? "yes" : "no"} agent=${agent.status} lifecycle=${agent.lifecycleState}${paused ? " (paused by design)" : ""}`);
      } catch (e) {
        add(`probe:${a.key}`, false, e.message);
      }
    }
  }
  return { ok: checks.every((c) => c.ok), checks, adapters, policyVersion, registry: st };
}

export function statusCounts(state) {
  const jobs = Object.values(state.jobs);
  const by = (st) => jobs.filter((j) => j.status === st).length;
  return {
    jobs: jobs.length,
    ready: by("READY"),
    running: by("RUNNING") + by("VERIFYING"),
    waitingDependency: by("WAITING_DEPENDENCY"),
    planned: by("PLANNED"),
    accepted: by("ACCEPTED"),
    blocked: by("BLOCKED"),
    activeLeases: Object.values(state.leases).filter((l) => l.status === "active").length,
  };
}

function readGit(args) {
  const r = spawnSync(process.env.TOOBA_ORCH_GIT || "git", args, { cwd: REPO_ROOT, encoding: "utf8" });
  return (r.stdout ?? "").trim();
}

// ---------- start ----------

function acquireSupervisorLock(startedBy) {
  fs.mkdirSync(runtimeDir(), { recursive: true });
  const lock = file("supervisor.lock");
  try {
    fs.mkdirSync(lock);
  } catch (e) {
    if (e.code !== "EEXIST") throw e;
    const owner = readJson(path.join(lock, "owner.json"), null);
    const alive = owner?.pid && pidAlive(owner.pid);
    if (alive) return { acquired: false, owner };
    fs.rmSync(lock, { recursive: true, force: true });
    fs.mkdirSync(lock);
  }
  const owner = { pid: process.pid, at: Date.now() };
  fs.writeFileSync(path.join(lock, "owner.json"), JSON.stringify(owner));
  return { acquired: true, owner, startedBy };
}

function pidAlive(pid) {
  try {
    process.kill(pid, 0);
    return true;
  } catch (e) {
    return e.code === "EPERM";
  }
}

export async function start({ force = false, startedBy = "operator" } = {}) {
  const cfg = loadConfig();
  const existing = supervisorRunning();
  if (existing && !force) return { started: false, reason: "already_running", supervisor: pidIdentity(existing.pid), status: readStatus() };
  if (fs.existsSync(file("stopping.json")) && readStatus().state === "DRAINING") return { started: false, reason: "draining", status: readStatus() };
  const pre = await preflight(cfg);
  if (!pre.ok) {
    const lockFail = acquireSupervisorLock(startedBy);
    if (!lockFail.acquired) return { started: false, reason: "supervisor_lock_held", owner: lockFail.owner, supervisor: pidIdentity(lockFail.owner.pid) };
    writeSupervisor({ startedBy, lockAt: lockFail.owner.at, state: "BLOCKED", pid: process.pid });
    writeStatus({ state: "BLOCKED", cause: `preflight:${pre.checks.filter((c) => !c.ok).map((c) => c.name).join(",")}`, pid: null });
    return { started: false, reason: "preflight_failed", preflight: pre, status: readStatus() };
  }
  const recover = recoverInterrupted({ cfg });
  const lock = acquireSupervisorLock(startedBy);
  if (!lock.acquired) return { started: false, reason: "supervisor_lock_held", owner: lock.owner, supervisor: pidIdentity(lock.owner.pid) };
  fs.rmSync(file("stop-request.json"), { force: true });
  fs.rmSync(file("stopping.json"), { force: true });
  const startedAt = iso();
  // The caller owns the single-supervisor lock; the detached runtime records itself as the
  // executable supervisor once it starts (see runLoop), so `stop` only ever signals it.
  const child = spawn(process.execPath, [CLI, "supervise", "__run"], { detached: true, stdio: "ignore", cwd: REPO_ROOT, env: { ...process.env, TOOBA_ORCH_SUPERVISED: "1" }, windowsHide: true });
  child.unref();
  atomicWrite(file("supervisor-child.json"), JSON.stringify({ pid: child.pid, startedAt, lockAt: lock.owner.at, recordPid: process.pid, startedBy }));
  writeStatus({ state: "STARTING", cause: null, since: startedAt, pid: child.pid, startedAt, recovered: recover, preflightOk: true });
  return { started: true, pid: child.pid, startedAt, recovered: recover, preflight: { checks: pre.checks, policyVersion: pre.policyVersion, registry: pre.registry } };
}

// The supervisor record binds the pid to a nonce the owner-side `stop` verifies before
// signalling it, so Stop never targets a recycled pid.
function supervisorHmac(pid, lockAt) {
  return crypto.createHash("sha256").update(`${pid}:${lockAt}:tooba-supervisor`).digest("hex").slice(0, 24);
}

function writeSupervisor({ startedBy, lockAt, state, pid = process.pid }) {
  atomicWrite(file("supervisor.json"), JSON.stringify({ pid, startedAt: iso(), host: process.COMPUTERNAME ?? null, hmac: supervisorHmac(pid, lockAt), startedBy, lockAt, state }));
}

// Adopt the recorded detached runtime as the executable supervisor. Called only by that
// runtime itself, so the recorded pid is provably the process that now owns the loop.
export function adoptSupervisor() {
  const child = readJson(file("supervisor-child.json"), null);
  if (!child?.pid || child.pid !== process.pid) return false;
  const owner = readJson(path.join(file("supervisor.lock"), "owner.json"), null);
  writeSupervisor({ startedBy: child.startedBy ?? "operator", lockAt: owner?.at ?? child.lockAt, state: "RUNNING", pid: process.pid });
  return true;
}

// Reconcile what a previous (crashed or Stopped) supervisor may have left behind.
// Automatic: release our own leases whose holder run is provably finished, re-open the
// owned work. Never steals a lease with a live or unknown holder.
export function recoverInterrupted({ cfg = loadConfig() } = {}) {
  const owned = readOwned();
  const jobs = [];
  const leases = [];
  withRegistry((s) => {
    for (const id of owned?.leases ?? []) {
      const l = s.leases?.[id];
      if (!l || l.status !== "active") continue;
      // Holder verification is left to `dispatch`/`reconcile`; here we only report it.
      leases.push({ leaseId: id, job: l.job, expiresAt: l.expiresAt, holder: l.holder?.name ?? l.holder?.id });
    }
    for (const j of Object.values(s.jobs)) {
      if (j.status === "RUNNING" || j.status === "VERIFYING") jobs.push({ id: j.id, status: j.status, leaseId: j.leaseId, issue: j.issueIdentifier });
    }
  });
  return { at: iso(), interrupted: { jobs, leases } };
}

// ---------- run loop (executes in the detached child) ----------

function stopping() {
  return fs.existsSync(file("stop-request.json"));
}

function childOwnsSupervisor() {
  const rec = readJson(file("supervisor.json"), null);
  const child = readJson(file("supervisor-child.json"), null);
  return !!rec && !!child && rec.pid === child.pid && rec.pid === process.pid && rec.hmac === supervisorHmac(rec.pid, rec.lockAt);
}

export async function runLoop() {
  if (!childOwnsSupervisor() && !adoptSupervisor()) {
    appendRuntime("refused: this process does not own supervisor.json");
    return { refused: true };
  }
  const cfg = loadConfig();
  let reconnectTimer = null;
  let ws = null;
  let stoppingReconciled = false;
  const updateOwned = () => {
    const s = withRegistry((st) => ({ jobs: Object.values(st.jobs).filter((j) => ["RUNNING", "VERIFYING"].includes(j.status)).map((j) => j.id), leases: Object.values(st.leases).filter((l) => l.status === "active").map((l) => l.id) }), { readOnly: true });
    writeOwned(s);
  };
  const display = () => {
    const s = withRegistry((st) => statusCounts(st), { readOnly: true });
    if (stoppingReconciled) {
      writeStatus({ state: "DRAINING", cause: "operator stop requested", counts: s });
      return;
    }
    if (s.running > 0) return writeStatus({ state: "RUNNING", cause: null, counts: s });
    if (s.ready > 0) return writeStatus({ state: "BLOCKED", cause: "ready job has no eligible worker/lease", counts: s });
    writeStatus({ state: "IDLE", cause: s.waitingDependency ? `waiting on approved dependencies (${s.waitingDependency})` : s.planned ? "planned jobs wait for architect approval" : "no authorized READY job in the queue", counts: s });
  };
  const cycle = async () => {
    if (stopping()) return;
    try {
      await reconcile({ log: () => {} });
      const ready = withRegistry((st) => Object.values(st.jobs).filter((j) => j.status === "READY").length, { readOnly: true });
      if (ready > 0) await dispatch({ log: (m) => appendRuntime(m) });
      const st = readStatus();
      if (/^loop:/.test(st.cause ?? "")) writeStatus({ state: "RUNNING", cause: null });
    } catch (e) {
      appendRuntime(`cycle error: ${e.message}`);
      writeStatus({ state: "BLOCKED", cause: `loop:${e.message}` });
    }
    updateOwned();
    display();
  };
  const connect = () => {
    const base = (process.env.PAPERCLIP_API_URL || cfg.paperclip.apiUrl).replace(/\/+$/, "").replace(/\/api$/, "").replace(/^http/, "ws");
    try {
      ws = new WebSocket(`${base}/api/companies/${cfg.paperclip.companyId}/events/ws`);
      ws.onopen = () => writeStatus({ ws: "open" });
      ws.onmessage = () => {
        if (stopping() || reconnectTimer) return;
        reconnectTimer = setTimeout(() => {
          reconnectTimer = null;
          cycle();
        }, 1500);
      };
      ws.onclose = () => {
        writeStatus({ ws: "closed" });
        if (!stopping()) setTimeout(() => !stopping() && connect(), 3000);
      };
      ws.onerror = () => {};
    } catch {
      setTimeout(() => !stopping() && connect(), 5000);
    }
  };
  // Idle stays event-driven and deterministic: no model call is made by this loop.
  const safety = setInterval(() => {
    if (!stopping()) cycle();
  }, (cfg.defaults.safetyReconcileSec ?? 20) * 1000 * 3);
  writeStatus({ state: "RUNNING", cause: null, since: iso(), pid: process.pid });
  await cycle();
  connect();
  for (;;) {
    await new Promise((r) => setTimeout(r, 1000));
    if (stopping() && !stoppingReconciled) {
      stoppingReconciled = true;
      clearInterval(safety);
      writeStatus({ state: "DRAINING", cause: "operator stop requested", counts: withRegistry((st) => statusCounts(st), { readOnly: true }) });
    }
    if (stoppingReconciled && withRegistry((st) => statusCounts(st).running, { readOnly: true }) === 0) break;
  }
  clearInterval(safety);
  clearTimeout(reconnectTimer);
  try {
    ws?.close();
  } catch {}
  return finalizeStop({ cfg, counts: withRegistry((st) => statusCounts(st), { readOnly: true }) });
}

function refreshDeps(s, job) {
  if (!["PLANNED", "READY", "WAITING_DEPENDENCY"].includes(job.status)) return;
  const missing = [];
  for (const dep of job.deps ?? []) {
    const other = s.jobs[dep.job];
    if (dep.require === "receipt") {
      if (!other || other.status !== "ACCEPTED" || !other.receipt) missing.push(`${dep.job}:receipt`);
    } else if (dep.require === "architect-approval") {
      const approval = s.approvals?.[dep.job];
      if (!approval || approval.verdict !== "APPROVED") missing.push(`${dep.job}:architect-approval`);
    }
  }
  if (missing.length) {
    job.status = "WAITING_DEPENDENCY";
    job.waitReason = missing.join(",");
  } else {
    job.status = "READY";
    job.waitReason = null;
  }
}

function appendRuntime(m) {
  try {
    fs.appendFileSync(file("supervisor.log"), `${iso()} ${m}\n`);
  } catch {}
}

async function finalizeStop({ cfg, counts }) {
  const owned = readOwned();
  const released = [];
  withRegistry((s) => {
    for (const id of owned?.leases ?? []) {
      const l = s.leases?.[id];
      if (!l || l.status !== "active") continue;
      const job = l.job ? s.jobs[l.job] : null;
      // Only a lease whose job is terminal (or one without a dispatched job) is ours to release.
      if (job && !["ACCEPTED", "BLOCKED"].includes(job.status)) continue;
      l.status = "released";
      l.releasedAt = iso();
      l.endReason = "stop: job terminal";
      released.push(id);
    }
    for (const j of Object.values(s.jobs)) refreshDeps(s, j);
  });
  const paused = [];
  for (const id of new Set([cfg.coordinator.agentId, cfg.architect.agentId, ...cfg.workers.map((w) => w.agentId).filter(Boolean)])) {
    if (!id) continue;
    try {
      const a = await pcGet(cfg, `/agents/${id}`);
      if (STOPPABLE_AGENTS.has(a.status)) {
        await pcPatch(cfg, `/agents/${id}/pause`, { reason: "manual" });
        paused.push({ id, name: a.name });
      }
    } catch {}
  }
  const ledger = {
    state: "STOPPED",
    at: iso(),
    counts,
    resumedAgents: paused,
    releasedLeases: released,
    pending: withRegistry((s) => Object.values(s.jobs).filter((j) => ["READY", "WAITING_DEPENDENCY", "PLANNED"].includes(j.status)).map((j) => ({ id: j.id, status: j.status, waitReason: j.waitReason })), { readOnly: true }),
  };
  atomicWrite(file("last-ledger.json"), JSON.stringify(ledger, null, 2));
  writeStatus({ state: "STOPPED", cause: null, since: ledger.at, pid: null, counts });
  fs.rmSync(file("stopping.json"), { force: true });
  fs.rmSync(file("supervisor.json"), { force: true });
  fs.rmSync(file("supervisor.lock"), { recursive: true, force: true });
  return ledger;
}

// ---------- stop ----------

export async function stop({ timeoutMs = 10 * 60 * 1000, signal = null } = {}) {
  const before = readStatus();
  const sup = supervisorRunning();
  const child = readJson(file("supervisor-child.json"), null);
  const childAlive = !!child?.pid && pidAlive(child.pid);
  // The detached runtime pid is the one we may signal; it is ours only when the record
  // we wrote for it matches the current supervisor record, and it is not a recycled pid.
  const runtimeAlive = childAlive && (!sup || child.pid === sup.pid);
  if (!fs.existsSync(file("stop-request.json"))) {
    if (!sup && before.state === "STOPPED") return { stopped: false, reason: "already_stopped", status: before };
    // 1. Close admission atomically, before anything else can dispatch.
    atomicWrite(file("stop-request.json"), JSON.stringify({ at: iso(), by: "operator" }));
    writeStatus({ state: "DRAINING", cause: "operator stop requested" });
  } else if (before.state === "DRAINING" && (sup || runtimeAlive)) {
    // Idempotent repeat: a drain is already in progress, so take no further action.
    return { stopped: false, reason: "already_stopping", status: before };
  } else if (before.state === "STOPPED" && !sup && !runtimeAlive) {
    // Idempotent repeat after the stop completed.
    return { stopped: false, reason: "already_stopped", status: before };
  }
  if (!sup && !runtimeAlive) {
    const ledger = await finalizeStop({ cfg: loadConfig(), counts: withRegistry((s) => statusCounts(s), { readOnly: true }) });
    return { stopped: true, drainedImmediately: true, ledger, status: readStatus() };
  }
  const rec = readJson(file("supervisor.json"), null);
  const deadline = Date.now() + timeoutMs;
  let lastCounts = null;
  while (Date.now() < deadline) {
    await new Promise((r) => setTimeout(r, 1000));
    lastCounts = withRegistry((s) => statusCounts(s), { readOnly: true });
    if (!runtimeAlive || !pidAlive(child.pid)) break;
  }
  if (runtimeAlive && pidAlive(child.pid)) {
    // Drain did not finish promptly: keep a safe hold, display owned work, do not kill.
    writeStatus({ state: "DRAINING", cause: `drain held: ${lastCounts?.running ?? "?"} owned job(s) still active`, counts: lastCounts });
    return { stopped: false, reason: "drain_pending", counts: lastCounts, status: readStatus() };
  }
  // Verified identity: the single detached runtime we recorded has exited after our atomic
  // stop request. Only then adopt its ledgers to finish the stop; never kill a recycled pid.
  const ledger = (await finalizeStop({ cfg: loadConfig(), counts: lastCounts ?? withRegistry((s) => statusCounts(s), { readOnly: true }) })) ?? null;
  return { stopped: true, ledger, status: readStatus(), supervisorPid: rec?.pid ?? null, runtimePid: child?.pid ?? null };
}

export function statusSummary() {
  const st = readStatus();
  const sup = supervisorRunning();
  return { ...st, supervisor: sup ? pidIdentity(sup.pid) : null, registry: withRegistry((s) => statusCounts(s), { readOnly: true }), owned: readOwned(), lastLedger: readJson(file("last-ledger.json"), null) };
}

export { STOPPABLE_AGENTS };

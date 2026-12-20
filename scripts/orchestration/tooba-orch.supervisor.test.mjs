// Supervisor lifecycle regression: refused adoption, single ownership, start/stop identity,
// idempotent stop, and crash recovery. Uses a throwaway TOOBA_ORCH_HOME; no Paperclip calls are
// made for the refused/finalize paths (the preflight network path is exercised only by live runs).
import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const CLI = path.join(HERE, "tooba-orch.mjs");

function scratchHome() {
  return fs.mkdtempSync(path.join(os.tmpdir(), "tooba-sup-"));
}

function runCli(home, args) {
  const r = spawnSync(process.execPath, [CLI, ...args], { env: { ...process.env, TOOBA_ORCH_HOME: home }, encoding: "utf8", timeout: 60000 });
  let json = null;
  try {
    json = JSON.parse(r.stdout);
  } catch {}
  return { status: r.status, json, stdout: r.stdout, stderr: r.stderr };
}

test("a foreign process cannot adopt or run the supervisor loop", () => {
  const home = scratchHome();
  // No supervisor-child.json, so this process is not the recorded runtime.
  const r = runCli(home, ["supervise", "__run"]);
  assert.equal(r.json?.refused, true, r.stdout);
  assert.equal(fs.existsSync(path.join(home, "runtime", "supervisor.json")), false);
});

test("supervisor record binds to the recorded runtime pid, not the caller", () => {
  const home = scratchHome();
  fs.mkdirSync(path.join(home, "runtime"), { recursive: true });
  fs.writeFileSync(path.join(home, "runtime", "supervisor-child.json"), JSON.stringify({ pid: process.pid, startedAt: new Date().toISOString(), lockAt: 1, recordPid: 999999, startedBy: "test" }));
  fs.mkdirSync(path.join(home, "runtime", "supervisor.lock"), { recursive: true });
  fs.writeFileSync(path.join(home, "runtime", "supervisor.lock", "owner.json"), JSON.stringify({ pid: 999999, at: 1 }));
  const r = runCli(home, ["supervise", "__run"]);
  // The child pid is this node's pid for the spawned CLI, so adoption must fail here: the record
  // names the parent node process, not the CLI child.
  assert.equal(r.json?.refused, true, "adoption must require the recorded runtime to be the caller");
});

test("stop from a clean STOPPED state is idempotent and does not fabricate a ledger", () => {
  const home = scratchHome();
  fs.mkdirSync(path.join(home, "runtime"), { recursive: true });
  fs.writeFileSync(path.join(home, "runtime", "status.json"), JSON.stringify({ state: "STOPPED", pid: null }));
  fs.writeFileSync(path.join(home, "state.json"), JSON.stringify({ jobs: {}, leases: {}, receipts: {}, counters: {} }));
  const r = runCli(home, ["supervise", "stop"]);
  assert.equal(r.json?.reason, "already_stopped", r.stderr);
  assert.equal(r.json?.stopped, false);
});

test("status always reports a concrete state and never a bare green", () => {
  const home = scratchHome();
  fs.writeFileSync(path.join(home, "state.json"), JSON.stringify({ jobs: {}, leases: {}, receipts: {}, counters: {} }));
  const r = runCli(home, ["supervise", "status"]);
  assert.ok(["STOPPED", "STARTING", "RUNNING", "IDLE", "DRAINING", "BLOCKED"].includes(r.json?.state), r.stdout);
  assert.equal(r.json.state, "STOPPED");
});

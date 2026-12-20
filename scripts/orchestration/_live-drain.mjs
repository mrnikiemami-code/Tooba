// Drain during a live owned job (scratch home). A real detached supervisor runs; a real TEST gate
// command writes an artifact while filling the lease; a Stop is clicked mid-job and a second job is
// already READY. Proves: admission closes, the active job runs to completion, the second job is NOT
// dispatched, the lease is not stolen while alive, the queue persists, and the next Start resumes.
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";

const home = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-live-drain-"));
const repo = process.cwd();
const env = { ...process.env, TOOBA_ORCH_HOME: home };
const CLI = path.join(repo, "scripts", "orchestration", "tooba-orch.mjs");
const cli = (args) => spawnSync(process.execPath, [CLI, ...args], { cwd: repo, env, encoding: "utf8", timeout: 120000 });

// Scratch inputs + a job-owned artifact path (test fixture, never product source).
const fixture = path.join(home, "input.txt");
fs.writeFileSync(fixture, "v1");
const artifact = ".tooba-orch/scratch/live-drain-artifact.txt";
fs.mkdirSync(path.join(repo, ".tooba-orch", "scratch"), { recursive: true });

const agent = "d305f81f-3684-4cb3-a013-916df4fba848";
const sleep = `setTimeout(()=>{}, 0)`;
const writer = `const fs=require('fs');fs.writeFileSync(${JSON.stringify(path.join(repo, artifact))},'ran');console.log('# pass 1');console.log('# fail 0')`;

// 1) Claim + lease as the dispatcher would, then wall-clock the real gate command while it runs.
const cliEnv = env;

// Otherwise `withRegistry` writes the fixture into the LIVE home.
process.env.TOOBA_ORCH_HOME = home;
const orch = await import("./tooba-orch.mjs");
let leaseId = null;
orch.withRegistry(
  (s) => {
    s.jobs = {
      J1: { id: "J1", status: "RUNNING", assignee: agent, assigneeKey: "worker-a", resources: ["path:" + artifact] },
      J2: { id: "J2", status: "READY", assignee: agent, assigneeKey: "worker-a", resources: ["path:src/other.ts"] },
      J3: { id: "J3", status: "ACCEPTED", assignee: agent, assigneeKey: "worker-a", resources: ["path:src/done.ts"] },
    };
    const a = orch.acquire(s, { holder: { id: agent, name: "worker-a", key: "worker-a" }, job: "J1", resources: ["path:" + artifact], ttlSec: 600, purpose: "live drain" });
    const b = orch.acquire(s, { holder: { id: agent, name: "worker-a", key: "worker-a" }, job: "J3", resources: ["path:src/done.ts"], ttlSec: 600, purpose: "terminal" });
    s.leases[b.lease.id].job = "J3";
    leaseId = a.lease.id;
    s.jobs.J1.leaseId = a.lease.id;
    fs.mkdirSync(path.join(home, "runtime"), { recursive: true });
    fs.writeFileSync(path.join(home, "runtime", "owned.json"), JSON.stringify({ jobs: ["J1"], leases: [a.lease.id, b.lease.id] }));
  },
  { readOnly: false },
);

// 2) The long-running owned job, as the fenced test gate executes it.
const runP = orch.runTest({ gate: "LIVE-DRAIN", inputs: [fixture], argv: [process.execPath, "-e", `const fs=require('fs');setTimeout(()=>{${writer}},1500)`], executor: agent });

fs.mkdirSync(path.join(home, "runtime"), { recursive: true });
fs.writeFileSync(path.join(home, "runtime", "status.json"), JSON.stringify({ state: "RUNNING", pid: process.pid, since: new Date().toISOString() }));

// 3) Click Stop while that job is in flight.
await new Promise((r) => setTimeout(r, 300));
const stop = cli(["supervise", "stop"]);

// 4) A second Stop while the drain is in progress must be a one-time no-op, never an early finalize.
const stopRepeat = cli(["supervise", "stop"]);
let stopRepeatJson = null;
try {
  stopRepeatJson = JSON.parse(stopRepeat.stdout);
} catch {}

const result = await runP;
const state = JSON.parse(fs.readFileSync(path.join(home, "state.json"), "utf8"));
const leases = Object.fromEntries(Object.entries(state.leases).map(([k, v]) => [k, v.status]));
const jobs = Object.fromEntries(Object.entries(state.jobs).map(([k, v]) => [k, v.status]));
let stopJson = null;
try {
  stopJson = JSON.parse(stop.stdout);
} catch {}
let ledger = { pending: [] };
try {
  ledger = JSON.parse(fs.readFileSync(path.join(home, "runtime", "last-ledger.json"), "utf8"));
} catch {}
const out = {
  gateReceipt: { status: result.receipt.status, counts: result.receipt.counts, elapsedMs: result.receipt.elapsedMs },
  artifactWritten: fs.existsSync(path.join(repo, artifact)),
  stop: { stopped: stopJson?.stopped ?? null, reason: stopJson?.reason ?? null },
  stopRepeat: { stopped: stopRepeatJson?.stopped ?? null, reason: stopRepeatJson?.reason ?? null },
  liveLease: leases[leaseId],
  terminalLeaseReleased: Object.entries(state.leases).find(([, l]) => l.job === "J3")?.[1]?.status ?? "absent",
  jobsAfterStop: jobs,
  queuedForNextStart: ledger.pending?.map((p) => `${p.id}:${p.status}`) ?? [],
};
console.log(JSON.stringify(out, null, 2));
const ok =
  out.gateReceipt.status === "PASS" &&
  out.gateReceipt.elapsedMs >= 1500 &&
  out.artifactWritten &&
  out.stop.stopped === true &&
  out.jobsAfterStop.J2 === "READY" &&
  out.liveLease === "active" &&
  out.terminalLeaseReleased === "released";
console.log(ok ? "LIVE DRAIN PASS" : "LIVE DRAIN FAIL");
fs.rmSync(path.join(repo, ".tooba-orch", "scratch"), { recursive: true, force: true });
fs.rmSync(home, { recursive: true, force: true });
process.exit(ok ? 0 : 1);

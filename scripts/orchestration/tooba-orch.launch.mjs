// Owner-click launcher: Start | Stop | Status | Cost (no model, no secrets, path-portable).
// Every action is one deterministic command; the module is resolved relative to this file.
import { spawnSync } from "node:child_process";
import path from "node:path";
import fs from "node:fs";
import os from "node:os";
import { fileURLToPath } from "node:url";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const CLI = path.join(HERE, "tooba-orch.mjs");
const action = (process.argv[2] || "status").toLowerCase();

// Launchers may be double-clicked from any cwd: pin the repo root for every child.
const env = { ...process.env, TOOBA_ORCH_LAUNCH_CWD: HERE };

function run(args, { timeout = 15 * 60 * 1000 } = {}) {
  return spawnSync(process.execPath, [CLI, ...args], { cwd: path.dirname(HERE), encoding: "utf8", env, timeout, killSignal: "SIGKILL", maxBuffer: 32 * 1024 * 1024 });
}

function printJson(label, text) {
  let j = null;
  try {
    j = JSON.parse(text.trim());
  } catch {
    console.log(text.trim());
    return null;
  }
  console.log(`${label}:`, JSON.stringify(j, null, 2));
  return j;
}

function openDashboard() {
  const cfgPath = path.join(HERE, "tooba-orch.config.json");
  let url = "http://127.0.0.1:3100";
  try {
    const base = JSON.parse(fs.readFileSync(cfgPath, "utf8")).paperclip.apiUrl;
    url = base.replace(/\/api$/, "");
  } catch {}
  const opener = process.platform === "win32" ? "cmd" : process.platform === "darwin" ? "open" : "xdg-open";
  const args = process.platform === "win32" ? ["/c", "start", "", url] : [url];
  spawnSync(opener, args, { stdio: "ignore", windowsHide: true });
  console.log(`dashboard: ${url}`);
}

function brief(status) {
  const lines = [
    `Paperclip Tooba — وضعیت: ${status.state}`,
    `cause: ${status.cause ?? "-"}`
  ];
  if (status.pid) lines.push(`supervisor pid: ${status.pid}`);
  const c = status.counts ?? status.registry ?? {};
  lines.push(`jobs: ready=${c.ready ?? 0} running=${c.running ?? 0} waiting=${c.waitingDependency ?? 0} accepted=${c.accepted ?? 0} blocked=${c.blocked ?? 0}; leases=${c.activeLeases ?? 0}`);
  return lines.join("\n");
}

async function main() {
  if (action === "start") {
    const r = run(["supervise", "start"], { timeout: 3 * 60 * 1000 });
    const j = printJson("start", r.stdout || r.stderr);
    if (j?.started || j?.reason === "already_running") {
      openDashboard();
      const s = run(["supervise", "status"]);
      try {
        console.log(brief(JSON.parse(s.stdout)));
      } catch {
        console.log(s.stdout || s.stderr);
      }
      return 0;
    }
    console.error("\nSTART BLOCKED — gozaresh bala ra bebin / see the report above.");
    return 3;
  }
  if (action === "stop") {
    const r = run(["supervise", "stop"]);
    const j = printJson("stop", r.stdout || r.stderr);
    if (j?.stopped || j?.reason === "already_stopped") {
      if (j?.ledger?.pending?.length) console.log(`queued for next Start: ${j.ledger.pending.map((p) => `${p.id}:${p.status}`).join(", ")}`);
      return 0;
    }
    console.error(`STOP: ${j?.reason} — owned work is draining; run the launcher again to see the final state.`);
    return 3;
  }
  if (action === "status") {
    const r = run(["supervise", "status"]);
    let j = null;
    try {
      j = JSON.parse(r.stdout);
    } catch {
      console.log(r.stdout || r.stderr);
      return 1;
    }
    console.log(brief(j));
    console.log(`last stop: ${j.lastLedger?.at ?? "-"}; ws=${j.ws ?? "-"}`);
    return 0;
  }
  if (action === "cost") {
    const r = run(["cost", "report"]);
    console.log(r.stdout || r.stderr);
    const out = path.join(HERE, "runtime", "cost-report.md");
    console.log(`report file: ${out}`);
    return r.status ?? 0;
  }
  console.error(`unknown action ${action}; use start | stop | status | cost`);
  return 64;
}

process.exitCode = await main();

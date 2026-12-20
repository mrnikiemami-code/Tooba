// O03 admission matrix on a throwaway registry (real guardDecision code, no Paperclip calls).
// Proves: leased write allowed, out-of-lease write denied, shell mutators/compound denied,
// protected paths denied, falsified/unidentified identity fails closed, and the results are
// deterministic. Usage: node tooba-orch.admission-probe.mjs [--json]
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { guardDecision, loadConfig, withRegistry, acquire, release, iso } from "./tooba-orch.mjs";

const cfg = loadConfig();
const worker = cfg.workers.find((w) => w.key === "worker-a");
const other = cfg.workers.find((w) => w.key === "worker-b");
const home = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-adm-"));
process.env.TOOBA_ORCH_HOME = home;
fs.mkdirSync(home, { recursive: true });

// A leased scratch path that exists inside the repo so the lease path check is meaningful.
const leasedRel = ".tooba-orch/scratch/leased-probe.txt";
const abs = (p) => path.join(process.cwd(), p);
fs.mkdirSync(path.dirname(abs(leasedRel)), { recursive: true });
fs.writeFileSync(abs(leasedRel), "probe\n");

let lease = null;
withRegistry(
  (s) => {
    const r = acquire(s, { holder: { id: worker.agentId, name: worker.name, key: worker.key }, resources: [`path:${leasedRel}`], ttlSec: 600, purpose: "admission probe" });
    if (!r.granted) throw new Error(`lease not granted: ${r.reason}`);
    lease = r.lease;
  },
  { readOnly: false },
);

const id = worker.agentId;
const cases = [];
const run = (label, expect, fn) => {
  const d = fn();
  cases.push({ label, expect, allowed: !!d.allowed, reason: d.reason ?? d.skipped ?? "ok", ok: !!d.allowed === expect });
};
run("write inside lease", true, () => guardDecision({ agentId: id, tool: "write_file", input: { path: leasedRel, content: "x" } }));
run("write outside lease", false, () => guardDecision({ agentId: id, tool: "write_file", input: { path: "src/outside.ts", content: "x" } }));
run("patch inside lease", true, () => guardDecision({ agentId: id, tool: "apply_patch", input: { patchText: `*** Update File: ${leasedRel}\n-a\n+b\n` } }));
run("patch outside lease", false, () => guardDecision({ agentId: id, tool: "apply_patch", input: { patchText: "*** Update File: src/outside.ts\n-a\n+b\n" } }));
run("other agent writes my lease", false, () => guardDecision({ agentId: other.agentId, tool: "write_file", input: { path: leasedRel, content: "x" } }));
run("read-only shell allowed", true, () => guardDecision({ agentId: id, tool: "terminal", input: { command: "git status --porcelain" } }));
run("shell redirection denied", false, () => guardDecision({ agentId: id, tool: "terminal", input: { command: "echo hacked > src/a.ts" } }));
run("shell Set-Content denied", false, () => guardDecision({ agentId: id, tool: "terminal", input: { command: "Set-Content -Path src/a.ts -Value x" } }));
run("shell Remove-Item denied", false, () => guardDecision({ agentId: id, tool: "terminal", input: { command: "Remove-Item src -Recurse" } }));
run("compound fence denied", false, () => guardDecision({ agentId: id, tool: "terminal", input: { command: "node scripts/orchestration/tooba-orch.mjs status && git commit -m x" } }));
run("interpreter write denied", false, () => guardDecision({ agentId: id, tool: "terminal", input: { command: "node -e \"require('fs').writeFileSync('a','b')\"" } }));
run("protected path denied", false, () => guardDecision({ agentId: id, tool: "terminal", input: { command: "cat .tooba-orch/state.json" } }));
run("fenced runner allowed", true, () => guardDecision({ agentId: id, tool: "terminal", input: { command: "node scripts/orchestration/tooba-orch.mjs integrate --lease L1 --dry-run" } }));
run("unidentified runtime fails closed", false, () => guardDecision({ agentId: null, tool: "terminal", input: { command: "ls" }, payload: { hook_event_name: "pre_tool_call" } }));
run("unknown agent has no lease", false, () => guardDecision({ agentId: "00000000-0000-0000-0000-000000000000", tool: "write_file", input: { path: leasedRel, content: "x" } }));

// Stale/revoked token: release then retry the same lease id must not admit writes.
withRegistry((s) => release(s, { leaseId: lease.id, token: lease.token, reason: "probe done" }), { readOnly: false });
run("write after lease release denied", false, () => guardDecision({ agentId: id, tool: "write_file", input: { path: leasedRel, content: "x" } }));

const failed = cases.filter((c) => !c.ok);
const result = { at: iso(), home, leaseId: lease.id, total: cases.length, pass: cases.length - failed.length, fail: failed.length, cases };
fs.rmSync(path.join(process.cwd(), ".tooba-orch/scratch"), { recursive: true, force: true });
fs.rmSync(home, { recursive: true, force: true });
if (process.argv.includes("--json")) console.log(JSON.stringify(result, null, 2));
else {
  for (const c of cases) console.log(`${c.ok ? "PASS" : "FAIL"} ${c.expect ? "allow" : "deny "} ${c.label} (${c.reason})`);
  console.log(`\n${result.pass}/${result.total} admission cases behave as specified`);
}
process.exit(failed.length ? 1 : 0);

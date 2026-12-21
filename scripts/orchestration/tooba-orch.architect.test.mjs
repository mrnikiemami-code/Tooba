import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { pathToFileURL } from "node:url";

// The architect's read-only contract used to live only in configuration as
// `writeEnforcement: "read-only-review"`, which no code read. These tests hold the code to it: a
// reviewer that can edit the diff it is judging is not an independent reviewer.
//
// The check must key off the architect's agent *id*. Workers share the same claude_local adapter,
// so an adapter-based check would either lock out every worker or free the architect.

const sandbox = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-architect-"));
const home = path.join(sandbox, ".tooba-orch");
const repo = process.cwd();
const CONFIG = path.join(repo, "scripts", "orchestration", "tooba-orch.six-worker.config.json");

process.env.TOOBA_ORCH_HOME = home;
process.env.TOOBA_ORCH_CONFIG = CONFIG;

const mod = await import(pathToFileURL(path.join(repo, "scripts", "orchestration", "tooba-orch.mjs")).href);

const cfg = JSON.parse(fs.readFileSync(CONFIG, "utf8"));
const ARCHITECT = cfg.architect.agentId;
const WORKER = cfg.workers[0].agentId;

test.after(() => fs.rmSync(sandbox, { recursive: true, force: true }));

// Leases live in the registry's `state.json` under `leases`, keyed by id, in the real shape:
// `status`, `holder.id`, `task` and namespaced resources. Writing the wrong file or shape makes a
// refusal test pass for the wrong reason, so both are spelled out here.
function grantLeaseTo(agentId) {
  fs.mkdirSync(home, { recursive: true });
  fs.writeFileSync(
    path.join(home, "state.json"),
    JSON.stringify({
      leases: {
        "lease-test": {
          id: "lease-test",
          status: "active",
          holder: { id: agentId, role: "worker" },
          task: "TASK-TEST",
          resources: ["path:src/backend/Modules/Promotion"],
          issuedAt: new Date().toISOString(),
          expiresAt: new Date(Date.now() + 3600000).toISOString(),
          token: "tok",
        },
      },
    }),
  );
}

const decision = (agentId, tool, input) => mod.guardDecision({ agentId, taskId: "TASK-TEST", tool, input, payload: {} });

test("the architect cannot Write even while holding a repo-wide lease", () => {
  grantLeaseTo(ARCHITECT);
  const d = decision(ARCHITECT, "Write", { file_path: "src/backend/Modules/Promotion/Anything.cs", content: "x" });
  assert.equal(d.allowed, false);
  assert.equal(d.reason, "architect_read_only");
});

test("the architect cannot Edit or MultiEdit", () => {
  grantLeaseTo(ARCHITECT);
  for (const tool of ["Edit", "MultiEdit", "StrReplace", "NotebookEdit"]) {
    const d = decision(ARCHITECT, tool, { file_path: "src/backend/Modules/Promotion/A.cs" });
    assert.equal(d.allowed, false, `${tool} must be refused for the architect`);
  }
});

test("the architect cannot MultiEdit through its edits array", () => {
  grantLeaseTo(ARCHITECT);
  const d = decision(ARCHITECT, "MultiEdit", { edits: [{ file_path: "src/backend/Modules/Promotion/A.cs" }] });
  assert.equal(d.allowed, false);
});

test("the architect cannot write through an apply-patch payload", () => {
  grantLeaseTo(ARCHITECT);
  const d = decision(ARCHITECT, "Edit", { patchText: "*** Begin Patch\n*** Update File: src/backend/Modules/Promotion/A.cs\n" });
  assert.equal(d.allowed, false);
});

test("the architect cannot run a mutating shell command", () => {
  grantLeaseTo(ARCHITECT);
  for (const command of ["git add .", "git commit -m x", "Set-Content a.txt b", "Remove-Item -Recurse src"]) {
    const d = decision(ARCHITECT, "Bash", { command });
    assert.equal(d.allowed, false, `must refuse: ${command}`);
  }
});

test("the architect may still read, which is the whole point of the role", () => {
  grantLeaseTo(ARCHITECT);
  const d = decision(ARCHITECT, "Bash", { command: "git diff HEAD" });
  assert.equal(d.allowed, true, "a reviewer that cannot read cannot review");
});

test("a worker with the same adapter is unaffected by the architect rule", () => {
  grantLeaseTo(WORKER);
  const d = decision(WORKER, "Write", { file_path: "src/backend/Modules/Promotion/Ok.cs" });
  assert.equal(d.allowed, true, "the rule must key off agent id, not adapter type");
});

test("the architect's read-only rule applies even when no lease exists", () => {
  fs.rmSync(path.join(home, "state.json"), { force: true });
  const d = decision(ARCHITECT, "Write", { file_path: "src/backend/Modules/Promotion/Anything.cs" });
  assert.equal(d.allowed, false, "the architect is read-only regardless of leases");
});

test("the claude hook refuses an architect write and reports a non-zero exit", () => {
  grantLeaseTo(ARCHITECT);
  const r = spawnSync(process.execPath, ["scripts/orchestration/tooba-orch.mjs", "hook", "claude"], {
    cwd: repo,
    input: JSON.stringify({
      hook_event_name: "PreToolUse",
      tool_name: "Write",
      tool_input: { file_path: "src/backend/Modules/Promotion/Anything.cs", content: "x" },
    }),
    encoding: "utf8",
    env: { ...process.env, TOOBA_ORCH_HOME: home, TOOBA_ORCH_CONFIG: CONFIG, PAPERCLIP_AGENT_ID: ARCHITECT, PAPERCLIP_RUN_ID: "run-arch" },
  });
  assert.equal(r.status, 2, `expected refusal, got ${r.status}: ${r.stderr}`);
  assert.match(r.stderr, /architect_read_only/);
});

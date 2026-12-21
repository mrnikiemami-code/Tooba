import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { pathToFileURL } from "node:url";

// The state home must be redirected BEFORE the module is imported, otherwise the guard would open
// the live registry. This keeps the proof off the real state entirely.
const sandbox = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-guard-"));
process.env.TOOBA_ORCH_HOME = path.join(sandbox, ".tooba-orch");
process.env.TOOBA_ORCH_CONFIG = path.join(process.cwd(), "scripts", "orchestration", "tooba-orch.six-worker.config.json");

const mod = await import(
  pathToFileURL(path.join(process.cwd(), "scripts", "orchestration", "tooba-orch.mjs")).href
);

const AGENT = "d305f81f-3684-4cb3-a013-916df4fba848";
const OTHER_AGENT = "7e49b2d1-f18c-4c91-85c1-1ff409ca59e1";

test.after(() => fs.rmSync(sandbox, { recursive: true, force: true }));

function lease(resources, holder = AGENT) {
  return mod.withRegistry((s) =>
    mod.acquire(s, {
      holder: { id: holder, name: "test" },
      job: `unit-${Math.random().toString(36).slice(2, 8)}`,
      resources: resources.map((r) => (r.includes(":") ? r : `path:${r}`)),
      ttlSec: 300,
      purpose: "guard proof",
    }),
  );
}

test("MultiEdit is checked for every one of its targets, not just the first", () => {
  const r = lease(["docs/opencode/tasks/tooba-promotion-s11-operational-closure"]);
  assert.equal(r.granted, true);

  // one in-lease edit and one out-of-lease edit: the batch must be refused as a whole
  const decision = mod.guardDecision({
    agentId: AGENT,
    tool: "MultiEdit",
    input: {
      edits: [
        { file_path: "docs/opencode/tasks/tooba-promotion-s11-operational-closure/ok.md", old_string: "a", new_string: "b" },
        { file_path: "src/backend/Modules/Promotion/Evil.cs", old_string: "a", new_string: "b" },
      ],
    },
  });
  assert.equal(decision.allowed, false, "a batched edit must not smuggle a write outside the lease");
  assert.equal(decision.reason, "path_outside_lease");
});

test("a mutating tool with no resolvable target is refused", () => {
  const decision = mod.guardDecision({ agentId: AGENT, tool: "Write", input: {} });
  assert.equal(decision.allowed, false);
  assert.equal(decision.reason, "unresolved_write_target");
});

test("an unleased write is still refused", () => {
  const decision = mod.guardDecision({
    agentId: AGENT,
    tool: "Write",
    input: { file_path: "src/backend/Modules/Promotion/Unleased.cs", content: "x" },
  });
  assert.equal(decision.allowed, false);
});

test("a write claimed for another agent's lease is refused", () => {
  // A resource held by the first test must be released before this one can prove exclusivity,
  // otherwise this test would be asserting a resource conflict rather than a holder mismatch.
  const dir = "docs/opencode/tasks/tooba-promotion-s11-foreign-holder";
  const foreign = lease([dir], OTHER_AGENT);
  assert.equal(foreign.granted, true, "sanity: the foreign lease must exist for this test to mean anything");
  assert.equal(foreign.lease.holder.id, OTHER_AGENT);

  const decision = mod.guardDecision({
    agentId: AGENT,
    tool: "Write",
    input: { file_path: `${dir}/foreign.md`, content: "x" },
  });
  assert.equal(decision.allowed, false, "a lease held by another agent must never authorise this agent");
});

test("pathless code-executing tool is refused", () => {
  const decision = mod.guardDecision({ agentId: AGENT, tool: "execute_code", input: { code: "print(1)" } });
  assert.equal(decision.allowed, false);
});

import test from "node:test";
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import path from "node:path";

const ROOT = path.join(import.meta.dirname, "..", "..");
const ORCH = path.join(ROOT, "scripts", "orchestration", "tooba-orch.mjs");
const TARGET = "scripts/orchestration/tooba-orch.mjs";

// The guard must fail closed: a write is refused unless an active lease covers
// exactly that path for exactly that holder. These tests prove the refusal is
// real and that it does not depend on whether some unrelated lease is active.
//
// Each test uses a holder that is unique to this run, so a lease held by any
// other agent (a real worker, or a manual acquire) cannot flip the verdict.

function checkWrite(holder, target) {
  const r = spawnSync(
    process.execPath,
    [ORCH, "lease", "check-write", "--holder", holder, "--path", target],
    { cwd: ROOT, encoding: "utf8" },
  );
  const raw = (r.stdout || "").trim();
  assert.notEqual(raw, "", `check-write produced no stdout (stderr: ${(r.stderr || "").trim()})`);
  return { status: r.status, json: JSON.parse(raw) };
}

test("write to an unleased path is refused", () => {
  const holder = `local:test-unleased-${process.pid}-${Date.now()}`;
  const r = checkWrite(holder, TARGET);
  assert.equal(r.status, 3, "the guard must exit 3 when refusing");
  assert.equal(r.json.allowed, false);
  assert.ok(
    ["no_active_lease", "path_outside_lease"].includes(r.json.reason),
    `unexpected refusal reason: ${r.json.reason}`,
  );
});

test("a refusal names the path it was asked about", () => {
  const holder = `local:test-target-${process.pid}-${Date.now()}`;
  const r = checkWrite(holder, TARGET);
  assert.equal(r.json.allowed, false);
  assert.equal(typeof r.json.target, "string");
  assert.ok(
    r.json.target.toLowerCase().endsWith(TARGET.toLowerCase()),
    `refusal did not name the requested path: ${r.json.target}`,
  );
});

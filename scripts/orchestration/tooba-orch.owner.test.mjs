import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { pathToFileURL } from "node:url";

const sandbox = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-owner-"));
const home = path.join(sandbox, ".tooba-orch");
const repo = process.cwd();
const GRANT = path.join(home, "owner-grant.json");

process.env.TOOBA_ORCH_HOME = home;
process.env.TOOBA_OWNER_GRANT = GRANT;
process.env.TOOBA_ORCH_CONFIG = path.join(repo, "scripts", "orchestration", "tooba-orch.six-worker.config.json");

const mod = await import(pathToFileURL(path.join(repo, "scripts", "orchestration", "tooba-orch.mjs")).href);

test.after(() => fs.rmSync(sandbox, { recursive: true, force: true }));

function writeGrant(overrides = {}) {
  fs.mkdirSync(home, { recursive: true });
  const g = {
    ownerId: "owner:testuser",
    token: "t0ken",
    resources: ["path:src/backend/Modules/Promotion"],
    grantedAt: new Date().toISOString(),
    expiresAt: new Date(Date.now() + 600000).toISOString(),
    ttlSec: 600,
    revokedAt: null,
    ...overrides,
  };
  fs.writeFileSync(GRANT, JSON.stringify(g));
  return g;
}

const runHook = (payload, env = {}) =>
  spawnSync(process.execPath, ["scripts/orchestration/tooba-orch.mjs", "hook", "claude"], {
    cwd: repo,
    input: JSON.stringify(payload),
    encoding: "utf8",
    env: { ...process.env, TOOBA_ORCH_HOME: home, TOOBA_OWNER_GRANT: GRANT, PAPERCLIP_AGENT_ID: "", PAPERCLIP_RUN_ID: "", ...env },
  });

const write = (file) => ({
  hook_event_name: "PreToolUse",
  tool_name: "Write",
  tool_input: { file_path: file, content: "// owner" },
});

// --- the failure that broke Desktop, now fixed ------------------------------
test("owner write works in Desktop in-lease", () => {
  writeGrant();
  const r = runHook(write("src/backend/Modules/Promotion/OwnerEdit.cs"));
  assert.equal(r.status, 0, `expected admission, got ${r.status}: ${r.stderr}`);
});

// --- and it is still bounded ------------------------------------------------
test("owner write outside the granted scope is refused", () => {
  writeGrant();
  const r = runHook(write("src/backend/Modules/Promotion/../../Cart/Cart.cs"));
  assert.equal(r.status, 2, "traversal out of the grant must be refused");
});

test("owner write to a different module is refused", () => {
  writeGrant();
  const r = runHook(write("src/backend/Modules/Cart/Cart.cs"));
  assert.equal(r.status, 2);
});

test("no grant means the owner path is closed, not open", () => {
  if (fs.existsSync(GRANT)) fs.rmSync(GRANT);
  const r = runHook(write("src/backend/Modules/Promotion/OwnerEdit.cs"));
  assert.equal(r.status, 2);
  assert.match(r.stderr, /owner_grant_missing/);
});

// --- an unknown agent cannot use the owner path ----------------------------
test("an unidentified agent without a grant is not treated as the owner", () => {
  if (fs.existsSync(GRANT)) fs.rmSync(GRANT);
  const r = runHook(write("src/backend/Modules/Promotion/Anonymous.cs"), { PAPERCLIP_RUN_ID: "run-x" });
  assert.equal(r.status, 2, "an unknown runtime must not be silently admitted");
});

test("a worker identity never uses the owner grant", () => {
  writeGrant();
  const r = runHook(write("src/backend/Modules/Promotion/OwnerEdit.cs"), {
    PAPERCLIP_AGENT_ID: "d305f81f-3684-4cb3-a013-916df4fba848",
  });
  assert.equal(r.status, 2, "a worker must be bound to its lease, not to the owner grant");
  assert.match(r.stderr, /no_active_lease/);
});

// --- expiry, revocation, and the shell escape ------------------------------
test("an expired grant is refused", () => {
  writeGrant({ expiresAt: new Date(Date.now() - 1000).toISOString() });
  const r = runHook(write("src/backend/Modules/Promotion/OwnerEdit.cs"));
  assert.equal(r.status, 2);
  assert.match(r.stderr, /owner_grant_expired/);
});

test("a revoked grant is refused", () => {
  writeGrant({ revokedAt: new Date().toISOString() });
  const r = runHook(write("src/backend/Modules/Promotion/OwnerEdit.cs"));
  assert.equal(r.status, 2);
  assert.match(r.stderr, /owner_grant_revoked/);
});

test("a malformed owner identity is refused", () => {
  writeGrant({ ownerId: "admin" });
  const r = runHook(write("src/backend/Modules/Promotion/OwnerEdit.cs"));
  assert.equal(r.status, 2);
  assert.match(r.stderr, /owner_grant_bad_identity/);
});

test("the owner path cannot be used to run a mutating shell", () => {
  writeGrant();
  const r = runHook({ hook_event_name: "PreToolUse", tool_name: "Bash", tool_input: { command: "rm -rf src" } });
  assert.equal(r.status, 2, "the owner path must not become a shell escape hatch");
});

test("the owner path permits read-only inspection", () => {
  writeGrant();
  const r = runHook({ hook_event_name: "PreToolUse", tool_name: "Bash", tool_input: { command: "git status --short" } });
  assert.equal(r.status, 0);
});

test("a batched edit is bounded on the owner path too", () => {
  writeGrant();
  const r = runHook({
    hook_event_name: "PreToolUse",
    tool_name: "MultiEdit",
    tool_input: {
      edits: [
        { file_path: "src/backend/Modules/Promotion/A.cs", old_string: "a", new_string: "b" },
        { file_path: "src/backend/Modules/Cart/B.cs", old_string: "a", new_string: "b" },
      ],
    },
  });
  assert.equal(r.status, 2, "one out-of-scope target must refuse the whole batch");
});

// --- decision unit checks ---------------------------------------------------
test("ownerDecision reports the scope violation it found", () => {
  writeGrant();
  const d = mod.ownerDecision({ evt: write("src/backend/Modules/Cart/X.cs") });
  assert.equal(d.allowed, false);
  assert.equal(d.reason, "owner_path_outside_grant");
});

test("ownerDecision admits a scoped write and names the owner", () => {
  writeGrant();
  const d = mod.ownerDecision({ evt: write("src/backend/Modules/Promotion/Ok.cs") });
  assert.equal(d.allowed, true);
  assert.equal(d.ownerId, "owner:testuser");
});

// --- session pinning -------------------------------------------------------
test("a grant pinned to one session refuses a different session", () => {
  writeGrant({ sessionId: "aaaaaaaa-1111-2222-3333-444444444444" });
  const evt = { ...write("src/backend/Modules/Promotion/Ok.cs"), session_id: "bbbbbbbb-1111-2222-3333-444444444444" };
  const d = mod.ownerDecision({ evt });
  assert.equal(d.allowed, false);
  assert.equal(d.reason, "owner_grant_other_session");
});

test("a grant pinned to one session admits that session", () => {
  const sid = "aaaaaaaa-1111-2222-3333-444444444444";
  writeGrant({ sessionId: sid });
  const evt = { ...write("src/backend/Modules/Promotion/Ok.cs"), session_id: sid };
  const d = mod.ownerDecision({ evt });
  assert.equal(d.allowed, true);
});

test("an unpinned grant is not defeated by a missing session id", () => {
  writeGrant({ sessionId: null });
  const d = mod.ownerDecision({ evt: write("src/backend/Modules/Promotion/Ok.cs") });
  assert.equal(d.allowed, true);
});

// The architect found this at c972bf1: the session check only ran when the event supplied a
// session id, so a payload with no session_id bypassed a pinned grant entirely. Absence is not
// consent — a pinned grant must require the session id, not merely compare it when present.
test("a pinned grant refuses an event that carries no session id", () => {
  writeGrant({ sessionId: "aaaaaaaa-1111-2222-3333-444444444444" });
  const evt = write("src/backend/Modules/Promotion/Ok.cs"); // deliberately no session_id
  const d = mod.ownerDecision({ evt });
  assert.equal(d.allowed, false, "a missing session id must not satisfy a pinned grant");
  assert.equal(d.reason, "owner_grant_session_required");
});

// The architect also found that a managed runtime missing its agent id must never fall through to
// the owner path, including when only PAPERCLIP_RUN_ID is present.
test("a managed runtime with a run id and no agent id never becomes the owner", () => {
  writeGrant({ sessionId: "aaaaaaaa-1111-2222-3333-444444444444" });
  const r = runHook(
    { ...write("src/backend/Modules/Promotion/Ok.cs"), session_id: "aaaaaaaa-1111-2222-3333-444444444444" },
    { PAPERCLIP_RUN_ID: "run-abc", PAPERCLIP_AGENT_ID: "" },
  );
  assert.equal(r.status, 2, "a run that lost its agent identity must fail closed, not become the owner");
});

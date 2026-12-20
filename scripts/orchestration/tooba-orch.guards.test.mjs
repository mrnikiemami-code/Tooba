// Targeted tests for the fail-closed shell admission and the Hermes/Claude guard payloads.
// Run: node --test scripts/orchestration/tooba-orch.guards.test.mjs
import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { classifyShell } from "./tooba-orch.guards.mjs";
import { guardDecision } from "./tooba-orch.mjs";

const allow = (c) => assert.equal(classifyShell({ command: c }).allowed, true, `expected allow: ${c}`);
const deny = (c, reason) => {
  const r = classifyShell({ command: c });
  assert.equal(r.allowed, false, `expected deny: ${c}`);
  if (reason) assert.equal(r.reason, reason, `reason for ${c}`);
};

test("read-only inspection is allowed", () => {
  for (const c of [
    "git status --porcelain",
    "git diff --stat HEAD",
    "git log --oneline -5",
    "rg -n tooba scripts/orchestration",
    "ls -la",
    "cat docs/architecture/TOOBA-AI-ORCHESTRATION-STANDARD.md",
    "Get-Content a.txt",
    "node --version",
    "npm ls --depth=0",
    "dotnet --info",
    "graphify query foo",
  ])
    allow(c);
});

test("mutating shells are denied, compound included", () => {
  deny("echo hi > x.txt", "mutating_command");
  deny("echo hi >> x.txt", "mutating_command");
  deny("rm -rf scratch", "mutating_command");
  deny("Remove-Item x -Force", "mutating_command");
  deny("Set-Content x.txt hi", "mutating_command");
  deny("copy a b", "mutating_command");
  deny("mkdir newdir", "mutating_command");
  deny("cat a | tee b", "mutating_command");
  deny("git status && rm x", "mutating_command");
  deny("ls; rm x", "mutating_command");
  deny("git add -A", "mutating_command");
  deny("git commit -m x", "mutating_command");
  deny("git checkout main", "mutating_command");
  deny("npm test", "mutating_command");
  deny("dotnet build", "mutating_command");
  deny("graphify extract .", "mutating_command");
});

test("interpreters, substitution and unclassified executables are denied", () => {
  deny("powershell -Command Remove-Item x", "mutating_command");
  deny("cmd /c del x", "mutating_command");
  deny("bash -c 'rm x'", "mutating_command");
  deny("node -e \"fs.writeFileSync('x','y')\"", "mutating_command");
  deny("python -c 'open(\"x\",\"w\")'", "mutating_command");
  deny("cat $(ls)", "command_substitution");
  deny("echo `whoami`", "command_substitution");
  deny("somevendor.exe run", "unclassified_command");
  deny("terraform apply", "unclassified_command");
});

test("protected credential/provider locations are denied for readers", () => {
  deny("cat C:/Users/User/Claude-Metis-3p/provider-keys.json", "protected_path");
  deny("type .hermes/.env", "protected_path");
  deny("get-content .config/opencode/auth.json", "protected_path");
  deny("copy .paperclip/x y", "protected_path");
  deny("rg .paperclip .hermes", "protected_path");
});

test("only the fenced runner may mutate, and only directly", () => {
  allow("node scripts/orchestration/tooba-orch.mjs integrate --lease L1 --token 1 --paths a.txt --dry-run");
  allow("node scripts/orchestration/tooba-orch.mjs test --gate G --inputs a,b -- npm run build");
  allow("node scripts/orchestration/tooba-orch.mjs status");
  deny("node scripts/orchestration/tooba-orch.mjs integrate --lease L1 > out.txt", "mutating_command");
  deny("bash -c 'node scripts/orchestration/tooba-orch.mjs integrate'", "mutating_command");
  deny("cd repo && node scripts/orchestration/tooba-orch.mjs integrate", "fenced_runner_compound");
  deny("node scripts/orchestration/tooba-orch.mjs test --gate G -- cmd <<EOF\nrm x\nEOF", "mutating_command");
  // A read-only (architect) agent cannot even call the mutating runner.
  assert.equal(classifyShell({ command: "node scripts/orchestration/tooba-orch.mjs integrate --lease L1", strict: true }).allowed, false);
});

test("guard fails closed without agent identity for hook runtimes", () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "tooba-guard-"));
  const prev = process.env.TOOBA_ORCH_HOME;
  process.env.TOOBA_ORCH_HOME = dir;
  try {
    const d = guardDecision({ agentId: null, tool: "write_file", input: { path: "x.txt" }, payload: { hook_event_name: "pre_tool_call" } });
    assert.equal(d.allowed, false);
    assert.equal(d.reason, "unguarded_runtime");
    // An out-of-lease write is denied even with a real agent id and no lease.
    const w = guardDecision({ agentId: "agent-x", tool: "write_file", input: { path: path.join(dir, "x.txt") } });
    assert.equal(w.allowed, false);
    assert.equal(w.reason, "no_active_lease");
  } finally {
    if (prev === undefined) delete process.env.TOOBA_ORCH_HOME;
    else process.env.TOOBA_ORCH_HOME = prev;
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

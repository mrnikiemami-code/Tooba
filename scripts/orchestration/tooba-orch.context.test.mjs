import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import { spawnSync } from "node:child_process";

// These tests prove the cost-control layers do what they claim: a worker receives only its own
// slice of the shared brief, a job without context is refused rather than dispatched blind, and a
// skill named in config resolves to a file that exists.

const ROOT = path.join(import.meta.dirname, "..", "..");
const ORCH = path.join(ROOT, ".tooba-orch");
const CTX_FILE = path.join(ORCH, "shared-context.json");
const CTX_TOOL = path.join(ROOT, "scripts", "orchestration", "tooba-context.mjs");

function run(tool, args) {
  const r = spawnSync(process.execPath, [tool, ...args], { cwd: ROOT, encoding: "utf8" });
  return { status: r.status, out: r.stdout, err: r.stderr };
}

function withBackup(t) {
  const had = fs.existsSync(CTX_FILE);
  const prior = had ? fs.readFileSync(CTX_FILE) : null;
  t.after(() => {
    if (had) fs.writeFileSync(CTX_FILE, prior);
    else if (fs.existsSync(CTX_FILE)) fs.unlinkSync(CTX_FILE);
  });
}

const BRIEF = {
  batch: "test-batch",
  glossary: { S11: "promotion closure" },
  constraints: ["write only inside the lease"],
  conventions: ["cqrs commands never read the write model"],
  architecture: {
    promotion: { module: "src/backend/Modules/Promotion" },
    partner: { module: "src/backend/Modules/Party" },
  },
  integration: ["partner before campaign"],
  acceptance: ["AQ gates pass"],
  slices: {
    "JOB-A": { summary: "campaign only", sections: ["architecture.promotion"] },
    "JOB-B": { summary: "partner only", sections: ["architecture.partner"] },
  },
};

function writeBrief(t) {
  withBackup(t);
  const tmp = path.join(os.tmpdir(), `ctx-${process.pid}-${Date.now()}.json`);
  fs.writeFileSync(tmp, JSON.stringify(BRIEF));
  const r = run(CTX_TOOL, ["set", `--from=${tmp}`]);
  fs.unlinkSync(tmp);
  assert.equal(r.status, 0, r.err);
  return r.out;
}

test("a worker receives only the sections its job declares", (t) => {
  writeBrief(t);
  const a = run(CTX_TOOL, ["show", "--batch=test-batch", "--audience=worker", "--job=JOB-A"]);
  assert.equal(a.status, 0, a.err);
  assert.match(a.out, /architecture\.promotion/, "its own section is present");
  assert.doesNotMatch(a.out, /Modules\/Party/, "a sibling's section is withheld");
});

test("a worker still gets the shared constraints and conventions", (t) => {
  writeBrief(t);
  const a = run(CTX_TOOL, ["show", "--batch=test-batch", "--audience=worker", "--job=JOB-A"]);
  assert.match(a.out, /write only inside the lease/);
  assert.match(a.out, /cqrs commands never read the write model/);
});

test("the architect receives the whole brief, including other jobs' slices", (t) => {
  writeBrief(t);
  const a = run(CTX_TOOL, ["show", "--batch=test-batch", "--audience=architect"]);
  assert.equal(a.status, 0, a.err);
  assert.match(a.out, /Modules\/Promotion/);
  assert.match(a.out, /Modules\/Party/);
  assert.match(a.out, /partner before campaign/);
});

test("a job with no declared slice gets nothing rather than everything", (t) => {
  writeBrief(t);
  const a = run(CTX_TOOL, ["show", "--batch=test-batch", "--audience=worker", "--job=UNKNOWN-JOB"]);
  assert.notEqual(a.status, 0, "must fail closed");
  assert.doesNotMatch(a.out, /Modules/);
});

test("an unknown batch cannot leak another batch's context", (t) => {
  writeBrief(t);
  const a = run(CTX_TOOL, ["show", "--batch=nope", "--audience=worker", "--job=JOB-A"]);
  assert.notEqual(a.status, 0);
});

test("the brief digest is stable, and a changed brief is detectable", (t) => {
  const out = writeBrief(t);
  const digest = /digest ([0-9a-f]+)/.exec(out)?.[1];
  assert.ok(digest, "a digest is reported");
  const same = run(CTX_TOOL, ["diff", "--batch=test-batch"]);
  assert.equal(same.status, 0, "unchanged brief verifies as intact");

  const db = JSON.parse(fs.readFileSync(CTX_FILE, "utf8"));
  db.batches["test-batch"].constraints.push("a change made after dispatch");
  fs.writeFileSync(CTX_FILE, JSON.stringify(db));
  const drifted = run(CTX_TOOL, ["diff", "--batch=test-batch"]);
  assert.notEqual(drifted.status, 0, "a brief edited after dispatch must not verify");
});

test("importing the context module has no side effects", () => {
  // If the module ran its CLI on import, requiring it from the orchestrator would exit the host.
  const r = spawnSync(process.execPath, ["-e", `import(${JSON.stringify(`file:///${CTX_TOOL.replace(/\\/g, "/")}`)}).then(()=>process.stdout.write("ok"))`], {
    cwd: ROOT,
    encoding: "utf8",
  });
  assert.equal(r.status, 0);
  assert.equal(r.stdout.trim(), "ok");
  assert.doesNotMatch(r.stdout + r.stderr, /no context available/);
});

test("every skill declared by the worker config exists in the repository registry", () => {
  const cfg = JSON.parse(fs.readFileSync(path.join(ROOT, "scripts", "orchestration", "tooba-orch.six-worker.config.json"), "utf8"));
  const missing = [];
  for (const w of [...(cfg.workers ?? []), { key: "architect", skills: cfg.architect?.skills ?? [] }]) {
    for (const s of w.skills ?? []) {
      if (!fs.existsSync(path.join(ROOT, ".cursor", "skills", s, "SKILL.md"))) missing.push(`${w.key}:${s}`);
    }
  }
  assert.deepEqual(missing, [], `phantom skills declared: ${missing.join(", ")}`);
});

test("the skill coverage check passes", () => {
  const r = run(path.join(ROOT, "scripts", "orchestration", "tooba-skills.mjs"), ["check"]);
  assert.equal(r.status, 0, r.out + r.err);
  assert.match(r.out, /coverage: OK/);
});

test("the gates skill documents all eight gates", () => {
  const body = fs.readFileSync(path.join(ROOT, ".cursor", "skills", "tooba-architecture-gates", "SKILL.md"), "utf8");
  for (const g of ["AQ-01", "AQ-02", "AQ-03", "AQ-04", "AQ-05", "AQ-06", "AQ-07", "AQ-08"]) {
    assert.match(body, new RegExp(g), `${g} is documented`);
  }
});

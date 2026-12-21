#!/usr/bin/env node
// Shared, audience-scoped context for the Tooba team.
//
// The problem: six workers each starting from the same blank slate re-read the same repository and
// reach the same conclusions six times. The expensive part is not the file reads, it is the model
// tokens spent rediscovering what a sibling already established.
//
// The rule this enforces: context is written ONCE per batch, by the architect, and each job carries
// only the slice its assignee needs. A worker never receives the whole brief, and never needs to
// derive it. Three audiences exist per batch:
//
//   architect — the full brief, including cross-cutting constraints and integration order.
//   worker    — only the sections this job is responsible for, plus the glossary and the hard
//               constraints (these are cheap and prevent a wrong local decision).
//   review    — the acceptance criteria and gate list, nothing else.
//
// Context is content-addressed: every slice carries a digest, and a job records which digest it was
// dispatched with. If the brief changes after dispatch, the job's digest no longer matches and the
// coordinator can see it (see `verify`), so a worker is never graded against a brief it never saw.
//
// Usage:
//   node scripts/orchestration/tooba-context.mjs set --from=<file.json>
//   node scripts/orchestration/tooba-context.mjs show --batch=<batch> --audience=worker --job=<jobId>
//   node scripts/orchestration/tooba-context.mjs verify
//   node scripts/orchestration/tooba-context.mjs diff --batch=<batch>
import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";

const ORCH_DIR = path.join(import.meta.dirname, "..", "..", ".tooba-orch");
const FILE = path.join(ORCH_DIR, "shared-context.json");

const argv = process.argv.slice(2);
const command = argv.find((a) => !a.startsWith("--")) ?? "show";
const opt = (k, d = null) => argv.find((a) => a.startsWith(`--${k}=`))?.slice(k.length + 3) ?? d;

const sha = (s) => crypto.createHash("sha256").update(s).digest("hex").slice(0, 16);

function load() {
  if (!fs.existsSync(FILE)) return { batches: {} };
  return JSON.parse(fs.readFileSync(FILE, "utf8"));
}

function save(db) {
  fs.mkdirSync(ORCH_DIR, { recursive: true });
  fs.writeFileSync(FILE, JSON.stringify(db, null, 2) + "\n");
}

// Sections a worker always needs: they are short and a wrong assumption about them is expensive.
const ALWAYS_SHARED = ["glossary", "constraints", "conventions"];

export function setBatch(batch, brief) {
  const db = load();
  db.batches[batch] = {
    batch,
    owner: brief.owner ?? "architect",
    writtenAt: new Date().toISOString(),
    glossary: brief.glossary ?? {},
    constraints: brief.constraints ?? [],
    conventions: brief.conventions ?? [],
    architecture: brief.architecture ?? {},
    integration: brief.integration ?? [],
    acceptance: brief.acceptance ?? [],
    // Per-job slices: { "<jobId>": { summary: "...", sections: ["architecture.foo"] } }
    slices: brief.slices ?? {},
    graph: brief.graph ?? null,
  };
  db.batches[batch].digest = digestOf(db.batches[batch]);
  save(db);
  return db.batches[batch];
}

function digestOf(b) {
  const payload = {
    glossary: b.glossary,
    constraints: b.constraints,
    conventions: b.conventions,
    architecture: b.architecture,
    integration: b.integration,
    acceptance: b.acceptance,
    slices: b.slices,
    graph: b.graph,
  };
  return sha(JSON.stringify(payload));
}

function pick(obj, dotted) {
  return dotted.split(".").reduce((acc, k) => (acc && typeof acc === "object" ? acc[k] : undefined), obj);
}

// The slice a given audience receives. Architect gets everything; a worker gets only what its job
// declares, plus things every worker must know; review gets acceptance only.
export function contextFor(batch, { audience, jobId }) {
  const db = load();
  const b = db.batches[batch];
  if (!b) return null;
  if (audience === "architect") {
    return {
      digest: b.digest,
      audience,
      body: {
        glossary: b.glossary,
        constraints: b.constraints,
        conventions: b.conventions,
        architecture: b.architecture,
        integration: b.integration,
        acceptance: b.acceptance,
        graph: b.graph,
        slices: b.slices,
      },
    };
  }
  if (audience === "review") {
    return { digest: b.digest, audience, body: { acceptance: b.acceptance, constraints: b.constraints } };
  }
  // worker
  if (!jobId) return null;
  const slice = b.slices[jobId];
  if (!slice) return null;
  const body = {
    summary: slice.summary ?? null,
    sections: Object.fromEntries((slice.sections ?? []).map((s) => [s, pick(b, s)]).filter(([, v]) => v !== undefined)),
  };
  for (const key of ALWAYS_SHARED) if (b[key] !== undefined) body[key] = b[key];
  if (slice.graph ?? b.graph) body.graph = slice.graph ?? b.graph;
  // Explicitly record what was withheld, so a worker knows the context is deliberately partial
  // rather than assuming it has seen everything and re-deriving the rest.
  body.withheld = Object.keys(body).filter((k) => !["summary", "sections", "glossary", "constraints", "conventions", "graph", "withheld"].includes(k));
  return { digest: b.digest, audience, body };
}

export function renderContext(ctx) {
  if (!ctx) return "";
  return [`Shared context digest ${ctx.digest} (audience: ${ctx.audience}):`, "```json", JSON.stringify(ctx.body, null, 1), "```"].join("\n");
}

function verify() {
  const db = load();
  const statePath = path.join(ORCH_DIR, "state.json");
  const state = fs.existsSync(statePath) ? JSON.parse(fs.readFileSync(statePath, "utf8")) : { jobs: {} };
  const problems = [];
  let checked = 0;
  for (const job of Object.values(state.jobs ?? {})) {
    if (!job.contextDigest) continue;
    checked++;
    const b = db.batches[job.batch];
    if (!b) {
      problems.push(`${job.id}: no shared context for batch ${job.batch}`);
      continue;
    }
    if (b.digest !== job.contextDigest) {
      problems.push(`${job.id}: dispatched with ${job.contextDigest}, brief is now ${b.digest}`);
    }
  }
  return { checked, problems, ok: problems.length === 0, batches: Object.keys(db.batches) };
}

// A module that runs its CLI on import is unusable as a library: importing it from the orchestrator
// would execute the command dispatcher and exit the host process. Only run the CLI when this file
// is the entry point.
const invokedDirectly = process.argv[1] && path.resolve(process.argv[1]) === path.resolve(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1"));

if (invokedDirectly) {
  if (command === "set") {
    const from = opt("from");
    if (!from) throw new Error("--from=<file.json> required");
    const brief = JSON.parse(fs.readFileSync(from, "utf8"));
    const b = setBatch(brief.batch, brief);
    console.log(`stored context for ${b.batch} digest ${b.digest} (${Object.keys(b.slices).length} job slices)`);
  } else if (command === "show") {
    const ctx = contextFor(opt("batch"), { audience: opt("audience", "worker"), jobId: opt("job") });
    if (!ctx) {
      console.error("no context available for that batch/job/audience");
      process.exitCode = 1;
    } else {
      console.log(renderContext(ctx));
    }
  } else if (command === "verify") {
    const v = verify();
    console.log(JSON.stringify(v, null, 2));
    if (!v.ok) process.exitCode = 1;
  } else if (command === "diff") {
    const db = load();
    const b = db.batches[opt("batch")];
    if (!b) throw new Error("unknown batch");
    const recomputed = digestOf(b);
    console.log(`stored ${b.digest} recomputed ${recomputed} -> ${recomputed === b.digest ? "intact" : "CHANGED"}`);
    if (recomputed !== b.digest) process.exitCode = 1;
  } else {
    console.error(`unknown command: ${command}`);
    process.exitCode = 2;
  }
}

#!/usr/bin/env node
// Dependency briefings extracted from the local Graphify graph, with no model call.
//
// Why this matters for cost: the graph already knows what imports what across 63k nodes. A worker
// that asks "what does this module touch?" from the graph spends zero tokens on discovery, while the
// same worker reading files to find out spends thousands and duplicates what a sibling is doing.
//
// The output is deliberately small: a token budget is passed to Graphify, and the caller gets the
// most relevant N nodes. A briefing is keyed by the paths a job already holds a lease on, so it is
// scoped to the work rather than to the repository.
//
// If the graph is older than the current commit, the briefing is marked stale rather than silently
// trusted — dependencies may have moved.
//
// Usage:
//   node scripts/orchestration/tooba-graph-brief.mjs --paths=src/backend/Modules/Promotion --budget=300
//   node scripts/orchestration/tooba-graph-brief.mjs --paths=... --json
import fs from "node:fs";
import path from "node:path";
import { spawnSync } from "node:child_process";

const argv = process.argv.slice(2);
const opt = (k, d = null) => argv.find((a) => a.startsWith(`--${k}=`))?.slice(k.length + 3) ?? d;
const asJson = argv.includes("--json");

const paths = (opt("paths") ?? "").split(",").map((p) => p.trim()).filter(Boolean);
const budget = Number(opt("budget", "300"));
if (!paths.length) {
  console.error("--paths=<comma separated> is required");
  process.exit(2);
}

const GRAPH_DIR = path.join(process.cwd(), "graphify-out");

function graphState() {
  if (!fs.existsSync(path.join(GRAPH_DIR, "graph.json"))) return { present: false, builtAt: null };
  const GA = path.join(GRAPH_DIR, ".graphify_build_state.json");
  let builtAt = null;
  if (fs.existsSync(GA)) {
    try {
      builtAt = JSON.parse(fs.readFileSync(GA, "utf8")).timestamp ?? null;
    } catch {
      builtAt = null;
    }
  }
  return { present: true, builtAt };
}

function headSha() {
  const r = spawnSync("git", ["rev-parse", "--short", "HEAD"], { encoding: "utf8" });
  return r.status === 0 ? r.stdout.trim() : null;
}

// A briefing is only trusted if the graph was built from the current tree. The build state records
// the scan digest and graph mtime, not a wall clock, so freshness is decided by comparing the graph
// file time against the newest source commit. Otherwise the dependency picture may be wrong, and a
// wrong picture is worse than none.
function freshness() {
  const st = graphState();
  if (!st.present) return { ok: false, reason: "no_graph" };
  const graphPath = path.join(GRAPH_DIR, "graph.json");
  const graphMtime = new Date(fs.statSync(graphPath).mtimeMs);
  const headTime = spawnSync("git", ["log", "-1", "--format=%cI"], { encoding: "utf8" });
  const head = headTime.status === 0 ? new Date(headTime.stdout.trim()) : null;
  // Commits touching source are what move dependencies; a docs-only commit does not invalidate.
  const srcCommit = spawnSync("git", ["log", "-1", "--format=%cI", "--", "src"], { encoding: "utf8" });
  const srcAt = srcCommit.status === 0 && srcCommit.stdout.trim() ? new Date(srcCommit.stdout.trim()) : head;
  if (srcAt && graphMtime < srcAt) {
    return { ok: false, reason: "graph_older_than_source", graphMtime: graphMtime.toISOString(), sourceSince: srcAt.toISOString() };
  }
  return { ok: true, graphMtime: graphMtime.toISOString() };
}

function briefFor(p) {
  // Offline: no backend means the graph is traversed locally and no provider is contacted.
  const r = spawnSync("graphify", ["query", `what depends on ${p} and what does it import`, "--budget", String(budget)], {
    encoding: "utf8",
    env: { ...process.env, GRAPHIFY_BACKEND: "none" },
    timeout: 120000,
  });
  if (r.status !== 0) return { path: p, ok: false, error: (r.stderr || r.stdout || "").slice(0, 300) };
  const lines = r.stdout.split(/\r?\n/);
  const header = lines.find((l) => l.startsWith("Graph:")) ?? null;
  const nodes = lines
    .filter((l) => l.startsWith("NODE "))
    .map((l) => {
      const m = /^NODE (.+?) \[src=(.+?) loc=(.+?) community=(.+)\]/.exec(l);
      return m ? { name: m[1], src: m[2], loc: m[3], community: m[4] } : { raw: l };
    });
  return { path: p, ok: true, header, nodes, truncated: lines.some((l) => l.includes("TRUNCATED")) };
}

const fresh = freshness();
const result = {
  generatedAt: new Date().toISOString(),
  head: headSha(),
  graph: fresh,
  budget,
  briefings: paths.map(briefFor),
  // Stated explicitly so a consumer cannot mistake a stale briefing for current fact.
  trust: fresh.ok ? "current" : "stale",
};

if (asJson) {
  console.log(JSON.stringify(result, null, 2));
} else {
  console.log(`graph: ${fresh.ok ? "current" : `STALE (${fresh.reason})`}  head=${result.head ?? "?"}  budget=${budget}`);
  for (const b of result.briefings) {
    if (!b.ok) {
      console.log(`  ${b.path}: FAILED ${b.error}`);
      continue;
    }
    console.log(`  ${b.path}: ${b.header ?? ""}${b.truncated ? " [truncated]" : ""}`);
    for (const n of b.nodes.slice(0, 8)) console.log(`    - ${n.name} (${n.src}:${n.loc})`);
  }
}

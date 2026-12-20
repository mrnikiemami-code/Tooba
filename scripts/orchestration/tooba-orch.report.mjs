// Deterministic cost/rework report (no model calls, no secrets). Reads Paperclip's own
// run-scoped usage and attributes it per task. Never prices an unknown as zero: UNKNOWN and
// UNPRICED are reported as such, with token totals kept separate from spend.
//
// Usage: node tooba-orch.report.mjs [--out <path>] [--json]
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { loadConfig, stateDir, iso } from "./tooba-orch.mjs";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const cents = (v) => (Number.isFinite(Number(v)) ? Number(v) : null);
const fmtCents = (v) => (v === null ? "UNKNOWN" : `${(v / 100).toFixed(4)} USD (${v.toFixed(2)}c)`);

async function api(cfg, p) {
  const base = (process.env.PAPERCLIP_API_URL || cfg.paperclip.apiUrl).replace(/\/+$/, "").replace(/\/api$/, "");
  const res = await fetch(`${base}/api${p}`, { headers: { "content-type": "application/json" } });
  if (!res.ok) throw new Error(`${p} -> ${res.status}`);
  return res.json();
}

function normalizeUsage(u) {
  if (!u) return null;
  const pick = (k, alt) => (u[k] !== undefined ? u[k] : u[alt]);
  return {
    billingType: pick("billingType", "billing_type") ?? "unknown",
    inputTokens: Number(pick("inputTokens", "input_tokens") ?? 0) || 0,
    outputTokens: Number(pick("outputTokens", "output_tokens") ?? 0) || 0,
    cachedInputTokens: Number(pick("cachedInputTokens", "cached_input_tokens") ?? pick("cacheReadInputTokens", "cache_read_input_tokens") ?? 0) || 0,
    model: pick("model", "resolvedModel") ?? null,
    costCents: cents(pick("costCents", "cost_cents")),
    costSource: pick("costSource", "cost_source") ?? null,
  };
}

export async function collect(cfg = loadConfig()) {
  const issues = await api(cfg, `/companies/${cfg.paperclip.companyId}/issues?limit=200`);
  const summary = await api(cfg, `/companies/${cfg.paperclip.companyId}/costs/summary`).catch((e) => ({ error: e.message }));
  const agents = await api(cfg, `/companies/${cfg.paperclip.companyId}/agents`).catch(() => []);
  const agentName = Object.fromEntries(agents.map((a) => [a.id, a.name]));
  const role = { [cfg.coordinator.agentId]: "coordinator", [cfg.architect.agentId]: "architect" };
  for (const w of cfg.workers) if (w.agentId) role[w.agentId] = "worker";

  const runs = [];
  for (const issue of issues) {
    let list = [];
    try {
      list = await api(cfg, `/issues/${issue.id}/runs`);
    } catch {
      continue;
    }
    for (const r of list ?? []) {
      runs.push({
        issue: issue.identifier,
        issueId: issue.id,
        runId: r.runId ?? r.id,
        agentId: r.agentId,
        agent: agentName[r.agentId] ?? role[r.agentId] ?? "unknown",
        role: role[r.agentId] ?? "unknown",
        adapter: r.adapterType,
        status: r.status,
        createdAt: r.createdAt,
        startedAt: r.startedAt,
        finishedAt: r.finishedAt,
        usage: normalizeUsage(r.usageJson),
      });
    }
  }
  return { issues: issues.map((i) => ({ id: i.id, identifier: i.identifier, title: i.title, status: i.status, assigneeAgentId: i.assigneeAgentId, createdAt: i.createdAt })), runs, summary, agentName };
}

export function buildReport(data) {
  const { issues, runs, summary, agentName } = data;
  const now = iso();
  const bounded = (a, b) => {
    const t0 = a ? Date.parse(a) : null;
    const t1 = b ? Date.parse(b) : null;
    return t0 && t1 && t1 >= t0 ? t1 - t0 : null;
  };
  const byIssue = new Map();
  for (const issue of issues) byIssue.set(issue.identifier, { issue, runs: [], tokens: { input: 0, output: 0, cached: 0 }, costCents: null, unknownCostRuns: 0, unpricedRuns: 0 });
  for (const r of runs) {
    const e = byIssue.get(r.issue) ?? { issue: { identifier: r.issue }, runs: [], tokens: { input: 0, output: 0, cached: 0 }, costCents: null };
    e.runs.push(r);
    if (r.usage) {
      e.tokens.input += r.usage.inputTokens;
      e.tokens.output += r.usage.outputTokens;
      e.tokens.cached += r.usage.cachedInputTokens;
      if (r.usage.costCents === null) {
        e.unpricedRuns += 1;
        if (r.usage.billingType === "unknown") e.unknownCostRuns += 1;
      } else {
        e.costCents = (e.costCents ?? 0) + r.usage.costCents;
      }
    }
    byIssue.set(r.issue, e);
  }
  const tasks = [...byIssue.values()]
    .filter((e) => e.runs.length)
    .map((e) => {
      const finished = e.runs.filter((r) => r.finishedAt).map((r) => r.finishedAt).sort();
      const starts = e.runs.filter((r) => r.startedAt).map((r) => r.startedAt).sort();
      const attempts = e.runs.filter((r) => r.status === "succeeded").length;
      return {
        issue: e.issue.identifier,
        title: e.issue.title?.slice(0, 80) ?? null,
        status: e.issue.status ?? null,
        runs: e.runs.length,
        roles: [...new Set(e.runs.map((r) => r.role))],
        succeeded: attempts,
        failed: e.runs.filter((r) => r.status === "failed").length,
        cancelled: e.runs.filter((r) => r.status === "cancelled").length,
        tokens: e.tokens,
        costCents: e.costCents,
        unpricedRuns: e.unpricedRuns,
        unknownCostRuns: e.unknownCostRuns,
        first: starts[0] ?? null,
        last: finished.at(-1) ?? null,
        wallMs: starts.length && finished.length ? bounded(starts[0], finished.at(-1)) : null,
        runIds: e.runs.map((r) => r.runId).filter(Boolean),
      };
    })
    .sort((a, b) => (a.issue < b.issue ? 1 : -1));

  const totals = tasks.reduce((t, x) => {
    t.runs += x.runs;
    t.succeeded += x.succeeded;
    t.failed += x.failed;
    t.cancelled += x.cancelled;
    t.tokens.input += x.tokens.input;
    t.tokens.output += x.tokens.output;
    t.tokens.cached += x.tokens.cached;
    t.unpricedRuns += x.unpricedRuns;
    t.unknownCostRuns += x.unknownCostRuns;
    if (x.costCents !== null) t.costCents = (t.costCents ?? 0) + x.costCents;
    return t;
  }, { runs: 0, succeeded: 0, failed: 0, cancelled: 0, tokens: { input: 0, output: 0, cached: 0 }, costCents: null, unpricedRuns: 0, unknownCostRuns: 0 });

  return { generatedAt: now, paperclipSummary: summary, totals, tasks: tasks.slice(0, 40), agentName };
}

export function renderMarkdown(report) {
  const { totals, tasks, paperclipSummary, generatedAt } = report;
  const L = [];
  L.push(`# Tooba Paperclip — cost & rework report`, "");
  L.push(`Generated: ${generatedAt} (deterministic; no model calls). Source: Paperclip run usage + cost summary.`, "");
  const s = paperclipSummary ?? {};
  L.push(`## Paperclip ledger (authoritative aggregate)`, "");
  L.push(`- spendCents: ${s.spendCentsExact ?? s.spendCents ?? "UNKNOWN"} | budgetCents: ${s.budgetCents ?? "?"} (0 = no ceiling in measurement mode)`);
  L.push(`- events: ${s.eventCount ?? "?"} | unpriced: ${s.unpricedEventCount ?? "?"} | unknown billing: ${s.unknownBillingEventCount ?? "?"} | estimated: ${s.estimatedEventCount ?? "?"} | pending runs: ${s.pendingRunCount ?? "?"}`);
  L.push(`- pricingComplete: ${s.pricingComplete ?? "UNKNOWN"}${s.error ? ` (summary error: ${s.error})` : ""}`, "");
  L.push(`## All tasks (run-linked usage)`, "");
  L.push(`| Task | Runs | ok/fail/cancel | Roles | in tok | out tok | cached | cost | unpriced/unknown runs |`);
  L.push(`|---|---|---|---|---|---|---|---|---|`);
  for (const t of tasks) {
    L.push(`| ${t.issue} | ${t.runs} | ${t.succeeded}/${t.failed}/${t.cancelled} | ${t.roles.join(",")} | ${t.tokens.input} | ${t.tokens.output} | ${t.tokens.cached} | ${t.costCents === null ? "UNKNOWN" : `${t.costCents.toFixed(2)}c`} | ${t.unpricedRuns}/${t.unknownCostRuns} |`);
  }
  L.push("");
  L.push(`## Totals`, "");
  L.push(`- runs: ${totals.runs} (succeeded ${totals.succeeded}, failed ${totals.failed}, cancelled ${totals.cancelled})`);
  L.push(`- tokens: input ${totals.tokens.input}, output ${totals.tokens.output}, cached ${totals.tokens.cached}`);
  L.push(`- attributed cost: ${fmtCents(totals.costCents)}`);
  L.push(`- runs with no priced cost: ${totals.unpricedRuns} (of which billing type unknown: ${totals.unknownCostRuns}) — these are UNPRICED/UNKNOWN, never counted as zero.`);
  L.push("", `## Notes`, "");
  L.push(`- Measured cost is only what Paperclip priced. Provider invoices (Tars Sol / DeepSeek gateway) have not been reconciled here; no rate was invented.`);
  L.push(`- Rework is derived deterministically: failed/cancelled runs per task are listed, not estimated in currency unless both the failed run and its rate are priced.`);
  return L.join("\n");
}

if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(fileURLToPath(import.meta.url))) {
  const outIdx = process.argv.indexOf("--out");
  const json = process.argv.includes("--json");
  const data = await collect();
  const report = buildReport(data);
  const dir = path.join(stateDir(), "runtime");
  fs.mkdirSync(dir, { recursive: true });
  const out = outIdx > 0 ? path.resolve(process.argv[outIdx + 1]) : path.join(dir, "cost-report.md");
  fs.writeFileSync(out, json ? JSON.stringify(report, null, 2) : renderMarkdown(report));
  fs.writeFileSync(path.join(dir, "cost-report.json"), JSON.stringify(report, null, 2));
  console.log(json ? JSON.stringify(report, null, 2) : renderMarkdown(report));
  console.error(`written: ${out}`);
}

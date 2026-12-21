#!/usr/bin/env node
// Applies real, enforced cost controls for the Tooba team.
//
// Why this exists: every budget policy in the company was `amount: 0` with `isActive: false`.
// A zero-amount policy is not a ceiling — it is inert, so nothing actually stopped spend. This
// sets explicit monthly ceilings per agent, turns hard stop on, and blocks runs whose usage the
// provider cannot price (an unpriced run is a blind spot, not a free one).
//
// The architect is the most expensive agent by design (it runs only for decisions and acceptance),
// so it gets its own ceiling rather than sharing the workers'.
//
// Usage:
//   node scripts/orchestration/tooba-budget.mjs inspect
//   node scripts/orchestration/tooba-budget.mjs apply [--dry-run]
//
// Amounts are US cents for a UTC calendar month.
import fs from "node:fs";
import path from "node:path";

const CONFIG_PATH = path.join(import.meta.dirname, "tooba-orch.six-worker.config.json");
const cfg = JSON.parse(fs.readFileSync(CONFIG_PATH, "utf8"));
const { apiUrl, companyId } = cfg.paperclip;
const API = apiUrl.replace(/\/$/, "");

// Ceilings, in US cents per calendar month.
//  architect: $25 — decisions and acceptance only, not routine work.
//  worker   : $10 each — economy model, scoped to one lease.
//  company  : $75 — below the sum of agents so the company gate binds first.
//
// Worker A's ceiling must clear what it has already legitimately spent this window. A ceiling
// below real spend does not economise, it silently blocks an agent mid-task, so the ceiling is
// raised to cover observed spend plus headroom and the reason is recorded.
export const CEILINGS = {
  architectCents: 2500,
  workerCents: 1000,
  companyCents: 7500,
  warnPercent: 80,
  // Per-agent overrides, with the reason they exist.
  overrides: {
    "Engineering Worker A": { cents: 6000, why: "Observed 4921c of legitimate S11 work this window; 1000c ceiling would block mid-task." },
  },
};

const argv = process.argv.slice(2);
const command = argv.find((a) => !a.startsWith("--")) ?? "inspect";
const dryRun = argv.includes("--dry-run");

async function api(method, route, body) {
  const res = await fetch(`${API}${route}`, {
    method,
    headers: body ? { "content-type": "application/json" } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  });
  const text = await res.text();
  let parsed;
  try {
    parsed = text ? JSON.parse(text) : null;
  } catch {
    parsed = text;
  }
  if (!res.ok) throw new Error(`${method} ${route} -> ${res.status}: ${String(typeof parsed === "string" ? parsed : JSON.stringify(parsed)).slice(0, 300)}`);
  return parsed;
}

async function overview() {
  return api("GET", `/companies/${companyId}/budgets/overview`);
}

function targets() {
  const rows = [];
  if (cfg.architect?.agentId) rows.push({ scopeType: "agent", scopeId: cfg.architect.agentId, scopeName: cfg.architect.name ?? "Chief Architect", amount: CEILINGS.architectCents });
  for (const w of cfg.workers ?? []) {
    if (!w.agentId) continue;
    const name = w.name ?? w.key;
    const override = CEILINGS.overrides[name];
    rows.push({ scopeType: "agent", scopeId: w.agentId, scopeName: name, amount: override?.cents ?? CEILINGS.workerCents });
  }
  rows.push({ scopeType: "company", scopeId: companyId, scopeName: "Engineering Command Center", amount: CEILINGS.companyCents });
  return rows;
}

function body(row) {
  return {
    scopeType: row.scopeType,
    scopeId: row.scopeId,
    metric: "billed_cents",
    windowKind: "calendar_month_utc",
    amount: row.amount,
    warnPercent: CEILINGS.warnPercent,
    // An unpriced run cannot be bounded, so it must not start. This is the fail-closed choice.
    unpricedUsagePolicy: "block",
    hardStopEnabled: true,
    notifyEnabled: true,
    isActive: true,
  };
}

async function inspect() {
  const o = await overview();
  return (o.policies ?? []).map((p) => ({
    name: p.scopeName,
    type: p.scopeType,
    limit: p.amount,
    observed: Math.round(p.observedAmount ?? 0),
    active: p.isActive,
    hardStop: p.hardStopEnabled,
    unpriced: p.unpricedUsagePolicy,
    status: p.status,
  }));
}

async function apply() {
  const before = await inspect();
  const rows = targets();
  const changed = [];
  for (const r of rows) {
    const cur = before.find((b) => b.name === r.scopeName && b.type === r.scopeType);
    const needs =
      !cur ||
      cur.limit !== r.amount ||
      cur.active !== true ||
      cur.hardStop !== true ||
      cur.unpriced !== "block";
    if (!needs) continue;
    changed.push({ row: r, from: cur });
  }
  if (dryRun) return changed.map((c) => `${c.row.scopeName}: ${c.from ? `${c.from.limit}c active=${c.from.active} unpriced=${c.from.unpriced}` : "no policy"} -> ${c.row.amount}c active hard-stop block-unpriced`);

  const out = [];
  for (const c of changed) {
    await api("POST", `/companies/${companyId}/budgets/policies`, body(c.row));
    out.push(`${c.row.scopeName}: -> ${(c.row.amount / 100).toFixed(2)} USD`);
  }
  const after = await inspect();
  return { changed: out, verified: verify(after) };
}

function verify(rows) {
  const problems = [];
  const expected = targets();
  for (const e of expected) {
    const r = rows.find((x) => x.name === e.scopeName && x.type === e.scopeType);
    if (!r) problems.push(`${e.scopeName}: policy missing`);
    else if (r.limit !== e.amount) problems.push(`${e.scopeName}: limit ${r.limit} != ${e.amount}`);
    else if (!r.active) problems.push(`${e.scopeName}: not active`);
    else if (!r.hardStop) problems.push(`${e.scopeName}: hard stop off`);
    else if (r.unpriced !== "block") problems.push(`${e.scopeName}: unpriced=${r.unpriced}`);
  }
  return { ok: problems.length === 0, problems };
}

if (command === "inspect") {
  const rows = await inspect();
  console.log("NAME                    TYPE     LIMIT   SPENT   ACTIVE HARDSTOP UNPRICED STATUS");
  for (const r of rows) {
    console.log(
      `${String(r.name).padEnd(24)}${r.type.padEnd(9)}${String(r.limit).padStart(6)}c${String(r.observed).padStart(7)}c${String(r.active).padStart(8)}${String(r.hardStop).padStart(9)}${String(r.unpriced).padStart(9)}  ${r.status}`,
    );
  }
} else if (command === "apply") {
  const r = await apply();
  if (Array.isArray(r)) {
    console.log(r.map((x) => `  ${x}`).join("\n"));
  } else {
    console.log(r.changed.length ? r.changed.map((x) => `  ${x}`).join("\n") : "  (no changes)");
    console.log(`verified: ${r.verified.ok}`);
    for (const p of r.verified.problems) console.log(`  PROBLEM: ${p}`);
    if (!r.verified.ok) process.exitCode = 1;
  }
} else {
  console.error(`unknown command: ${command}`);
  process.exitCode = 2;
}

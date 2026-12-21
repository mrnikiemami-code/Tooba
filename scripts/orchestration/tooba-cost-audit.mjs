#!/usr/bin/env node
// Separates historical spend from the budget a new execution may draw on, and reports where a
// spend figure came from. Read-only: this script never calls a model and never mutates budget.
//
// Why this exists: a monthly ceiling that already includes past spend silently starves the next
// run. Raising the ceiling to fix that is arbitrary unless the number is derived from evidence.
// So we classify each run's cost by provenance and compute, from facts, what a new run may spend.
//
// Provenance classes, strongest first:
//   provider_invoiced — a row exists in the finance ledger (`/costs/finance-summary`). This is a
//                       real charge from the provider.
//   run_reported      — the CLI reported a per-run figure and Paperclip stored it. For a metered
//                       API key this tracks the bill closely; for a subscription plan the figure is
//                       an internal valuation and is NOT money leaving an account.
//   unpriced          — no figure at all. Unknown, so it must not be treated as free.
//
// Usage:
//   node scripts/orchestration/tooba-cost-audit.mjs
//   node scripts/orchestration/tooba-cost-audit.mjs --json
import fs from "node:fs";
import path from "node:path";

const CONFIG_PATH = path.join(import.meta.dirname, "tooba-orch.six-worker.config.json");
const cfg = JSON.parse(fs.readFileSync(CONFIG_PATH, "utf8"));
const { apiUrl, companyId } = cfg.paperclip;
const API = apiUrl.replace(/\/$/, "");
const asJson = process.argv.includes("--json");

async function get(route) {
  const res = await fetch(`${API}${route}`);
  const text = await res.text();
  const parsed = text ? JSON.parse(text) : null;
  if (!res.ok) throw new Error(`GET ${route} -> ${res.status}`);
  return parsed;
}

const cents = (usd) => Math.round(usd * 10000) / 100;
const usd = (c) => (c / 100).toFixed(2);

async function audit() {
  const [ledger, runs, overview] = await Promise.all([
    get(`/companies/${companyId}/costs/finance-summary`),
    get(`/companies/${companyId}/heartbeat-runs?limit=100`),
    get(`/companies/${companyId}/budgets/overview`),
  ]);

  const rows = (runs ?? []).map((r) => {
    const uj = r.usageJson ?? {};
    const hasCost = r.costUsd !== null && r.costUsd !== undefined && r.costUsd !== "";
    const cost = hasCost ? Number(r.costUsd) : null;
    let cls;
    if (uj.costStatus === "unpriced" || !hasCost) cls = "unpriced";
    else if ((ledger?.eventCount ?? 0) > 0 && (ledger?.netCentsExact ?? "0") !== "0") cls = "provider_invoiced";
    else cls = "run_reported";
    return {
      run: r.id.slice(0, 8),
      agent: r.agentId ? r.agentId.slice(0, 8) : null,
      status: r.status,
      model: uj.model ?? null,
      billingType: uj.billingType || "unknown",
      cost,
      class: cls,
      chargedToProvider: cls === "provider_invoiced",
      endAccount: uj.billingType === "subscription_included" ? "plan" : "payg",
    };
  });

  const priced = rows.filter((r) => r.cost !== null);
  const metered = priced.filter((r) => r.endAccount === "payg");
  const planIncluded = priced.filter((r) => r.endAccount === "plan");
  const unpriced = rows.filter((r) => r.class === "unpriced");

  const companyPolicy = (overview.policies ?? []).find((p) => p.scopeType === "company");
  const observed = Number(companyPolicy?.observedAmount ?? 0);
  const limit = Number(companyPolicy?.amount ?? 0);

  const sumAll = priced.reduce((a, r) => a + r.cost, 0);
  const sumMetered = metered.reduce((a, r) => a + r.cost, 0);
  const sumPlan = planIncluded.reduce((a, r) => a + r.cost, 0);

  return {
    ledger: {
      eventCount: ledger?.eventCount ?? 0,
      providerReportedCents: ledger?.providerReportedCents ?? 0,
      note:
        (ledger?.eventCount ?? 0) === 0
          ? "The finance ledger holds no cost events, so no spend figure has been invoiced by a provider."
          : "The finance ledger holds invoiced cost events.",
    },
    totals: {
      runs: rows.length,
      runReportedUsd: cents(sumAll),
      meteredUsd: cents(sumMetered),
      planIncludedUsd: cents(sumPlan),
      unpricedRuns: unpriced.length,
    },
    reconciliation: {
      policyObservedUsd: cents(observed / 100),
      // A mismatch between the policy's observed amount and the runs we can see means the policy
      // is counting from data we cannot itemise. Reporting it beats pretending it reconciled.
      matchesVisibleRuns: Math.abs(observed / 100 - sumAll) < 0.01,
      unattributedUsd: cents(observed / 100 - sumAll),
    },
    budget: {
      monthlyCeilingUsd: cents(limit / 100),
      historicalConsumedUsd: cents(observed / 100),
      // The number that actually governs the next run.
      availableForNewWorkUsd: cents(Math.max(0, (limit - observed) / 100)),
      hardStop: Boolean(companyPolicy?.hardStopEnabled),
      unpricedUsagePolicy: companyPolicy?.unpricedUsagePolicy ?? null,
    },
    rows,
  };
}

const a = await audit();

if (asJson) {
  console.log(JSON.stringify(a, null, 2));
} else {
  console.log("COST PROVENANCE");
  console.log(`  finance ledger events : ${a.ledger.eventCount}`);
  console.log(`  provider-invoiced     : ${a.ledger.providerReportedCents}c`);
  console.log(`  ${a.ledger.note}`);
  console.log("");
  console.log("TOTALS (run-reported, NOT necessarily paid)");
  console.log(`  priced runs           : ${a.totals.runs - a.totals.unpricedRuns}`);
  console.log(`  metered (pay-as-you-go): $${usd(a.totals.meteredUsd)}`);
  console.log(`  plan-included (no charge on plan): $${usd(a.totals.planIncludedUsd)}`);
  console.log(`  unpriced runs         : ${a.totals.unpricedRuns}  <- unknown cost, not free`);
  console.log("");
  console.log("RECONCILIATION vs BUDGET");
  console.log(`  policy observed       : $${usd(a.reconciliation.policyObservedUsd)}`);
  console.log(`  visible runs sum      : $${usd(a.totals.runReportedUsd)}`);
  console.log(`  unattributed          : $${usd(a.reconciliation.unattributedUsd)}`);
  console.log("");
  console.log("BUDGET SEPARATION");
  console.log(`  monthly ceiling       : $${usd(a.budget.monthlyCeilingUsd)}`);
  console.log(`  historical consumed   : $${usd(a.budget.historicalConsumedUsd)}`);
  console.log(`  available for new work: $${usd(a.budget.availableForNewWorkUsd)}`);
  console.log(`  hard stop             : ${a.budget.hardStop}`);
  console.log(`  unpriced policy       : ${a.budget.unpricedUsagePolicy}`);
}

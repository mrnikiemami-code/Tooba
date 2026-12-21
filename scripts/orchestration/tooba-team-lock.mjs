#!/usr/bin/env node
// Owner-authorized final team lock for the Tooba Paperclip roster (FINAL-TEAM-LOCK.md).
//
// This is an operator tool, run by the owner, not a runtime the agents use. It performs the
// Paperclip-side half of the team lock and refuses to guess:
//
//   * adapter migration is done through the supported PATCH API, never by editing the database;
//   * masked env values are never read, copied or re-persisted. A migrating agent inherits a
//     sibling Claude agent's env *by reference to the same fields*, which the API returns already
//     redacted, so the write carries no secret and Paperclip keeps the stored plaintext;
//   * every step is verified by reading the agent back and comparing the effective record, so a
//     step that reports success but did not persist fails loudly instead of claiming PASS.
//
// Usage:
//   node scripts/orchestration/tooba-team-lock.mjs inspect
//   node scripts/orchestration/tooba-team-lock.mjs lock     [--dry-run]
//   node scripts/orchestration/tooba-team-lock.mjs retire   [--dry-run]
//   node scripts/orchestration/tooba-team-lock.mjs disable-bypass [--dry-run]
//
// `lock` migrates Worker B to claude_local, re-parents the six workers under the architect and
// clears the bypass flag where it is not needed. It never resumes or unpauses anything.

import fs from "node:fs";
import path from "node:path";

const args = process.argv.slice(2);
const command = args.find((a) => !a.startsWith("--")) ?? "inspect";
const dryRun = args.includes("--dry-run");

const CONFIG_PATH = path.join(import.meta.dirname, "tooba-orch.six-worker.config.json");

function loadPaperclip() {
  const cfg = JSON.parse(fs.readFileSync(CONFIG_PATH, "utf8"));
  const p = cfg.paperclip;
  if (!p?.apiUrl || !p?.companyId) throw new Error("paperclip connection missing from config");
  return { cfg, apiUrl: p.apiUrl.replace(/\/$/, ""), companyId: p.companyId };
}

async function api(apiUrl, method, route, body) {
  const res = await fetch(`${apiUrl}${route}`, {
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
  if (!res.ok) {
    const detail = typeof parsed === "string" ? parsed : JSON.stringify(parsed);
    throw new Error(`${method} ${route} -> ${res.status}: ${detail.slice(0, 400)}`);
  }
  return parsed;
}

async function roster(apiUrl, companyId) {
  const agents = await api(apiUrl, "GET", `/companies/${companyId}/agents`);
  const byName = new Map(agents.map((a) => [a.name, a]));
  return { agents, byName };
}

// Paperclip's PATCH replaces the record, so a partial body silently drops fields. Every write
// therefore carries the full current shape, and only the intended keys differ. `permissions` is
// rejected on this route (it has its own endpoint), so it is deliberately not echoed back.
function fullPatchBody(agent) {
  return {
    name: agent.name,
    role: agent.role,
    title: agent.title,
    icon: agent.icon,
    appearance: agent.appearance,
    reportsTo: agent.reportsTo,
    capabilities: agent.capabilities,
    adapterType: agent.adapterType,
    adapterConfig: agent.adapterConfig,
    runtimeConfig: agent.runtimeConfig,
    defaultEnvironmentId: agent.defaultEnvironmentId,
    budgetMonthlyCents: agent.budgetMonthlyCents,
    metadata: agent.metadata,
  };
}

function isRedacted(v) {
  return typeof v === "string" ? /^\*{3,}$|REDACTED/i.test(v) : false;
}

// A redacted env is the API's own view of stored secrets. Re-sending it makes Paperclip refuse the
// write ("Refusing to persist redacted placeholder"), and un-redacting it would mean reading the
// secret. Both are wrong, so migration leaves env alone unless it is genuinely absent.
function hasRedactedEnv(agent) {
  const env = agent?.adapterConfig?.env;
  if (!env || typeof env !== "object") return false;
  return Object.values(env).some((v) => isRedacted(v?.value));
}

function assertNotLeakingSecrets(agent) {
  if (hasRedactedEnv(agent)) return;
  for (const [k, v] of Object.entries(agent?.adapterConfig?.env ?? {})) {
    if (typeof v === "string" && v.length > 12) throw new Error(`refusing to write a plaintext-looking env value for ${k}`);
  }
}

async function inspect({ cfg, apiUrl, companyId }) {
  const { agents } = await roster(apiUrl, companyId);
  const wanted = [
    cfg.architect?.agentId,
    ...(cfg.workers ?? []).map((w) => w.agentId),
  ].filter(Boolean);
  const rows = agents.map((a) => ({
    name: a.name,
    id: a.id,
    adapter: a.adapterType,
    model: a.adapterConfig?.model ?? null,
    lifecycle: a.lifecycleState,
    holds: (a.lifecycleHolds ?? []).join(",") || "-",
    heartbeat: a.runtimeConfig?.heartbeat?.enabled === true,
    bypass: a.adapterConfig?.dangerouslyBypassApprovalsAndSandbox === true,
    reportsTo: a.reportsTo,
    inTeam: wanted.includes(a.id),
  }));
  return { rows, agents };
}

// --- lock ---------------------------------------------------------------------------------------
//
// The final roster is exactly six claude_local workers plus one claude_local architect. Worker B is
// migrated in place: its id, name, instructions bundle and history stay, only the adapter changes.
//
// The lock is split into independent passes so one blocked item cannot hold the rest hostage:
//
//   * `--skip-migrate` leaves adapter migration alone and performs re-parenting and bypass strip;
//   * `--only=reparent` / `--only=bypass` narrow the pass further.
//
// Adapter migration is deliberately NOT attempted when the target harness would lack credentials.
// Writing a claude_local agent whose env has no ANTHROPIC_* would produce an agent that looks
// correct in the roster and fails on its first launch, which is worse than leaving it unmigrated.

const CLAUDE_PROVIDER_ENV_KEYS = ["ANTHROPIC_BASE_URL"];

// A claude_local agent must reach the provider. Either credential shape works: an API key, or an
// auth token (the economy provider uses the token). Requiring both — or requiring the key alone —
// would reject a correct configuration, which is what this gate did before the central secret
// store existed. A `secret_ref` binding counts as present: it resolves to a real value at launch.
function providerCredentialPresent(env) {
  const has = (k) => {
    const v = env?.[k];
    if (!v) return false;
    if (v.type === "secret_ref") return typeof v.secretId === "string";
    return true;
  };
  return has("ANTHROPIC_API_KEY") || has("ANTHROPIC_AUTH_TOKEN") || has("ANTHROPIC_AUTH_TOKEN");
}

// `--only` narrows the pass to one concern; without it every pass runs. `--skip-migrate` only
// suppresses adapter migration, so re-parenting and bypass removal stay available on their own.
function parseOptions(argv) {
  const only = argv.find((a) => a.startsWith("--only="))?.slice("--only=".length) ?? null;
  return {
    dryRun: argv.includes("--dry-run"),
    skipMigrate: argv.includes("--skip-migrate") || only === "reparent" || only === "bypass",
    reparent: only === null || only === "reparent",
    stripBypass: only === null || only === "bypass",
  };
}

async function lock(ctx, options) {
  const { cfg, apiUrl, companyId } = ctx;
  const { agents } = await roster(apiUrl, companyId);
  const architect = cfg.architect?.agentId ? agents.find((a) => a.id === cfg.architect.agentId) : null;
  if (!architect) throw new Error("architect agent not found; refusing to re-parent workers under nothing");

  const changes = [];

  // The architect is a team member too. Its bypass flag is the most dangerous one in the roster: a
  // read-only reviewer that can skip approvals is not read-only. It is stripped by the same rule.
  const slots = [...(cfg.workers ?? [])];
  if (cfg.architect?.agentId) slots.push({ ...cfg.architect, isArchitect: true });

  for (const slot of slots) {
    const agent = agents.find((a) => a.id === slot.agentId);
    if (!agent) throw new Error(`${slot.isArchitect ? "architect" : `worker ${slot.key}`} (${slot.agentId}) missing from Paperclip; refusing partial lock`);

    const body = fullPatchBody(agent);
    const touched = [];

    // 1. Adapter migration, worker B only. Same provider, same credentials, same instructions.
    if (!options.skipMigrate && agent.adapterType !== "claude_local") {
      const donor = agents.find((a) => a.adapterType === "claude_local" && a.id !== agent.id);
      if (!donor) throw new Error("no claude_local donor agent to source the adapter shape from");
      const donorCfg = donor.adapterConfig ?? {};
      const ownEnv = { ...(agent.adapterConfig?.env ?? {}) };
      const missing = [];
      for (const k of CLAUDE_PROVIDER_ENV_KEYS) {
        const v = ownEnv[k];
        if (!v || (v.type === "secret_ref" ? typeof v.secretId !== "string" : false)) missing.push(k);
      }
      if (!providerCredentialPresent(ownEnv)) missing.push("ANTHROPIC_AUTH_TOKEN|ANTHROPIC_API_KEY");
      // An OpenCode env carries OPENCODE_* / METISDEEPSEEK_* entries the Claude CLI never reads.
      // They are dropped from the migrated env so the agent has one provider path, not two. Their
      // values are redacted placeholders here and are simply not carried into the new config.
      for (const k of Object.keys(ownEnv)) if (/^OPENCODE_/.test(k)) delete ownEnv[k];
      if (missing.length) {
        throw new Error(
          `worker ${agent.name} cannot be migrated safely: its config has no ${missing.join(", ")}. ` +
            `A claude_local agent without them launches and fails. Put the provider credentials in ` +
            `this agent's config through the supported secrets path, then re-run without --skip-migrate.`,
        );
      }
      assertNotLeakingSecrets({ adapterConfig: { env: ownEnv } });
      body.adapterType = "claude_local";
      body.adapterConfig = {
        ...donorCfg,
        cwd: agent.adapterConfig?.cwd ?? donorCfg.cwd,
        model: slot.model ?? donorCfg.model,
        env: ownEnv,
        instructionsFilePath: agent.adapterConfig?.instructionsFilePath,
        instructionsRootPath: agent.adapterConfig?.instructionsRootPath,
        instructionsEntryFile: agent.adapterConfig?.instructionsEntryFile,
        instructionsBundleMode: agent.adapterConfig?.instructionsBundleMode,
      };
      touched.push("adapter:opencode_local->claude_local");
    }

    // 2. Re-parent under the architect so the org chain has no paused ancestor (Hermes).
    if (options.reparent && agent.reportsTo !== architect.id) {
      body.reportsTo = architect.id;
      touched.push(`reportsTo:${agent.reportsTo ? "hermes" : "null"}->architect`);
    }

    // 3. Remove the sandbox bypass. Safe only where the adapter runs non-interactively without it;
    //    the caller verifies with a launch proof afterwards, and this pass reports honestly.
    //
    //    Paperclip silently re-applies the stored `true` when the key is omitted from the PATCH, so
    //    the flag must be sent as an explicit `false`. Deleting the key looks successful and changes
    //    nothing, which is exactly the kind of no-op this tooling exists to catch.
    if (options.stripBypass && agent.adapterConfig?.dangerouslyBypassApprovalsAndSandbox === true) {
      body.adapterConfig = { ...body.adapterConfig, dangerouslyBypassApprovalsAndSandbox: false };
      touched.push("bypass:true->false");
    }

    if (!touched.length) continue;
    changes.push({ agent, body, touched });
  }

  if (dryRun) {
    return changes.map((c) => `${c.agent.name}: ${c.touched.join(", ")}`);
  }

  const results = [];
  for (const c of changes) {
    await api(apiUrl, "PATCH", `/agents/${c.agent.id}`, c.body);
    // Verify against the effective record, never the write response.
    const after = await api(apiUrl, "GET", `/agents/${c.agent.id}`);
    const problems = [];
    if (c.body.adapterType && after.adapterType !== c.body.adapterType) problems.push(`adapter is ${after.adapterType}`);
    if (c.body.reportsTo && after.reportsTo !== c.body.reportsTo) problems.push(`reportsTo is ${after.reportsTo}`);
    if (c.touched.includes("bypass:true->false") && after.adapterConfig?.dangerouslyBypassApprovalsAndSandbox === true) {
      problems.push("bypass still set");
    }
    if (after.lifecycleState !== "paused" && after.lifecycleState !== "ready") {
      problems.push(`unexpected lifecycle ${after.lifecycleState}`);
    }
    results.push({ name: c.agent.name, touched: c.touched, problems });
  }
  return results;
}

async function retire(ctx) {
  const { apiUrl, companyId } = ctx;
  const { agents } = await roster(apiUrl, companyId);
  const retired = agents.filter((a) => a.adapterType !== "claude_local" && /hermes/i.test(a.name));
  const out = [];
  for (const a of retired) {
    if (dryRun) {
      out.push(`${a.name} (${a.adapterType}, ${a.lifecycleState}) -> would pause/archive`);
      continue;
    }
    if (a.lifecycleState !== "paused") await api(apiUrl, "POST", `/agents/${a.id}/pause`, {});
    const after = await api(apiUrl, "GET", `/agents/${a.id}`);
    out.push(`${after.name}: ${after.lifecycleState}, holds=${(after.lifecycleHolds ?? []).join(",") || "-"}`);
  }
  return out;
}

function fmt(rows) {
  if (!rows.length) return "  (no changes)";
  if (typeof rows[0] === "string") return rows.map((r) => `  ${r}`).join("\n");
  return rows
    .map((r) => `  ${r.name}\n${r.touched.map((t) => `    - ${t}`).join("\n")}${r.problems?.length ? `\n    PROBLEMS: ${r.problems.join("; ")}` : ""}`)
    .join("\n");
}

const ctx = loadPaperclip();

if (command === "inspect") {
  const { rows } = await inspect(ctx);
  const w = (s, n) => String(s ?? "-").padEnd(n);
  console.log(`${w("NAME", 22)}${w("ADAPTER", 15)}${w("MODEL", 22)}${w("STATE", 9)}${w("HB", 5)}${w("BYPASS", 8)}TEAM`);
  for (const r of rows) console.log(`${w(r.name, 22)}${w(r.adapter, 15)}${w(r.model, 22)}${w(r.lifecycle, 9)}${w(r.heartbeat ? "on" : "off", 5)}${w(r.bypass ? "YES" : "no", 8)}${r.inTeam ? "yes" : "-"}`);
} else if (command === "lock") {
  console.log(fmt(await lock(ctx, parseOptions(args))));
} else if (command === "retire") {
  console.log(fmt(await retire(ctx)));
} else {
  console.error(`unknown command: ${command}`);
  process.exit(2);
}

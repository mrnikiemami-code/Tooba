#!/usr/bin/env node
// Wires every team agent's provider credentials to the central company secret store.
//
// The owner's requirement is one provider source of truth: no per-agent copies, no new keys, no
// value ever read back. Paperclip supports this natively — an adapter env value may be a
// `secret_ref` binding (`{ type: "secret_ref", secretId }`) — and it records the binding as a real
// target (`configPath: env.<KEY>`) so the reference is auditable and rotating the secret updates
// every agent at once.
//
// This script refuses to write a plaintext secret. It only ever sends `secret_ref` objects, which
// carry no secret material, so nothing here can leak a credential into the repo, a log or a commit.
//
// Usage:
//   node scripts/orchestration/tooba-secret-bind.mjs inspect
//   node scripts/orchestration/tooba-secret-bind.mjs bind [--dry-run] [--agents=worker-a,worker-b]
//   node scripts/orchestration/tooba-secret-bind.mjs verify

import fs from "node:fs";
import path from "node:path";

const CONFIG_PATH = path.join(import.meta.dirname, "tooba-orch.six-worker.config.json");
const cfg = JSON.parse(fs.readFileSync(CONFIG_PATH, "utf8"));
const { apiUrl, companyId } = cfg.paperclip;
const API = apiUrl.replace(/\/$/, "");

// Provider keys the team shares. The architect shares the transport (base URL) but keeps its own
// model selection, so the model key is bound per role rather than globally.
const SHARED_KEYS = ["ANTHROPIC_AUTH_TOKEN", "ANTHROPIC_BASE_URL"];

const argv = process.argv.slice(2);
const command = argv.find((a) => !a.startsWith("--")) ?? "inspect";
const dryRun = argv.includes("--dry-run");
const only = argv.find((a) => a.startsWith("--agents="))?.slice("--agents=".length).split(",").map((s) => s.trim());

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
  if (!res.ok) throw new Error(`${method} ${route} -> ${res.status}: ${(typeof parsed === "string" ? parsed : JSON.stringify(parsed)).slice(0, 300)}`);
  return parsed;
}

async function secretIds() {
  const secrets = await api("GET", `/companies/${companyId}/secrets`);
  const map = new Map();
  for (const s of secrets ?? []) if (s.status === "active" && s.key) map.set(s.key, s.id);
  return map;
}

const KEY_TO_ENV = { anthropic_auth_token: "ANTHROPIC_AUTH_TOKEN", anthropic_base_url: "ANTHROPIC_BASE_URL" };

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

// The team is exactly the architect plus the six workers in config. Hermes is deliberately absent:
// it is out of the execution path, not deleted, so it must not receive a provider binding.
function teamAgents(agents) {
  const ids = [cfg.architect?.agentId, ...(cfg.workers ?? []).map((w) => w.agentId)].filter(Boolean);
  return agents.filter((a) => ids.includes(a.id));
}

function isSecretRef(v) {
  return v && typeof v === "object" && v.type === "secret_ref" && typeof v.secretId === "string";
}

function looksLikeSecret(v) {
  if (typeof v === "string") return v.length > 20 && !v.startsWith("http");
  return typeof v?.value === "string" && v.value.length > 20 && !v.value.startsWith("http");
}

async function inspect() {
  const agents = await api("GET", `/companies/${companyId}/agents`);
  const secrets = await secretIds();
  const rows = [];
  for (const a of teamAgents(agents).sort((x, y) => x.name.localeCompare(y.name))) {
    const env = a.adapterConfig?.env ?? {};
    const refs = SHARED_KEYS.filter((k) => isSecretRef(env[k]));
    const inline = SHARED_KEYS.filter((k) => env[k] && !isSecretRef(env[k]));
    rows.push({ name: a.name, adapter: a.adapterType, refs: refs.length, inline: inline.length, missing: SHARED_KEYS.length - refs.length - inline.length });
  }
  return { secrets: [...secrets.keys()], rows };
}

async function bind() {
  const agents = await api("GET", `/companies/${companyId}/agents`);
  const secrets = await secretIds();
  const missingSecrets = SHARED_KEYS.map((k) => Object.entries(KEY_TO_ENV).find(([, env]) => env === k)?.[0]).filter((k) => k && !secrets.has(k));
  if (missingSecrets.length) throw new Error(`central secret(s) missing: ${missingSecrets.join(", ")}`);

  const byEnv = {};
  for (const [k, env] of Object.entries(KEY_TO_ENV)) if (secrets.has(k)) byEnv[env] = secrets.get(k);

  const results = [];
  for (const agent of teamAgents(agents)) {
    const slotKey = [...(cfg.workers ?? []), cfg.architect].find((w) => w?.agentId === agent.id)?.key;
    if (only && slotKey && !only.includes(slotKey)) continue;

    const body = fullPatchBody(agent);
    const env = { ...(agent.adapterConfig?.env ?? {}) };
    const changed = [];
    for (const [key, secretId] of Object.entries(byEnv)) {
      if (isSecretRef(env[key]) && env[key].secretId === secretId) continue;
      // A plaintext value is never carried forward: it is replaced by the reference, and the old
      // value is not read, compared or logged.
      if (env[key] && !isSecretRef(env[key])) changed.push(`${key}:plaintext->secret_ref`);
      else changed.push(`${key}:added`);
      env[key] = { type: "secret_ref", secretId };
    }
    if (!changed.length) continue;
    body.adapterConfig = { ...body.adapterConfig, env };
    results.push({ agent, body, changed });
  }

  if (dryRun) return results.map((r) => `${r.agent.name}: ${r.changed.join(", ")}`);

  const out = [];
  for (const r of results) {
    // Guard: the payload must contain no credential material, only references.
    for (const [k, v] of Object.entries(r.body.adapterConfig.env)) {
      if (SHARED_KEYS.includes(k) && !isSecretRef(v)) throw new Error(`refusing to write non-reference ${k} on ${r.body.name}`);
      if (looksLikeSecret(v?.value)) throw new Error(`refusing to write plaintext-looking value for ${k}`);
    }
    await api("PATCH", `/agents/${r.agent.id}`, r.body);
    const after = await api("GET", `/agents/${r.agent.id}`);
    const ok = Object.entries(byEnv).every(([k, id]) => isSecretRef(after.adapterConfig?.env?.[k]) && after.adapterConfig.env[k].secretId === id);
    out.push({ name: r.agent.name, changed: r.changed, verified: ok });
  }
  return out;
}

async function verify() {
  const agents = await api("GET", `/companies/${companyId}/agents`);
  const secrets = await secretIds();
  const missing = [];
  let checked = 0;
  for (const a of teamAgents(agents)) {
    for (const key of SHARED_KEYS) {
      const binding = a.adapterConfig?.env?.[key];
      checked++;
      if (!isSecretRef(binding)) missing.push(`${a.name}:${key}:not_a_reference`);
      else if (!secrets.has(Object.entries(KEY_TO_ENV).find(([, e]) => e === key)?.[0])) missing.push(`${a.name}:${key}:unknown_secret`);
    }
  }
  return { checked, missing, ok: missing.length === 0 };
}

const fmt = (rows) => {
  if (!rows.length) return "  (no changes)";
  if (typeof rows[0] === "string") return rows.map((r) => `  ${r}`).join("\n");
  return rows.map((r) => `  ${r.name}: ${r.changed.join(", ")}${r.verified === false ? "  VERIFY FAILED" : r.verified ? "  verified" : ""}`).join("\n");
};

if (command === "inspect") {
  const { secrets, rows } = await inspect();
  console.log(`central secrets: ${secrets.join(", ") || "(none)"}`);
  console.log("NAME                 ADAPTER       refs inline missing");
  for (const r of rows) console.log(`${r.name.padEnd(21)}${r.adapter.padEnd(14)}${String(r.refs).padEnd(5)}${String(r.inline).padEnd(7)}${r.missing}`);
} else if (command === "bind") {
  console.log(fmt(await bind()));
} else if (command === "verify") {
  const v = await verify();
  console.log(JSON.stringify(v, null, 2));
  process.exit(v.ok ? 0 : 1);
} else {
  console.error(`unknown command: ${command}`);
  process.exit(2);
}

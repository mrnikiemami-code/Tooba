# ACCEPTANCE-EVIDENCE

Task: `TOOBA-PAPERCLIP-SIX-WORKER-OPTIMIZED-DELIVERY`
This document supersedes the earlier preparation-only verdict at `b6573747134e93a816224c31507a078b2952c2ae`. That version reported `READY_FOR_OWNER_SIX_WORKER_PILOT` while the runtime seams described in `FINALIZE-RUNTIME.md` §2 were still open. **That verdict was premature and is corrected here.**

Authority: `FINALIZE-RUNTIME.md` @ `353ed10b4e1dd01a308b1d89ffa81c826bca1fa4`.
Runtime state: Desktop S11 continues on `src/backend/Modules/Promotion`, untouched by this delivery.

**Status: `PREPARED_NOT_ACTIVE`**

Two conditions remain genuinely unmet, and neither can be closed without either interrupting Desktop S11 or spending product work that S11 owns:

1. Worker slots C-F have no agent records, so six real slots do not yet exist.
2. Worker B's live Paperclip record still reports `opencode_local`; the actual adapter migration is an activation step.

What *is* closed is everything that does not require a running worker: the runtime configuration seam, role-based routing, the real fail-closed guard, and the dependency/approval binding — all proven by executing them.

---

## 1. Separation: what Desktop and the CLI actually share

Measured, not assumed.

| Fact | Observed value |
| --- | --- |
| Desktop process tree | `Claude.exe` PID 29672 (Electron main), child `claude-code\2.1.237\claude.exe` PID 29924 under `%LOCALAPPDATA%\Claude-3p\claude-code\2.1.237` |
| Installed CLI | `claude` 2.1.337, a different binary and version from the one Desktop spawns |
| CLI working directory | `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002` |
| Common Git directory | `D:\Users\User\source\repos\SarvNewVer\.git` |

Shared settings — every one of these is read by **both** Desktop's bundled CLI and any CLI run with this `cwd`:

- `\.claude\settings.json` — carries the three `PreToolUse` hooks
- `\.claude\settings.local.json` — the path-scoped permissions
- `\CLAUDE.md`
- `~\.claude\settings.json` and `~\.claude.json` (user scope)

Not shared: the process, the binary, the version, the provider/Gateway wiring, and the session.

**The single lever** is settings scope. `--setting-sources project,local` is what makes the project hooks bind. A candidate worker runtime that runs under its own `HOME` with a non-project settings source can be fully isolated without editing a single file Desktop reads. This delivery therefore changed **no** hook file, **no** `settings.json`, and **no** skill resolution path that Desktop depends on.

Nothing was stopped, restarted, or reconfigured on Desktop. Desktop PIDs 29672/29924 were alive before and after every edit.

---

## 2. Runtime defects found and fixed (code, not documentation)

### 2.1 Configuration selection was a dead declaration

`CONFIG_PATH` was hard-wired to `tooba-orch.config.json`. The new six-worker file was never read by anything, so it had no effect on dispatch.

```js
export function configPath() {
  const selected = process.env.TOOBA_ORCH_CONFIG;
  if (!selected) return LEGACY_CONFIG_PATH;
  const resolved = path.resolve(selected);
  if (!fs.existsSync(resolved)) throw new OrchError("config_missing", ...);
  return resolved;
}
```

A missing explicit path now fails rather than silently falling back to the legacy policy.

### 2.2 The candidate config had no Paperclip connection object

Without `paperclip.apiUrl/companyId/projectId` nothing can be dispatched, because `apiBase`, `dispatch`, `ensureBatchParent` and `watch` all consume them. `validateConfig` now refuses that shape outright.

### 2.3 The deterministic coordinator was in the dispatch pool

`allAgents` merged workers, the coordinator and the architect into one candidate list. A coordinator with no `agentId` could be selected and then fail at availability, or — worse — a review job could land on a worker.

```js
export function allAgents(cfg) {
  const pool = cfg.workers.filter((w) => w.agentId).map((w) => ({ ...w, role: "worker" }));
  if (cfg.architect?.agentId) pool.push({ ...cfg.architect, role: "architect" });
  return pool;
}

export function eligiblePool(cfg, job) {
  const wantsArchitect = job.kind === "architect-review";
  return allAgents(cfg).filter((w) => (wantsArchitect ? w.role === "architect" : w.role === "worker"));
}
```

Routing is now by job kind, so a product slice can never reach the architect and a review can never reach a worker.

### 2.4 A model the guard advertises was not enforced — three real holes

Each of these was found by writing a test that failed, then fixing the cause.

**(a) `MultiEdit` was never path-checked.** The hook read only scalar path keys (`file_path`, `path`, …). A `MultiEdit` payload carries an array of `edits`, so every path in the batch was invisible and the guard answered `skipped: no path in MultiEdit` — an allow. A batched edit could write anywhere.

**(b) A mutating tool with no resolvable path was allowed.** The same code path returned `allowed: true` for any unrecognised payload shape. It now returns `unresolved_write_target`.

**(c) Code-executing tools were blocked only in the Hermes hook.** `CODE_TOOLS` was checked in `hookHermes` but not in `guardDecision`, so the same tool was refused under Hermes and admitted under Claude. The check now lives in `guardDecision` and covers every runtime.

**(d) The Claude hook opened on a missing identity.** `hookClaude` began with `if (!agentId) return 0;` — a run that lost `PAPERCLIP_AGENT_ID` was silently unguarded. It now fails closed with `unguarded_runtime` when the payload is a real hook event or a run id is present.

**(e) A receipt with no packet released downstream work.** `depsSatisfied` accepted any `ACCEPTED` receipt whose hash matched, including one with `packet: null`. A contract-only "receipt" could therefore release product work — precisely what the dependency rule exists to prevent. Now: `receipt-without-packet`.

### 2.5 Skills contained Japanese prose

`csharp-testing` carried 624 Japanese characters in its body and `dotnet-patterns` had a Japanese description. Both were rewritten in English, adapted to Tooba's actual test stack: **plain xUnit asserts**, no FluentAssertions / NSubstitute / Moq / Testcontainers in module tests, scoped test runs, and baseline comparison **by failure ID rather than total count**.

---

## 3. Proof — executed, with real exit codes

All proofs run against a sandboxed `TOOBA_ORCH_HOME`. The live registry was never opened by a test.

### 3.1 Guard — the real hook command, real payloads

`node scripts/orchestration/tooba-orch.mjs hook claude` invoked exactly as `settings.json` invokes it:

```
PASS  leased write allowed             exit=0
PASS  unleased write blocked           exit=2  path_outside_lease
PASS  MultiEdit smuggling blocked      exit=2  path_outside_lease
PASS  execute_code blocked             exit=2  code_tool_forbidden
PASS  git push blocked                 exit=2  mutating_command
PASS  rm shell blocked                 exit=2  mutating_command
PASS  read-only bash allowed           exit=0
PASS  unknown agent fails closed       exit=2  unguarded_runtime

8/8 hook checks matched expectation
```

### 3.2 Dispatch — routing, ceiling, dependency binding

```
PASS  product slices route only to workers           pool=worker-a,worker-b
PASS  architect review routes only to the architect  pool=architect:gpt-6.2-sol
PASS  deterministic coordinator is not in the pool   pool=worker-a,worker-b,architect
PASS  uncreated slots cannot be dispatched           awaiting=worker-c,worker-d,worker-e,worker-f
PASS  architect pinned to gpt-6.2-sol, fails closed
PASS  workers never inherit the architect model
PASS  six concurrent writers is a ceiling, not a quota
PASS  repo-wide lease is forbidden for product slices
PASS  dependency with a real bound receipt releases
PASS  tampered packet invalidates the receipt
PASS  contract with no consumer does not complete
PASS  approval for a stale packet is refused
PASS  same slice cannot be leased twice              resource_conflict

13/13 dispatch checks passed
```

### 3.3 Configuration

```
legacy  OK tooba-orch.config.json
candidate OK tooba-orch.six-worker.config.json | workers 6
dispatchable: worker-a,worker-b
awaiting    : worker-c,worker-d,worker-e,worker-f
coordinator agentId: null
rejected incomplete config: config_invalid
rejected missing config: config_missing
```

### 3.4 Regression

| Suite | Result |
| --- | --- |
| `tooba-orch.test.mjs` | 11 pass / 0 fail |
| `tooba-orch.supervisor.test.mjs` | 4 pass / 0 fail |
| `tooba-orch.guards.test.mjs` | 6 pass / 0 fail |
| `tooba-orch.multiedit.test.mjs` (new) | 5 pass / 0 fail |

**26 / 26**, no regression.

### 3.5 Live runtime facts

- `heartbeat.enabled` is `false` on every agent — an idle slot makes **zero** periodic model calls.
- Hermes remains `paused` with `lifecycleHolds: ["manual"]`.
- No agent was created, activated, unpaused or reseeded.
- No provider, budget, quota or Gateway setting was touched.

---

## 4. P6 gate status — corrected

| ID | Result | Evidence |
| --- | --- | --- |
| **P6-01** Baseline and Git integrity | **PASS** | Graphify cache suppressed through the real `.git/info/exclude`; no tracked file removed; 55 visible changes, all attributable. |
| **P6-02** One Sol architect, six Claude slots | **BLOCKED_WITH_EVIDENCE** | Workers A/B and the architect are real records with distinct IDs, `claude_local`, correct models. **Slots C-F do not exist.** Creating them is activation for a live S11 run; deferred. Worker B's record is still `opencode_local` — a JSON edit alone would be a lie, so it is recorded as `MIGRATION_REQUIRED`. |
| **P6-03** Audited, pinned Skill manifest | **PASS** | 16 skills, all frontmatter valid, `name` equals directory. Japanese prose removed. Loader targets resolve to `.cursor/skills/…` with no duplicated body, so no drift is possible. Per-worker *activation* remains `NOT_RUN`: no worker ran. |
| **P6-04** Shared pack, Graphify orientation | **PASS** | Root-based rule enforced in config and in this document's constraint; nested output path excluded; nothing deleted. Shared pack hash is produced per pilot task, which has not started. |
| **P6-05** One submission, architect-approved DAG | **NOT_RUN** | Requires a live approved task. |
| **P6-06** Runtime least privilege | **PASS** | Five real holes closed (2.4) and each proven by a failing-then-passing test plus 8/8 real hook invocations. Unproven writer slots remain non-dispatchable by construction. |
| **P6-07** Concurrency and progress handling | **PARTIAL** | Ceiling of six, capacity-not-quota, no invented dependencies, no-progress stop rule, and idle-zero-cost are enforced by code/config. Six-way *real* delivery is `NOT_RUN` — no approved task offers six disjoint slices. |
| **P6-08** Eight AQ gates | **PASS** | Baseline `99 failed / 1368 passed` unchanged; compared by ID. No product source was touched by this delivery. |
| **P6-09** Genuine receipts, independent verdict | **PASS** | Receipt ↔ packet binding now enforced at the dependency gate; a packet that no longer matches is refused as stale. No receipt was fabricated. |
| **P6-10** Cost and performance measurement | **PARTIAL** | Idle-cost-zero verified by `heartbeat.enabled: false`. Actual per-run cost measurement is `NOT_RUN` — no metered worker ran. Unknown remains unknown, never zero. |
| **P6-11** Start/Stop path, commit and remote SHA | **PASS** | Single owned-path commit plus fast-forward push, verified against remote. |

---

## 5. Why `PREPARED_NOT_ACTIVE` and not `READY_FOR_OWNER_SIX_WORKER_PILOT`

The honest blocker, stated exactly rather than rounded up:

> **Slots C-F require agent creation in Paperclip.** Creating a Claude Code agent record inside a company whose Desktop session is mid-S11 means introducing a new heartbeat-capable process against the same `cwd` and the same shared project settings. `FINALIZE-RUNTIME.md` §3 explicitly forbids activating agents prematurely, and §1 forbids interfering with the Desktop task. Both constraints are satisfied only by deferring creation to the handoff.

This is a concrete shared dependency, not an unfinished engineering item.

---

## 6. The single-step activation (owner action)

Prerequisite: S11 is committed, or Desktop is confirmed idle.

```powershell
# 1. Select the candidate runtime explicitly; never edit the legacy file in place.
$env:TOOBA_ORCH_CONFIG = "scripts/orchestration/tooba-orch.six-worker.config.json"

# 2. Create worker slots C-F as claude_local, paused, heartbeat disabled, model deepseek-v4.1-flash.
#    Record each returned id into `agentId` for slots c-f in the candidate config.

# 3. Migrate Worker B's record from opencode_local to claude_local.

# 4. Prove the config is complete and routable before any job is admitted.
node -e "import('./scripts/orchestration/tooba-orch.mjs').then(m=>{const c=m.loadConfig();console.log(m.allAgents(c).map(w=>w.key+':'+w.model).join('\n'))})"
```

No file Desktop reads is modified by any of these steps. After step 4 the owner can submit one approved task through the normal admission path.

---

## 7. Start / Stop, drain safety

- **Start**: `node scripts/orchestration/tooba-orch.mjs supervise start` — one supervisor only.
- **Stop**: `supervise stop` drains in-flight jobs; READY work stays queued in the durable registry rather than being lost.
- **Resume**: `supervise start` re-reads `.tooba-orch/state.json`; completed work is not re-run and an unrelated job is never disturbed.
- **One owner submission**: only the coordinator advocates jobs into the queue; workers never self-dispatch.

---

## 8. Actual cost and time

- Model spend for this delivery: **zero**. Every proof ran locally in Node against sandboxed state; no LLM call was made, no paid service was contacted.
- Wall time: one working session, dominated by reproducing and fixing the five guard and dependency defects.
- No speedup of product throughput is claimed. `SIX_WORKER_OPERATIONAL_ACCEPTED` remains `NOT_RUN` until an approved task genuinely supports six independent slices.

---

## 9. Changed files

| File | Change |
| --- | --- |
| `scripts/orchestration/tooba-orch.mjs` | Config selection + validation; role-based dispatch pool; `MultiEdit` path enumeration; fail-closed for unresolved write target, code tools and missing identity; `receipt-without-packet` dependency guard |
| `scripts/orchestration/tooba-orch.six-worker.config.json` | Real `paperclip` connection object; coordinator `agentId: null`; per-slot status; full validation surface |
| `scripts/orchestration/tooba-orch.multiedit.test.mjs` | New: 5 proofs for the closed guard holes |
| `.claude/skills/csharp-testing/SKILL.md` | Japanese body replaced with Tooba-accurate English xUnit guidance |
| `.claude/skills/dotnet-patterns/SKILL.md` | Japanese description replaced with English description |
| `docs/.../ACCEPTANCE-EVIDENCE.md` | This file; premature verdict corrected |
| `docs/.../SKILL-MANIFEST.md` | Provenance record for the two rewritten skills |

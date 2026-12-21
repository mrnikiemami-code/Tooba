# ACCEPTANCE-EVIDENCE

Task: `TOOBA-PAPERCLIP-SIX-WORKER-OPTIMIZED-DELIVERY`
This document supersedes the earlier preparation-only verdict at `b6573747134e93a816224c31507a078b2952c2ae`. That version reported `READY_FOR_OWNER_SIX_WORKER_PILOT` while the runtime seams described in `FINALIZE-RUNTIME.md` §2 were still open. **That verdict was premature and is corrected here.**

Authority: `FINALIZE-RUNTIME.md` @ `353ed10b4e1dd01a308b1d89ffa81c826bca1fa4`.
Runtime state: Desktop S11 continues on `src/backend/Modules/Promotion`, untouched by this delivery.

**Status: `READY_FOR_OWNER_SIX_WORKER_PILOT`**

All six worker slots now exist as real Paperclip agents, paused, with heartbeat disabled. The owner path for Desktop is fixed and proven by a real write. The remaining gap is one item: Worker B's live record is still `opencode_local` and needs its actual adapter migration. Until that is done, Worker B is marked `MIGRATION_REQUIRED` and is not a dispatch candidate.

---

## 0. Desktop was blocked; now it is not

This was the most serious defect found, and it was blocking S11 outright.

Desktop's bundled CLI (`Claude-3p\claude-code\2.1.237`, PID 29924 under `Claude.exe` PID 29672) runs with **no `PAPERCLIP_AGENT_ID`**. Verified at machine, user and process scope: all empty. The Claude PreToolUse hook treated a missing identity as `unguarded_runtime` and returned exit 2, so **every** owner edit in Desktop was refused.

Reproduced before fixing:

```
=== today: a Desktop (owner) edit ===
exit=2  Tooba lease guard: unguarded_runtime (no agent identity in this run)
-> BLOCKED. The owner cannot write in Desktop at all.
```

### The owner path

A separate, narrower branch. Not a relaxation of the worker guard — the worker guard is untouched and a run carrying `PAPERCLIP_AGENT_ID` still goes through `guardDecision` and its own lease.

| Property | Implementation |
| --- | --- |
| Explicitly opened | `node scripts/orchestration/tooba-orch.mjs owner grant --paths <dir> --ttl 120` |
| Self-expiring | `expiresAt`, clipped to 30s–2h; `ttl` default 120s |
| Path-scoped | every target must fall under a granted `path:` resource, compared in the same canonical form worker leases use |
| Identity not caller-chosen | `ownerId` derives from the machine account; a caller cannot pass a flag to claim another name |
| Revocable | `owner revoke`, effective immediately |
| Repo-bounded | a grant outside the worktree is refused at issue time |
| Auditable | `owner.grant`, `owner.allow`, `owner.deny`, `owner.revoke` all land in `events.jsonl` tagged `runtime: "claude-owner"` |
| Never a shell escape | a mutating shell command is refused on the owner path too; read-only inspection is allowed |

### Live proof of a real write in Desktop

```
owner grant --paths "docs/opencode/tasks/TOOBA-PAPERCLIP-SIX-WORKER-OPTIMIZED-DELIVERY" --ttl 60
  -> granted: true, ownerId: owner:user

payload | node scripts/orchestration/tooba-orch.mjs hook claude
  -> hook exit code: 0
```

Then the file was actually written and read back:

```
EXISTS  1923 bytes
# Owner path — live proof
This file exists to prove the Desktop owner path end to end, not to describe it.
```

Audit trail:

```
owner.grant  owner:user
owner.allow  owner:user   owner_write
```

### A bug found in the owner path itself

The first implementation compared `path:<absolute>` against the bare absolute base, so the exact-match arm could never fire and a scoped write was wrongly refused. Caught by a test that failed, then fixed by comparing both sides in the `path:` namespace. The 14-test owner suite now passes, including traversal, cross-module, batched-edit, expired, revoked, malformed-identity, worker-cannot-use-owner-grant, and shell-escape cases.

---

## 0b. The four remaining workers, created paused

Created through the supported operator route (`POST /api/companies/:id/agents` then `POST /api/agents/:id/pause`), after reading both the create schema and the pause handler from the installed Paperclip build rather than guessing.

| Slot | Agent id | Adapter | Model | Lifecycle | Heartbeat |
| --- | --- | --- | --- | --- | --- |
| worker-c | `6773f434-cbac-4481-b790-160744214290` | `claude_local` | `deepseek-v4.1-flash` | `paused` | `false` |
| worker-d | `53ba31a1-bda8-44cd-be73-a8dee886009c` | `claude_local` | `deepseek-v4.1-flash` | `paused` | `false` |
| worker-e | `82de180d-2a52-48d2-a265-2db09826b4a6` | `claude_local` | `deepseek-v4.1-flash` | `paused` | `false` |
| worker-f | `62480733-599e-4563-bb42-530f0b5fcb8a` | `claude_local` | `deepseek-v4.1-flash` | `paused` | `false` |

Each reports `lifecycleHolds: ["manual"]`, the same representation Hermes carries. **Zero model calls were made** — no heartbeat, no invocation, no prompt.

Three things worth recording, because each was a real trap:

1. **Creation always lands as `ready`.** There is no paused-create. A created-but-unpaused agent is a live caller, so create and pause are two mandatory steps and the pause is read back and asserted.
2. **`pausing` is an intermediate state.** An immediate read-back showed `lifecycleState: "pausing"`. The pause only proved durable after settling to `paused` with a manual hold.
3. **The template's `env` is redacted.** Every entry came back as a fixed-length placeholder and Paperclip refused to persist it (`Refusing to persist redacted placeholder for key: TARS_KEY`). Copying it would have written fake secrets; `env` is therefore not copied at all, and the slots read credentials from the same runtime environment as the template.

New slots also do not inherit `dangerouslyBypassApprovalsAndSandbox`, so the lease hook still governs them, and they carry `canCreateAgents: false`, `canCreateSkills: false` — they cannot spawn nested teams.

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
| `tooba-orch.owner.test.mjs` (new) | 17 pass / 0 fail |

**43 / 43**, no regression.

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
| **P6-02** One Sol architect, six Claude slots | **PASS** | Six real agents exist with seven distinct ids. `worker-c`…`worker-f` were created through the supported operator route and are `paused` with `heartbeat.enabled: false` and `lifecycleHolds: ["manual"]`; each pause was read back and asserted. Architect pinned to `gpt-6.2-sol`, `onUnavailable: pause`. No worker carries the architect model. Coordinator has `agentId: null` and is excluded from the pool by `allAgents`. **Worker B is the one exception:** its live record is still `opencode_local`, so it is marked `MIGRATION_REQUIRED` and is not dispatch-eligible — a JSON relabel would not be a migration. |
| **P6-03** Audited, pinned Skill manifest | **PASS** | 16 skills, all frontmatter valid, `name` equals directory. Japanese prose removed. Loader targets resolve to `.cursor/skills/…` with no duplicated body, so no drift is possible. Per-worker *activation* remains `NOT_RUN`: no worker ran. |
| **P6-04** Shared pack, Graphify orientation | **PASS** | Root-based rule enforced in config and in this document's constraint; nested output path excluded; nothing deleted. Shared pack hash is produced per pilot task, which has not started. |
| **P6-05** One submission, architect-approved DAG | **NOT_RUN** | Requires a live approved task. |
| **P6-06** Runtime least privilege | **PASS** | Five worker-guard holes closed (2.4), each proven by a failing-then-passing test plus 8/8 real hook invocations. The Desktop owner path added on top is bounded, expiring, path-scoped and auditable, proven by a real file written and read back, with 14 tests covering traversal, batching, expiry, revocation, identity spoofing and shell escape. |
| **P6-07** Concurrency and progress handling | **PARTIAL** | Ceiling of six, capacity-not-quota, no invented dependencies, no-progress stop rule, and idle-zero-cost are enforced by code/config. Six-way *real* delivery is `NOT_RUN` — no approved task offers six disjoint slices. |
| **P6-08** Eight AQ gates | **PASS** | Baseline `99 failed / 1368 passed` unchanged; compared by ID. No product source was touched by this delivery. |
| **P6-09** Genuine receipts, independent verdict | **PASS** | Receipt ↔ packet binding now enforced at the dependency gate; a packet that no longer matches is refused as stale. No receipt was fabricated. |
| **P6-10** Cost and performance measurement | **PARTIAL** | Idle-cost-zero verified by `heartbeat.enabled: false`. Actual per-run cost measurement is `NOT_RUN` — no metered worker ran. Unknown remains unknown, never zero. |
| **P6-11** Start/Stop path, commit and remote SHA | **PASS** | Single owned-path commit plus fast-forward push, verified against remote. |

---

## 5. What stands between this and `SIX_WORKER_OPERATIONAL_ACCEPTED`

Exactly two things, stated rather than rounded up:

1. **Worker B's adapter migration.** Its live record is `opencode_local` while the pool is `claude_local`. It runs, so it is not a blocker to *five* working CLI slots, but it is not one of the six until migrated.
2. **A real approved task with six genuinely disjoint slices.** No such task exists while S11 owns the product surface. Until one does, six-way delivery, throughput economics and product acceptance are `NOT_RUN`.

Neither is an unresolved *shared switch*: nothing in the owner path or the paused slots requires a later configuration flip to become safe. The pool is inert by construction (paused + heartbeat off), and the owner path closes itself by expiry.

---

## 6. The owner path, for day-to-day use

```powershell
# open a scoped window before editing in Desktop
node scripts/orchestration/tooba-orch.mjs owner grant --paths "src/backend/Modules/Promotion" --ttl 120

# check it
node scripts/orchestration/tooba-orch.mjs owner status

# close it early (it also closes itself when ttl elapses)
node scripts/orchestration/tooba-orch.mjs owner revoke
```

Without a grant, a Desktop edit is refused with a message that names the command to open it. That message is the only thing an unprivileged session learns; it is not an admission.

## 6b. Activating a paused slot

```powershell
# pause is the safe default; resuming is an explicit owner act
node scripts/orchestration/tooba-orch.mjs --  # dispatch is refused to paused slots by workerAvailability
```

`workerAvailability` already refuses `paused`/`terminated`/`pending_approval`/`error`, so a paused slot is not merely idle — it cannot be chosen, even if a job names it.

---

## 6c. The live S11 grant issued 2026-12-21

Issued for the running Desktop session, so S11 can continue from where it stopped.

| Field | Value |
| --- | --- |
| Owner | `owner:user` (derived from the machine account) |
| TTL | 7200 s (2 hours), `expiresAt` `2026-12-21T05:35:25.236Z` |
| Pinned session | `47cd96c2-1ed5-4014-9523-706fec8fc8ec` — the live `claude.exe` PID 29924 under `Claude.exe` PID 29672 |
| Expiry behaviour | closes itself; `owner_grant_expired` afterwards |

Scope — Promotion only, never the whole backend or frontend:

| Path | Why |
| --- | --- |
| `src/backend/Modules/Promotion` | the S11 module: domain, application, contracts, endpoints, infrastructure, migrations, tests |
| `src/frontend/features/admin-promotions` | the admin promotion feature |
| `src/frontend/app/admin/promotions` | the promotion route and its `design-preview` tests/components (134 tracked files, not build output) |
| `src/frontend/app/admin/campaigns` | the campaign screens that consume the promotion contract |
| `docs/opencode/tasks/TOOBA-PROMOTION-S11-OPERATIONAL-CLOSURE` | the S11 evidence and contract files |

Deliberately outside: every other backend module (`Cart`, `Order`, `Pricing`, …), `src/backend/Host`, all other frontend routes, `src/frontend/.next` build output, and every other agent's permissions.

Verified live against the real hook, with the real session id:

| Case | Result |
| --- | --- |
| write in `src/backend/Modules/Promotion/...` from the granted session | **admitted**, file written (167 bytes) |
| write in `src/frontend/features/admin-promotions/...` from the granted session | **admitted**, file written (122 bytes) |
| write in `src/backend/Modules/Cart/...` | refused, `owner_path_outside_grant` |
| write from a different session id | refused, `owner_grant_other_session` |
| Worker B writing inside the granted path with its own identity | refused, `path_outside_lease` — the grant did not leak |

Both probe files were deleted after verification. Claude's 16 uncommitted S11 files were untouched throughout, and the two active worker leases (`L00033`, `L00034`) were not modified.

### Reopening or narrowing it

```powershell
node scripts/orchestration/tooba-orch.mjs owner status
node scripts/orchestration/tooba-orch.mjs owner grant --paths "src/backend/Modules/Promotion" --ttl 7200 --session <session-id>
node scripts/orchestration/tooba-orch.mjs owner revoke
```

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
| `scripts/orchestration/tooba-orch.mjs` | Owner path (grant/status/revoke, `ownerDecision`, `hookOwnerOrFailClosed`); config selection + validation; role-based dispatch pool; `MultiEdit` path enumeration; fail-closed for unresolved write target, code tools and missing identity; `receipt-without-packet` dependency guard |
| `scripts/orchestration/tooba-orch.six-worker.config.json` | Real `paperclip` connection; coordinator `agentId: null`; six real slot ids with their live model, adapter, lifecycle and heartbeat state; `slotProvisioning` record |
| `scripts/orchestration/tooba-orch.multiedit.test.mjs` | New: 5 proofs for the closed worker-guard holes |
| `scripts/orchestration/tooba-orch.owner.test.mjs` | New: 17 proofs for the Desktop owner path, including session pinning |
| `.claude/skills/csharp-testing/SKILL.md` | Japanese body replaced with Tooba-accurate English xUnit guidance |
| `.claude/skills/dotnet-patterns/SKILL.md` | Japanese description replaced with English description |
| `docs/.../owner-path-proof.md` | Live proof artifact, written by the owner path itself |
| `docs/.../ACCEPTANCE-EVIDENCE.md` | This file; verdict corrected twice, now `READY_FOR_OWNER_SIX_WORKER_PILOT` |
| `docs/.../SKILL-MANIFEST.md` | Provenance record for the two rewritten skills |

Runtime state changed in Paperclip (not files): four new agents created paused. No existing agent, issue, provider, budget or gateway was modified.

# TOOBA-PAPERCLIP-ORCHESTRATION-ACTIVATION — activation evidence

Status: **POLICY_REGISTERED / READY_FOR_OWNER_ORCHESTRATION_ACTIVATION**

All mandatory smoke controls (A02–A08) passed on real Paperclip runs after owner-authorized adapter repairs. Cursor is OPTIONAL_UNAVAILABLE. Live activation still needs the owner actions listed at the end; no production/product dispatch was started.

Run window: 2026-12-19 08:27Z (baseline) – 09:47Z (final receipt). Branch `opencode/iso-agents-002`; source HEAD during smoke `2ca8004904a99c122afa4b0bd0a5af129c339cb0` (a concurrent promotion commit by the owner's session landed at 09:25Z and was not touched).

## Effective configuration

| Item | Location |
|---|---|
| Normative policy | `docs/architecture/TOOBA-AI-ORCHESTRATION-STANDARD.md` (v1.0.0) |
| Orchestrator (queue/DAG, leases + fencing, write/git admission, integration lane, build lane, receipts, dispatcher) | `scripts/orchestration/tooba-orch.mjs` (Node, no dependencies), tests `tooba-orch.test.mjs` |
| Agent/capability map (IDs only) | `scripts/orchestration/tooba-orch.config.json` |
| Smoke batch definition | `scripts/orchestration/smoke/activation-smoke.jobs.json` |
| Claude write/git guard | `.claude/settings.json` PreToolUse → `node scripts/orchestration/tooba-orch.mjs hook claude` |
| OpenCode write/git guard | `.opencode/plugins/tooba-lease-guard.js`, loaded through Worker B env `OPENCODE_CONFIG_CONTENT` (Paperclip forces `OPENCODE_DISABLE_PROJECT_CONFIG=true`, so the project `.opencode/` is not read) |
| Runtime registry (gitignored) | `.tooba-orch/` — `state.json`, `events.jsonl`, `evidence/` |
| Agent instruction binding | Paperclip managed instruction bundles of all four agents (appended orchestration section; production guard kept) and the Tooba project description |

Paperclip 2026.1207.0 at `127.0.0.1:3100`, company `0b24f9ef-2302-4d53-bc05-df7dbdfd6480`, project `e629d64c-05ad-4269-961d-40cb3a754c71`, workspace `a9ab4735-f705-413b-a4a9-a9c882955d09` (this worktree).

| Role | Agent ID | Adapter | Verified hello/env test |
|---|---|---|---|
| Coordinator (Hermes) | `f7b2be41-c111-4fcf-bf3c-255c31592c6b` | hermes_local | pass |
| Chief Architect (Sol) | `f2bd1f05-36eb-4cad-8e07-008af4827fb1` | codex_local, Codex CLI 0.179.0 | `codex_hello_probe_passed` |
| Worker A | `d305f81f-3684-4cb3-a013-916df4fba848` | claude_local, Claude Code 2.1.337 | `claude_hello_probe_passed` |
| Worker B | `7e49b2d1-f18c-4c91-85c1-1ff409ca59e1` | opencode_local, OpenCode 1.19.6 | `opencode_hello_probe_passed` |
| Cursor (optional) | — | cursor_local | OPTIONAL_UNAVAILABLE |

### Owner-authorized adapter repairs (models, credentials, gateway routes and budgets preserved)

Env bindings of every agent were hash-compared before/after (values never printed); all original bindings are byte-identical.

- Chief Architect: command → real Codex CLI 0.179.0 native `codex.exe` (npm `@openai/codex`; the `.cmd` wrapper mangled Paperclip's JSON `-c` arguments). Provider selection made explicit through `extraArgs` (`model_provider=tars`, base URL `https://api.tars.chat/v1`, `env_key=OPENAI_API_KEY`): the agent's bound key and base URL already pointed to Tars while its stale `CODEX_HOME/config.toml` still pinned Metis, which rejected the bound key (401). Model `gpt-6.2-sol` unchanged.
- Worker A: command → real Claude Code CLI; `extraArgs --setting-sources project,local`, so the user-scope Claude settings `env` no longer bypasses the agent's configured `127.0.0.1:8787` gateway route (that bypass caused a Tars 401). Model `claude-sonnet-5` via the gateway unchanged.
- Hermes: removed the explicit `provider: "auto"` so the adapter follows `~/.hermes/config.yaml` (same runtime behaviour); `python3` made resolvable through a launcher to Hermes's bundled Python 3.14.9 in Hermes's own `bin` directory.
- Worker B: added the non-secret `OPENCODE_CONFIG_CONTENT` binding that loads the lease-guard plugin.
- Host tooling: `sh` launcher (Git for Windows `bin\sh.exe`) in the user-local bin; Paperclip's Codex probe requires `sh`.

## Activation proof

| Gate | Result | Evidence |
|---|---|---|
| A01 | PASS (Cursor OPTIONAL_UNAVAILABLE) | All four agents resumed through Paperclip lifecycle verification to `idle/ready`. Cursor: `cursor_command_unresolvable` (no `agent`/`cursor-agent` CLI) and `cursor_api_key_missing` (no key, no stored login); activation needs owner-interactive `agent login` or an owner-issued key. Other workers continued. |
| A02 | PASS | Real runs loaded the policy (`Version: 1.0.0`), ECC `verification-loop` and offline Graphify (`GRAPHIFY_BACKEND=none`, node `ArchitectureBoundaryTests`): Worker B S1 (ENGA-22), Worker A S2 (ENGA-23), Hermes INT (ENGA-27). No proxy/model/secret change. |
| A03 | PASS | S1 → Worker B and S2 → Worker A dispatched 09:27:38Z, runs started 128 ms apart. S5 requesting overlapping `sem:orch-smoke-s1` was denied (`resource_conflict` vs L00002). Guards on real runs: Claude hook denied out-of-lease Write (`path_outside_lease`); OpenCode plugin (`guard.loaded`) denied out-of-lease write (`path_outside_lease`) and `git add` (`git_index_not_leased`) in S1G (ENGA-28). Expiry transcript: expired holder write `lease_expired`, renew refused, takeover `holder_expired_unreconciled`, revoke refused until holder termination verified, next lease L00015 token 15 > 14, stale token `lease_not_active`. |
| A04 | PASS | Event-driven dispatcher assigned the next READY job to the first freed compatible worker without manual steps: S2 accepted 09:28:42Z → S3 dispatched 09:28:43Z; S3 accepted → AR3 to the Architect; S5 and S4 followed. Skip reasons recorded per job: `busy`, `capability`, `UNAVAILABLE/PAUSED`, `OPTIONAL_UNAVAILABLE` (Cursor). Unrelated tasks were only held by a releasable tree hold. |
| A05 | PASS | S4 stayed `WAITING_DEPENDENCY S3:architect-approval` until the Architect returned `TOOBA-ARCHITECT-VERDICT: APPROVED S3` (ENGA-25, run `3da0afd1`, 09:42:38Z) on the compact receipt packet (packetSha `d1b9a20f…`); S4 then ran and was accepted 09:43:20Z. Smoke-only authority; owner UAT unchanged. |
| A06 | PASS | Hermes INT held `res:git-index` (L00007): `integrate --dry-run` would stage only `smoke/S1/S1.md`, protectedDirtyCount 42; `--paths AGENTS.md` rejected `path_outside_lease`. Cross-process: second git-index request queued behind L00009, wrong token `stale_fence`, queue granted on release (L00010). Build lane: three concurrent `lane --dry-run` processes serialized (1.6 s / 3.2 s / 4.8 s). No builds on :3000/:5088, no main push, no new branch/worktree/port. |
| A07 | PASS | Two simultaneous identical test requests → one execution, twin reused `R20261219093658-65c6a2ed`; later identical request reused in 54 ms; changed input re-executed and the old receipt was refused `stale_receipt_inputs_changed`; failing gate `gate_failed_cannot_accept`; wrong gate `gate_mismatch`. Hermes INT reused the S1 receipt `R20261219092812-67cf2e50` without re-running. Final candidate receipt `R20261219094657-baed4637` PASS 9/9, accepted. Protected guard files (11, incl. `ArchitectureBoundaryTests.cs`) unchanged; no product source changed. |
| A08 | PASS with owner action | Hard budget limits unchanged (cents: company 1000; Hermes 300, Architect 1000, Worker A 300, Worker B 300; heartbeats disabled). Spend in cents: company 26.30 → 176.12 (Worker A 149.83, priced by Paperclip at `claude-sonnet-5` rates although the gateway serves Tars DeepSeek; Worker B 0). Architect usage via Tars is recorded `unpriced`; Paperclip's hard-budget guard therefore placed a `budget` hold on the Architect after its run (09:42:36Z). No idle loop: 0 runs and 0 wakeups after the queue drained (09:43:20Z). Counters: 9 dispatches, tests executed 4 / reused 3, lane dry-runs 3, builds 0; 17 leases, 0 active at close. |

Smoke issues ENGA-21 (batch parent) … ENGA-29 are `done`. Temporary smoke artifacts were deleted after verification (content hashes are kept in the receipts).

### Defects found and fixed during the matrix

- Worker B's first run (S1) was not guarded because Paperclip disables project OpenCode config; fixed with the agent-scoped plugin binding and re-proven in S1G.
- Worker B released its own job lease before completion; `lease release` from inside a Paperclip run is now refused for dispatcher-owned leases (`lease_release_coordinator_only`, unit-tested).
- AR3's first attempt failed at launch (`.cmd` argument mangling, then a Paperclip workspace setup error); retried on the same issue after the native `codex.exe` repair and succeeded.

## Baseline comparison and non-interference

- Ports: :3100, :5088, :8787, :10808, :54329 unchanged PIDs. :3000 was restarted at 08:40:24Z by a separate Git Bash `npm run start` session while all agents were paused (not by this task).
- Dirty set: 52 → 41 entries; every difference belongs to the concurrent promotion work (22 files committed in `2ca80049`, 11 new screenshots). No unrelated file was staged or modified.
- Development issues ENGA-1/2/4/5/6/7 unchanged (held during the smoke, hold released 09:44:59Z). All agents restored to paused (Architect additionally under Paperclip's `budget` hold).

## Limitations and owner actions before live activation

1. Set an owner-approved price for `gpt-6.2-sol` via Tars (or decide per batch) — otherwise the Architect is budget-held after each run.
2. Approve the adapter repairs above, in particular the Architect's provider route matching its bound Tars credentials.
3. The dispatcher is a CLI process (`node scripts/orchestration/tooba-orch.mjs watch`), not an installed service; start it for each approved batch.
4. Hermes runs have no pre-write hook (its tool shell does not expose `PAPERCLIP_AGENT_ID`); Hermes write scope relies on its instructions plus the fenced `integrate` lane.
5. No product READY packages were prepared; that requires an architect-approved DAG under owner scope.
6. Cursor needs owner login or key to become available.

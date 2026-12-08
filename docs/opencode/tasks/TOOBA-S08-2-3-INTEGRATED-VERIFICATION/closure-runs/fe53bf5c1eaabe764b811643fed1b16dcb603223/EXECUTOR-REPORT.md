# TOOBA-S08-FINAL-ONE-SHOT-EXECUTION — execution report

Mode: EXECUTION ONLY. Branch `opencode/iso-agents-002`. Existing worktree only; no source/test/script/frontend/migration/baseline edits; no branch/port/DB/worktree changes; no new Docker build.

Verified source synchronized cleanly to the architect-approved SHA.

## GitHub / preflight
- Working dir: `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`.
- Worktree identity + branch verified (`opencode/iso-agents-002`); clean fast-forward `4dbe76f17 → fe53bf5c1` succeeded (`git pull --ff-only`, exit 0).
- Tracked tree clean (only pre-existing unrelated untracked promotion screenshots / audit docs remain; untouched). No reset/stash/clean/rebase/force.
- Remote branch head confirmed `fe53bf5c1eaabe764b811643fed1b16dcb603223`.
- Local tools present: node v24.15.0, dotnet 10.0.103, docker; `postgres-db` and `rabbitmq` up; Host `:5088` PID `15948`, Next `:3000` PID `3740` unchanged. Existing DBs `tooba_alpha` + `tooba_marketplace`, PostgreSQL system id `7644592530349551654`.

## Instructions read at exact approved SHA
ARCHITECT-RECOVERY-FINAL, ONE-SHOT-RUN, RUN-CLOSURE.cjs, TASK.md, ACCEPTANCE-MATRIX.json, REQUIREMENTS.json, INPUTS.sha256 — read, not modified. Matrix unchanged.

## Script validation + single execution
- `node --check RUN-CLOSURE.cjs` → exit 0.
- Executed exactly once: `node RUN-CLOSURE.cjs fe53bf5c1eaabe764b811643fed1b16dcb603223 --focused` → **runner exit 1** (by design: targeted execution did not fully succeed). No manual re-runs of failed commands.
- Evidence dir created by runner: `docs/opencode/tasks/TOOBA-S08-2-3-INTEGRATED-VERIFICATION/closure-runs/fe53bf5c1eaabe764b811643fed1b16dcb603223/` (21 files, including RUN-SUMMARY.json, CASE-LEDGER.json, EVIDENCE.sha256, TRX + raw logs, PUBLIC-BEFORE/AFTER).

## Targeted execution results (actual)
Succeeded (real evidence):
- build-audience, build-host, build-runner, build-order, build-blocks — all exit 0.
- audience-offline 46/46 PASS (TRX); order-focused 4/4 PASS; buildingblocks 55/55 PASS; host-guards 35/35 PASS; fe-test-i18n 20/20 PASS; acceptance/architect self-tests OK.

Not executed (preflight refused provider/HTTP writes):
- **Preflight blocker**: the runner's catalog/history SQL uses `SELECT "MigrationId" FROM customer_audience.__ef_migrations_history`, but this EF config (`ToobaNpgsql.ConfigureModuleContext` + snake_case naming) creates the history columns as **`migration_id` / `product_version`**, not `"MigrationId"`. The psql probe therefore errors (`column "MigrationId" does not exist`), `safe=false`, and the runner correctly refuses all provider/private-HTTP/worker writes and DB status/plan/backup steps.
- Therefore: migration status/plan/refusal, backups, 15k/500k provider (both DBs), private HTTP authority/member-read/denial, worker, and public-after inventory were NOT_RUN. Public-before probes passed (audience routes 404; Host/Next 200).

CASE-LEDGER: PASS 2 / FAIL 0 / NOT_RUN 28. `targetedExecutionSucceeded=false`, `writePreflightPassed=false`.

## Constraints honored
No source/test/script/frontend/migration/baseline edits. No retries. No database/container/port/service created; no migration applied; no public route or permanent worker activated; no credentials/dumps committed. Host `:5088` and Next `:3000` preserved.

## Evidence
Path: `docs/opencode/tasks/TOOBA-S08-2-3-INTEGRATED-VERIFICATION/closure-runs/fe53bf5c1eaabe764b811643fed1b16dcb603223/`. `EVIDENCE.sha256` present (runner-generated; note the runner writes it before the final summary verdict staleness fix, so its last-line summary hash covers the pre-verdict summary — an architect-side script detail, not modified here).

Status: **BLOCKED_EVIDENCE** — exact blocker is the runner's `"MigrationId"` history-column query mismatch vs the snake_case `migration_id` schema. Independent architect review and the runner fix are required; not self-approved. S08.4 not started.

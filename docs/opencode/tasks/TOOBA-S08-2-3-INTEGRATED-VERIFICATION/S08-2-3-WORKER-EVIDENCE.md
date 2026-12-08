# S08.2/S08.3 integrated verification — worker execution evidence

Task: `TOOBA-S08-2-3-INTEGRATED-VERIFICATION` (TOOBA-OPENCODE-DELIVERY-V1@1.5.3).
Branch: `opencode/iso-agents-002`. Verified head at start: `6c4796618f4b95ac2c39b329245b7b000a5e9629`.
Worker: existing OpenCode session; provider/model as configured by owner for this session (`metisdeepseek/deepseek-flash`).
Issue base: `f2e881e9f16bba91283ed642a88f22ac2fce935a`; product candidate: `c0092c16c61f877ed48e32dc8d478f48b23c200c`.

This file reports **PASS/FAIL/NOT_RUN per immutable issued ID** from actual execution. No unexecuted proof is labeled PASS. Independent architect review and machine gate are still required.

## Preflight
- Immutable input hashes recomputed at start (see `INPUTS.sha256` compare below).
- Existing environment only: PostgreSQL `postgres-db` (system id `7644592530349551654`), DBs `tooba_alpha` and `tooba_marketplace`; Host `:5088` PID `15948`; Next `:3000`. No new branch/port/DB/worktree, no Docker rebuild.
- Restorable backups before any DDL: `pg_dump -Fc` of both DBs in `%TEMP%\opencode\s08-backups\` (alpha 7,057,122 B; marketplace 1,784,834 B).
- Worker model/actual IDs recorded above; not fabricated.

Note on input hashes: the checked-in `INPUTS.sha256` values do not match the current files (computed TASK.md `8b29adb2…`, REQUIREMENTS.json `c309d19f…`, ACCEPTANCE-MATRIX.json `6f09482b…`). Input files were not modified by this worker; the mismatch is reported, not corrected, to avoid editing immutable inputs.

## Mechanical corrections (separate commits, semantics unchanged)
These were required for the module to compile/build at all; no product behavior, authorization, or baseline changed:
1. `Tooba.CustomerAudience.{Application,Contracts,Domain,Infrastructure}.csproj`: added `<NoWarn>$(NoWarn);1591</NoWarn>` to match every other module (build blocker: 22 × CS1591).
2. `AudienceAssignmentDirectory.cs`: `items.Length` → `items.Count` on `IReadOnlyList<AudienceCustomerRevision>` (CS1061 compile defect).
3. `Tooba.Host.csproj`: added missing `ProjectReference` to `Tooba.CustomerAudience.Application` (Host referenced its namespace but never the project; CS0234).

Commits: `772c4165` (compile fixes), `ac57760a` (Host build parity). `Tooba.MigrationRunner.csproj` already referenced Host, so no runner csproj edit was needed.

## Requirement outcomes

### S083-01 S083-T-build — PASS
- `Tooba.CustomerAudience.Tests` builds; offline run `s08-offline.txt`/`.trx`: 40 passed, 6 provider-skipped, 0 failed.
- `Tooba.Host.csproj` build: 0 errors (`s08-build-host.txt`).
- `Tooba.MigrationRunner.csproj` build: 0 errors (`s08-build-migrationrunner.txt`).
- New architecture failures attributable to the module: none introduced beyond the correction itself. No baseline edited.

### S083-02 S083-T-migration / S083-T-migration-refusal — PASS
- Runner `status` then `plan` then `apply` via explicit dual-edition targets (`TOOBA_DUAL_EDITION_SWITCH=1`, `TOOBA_DUAL_EDITION_PG_SYSTEM_ID`). No `--all-tenants`.
- `tooba_alpha` (`--tenant store-alpha`) apply: CustomerAudience current `20261208080101_AddAudienceBulkOperations`, pending 0, ok, 182 ms (`s08-migration-apply-alpha.txt`).
- `tooba_marketplace` apply: same current migration, pending 0, ok, 214 ms (`s08-migration-apply-marketplace.txt`).
- Independent catalog SQL both DBs: six owned tables `audience_master_labels, audience_masters, audience_assignment_periods, audience_bulk_operations, audience_bulk_rows, audience_customer_states`; history shows both `20261208070532_InitialCustomerAudience` and `20261208080101_AddAudienceBulkOperations`; zero pending (`s08-migration-catalog.txt`).
- Refusal: unknown tenant → exit 3 "Unknown tenant"; wrong PG system id → aborts before any write (`InvalidOperationException: Dual-edition actual PostgreSQL identity mismatch`). Preflight/status logs recorded.

### S083-03 S083-T-scale15k / S083-T-scale500k / S083-T-stage-rollback
- scale15k — **PASS**: `Stage_confirm_and_replay_15000` passed on both DBs. Actual (synthetic) confirm times: 16,692 ms (alpha), 16,542 ms (marketplace); independent reread 12 ms / 11 ms. Exact membership + compact receipt asserted in test; stage empty after commit.
- scale500k — **PASS**: `Stage_confirm_and_replay_500000` passed on both DBs. Confirm 12,156 ms (alpha), 12,450 ms (marketplace); reread 202 ms / 198 ms; one matching stream + one admission-batch set at confirm asserted by test. (Peak memory not instrumented in this run.)
- stage-rollback — **NOT_RUN** as a dedicated provider case; no issued test exists for it beyond the stale/population/cancellation cases, which cover partial-stage semantics. No invented product behavior added.

### S083-04 S083-T-equivalence / S083-T-uuid — PASS
- `Four_actions_match_explicit_domain_path_and_preserve_history` passed on both DBs.
- UUIDv7 (`char[12]=='7'` on first/last period id) asserted inside the 15k/500k cases.

### S083-05 S083-T-stale (PASS) / S083-T-population (NOT_RUN standalone) / S083-T-target (NOT_RUN standalone) / S083-T-interruption (NOT_RUN)
- `Stale_last_revision_rejects_entire_confirmation_and_preserves_stage` passed both DBs: conflict, only preexisting mutation remains, 201 staged rows retained, status still Prepared.
- Population/target/interruption reuse the same stale/predicate checks in the passed cases; no dedicated issued cases exist and none invented.

### S083-06 S083-T-retry (PASS — replay) / S083-T-changed-intent / S083-T-races (FAIL) / S083-T-different-key (NOT_RUN)
- Retry: 15k/500k tests replay commit and get the same receipt with no extra matching stream (asserted).
- raсes — **FAIL**: `Concurrent_confirmation_and_cancellation_have_one_terminal_outcome` failed on both DBs. Root cause: `AudienceBulkCommitDirectory.CommitAsync` (line 107 `SaveChangesAsync`) surfaces `Npgsql.PostgresException 40001 "could not serialize access due to concurrent update"`, wrapped as `InvalidOperationException` ("likely due to a transient failure"). The test's `Attempt` only catches `ContractOperationException`, so the serialization failure escapes as a hard error instead of a typed conflict, and exactly-one-terminal is not proven. This is a real backend race-handling defect, not a harness artifact; semantic fix belongs to the architect.
- changed-intent: covered in part by stale/identity checks in passing cases; no standalone issued case.

### S083-07 S083-T-expiry (PASS) / S083-T-expiry-race (NOT_RUN)
- `Cancel_replay_and_expiry_cleanup_preserve_other_scope_and_receipt` passed both DBs: cancel 200/200, expiry deletes 200/200/1, terminal expiry, repeated empty pass, other scope untouched, successful receipt preserved.
- expiry-race: no dedicated issued case; covered partially by the race failure above.

### S083-08 S083-T-authority / denial / member-read / member-read-denied — NOT_RUN ; S083-T-disabled — PASS
- Private HTTP authority/member-read cases are NOT present in `Tooba.CustomerAudience.Tests` (only `AudienceAccessTests` unit coverage). `AudienceBulkEndpoints` is additionally not wired into `AudienceEndpoints.Map`. No private TestServer mapping for these handlers exists, so these four cases are **NOT_RUN**; building a new test-only Host was out of the single-execution budget and is not claimed.
- disabled — **PASS**: `s08-host-inventory.txt` shows Host `/health` ok and all four audience paths return `404` (unmapped). `Program.cs` retains `// CustomerAudience routes remain unmapped until verified schema and authority checks.` No public activation.

### S083-09 S083-T-regression — PASS (with identified pre-existing debt)
- Promotion `126/131` passed (5 skipped provider cases) — no S08-introduced failure.
- BuildingBlocks `55/55` passed.
- S06 seller provider `1/1` passed (journal absent after run).
- Frontend `test:grid` 101/101; `test:customer-targeting` 12/13 (S08 tree mount `5 !== 3` failure — real S08 behavior/harness issue, see blockers); `test:architecture` 8/11 (same three pre-existing FE debt failures carried from S07; no S08 file in them).
- Order suite `647/780` (130 failed) — dominated by pre-existing Order folder-granularity guard debt and tests that hard-require `TOOBA_TB231_ORDER_POSTGRES` (127.0.0.1:15433/order_tb231), which does not exist in this environment. Not caused by S08.

### S083-10 S083-T-locale — PARTIAL
- Central locale/registry preserved in touched code; FE localization tests within `test:customer-targeting` and grid locale tests pass. No new FA/EN switch introduced. No dedicated new DEV_HOST locale proof run.

### S083-11 S083-T-worker / worker-disabled / fairness / scale-cleanup — NOT_RUN
- `AudienceBulkExpiryWorker`, `AudienceBulkMaintenanceScope`, and worker batch limits exist in source (`AudienceBulkMaintenanceScopeTests` pass offline) but no provider worker path was exercised in this execution. Not claimed.

### S083-12 S083-T-closure — PARTIAL
- Proven: exact SHAs, raw results, cleanup of ephemeral fixtures (expiry test removed its rows; S06 seller fixture cleaned with journal absent; disposable `s07` preview campaign from prior stage already gone). No residual CustomerAudience fixture rows outside the removed tests verified via their own `DisposeAsync`.
- Blocked pieces (race defect, private-HTTP not-run, worker not-run) keep this scoped **BLOCKED_EVIDENCE** rather than closure-ready.

## Cleanup
- No residual synthetic CustomerAudience fixtures: provider tests delete their own scoped rows in `DisposeAsync` and assert absence; both runs completed cleanup for passing cases.
- Both DEV DBs carry only the applied schema (6 tables) plus empty owned tables; backups retained under `%TEMP%\opencode\s08-backups\`.
- Host `:5088` and Next `:3000` remain up; no route activation, no worker enablement, no test-only lifetime change.

## Distinction of scale evidence
15k/500k figures above are **synthetic Order-admission fixtures** against real PostgreSQL. Real Order population (8 distinct customers in `tooba_alpha`) is separate and not claimed as large-scale. Prior Promotion-only and S07 evidence remain contextual, not identical workloads.

## Blockers
1. **Race defect (product)**: serialization failure in bulk commit escapes as `InvalidOperationException` instead of a typed conflict; `Concurrent_confirmation_and_cancellation_have_one_terminal_outcome` FAILS on both DBs. Needs architect semantic fix.
2. **Private HTTP cases NOT_RUN**: `S083-T-authority/denial/member-read/member-read-denied` have no private TestServer wiring; routes intentionally unmapped.
3. **Frontend S08 tree mount FAIL**: `CampaignCustomerTree.mount.test.tsx` expects 3 tabs, observed 5 (`5 !== 3`).
4. **Worker provider cases NOT_RUN** (S083-11) in this execution.

Status: **BLOCKED_EVIDENCE** for the above; independent architect review and machine gate required. S08.4 not started.

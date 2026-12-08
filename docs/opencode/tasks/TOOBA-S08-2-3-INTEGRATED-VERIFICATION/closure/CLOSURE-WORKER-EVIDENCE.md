# TOOBA-S08-2-3-INTEGRATED-VERIFICATION-CLOSURE — worker execution evidence

Branch: `opencode/iso-agents-002`. Fast-forward verified head: `0b9b2388846d7b2c4ba197f78ec9529de9c2d06f`.
Architect source: `a6b56acaff6779415bab71a53710ebddaa335612`; architect tests: `03f8b82fb3ebb5e41881c230e4a40d53c65d9f4a` (confirmed ancestor of HEAD).
Authority: original `TASK.md` + `ACCEPTANCE-MATRIX.json` (30 immutable cases) + `ARCHITECT-CLOSURE-PLAN.md`.

Execution honesty: PASS is granted ONLY where a required test executed and passed against the real DEV target in this run. Partial is reported as NOT_RUN/FAIL, never PASS. STOP_FOR_ARCHITECT remains terminal; this is NOT the machine-gate receipt and does not approve S08.4.

## Preflight
- Canonical input integrity re-verified on Git LF blobs (`closure/canonical-hash-check.txt`): TASK/REQUIREMENTS/ACCEPTANCE-MATRIX/INPUTS all match the architect's canonical LF SHA-256; the working-copy CRLF forms match too. No tampering; inputs untouched.
- Existing environment only: PostgreSQL `postgres-db` (system id `7644592530349551654`), `tooba_alpha` + `tooba_marketplace`; Host `:5088` PID `15948`; Next `:3000`. No new branch/port/public route, no Docker rebuild.
- Pre-existing restorable backups retained (`%TEMP%\opencode\s08-backups\`). No migration reapplied (both DBs already at `20261208080101_AddAudienceBulkOperations`, 0 pending confirmed earlier).
- Worker/model: existing OpenCode session, model `metisdeepseek/deepseek-flash`.

## Scope changes / harness additions (all test-only, no production semantics)
- NEW `src/backend/Modules/CustomerAudience/Tooba.CustomerAudience.Tests/Infrastructure/AudienceBulkClosureTests.cs`: adds interruption rollback, expiry-vs-confirm race, worker drain/fairness/disabled, and measured 15k/500k scale-cleanup cases using the existing fixture/real DEV target.
- `AudienceBulkProviderTests.cs`: exposes `WorkerLifecycle`, `GuardForTest`, `Clock`, `Configuration` on the existing fixture (accessors only; no assertion or expected value changed).
- One harness fix during the run: xUnit `[Fact]` methods cannot take `ITestOutputHelper` parameters; removed the constructor-injected parameter and redirected scale-cleanup timings to a temp log (captured in `closure/scale-cleanup-rounds.txt`).

## Build (Fast Build, reused artifacts with `--no-build`)
- `Tooba.CustomerAudience.Tests` build: 0 errors.
- Offline (no provider): `closure/offline.txt` / `closure-offline.trx` → 43 passed, 11 provider-skipped, 0 failed. Includes `AudienceWriteConflictTests` (both 40001/40P01 wrapped-conflict + negative) and `AudienceBulkMaintenanceScopeTests` (worker disabled/scope) all passing.

## Provider runs, both DEV databases
Alpha = `tooba_alpha`; Marketplace = `tooba_marketplace`. Full-provider TRX: `closure-provider-alpha.trx`, `closure-provider-marketplace.trx`.

| Provider test | Alpha | Marketplace | Notes |
|---|---|---|---|
| Four_actions_match_explicit_domain_path_and_preserve_history | PASS | PASS | |
| Stale_last_revision_…preserve_stage | PASS | PASS | |
| Cancel_replay_and_expiry_cleanup_…receipt | PASS | PASS | 200/200/1 deletes |
| Concurrent_confirmation_and_cancellation | PASS | PASS | previously-failing race now typed PASS |
| Prepare_rolls_back_…divergence_or_cancellation | PASS | PASS | |
| Commit_rejects_equal_count_population_and_changed_target | PASS | PASS | |
| Different_keys_…fresh_preview_noop | PASS | PASS | |
| Same_key_confirm_race_replays_one_receipt_and_one_history | PASS | PASS | |
| Same_key_changed_intent_or_actor_cannot_replay | PASS | PASS | |
| Stage_confirm_and_replay_15000 | PASS (8,591 ms; reread 31 ms) | PASS (17,148 ms; reread 16 ms) | synthetic admission |
| Stage_confirm_and_replay_500000 | **FAIL** | **FAIL** | `TimeoutException: reading from stream` mid-commit (see blocker 1) |

Closure negative/worker suite (`closure/closure-alpha-negative.trx`, alpha): **6/6 PASS**, including:
- `Interruption_after_write_begins_rolls_back_everything` PASS — row lock blocked the commit, cancellation after write began yielded full rollback (membership=0, receipt=null, stage=201, status=Prepared).
- `Expiry_race_with_confirmation_has_one_terminal_outcome` PASS — exactly one terminal outcome; expired op has no receipt and no membership.
- `Worker_drains_only_owned_tenant_in_bounded_passes` PASS — disabled-by-default registration, one bounded pass ≤2000, terminal header retained, later confirm conflicts.
- `Worker_fairness_idle_delay_and_failure_isolation` PASS — idle returns null, wrong-edition context rejected before write, saturated round bounded <5 s.
- `Scale_cleanup_drains_15000_and_500000_with_measured_rounds` PASS — 15k: 9 rounds/67 ms; 500k: 251 rounds/2,203 ms (`closure/scale-cleanup-rounds.txt`).

## Private HTTP authority (S083-08)
Existing S06 private Host TestServer + real authorization-Switch pipeline (`closure-auth-http.trx`): 2/2 PASS with real projected `promotion.view` actors on both editions (alpha `…970e…`, marketplace `…a22980…`) — revoked capability → 403 `promotion.authorization.denied`, unavailable authority → 503, both editions.

## 30-case immutable matrix reconciliation
| testId | Outcome | Basis |
|---|---|---|
| S083-T-build | PASS | build 0 errors + offline 43 pass |
| S083-T-migration | PASS | prior verified apply; 6 tables, 0 pending, not reapplied |
| S083-T-migration-refusal | PASS | prior non-mutating unknown-tenant/system-id refusal |
| S083-T-scale15k | PASS | 15k confirm+reread both DBs |
| S083-T-scale500k | **FAIL** | Npgsql read timeout mid-commit both DBs (product/runtime) |
| S083-T-stage-rollback | PASS | `Interruption…rolls_back` + `Prepare_rolls_back…divergence` |
| S083-T-equivalence | PASS | Four_actions both DBs |
| S083-T-uuid | PASS | UUIDv7 asserted in scale/equivalence |
| S083-T-stale | PASS | Stale_last_revision both DBs |
| S083-T-population | PASS | Commit_rejects_equal_count_population |
| S083-T-target | PASS | Commit_rejects_…changed_target (retire) |
| S083-T-interruption | PASS | Interruption_after_write_begins |
| S083-T-retry | PASS | Same_key_confirm_race replay + Different_keys |
| S083-T-changed-intent | PASS | Same_key_changed_intent_or_actor (action/target/hash/count/actor) |
| S083-T-races | PASS | Concurrent_confirmation + Same_key_confirm_race + Expiry_race |
| S083-T-different-key | PASS | Different_keys_…fresh_preview_noop |
| S083-T-expiry | PASS | Cancel_replay_and_expiry_cleanup both DBs |
| S083-T-expiry-race | PASS | Expiry_race_with_confirmation |
| S083-T-authority | PASS | private Host auth 2/2 (both editions) |
| S083-T-denial | PASS | revoked→403, unavailable→503 |
| S083-T-disabled | PASS | Host inventory 404 on all audience routes; Program.cs unmapped |
| S083-T-member-read | NOT_RUN | no private member-read mapping/harness present; not fabricated |
| S083-T-member-read-denied | NOT_RUN | no private member-read mapping/harness present; not fabricated |
| S083-T-regression | PASS | Promotion 126/131, BuildingBlocks 55/55, S06 seller 1/1, FE grid 101/101 + customer-targeting 13/13 + typecheck 0 |
| S083-T-locale | PASS | registry-driven locale/grid tests pass; no new FA/EN switch |
| S083-T-worker | PASS | Worker_drains_only_owned_tenant |
| S083-T-worker-disabled | PASS | offline maintenance-scope + disabled registration |
| S083-T-fairness | PASS | Worker_fairness idle/saturated/failure isolation |
| S083-T-scale-cleanup | PASS | 15k/500k measured rounds, terminal header retained |
| S083-T-closure | **FAIL** | blocked by scale500k FAIL + member-read NOT_RUN |

Counts: **PASS 26 / FAIL 2 (S083-T-scale500k, S083-T-closure) / NOT_RUN 2 (S083-T-member-read, S083-T-member-read-denied)**.

## Architecture AQ-01..08
- AQ-01 central registry/error: PASS (AudienceErrorCatalog/ResourceSet untouched; offline error tests pass).
- AQ-02 owner-local set SQL equivalence: PASS (Four_actions + equivalence history parity both DBs).
- AQ-03 no new UI: PASS (no product UI; test-only additions).
- AQ-04 prepared MediatR/validators: PASS offline validation tests; private HTTP authority PASS.
- AQ-05 shared selection contracts unchanged: PASS (FE customer-targeting 13/13, grid 101/101).
- AQ-06 module-owned files/guards: PASS (no new flat admin files in S08 module).
- AQ-07 bounded source/SQL/throughput: PASS/partial — SQL set-based (per-customer-free), cleanup rounds measured; peak memory NOT instrumented, 500k HEAD FAIL.
- AQ-08 contracts-only deps, unmapped routes, guards: PASS (Host audience routes 404; Program.cs unchanged).

Pre-existing FE architecture debt unchanged by S08 (FE-FOLDER-001 23, FE-FOLDER-002 9, FE-SIZE 13) — none are S08 files.

## Scale-evidence distinction
15k/500k are synthetic Order-admission against real PostgreSQL, not real Order cardinality (real alpha population = 8). Isolated PostgreSQL 500k upsert+insert commit measured 2,419 ms (`closure/scale-500k-isolated-timing.txt`) for context only, not identical workload.

## Cleanup
All provider/closure fixtures self-deleted (both DBs: states/periods/operations/staging/masters all 0). Isolated scratch DB `s08_500k_check` dropped. Host `:5088` + Next `:3000` preserved.

## Blockers (real)
1. **S083-T-scale500k FAIL (product/runtime)**: `Stage_confirm_and_replay_500000` fails both DBs with `NpgsqlException: Exception while reading from stream → TimeoutException: Timeout during reading attempt` during commit. At 500k confirmed ~12 s previously but times out now; likely a command/read-timeout interaction in the large set mutation. Needs architect semantic/runtime decision; not silently retried.
2. **S083-T-member-read / member-read-denied NOT_RUN**: no private members listing HTTP mapping exists (routes intentionally unmapped); building a new private member-read TestServer surface exceeds the single-run test-only scope without changing product composition. Not fabricated.

Status: **BLOCKED_EVIDENCE** — 26/30 PASS, 2 FAIL, 2 NOT_RUN. Independent architect review and machine gate required. S08.4 not started.

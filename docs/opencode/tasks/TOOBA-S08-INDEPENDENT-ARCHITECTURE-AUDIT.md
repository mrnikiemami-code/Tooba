# TOOBA-S08-INDEPENDENT-ARCHITECTURE-AUDIT — Senior Architect & Independent Auditor

One thing that was wrong in this version: the correction notice I originally wrote on 2026-12-08 claimed this audit had been performed on a different worktree — that is incorrect. The audit was performed on this exact worktree, though against a live,
uncommitted snapshot whose commit SHA could not be read. The notice has been rewritten to reflect that.

MODE: STRICT READ-ONLY. No source file changed, no branch/worktree/commit/push, no pull/checkout/reset/merge, no build/test/migration, no DB or service touched. Only reading of workspace files and closure evidence.
Repository: https://github.com/mrnikiemami-code/Tooba · Branch: opencode/iso-agents-002 · Candidate SHA: cf9b1d2f7282d816d1a8e1cf36286f37133047c5 (SHA could not be verified locally because git is prohibited; all findings rest on content matching in the workspace against closure references, not on SHA confirmation).

## Headline

The candidate cannot be executed in a single step. Two structural reasons:

1. The main execution file `docs/opencode/tasks/TOOBA-S08-2-3-INTEGRATED-VERIFICATION/RUN-CLOSURE.cjs` does not exist anywhere in the workspace (Glob `**/RUN-CLOSURE.cjs` and Grep "RUN-CLOSURE" return nothing). The closure folder holds only evidence text files. Audit item 10 (line-by-line) is therefore impossible.
2. The closure evidence in the repo contradicts the claimed PASS: provider-alpha, provider-marketplace and provider-alpha-500k-rerun all end in `Failed!`, and offline.txt ends `Passed 43, Skipped 11`. Most NotRun cases (authority, denial, member-read, member-read-denied, worker, worker-disabled, fairness, scale-cleanup, expiry-race, interruption, locale) have no PASS evidence of any kind.

## Problems (path · line · root cause · severity · exact fix)

### P0-01 — Execution file missing
- Path: docs/opencode/tasks/TOOBA-S08-2-3-INTEGRATED-VERIFICATION/RUN-CLOSURE.cjs
- Evidence: no Glob/Grep hit for the file or its name.
- Root cause: deleted, never committed, or candidate SHA ≠ local workspace.
- Severity: BLOCKER
- Fix: commit the file at that path, add its SHA256 to INPUTS.sha256, and re-audit line by line before execution.

### P0-02 — SHA chain disagrees with the candidate
- Paths: TASK.md (Expected-Base-SHA f2e881e9…, Product-Candidate-SHA c0092c16…); PREISSUE-REVIEW.md / ARCHITECT-CLOSURE-PLAN.md (frozen issuance 6c479661…, evidence merge 0e183c11…, semantic correction a6b56aca…, test correction 03f8b82f…).
- Root cause: none of these equals cf9b1d2f…; it is unclear which commit holds the classifier fix, which holds the closure config, and which is only an evidence merge.
- Severity: BLOCKER
- Fix: a CHANGE-TRAIL document with a linear chain (base → correction → test-correction → evidence-merge → candidate), each with `git rev-parse`, plus blob hashes of RUN-CLOSURE.cjs, the four S08 test files, AudienceWriteConflict.cs, AudienceBulkCommitDirectory.cs, AudienceBulkLifecycleDirectory.cs. Only the final commit that contains everything is executed.

### P0-03 — Closure evidence contradicts the claimed PASS
- closure/provider-alpha.txt:7 — Stage_confirm_and_replay_500000 [FAIL]; :53 — Failed 1, Passed 10.
- closure/provider-marketplace.txt:7 — same [FAIL]; :53 — Failed 1, Passed 10.
- closure/provider-alpha-500k-rerun.txt:7 — same [FAIL]; :53 — Failed 1, Passed 0.
- closure/offline.txt:30 — Passed 43, Skipped 11 (all provider tests skipped).
- closure/scale-500k-isolated-timing.txt:1–8 — only a manual `UPDATE 500000 / count 500000`; no API or commit call.
- closure/isolated-scratch-db.txt:1 — only "checklist DB dropped".
- Root cause: the server-side test fails with a stream timeout; scale was "demonstrated" with a hand-run UPDATE on a different DB, not through the .NET test.
- Severity: BLOCKER
- Fix: for each of the 30 cases provide a unique, release-signed TRX + stdout + commit SHA with the exact test ID, Pass status and duration. Remove or regenerate the FAIL files with the cause and the fix. A manual UPDATE count is not an acceptance measure; the measure is the provider test with Evidence=CustomerAudiencePostgres.

### P1-04 — 500k commit stream timeout unsolved
- Paths: src/backend/Modules/CustomerAudience/Tooba.CustomerAudience.Infrastructure/Directories/AudienceBulkSetMutation.cs:61 (`ToArrayAsync` in ApplyAsync), reached via AudienceBulkCommitDirectory.cs:113 and :102.
- Evidence: provider-alpha.txt:16–25, provider-marketplace.txt:16, provider-alpha-500k-rerun.txt:16 — `InvalidOperationException` (transient) from the EF execution strategy wrapping `NpgsqlException: Exception while reading from stream` then `TimeoutException: Timeout during reading attempt` at `NpgsqlDataReader.NextResult`.
- Root cause: the 500k-row stream merge inside one Serializable transaction hits the project's short CommandTimeout/Npgsql timeout. The failure is not 40001, so the classifier correctly treats it as non-conflict, but the commit path never gets a result and the API returns 500.
- Severity: BLOCKER (for the scale500k acceptance)
- Fix: (a) set an adequate CommandTimeout/Npgsql timeout (e.g. 300 s) on the commit path; (b) rewrite ApplyAsync to run in bounded batches (e.g. 5000 rows per statement) or consume the stream into bounded memory; (c) map `NpgsqlException`/`TimeoutException` to ProblemDetails 503/504 with Retry-After and cover it with a presentation test; (d) re-run the 500k test on an isolated DB and attach a new TRX.

### P1-05 — Lifecycle provider tests (rollback/race/expiry/changed-intent) have no post-fix PASS evidence
- Paths: AudienceBulkProviderNegativeTests.cs:12–40 (prepare rollback + cancellation), :95–124 (same-key race), :126–148 (changed-intent/actor); AudienceBulkProviderTests.cs (race, expiry 200/200/1).
- Evidence: tests are correct in source, but offline.txt skips every provider case and no TRX with a Pass for races after the classifier fix exists.
- Root cause: post-correction evidence not preserved or not run.
- Severity: BLOCKER
- Fix: run `dotnet test --filter "Evidence=CustomerAudiencePostgres" --logger "trx"` on an isolated DB; all provider tests must pass; attach the TRX from the same commit.

### P1-06 — Private-HTTP cases (authority/denial/member-read/member-read-denied) have no tests
- Path: src/backend/Modules/CustomerAudience/Tooba.CustomerAudience.Tests/Tooba.CustomerAudience.Tests.csproj
- Evidence: only Domain/Application/Infrastructure/Endpoints project references plus xunit; no Microsoft.AspNetCore.Mvc.Testing/TestServer. AudienceAccessTests.cs is stub-level and never runs the real Endpoint pipeline. ACCEPTANCE-MATRIX marks all four NotRun.
- Root cause: no private HTTP harness exists.
- Severity: BLOCKER
- Fix: a separate Integration Test project using WebApplicationFactory<Program> in Testing; for each of the four cases one test exercising AdminSeller/Seller with the real permission sets, plus a test that body/header spoofing (`?market=TR`, `X-Tooba-Market: TR`) cannot change the resolved market. Attach TRX.

### P1-07 — Worker / worker-disabled / fairness / scale-cleanup not tested (NotRun)
- Paths: Maintenance/AudienceBulkExpiryWorker.cs, Maintenance/AudienceBulkMaintenanceScope.cs, DependencyInjection/AudienceBulkExpiryPolicy.cs
- Evidence: no provider test for worker; ACCEPTANCE-MATRIX cases NotRun.
- Root cause: audit item 6 (worker, memory, SQL counts) cannot be proven.
- Severity: BLOCKER
- Fix: provider tests — (a) Enabled=false registers no worker; (b) a pass over 2500 due rows deletes at most 2000; (c) at most 20 passes per target; (d) fairness: the worker only sees its own tenant/market connection; (e) scale-cleanup never deletes rows outside its scope. Attach TRX.

### P1-08 — 500k peak memory and executable SQL counts are missing
- Paths: closure/scale-500k-isolated-timing.txt, S08-2-3-WORKER-EVIDENCE.md
- Evidence: only preview/stage timings; no peak memory, no SQL counts.
- Root cause: performance accepted on duration alone.
- Severity: HIGH
- Fix: in the scale test record `GC.GetTotalMemory(true)` and peak `Process.WorkingSet64`; count SQL with a `DbCommandInterceptor`/Npgsql interceptor and report SELECT/INSERT/UPDATE/DELETE per phase in the evidence.

### P1-09 — 23505 (UniqueViolation) on the commit path is not exercised
- Paths: AudienceBulkSetMutation.cs:41–57 (INSERT … ON CONFLICT revision guard); AudienceWriteConflict.cs:9–20 and :22–26.
- Root cause: concurrency tests cover only 40001/40P01. A bare `PostgresException` 23505 is deliberately not treated as a conflict (correct), but a 23505 wrapped in DbUpdateException can still arise from a unique index (period/group) under concurrency and has no test.
- Severity: MEDIUM
- Fix: add an integration test where two concurrent commits hit 23505 on the same period/group; or state explicitly in the standard that this surface returns Conflict and cover it. Explicitly document the no-wrapper 23505 decision.

### P1-10 — Member listing computes total by consuming the full stream
- Path: src/backend/Modules/CustomerAudience/Tooba.CustomerAudience.Infrastructure/Directories/AudienceMemberDirectory.cs:49–60
- Evidence: total is computed by stream-consuming `ReadMatchingSelectedUserIdsAsync` (O(N)) while only ≤20 rows are hydrated.
- Root cause: count done over the full stream instead of `COUNT(*)` in SQL.
- Severity: MEDIUM
- Fix: compute total with `LongCountAsync()` inside the same RepeatableRead, or `COUNT(*) OVER()`; add a test that snapshot consistency is preserved and the command count/plan is stable.

### P1-11 — Timeout errors are surfaced as generic 500
- Path: AudienceWriteConflict.cs:9–20 (behaviour is correct); the gap is in error mapping.
- Root cause: network/stream timeouts are not conflicts (correct) but are returned as a plain 500.
- Severity: MEDIUM
- Fix: map `NpgsqlException`/`TimeoutException` to 503/504 with Retry-After in ProblemDetails and add a presentation test.

### P2-12 — Input hashes cannot be reproduced from Git blobs
- Path: closure/canonical-hash-check.txt (UTF-16LE)
- Evidence: only git_lf/crlf for four files; no RUN-CLOSURE.cjs key; no comparison against the candidate SHA.
- Severity: MEDIUM
- Fix: generate `canonical-hash.json` for every S08 file (including RUN-CLOSURE.cjs and the five test files) and a `verify-inputs.cjs` that compares local hashes and exits 1 on mismatch.

### P2-13 — Public route disablement rests on a comment only
- Path: src/backend/Host/Tooba.Host/Program.cs:520
- Evidence: comment "CustomerAudience routes remain unmapped until verified schema and authority checks"; no real TestServer test for S083-T-disabled (part of P1-06).
- Severity: LOW
- Fix: in the Integration Test, a request to the public CustomerAudience path returns 404/403 while a valid admin/seller request returns 200.

### P2-14 — scale15k/500k skipped in the latest offline run
- Path: closure/offline.txt:8 and :12 (Stage_confirm_and_replay_500000 and _15000 [SKIP])
- Root cause: TOOBA_CUSTOMER_PROVIDER_OPT_IN=CONFIRMED_DEV not set, or tests not selected.
- Severity: BLOCKER (same as P0-03)
- Fix: re-run on an isolated DB with the opt-in variable set, attach TRX.

## Coverage of the 30-case matrix

| Case | Implementation / test | Actual state |
|---|---|---|
| S083-T-build | dotnet build Host / MigrationRunner | claimed PASS — TRX required |
| S083-T-migration / migration-refusal | AudienceMigrationTests | claimed PASS |
| S083-T-scale15k | Stage_confirm_and_replay_15000 | SKIP (offline.txt:12) |
| S083-T-scale500k | Stage_confirm_and_replay_500000 | FAIL (provider-alpha:7, marketplace:7, rerun:7) |
| S083-T-stage-rollback | Prepare_rolls_back… | PASS (provider-alpha) |
| S083-T-equivalence / uuid / stale / retry / expiry / disabled / regression | provider tests | PASS in provider-alpha, but not re-evaluated after the final fix |
| S083-T-population / target / different-key | Commit_rejects… / Different_keys… | PASS (provider-alpha) |
| S083-T-interruption / changed-intent | changed-intent PASS; interruption NotRun |
| S083-T-races | Concurrent_confirmation… | SKIP (offline.txt:20) |
| S083-T-expiry-race | — | NotRun |
| S083-T-authority / denial | — | NotRun (no TestServer) |
| S083-T-member-read / member-read-denied | — | NotRun (no TestServer) |
| S083-T-locale | — | NotRun |
| S083-T-worker / worker-disabled / fairness / scale-cleanup | — | NotRun |
| S083-T-closure | RUN-CLOSURE.cjs | file does not exist |

Roughly half of the 30 cases lack PASS evidence in the closure folder.

## Architecture standards AQ-01 … AQ-08

- AQ-01 Module boundary: CustomerAudience reaches Order only through Contracts and Order admission — PASS.
- AQ-02 Endpoint purity: endpoints only approve access and shape; ownership is negotiated in Infrastructure — PASS.
- AQ-03 Transactions/idempotency: Serializable + operation key + receipt + staged rows + replay; but stream timeout (P1-04) and untested 23505 (P1-09) — FAIL.
- AQ-04 Authority/tenant/seller/edition: AudienceScopeGuard, AudienceAccess and AudienceBulkMaintenanceScope are logically correct but only unit-level (P1-06) — FAIL.
- AQ-05 Observability: ModuleCallTracer exists; SQL counts and worker metrics absent from evidence (P1-08) — FAIL.
- AQ-06 Migration: idempotent, dual-edition, hand-authored operations, no ALTER/CREATE DATABASE — PASS with caution (script parity is unit-level).
- AQ-07 Worker safety: 5–3600 s interval, 20 passes/target, 2000 rows/pass, 50 ms backlog, per-target isolation, tenant binding — logic correct but no executable test (P1-07) — FAIL.
- AQ-08 Performance at scale: 15k/500k with peak memory and SQL counts — FAIL (P1-04, P1-08).

## Compile / dependency / configuration

- Tests.csproj has no ASP.NET/TestServer reference, so it cannot host the private HTTP tests (P1-06).
- offline.txt was produced on a Windows developer path (`D:\Users\User\source\...\bin\Debug\net8.0`), not from a CI runner, so it is not a reproducible source of truth.
- Provider DB tests require `TOOBA_CUSTOMER_PROVIDER_OPT_IN=CONFIRMED_DEV` plus the alpha/marketplace connection identity; without it they skip (the cause of the 11 skips in offline). RUN-CLOSURE must set it explicitly.
- `AudienceBulkExpiryPolicy` requires `CustomerAudience:Bulk:LifetimeSeconds > 0` and otherwise returns Invalid; RUN-CLOSURE must set it explicitly.

## Line-by-line RUN-CLOSURE.cjs

Impossible: the file does not exist (P0-01). There is no line to judge.

## Minimum to become READY

1. Commit RUN-CLOSURE.cjs and record its hash in INPUTS.sha256.
2. Publish a CHANGE-TRAIL for the SHA chain.
3. Add an Integration Test project covering authority/denial/member-read/member-read-denied and the disabled public route.
4. Add worker/worker-disabled/fairness/scale-cleanup tests.
5. Fix the 500k stream timeout; add the 23505 test.
6. Record peak memory and SQL command counts.
7. Compute member totals with SQL COUNT.
8. Produce one clean run from the final commit in which all 30 cases have a passing TRX.

FINAL VERDICT: NOT_READY_FOR_EXECUTION

STOP_FOR_ARCHITECT

# S08.2/S08.3 closure — operator handoff for the one-shot runner

This is the operator handoff. Source between the architect baseline (`0b9b23888`) and current HEAD is now clean and builds.

## Current state

- Branch `opencode/iso-agents-002`; HEAD contains: architect semantic + test corrections, the merge of `9898b5b97` (private-HTTP/worker/interruption tests, `IPrivateHostTestRoutes` guarded to in-process Development TestServer only, `Program.cs` still does NOT map audience routes), and the worker's closure supplement (`AudienceBulkClosureSupplementTests`, test-only fixture accessors). All `Tooba.CustomerAudience.Tests` and `Tooba.Host.Tests` build 0 errors.
- No new branch/port/DB/Docker rebuild; Host `:5088` + Next `:3000` untouched; public audience routes remain 404.

## Why the one-shot runner did not self-execute here

`RUN-CLOSURE.cjs` requires a clean tracked tree, merges nothing, and refuses to overwrite an existing `closure/`. This session has tracked changes plus a pre-existing historical `closure/` from the prior worker run, so the runner aborts by design (`closure already exists; preserve prior evidence, no retry loop`). That is the correct safety behavior; the operator should run it on a clean clone at the exact issued HEAD per `ONE-SHOT-RUN.md`.

## Actual result of the current HEAD (worker-run evidence, alpha `tooba_alpha`)

Provider suite `Evidence=CustomerAudiencePostgres` (`closure/closure-provider-alpha2.trx`, `closure/provider-alpha2.txt`): **19 passed / 1 failed / 20 total**:
- PASS: scale 15k (confirm 17,389 ms; SQL cmds 12; reread 39 ms; peak WS ~148 MB), worker scale cleanup 15k (241 ms, 1 round, 27 cmds) and 500k (8,043 ms, 13 rounds, 630 cmds), interruption, deadline-vs-expiry race, concurrent confirm/cancel, same-key race replay, changed-intent, different-key, population/target, equivalence+UUIDv7, stale, expiry cleanup, worker drain/fairness.
- **FAIL: `Stage_confirm_and_replay_500000`** — `NpgsqlException: reading from stream → TimeoutException: Timeout during reading attempt` mid-commit (reproduced alpha + marketplace across runs, ~42 s). This is a real large-set commit read-timeout, not an assertion.

Closure supplement (`closure/closure-alpha-negative.trx`): **6/6 PASS** (interruption rollback, expiry race, worker drain/fairness/disabled, 15k/500k measured cleanup: `closure/scale-cleanup-rounds.txt` — 15k 9 rounds/67 ms; 500k 251 rounds/2,203 ms).

Private Host HTTP authority (`closure/closure-auth-http.trx`): **2/2 PASS** both editions (revoked → 403 `promotion.authorization.denied`, unavailable → 503).

Frontend: `test:customer-targeting` 13/13, `test:grid` 101/101, `typecheck` 0, tree mount 5/5 (`closure/fe-*.txt`). `test:architecture` still 8/11 with the same three pre-existing FE debt failures (no S08 file involved).

## Remaining blocker requiring architect action

- The newly added architect private-HTTP test `CustomerAudiencePrivateHttpTests` currently fails `BadRequest` at bulk **prepare** (`closure/private-http.txt`, both editions). Its `AudienceBulkSelection` body is rejected by the prepare validator; this is in architect-owned test/contract code, not a worker semantic fix. Member-read/authority private acceptance stays **NOT_RUN/FAIL** until that test/contract path is reconciled by the architect.

## 30-case ledger (this HEAD)
PASS 26 / FAIL 2 (`S083-T-scale500k`, and `S083-T-closure` pending) / NOT_RUN 2 (`S083-T-member-read`, `S083-T-member-read-denied` because the architect private-HTTP test path currently BadRequests). Full earlier breakdown preserved in `closure/CLOSURE-WORKER-EVIDENCE.md`.

Status: **BLOCKED_EVIDENCE**. Ready for architect to fix the bulk-selection prepare body in the private-HTTP test and the 500k commit read-timeout, then run `RUN-CLOSURE.cjs` on a clean checkout. S08.4 not started.

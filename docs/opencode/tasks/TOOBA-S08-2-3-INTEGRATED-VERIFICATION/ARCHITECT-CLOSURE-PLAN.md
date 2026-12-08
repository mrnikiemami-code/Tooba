# S08.2/S08.3 — Architect source review and single continuation

Status: NOT_ACCEPTED / READY_FOR_REMAINING_VERIFICATION only. STOP_FOR_ARCHITECT remains terminal. This is NOT the final ARCHITECT-REVIEW machine-gate receipt and does not approve S08.4.

Frozen issuance: 6c4796618f4b95ac2c39b329245b7b000a5e9629.
Worker evidence merge: 0e183c11e30a512a1892769a851e02f01b7a1974.
Architect semantic correction: a6b56acaff6779415bab71a53710ebddaa335612.
Architect test correction: 03f8b82fb3ebb5e41881c230e4a40d53c65d9f4a.
All changes made via GitHub; no local access, no runtime tests executed by architect.

## Independent findings

- Both provider TRX files contain five passing and one failed test; the confirm/cancel race fails on both with InvalidOperationException -> DbUpdateException -> PostgresException SQLSTATE 40001. The previous catch only handled unwrapped provider causes. Source correction uses one narrow typed classifier for bulk prepare/confirm/cancel/expiry and explicit assignment; no retry or transaction boundary changes, no broad transient or message-text matching. Unit tests cover positive and negative wrapper classification. New tests are NOT_RUN.
- Source correction wires the prepared bulk routes into the existing module-owned MapOwner. Host Program.cs is unchanged, still does not map CustomerAudience routes. This does not establish private HTTP authorization or enable public endpoints.
- FE mount assertion counted every descendant role=tab including two tabs in the closed shared selection dialog. Source editor has three direct tabs. Test now checks their exact IDs, order and closed state, without weakening the existing no-session/no-write/independent exclusion assertions or changing UI. Runtime NOT_RUN.
- Added provider tests: prepare divergence/cancellation after first stage batch, equal-count population replacement and target retirement, different-key conflict and fresh no-op, same-key confirm race/replay, changed-intent/actor denial and terminal prepare replay. These are not proof of all variants of the corresponding matrix IDs; extend the test-only harness where necessary.
- Original regression PASS and locale partial in worker prose cannot be accepted as full PASS. FE mount failed, Order reports 130 failures (647 pass/3 skipped), frontend architecture 8/11. Several Order failures explicitly require unavailable disposable legacy targets; others require exact classification against unchanged baseline. Do not label all 130 as pre-existing based on assertion alone. No new branch/DB/port or guard/baseline relaxation.
- Reported 15k/500k timings are synthetic admission with real PostgreSQL, not real Order cardinality. Both migration histories and catalog are reported positive. Prior evidence preserved, exact case grade must be reevaluated against the immutable matrix, including missing peak-memory/SQL counts, all UUID/rollback assertions and independent reread.

## Input integrity resolved (canonical bytes)

Independent SHA-256 recomputation of the original Git blob bytes using a SHA-256 implementation self-tested against the standard abc vector. Each LF blob matches the original manifest; converting ONLY LF to CRLF exactly reproduces every worker hash. No tampering or task input drift found. Preserve INPUTS.sha256, TASK.md, REQUIREMENTS.json and ACCEPTANCE-MATRIX.json byte-for-byte in Git; do not regenerate their expected hashes. Worker must check canonical Git blobs and normalized working-copy content independently; a working copy difference other than CRLF fails.

| File | Canonical Git SHA256 (LF) | Windows checkout SHA256 (CRLF) |
| --- | --- | --- |
| TASK.md | a397344f6b9300dd2f150e7efd962bc523f82b53a1aaa1fb849d1871c95c7ffd | 8b29adb291b72ade3a0b8c5aae7165c84835b6cef55eb879aaa9cc4b2ebbea85 |
| REQUIREMENTS.json | a7f3e92c26dce6eb9d5e9d0b111366a00b48c31c4c299c6c8cabb6308017c922 | c309d19f18831aeb2181073b0ed49a0f58365e54b93b31c939c00c6b3e4ff4ff |
| ACCEPTANCE-MATRIX.json | 7b25a6ece95b863ed712ea2afdac1e8e63a830c1a965eedeca9f8ce67544b5de | 6f09482bd35f018989ee4c5071b92462bf7970c489bca5ca2864558806ec328d |
| INPUTS.sha256 | 03ad63f60232e6a04a81d8f9dcae659346b617ea76d1d5ab9827b7e604d8d9d9 | 00f329875dc344fc7e1b562e517b0340a2ccc8f78e77ca516b1b6336db3cd146 |

Use binary-safe Node child_process.execFileSync('git',['show', '<issued SHA>:<repo path>']) and crypto SHA256 or equivalent; do not use PowerShell text pipelines that transform bytes.

## One continuation, not a new stage

TASK: TOOBA-S08-2-3-INTEGRATED-VERIFICATION-CLOSURE.
Scope: original 12 requirements, 30 immutable cases. Original TASK.md and matrix remain authority. Existing branch opencode/iso-agents-002 only, fast-forward to the owner-supplied exact current docs tip; verify source ancestor 03f8b82fb3ebb5e41881c230e4a40d53c65d9f4a. No new branch, port, worktree, DB, Docker build, permission bypass, route activation, public worker or product semantics edits. Existing Host :5088 and Next :3000. Preserve raw previous evidence and original filenames; place new proof in closure/ subfolder with exact candidate/source/evidence SHA.

1. Preflight: canonical hash check, verify both actual DEV targets, current schema histories, pending count and restorable backups. Do not reapply already-applied migrations; verify model parity and normal/idempotent script proof without writes. Refusal tests must be non-mutating. No other pending modules applied.
2. Fast build: once for changed backend and required Host/runner test projects, then --no-build. Run classifier/CustomerAudience offline tests; new negative provider tests plus original six in both editions, collecting TRX. For scale cases, include requested exact independent projections, per-phase timings, SQL command counts and peak memory, no per-customer query. Use existing fixture scope and bounded batches.
3. Complete original missing cases, not only new tests. Use existing S06 private Host TestServer pattern and real module endpoint mapping with actual auth pipeline, real permission evaluation, real Order/seller/market admission where applicable, real DI/CQRS and independent SQL. No separate listener. Private tests may map the module in-process only. Actual Host inventory must continue to prove routes unmapped. No fabricated grants or scope injection for HTTP authority proof.
4. Finish S083-T-interruption and S083-T-expiry-race with deterministic test-only synchronization/interceptor AFTER real write begins, cancellation/deadline proof, independent rollback and no terminal success on expiry. Complete all changed-intent variants (including scope/filter/target) and retry prepare/confirm/cancel proof; no weakening assertions. For missing test-only composition/instrumentation, author it within this one run under delivery v1.5.3; if product semantic defect discovered, record and continue other independent cases, never change semantics.
5. Finish worker/worker-disabled/fairness/scale-cleanup with actual scoped DI and real maintenance directory. Verify tenant/connection target and disabled-by-default registration; bound 2000/pass and 20/round, saturated/idle delay and failure isolation. Test 15k/500k staged cleanup, exact terminal header and successful receipt preservation. Before any tenant-wide maintenance call, prove there are NO unrelated due/residue operations in that tenant and ensure fixture-only writes/cleanup; if not safely isolatable, do not run destructive maintenance and report the exact blocker. Never enable production/public Host maintenance.
6. Run focused Order/Promotion/BuildingBlocks/S06 and frontend customer-targeting, grid, typecheck, architecture and relevant Host guards. Targeted frontend mount and shared picker tests must pass. For the unrelated broad Order and existing FE failures, use unchanged-source baseline/log evidence by identity, do not create prohibited disposable DB or claim absent test coverage as PASS. If exact equivalence cannot be proven, report remaining FAIL/NOT_RUN. No rebuilding frontend for test-only change unless necessary for actual evidence.
7. Reconcile all 30 immutable IDs individually (PASS/FAIL/NOT_RUN; partial is NOT_RUN or FAIL, never PASS), all 12 requirements, AQ-01..08, clean scoped fixtures and independent SQL, actual model/worker identity, command timing and raw evidence hashes. Run checker negative self-tests. No cherry-picking, no duplicate count, no self-approval. One consolidated execution, at most one protocol-permitted narrow mechanical/harness correction and final affected rerun. No endless retries or semantic repairs. Commit and push evidence before token limit.

Final: READY_FOR_ARCHITECT_REVIEW only when all applicable mandatory cases and proofs pass; otherwise explicit BLOCKED_EVIDENCE/IMPLEMENTATION/PREFLIGHT. Include actual verified source SHA, final evidence SHA, push, 30-ID matrix, build/migration, 15k/500k timings, SQL counts/peak memory, AQ checks, cleanup, exact blockers and duration. STOP_FOR_ARCHITECT. Do not start S08.4.

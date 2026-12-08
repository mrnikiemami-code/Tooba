# TOOBA-S08-2-3-INTEGRATED-VERIFICATION — prepared handoff

Status: DRAFT_PREISSUE; do not treat as an issued execution task until architect pre-issue gate completes.
Protocol: TOOBA-OPENCODE-DELIVERY-V1@1.5.3
Repository: mrnikiemami-code/Tooba
Branch: opencode/iso-agents-002
Expected-Base-SHA: c0092c16c61f877ed48e32dc8d478f48b23c200c
Channel: owner handoff
Worker-Id / Model: not assigned
Agent-Type: opencode
Parent-Task: S08 CustomerAudience
automaticNextImplementationTask: NONE
STOP_FOR_ARCHITECT

## Scope and chain

One connected verification of S08.2 migration prerequisites and S08.3 CustomerAudience backend. S08.4 UI and later stages excluded. Current source is not accepted and public routes are not mapped. User-visible UI is deferred; the observable delivery is persisted reference membership, exact read and terminal receipt in provider/private HTTP tests. Existing AppMultiSelect/AppGridSelectionDialog contracts unchanged. Actual owner: CustomerAudience Endpoints/Admin/AudienceBulkEndpoints -> AudienceAccess.Assign -> MediatR bulk commands -> owner-local stores/domain -> private schema -> independent SQL/GET. Order.Contracts owns admission; Party owns seller identity; Localization owns registry; AccessControl owns permissions; Host only composition. No permission changes, no production use. Private TestServer may map the real prepared handlers using test-only composition without enabling public Host routes. If private mapping or test harness is missing, record the gap and implement test-only proof where permitted, not product authorization changes.

## Requirements and mandatory cases

### S083-01
- S083-T-build (positive): GIVEN Exact candidate on existing branch; WHEN Build backend once; execute non-provider CustomerAudience tests and guards; THEN Successful build, discovered validators, no new architecture failures. Forbidden: No baseline edits. Oracle: Raw build/test logs and diff. Grade: BUILD.

### S083-02
- S083-T-migration (positive): GIVEN Both verified existing DEV DBs and backup; WHEN Run model parity, normal/idempotent SQL, explicit runner status/plan/apply/status; THEN Both CustomerAudience migrations applied; six owned tables; zero pending. Forbidden: No unrelated migration or startup DDL. Oracle: Runner logs and independent catalog SQL. Grade: DEV_PROVIDER.
- S083-T-migration-refusal (negative): GIVEN Unknown DB or unrelated pending migration; WHEN Evaluate preflight; THEN Refuse apply and report exact blocker. Forbidden: No database write. Oracle: Preflight and plan logs. Grade: DEV_PROVIDER.

### S083-03
- S083-T-scale15k (boundary): GIVEN 15,000 synthetic admitted customers; WHEN Run Stage_confirm_and_replay_15000; THEN Exact stage and history, compact receipt; stage empty after commit. Forbidden: No browser IDs or unrelated writes. Oracle: TRX and independent SQL. Grade: DEV_PROVIDER.
- S083-T-scale500k (boundary): GIVEN 500,000 synthetic admitted customers; WHEN Run Stage_confirm_and_replay_500000; THEN Exact membership and versions; one admission stream and one stage reader at confirm. Forbidden: No per-customer confirm queries. Oracle: TRX, SQL command count, timings and peak memory. Grade: DEV_PROVIDER.

### S083-04
- S083-T-equivalence (positive): GIVEN Two isolated equivalent scopes; WHEN Run Four_actions_match_explicit_domain_path_and_preserve_history; THEN Exact same projected history and revisions across all four actions and no-ops. Forbidden: No loss of other groups; no duplicate current levels. Oracle: TRX and independent projections. Grade: DEV_PROVIDER.
- S083-T-uuid (boundary): GIVEN New history IDs; WHEN Inspect persisted IDs; THEN UUID version 7 and RFC variant; uniqueness. Forbidden: No alternate ID format. Oracle: Independent SQL. Grade: DEV_PROVIDER.

### S083-05
- S083-T-stale (negative): GIVEN Last customer version changed; WHEN Run Stale_last_revision_rejects_entire_confirmation_and_preserves_stage; THEN Conflict; only preexisting mutation remains; stage retained. Forbidden: No partial commit or receipt. Oracle: TRX, independent read. Grade: DEV_PROVIDER.
- S083-T-population (negative): GIVEN Last ID excluded or equal-count population changed; WHEN Confirm staged selection; THEN Conflict, no changes, stage retained. Forbidden: No unauthorized assignment. Oracle: TRX, independent read. Grade: DEV_PROVIDER.
- S083-T-target (negative): GIVEN Target revision changed or retired; WHEN Confirm original stage; THEN Typed rejection and unchanged membership. Forbidden: No receipt or partial mutation. Oracle: Provider test, SQL. Grade: DEV_PROVIDER.
- S083-T-interruption (negative): GIVEN Cancellation token or deadline crosses before transaction completion; WHEN Interrupt confirmation after write begins; THEN Full rollback. Forbidden: No partial membership or terminal success. Oracle: Provider test with controlled interruption, SQL. Grade: DEV_PROVIDER.

### S083-06
- S083-T-retry (positive): GIVEN Same key and exact intent after success; WHEN Replay prepare/confirm/cancel independently; THEN Stable original receipt or cancellation; no repeated mutation. Forbidden: No duplicate history. Oracle: TRX and independent SQL. Grade: DEV_PROVIDER.
- S083-T-changed-intent (negative): GIVEN Same operation key, different scope/actor/action/filter/target/hash/count; WHEN Attempt replay; THEN Typed missing/conflict; no other-owner disclosure. Forbidden: No new state or receipt. Oracle: Provider tests and SQL. Grade: DEV_PROVIDER.
- S083-T-races (boundary): GIVEN Separate contexts race confirm/cancel or same-key confirm; WHEN Run concurrency cases; THEN Exactly one terminal transition; losing confirm can replay same receipt after conflict. Forbidden: No double mutation. Oracle: TRX, independent state and history. Grade: DEV_PROVIDER.

### S083-07
- S083-T-expiry (boundary): GIVEN 401 staged rows at exact deadline; WHEN Run Cancel_replay_and_expiry_cleanup_preserve_other_scope_and_receipt; THEN 200/200/1 deletes, terminal expiry, repeated empty pass, other scope untouched. Forbidden: No receipt/real membership deletion. Oracle: TRX and SQL. Grade: DEV_PROVIDER.

### S083-08
- S083-T-authority (positive): GIVEN Platform, admin-seller, seller authenticated fixture; WHEN Exercise actual module route handlers in private Host/TestServer through canonical pipeline; THEN Correct bound scope and allowed operations. Forbidden: No forged context. Oracle: HTTP captures and actual grant assertions. Grade: PRIVATE_HTTP.
- S083-T-denial (negative): GIVEN Missing/revoked/scoped grants, authority unavailable, cross-owner body/route spoof; WHEN Exercise same routes; THEN 403/404/503 as applicable before dispatch. Forbidden: No bypass, new grant or mutation. Oracle: HTTP captures and independent SQL. Grade: PRIVATE_HTTP.
- S083-T-disabled (boundary): GIVEN Existing Host without activation; WHEN Inspect routes and runtime; THEN Public audience routes remain unmapped. Forbidden: No public activation. Oracle: Host inventory and HTTP. Grade: DEV_HOST.

### S083-09
- S083-T-regression (positive): GIVEN Existing S01–S07 and shared helpers; WHEN Run focused Promotion, Order, BuildingBlocks, grid/customer-targeting suites; THEN Prior behavior preserved; baseline debt identified. Forbidden: No repeated implementation or baseline weakening. Oracle: Raw TRX and npm logs. Grade: BUILD.

### S083-10
- S083-T-locale (boundary): GIVEN Registry-backed configured locales and fallback; WHEN Exercise error presentation and existing RTL/LTR paths; THEN Central locale authority unchanged; no local FA/EN switch. Forbidden: No fake locale proof. Oracle: Resource/registry tests and source audit. Grade: DEV_HOST.

### S083-11
- S083-T-worker (positive): GIVEN Verified active poll target with staged expired residue; WHEN Exercise private worker path using actual scoped DI; THEN Only owned tenant rows cleaned, <=2000 per pass, <=20 passes per round, preserves receipts. Forbidden: No other DB access or public route. Oracle: Provider/DI logs and independent counts. Grade: DEV_PROVIDER.
- S083-T-worker-disabled (negative): GIVEN Missing enable flag or invalid context; WHEN Start composition / exercise maintenance scope; THEN No registration by default; rejected wrong tenant/connection. Forbidden: No background writes. Oracle: DI and scope tests. Grade: BUILD.
- S083-T-fairness (boundary): GIVEN Busy backlog and multiple due/residue operations; WHEN Measure bounded rounds, cancellation, failure isolation; THEN Progress without fixed 5s sleep on saturated rounds; idle delay retained. Forbidden: No starvation in finite fixture or unbounded transaction. Oracle: Provider timing and logs. Grade: DEV_PROVIDER.

### S083-12
- S083-T-closure (positive): GIVEN All mandatory cases attempted; WHEN Clean fixture and collect immutable evidence; THEN Exact SHA, raw results, per-ID outcome, no residual fixtures, push and stop. Forbidden: No self-approval or next task. Oracle: Independent reread, manifest and push. Grade: DEV_PROVIDER.

## Execution

Read AGENTS.md, DEV-HOST-TEST-POLICY, S08-SELECTION-REUSE-AUDIT, S08-CUSTOMER-AUDIENCE-ACTIVATION, S08.3-MAINTENANCE-RECOVERY, ARCHITECT-DELIVERY-METHOD and ARCHITECT-QUALITY-GATE. Fast-forward exact branch; no new branch/port/DB, no Docker rebuild. Verify candidate, existing DEV target identities and restorable backups before changes. Only existing tooba_alpha and tooba_marketplace, one managed Host :5088, Next :3000. Build once, reuse artifacts with --no-build where possible. Run CustomerAudience project and opt-in provider cases for both editions with confirmed existing provider variables, never print credentials. Build Host and MigrationRunner; canonical runner explicit target status/plan before apply; stop affected migration if unrelated pending modules. Never edit an applied migration or weaken parity tests. Report actual real Order populations separately from synthetic 15k/500k evidence. Measure preview/stage/confirm/reread, SQL query counts and peak memory; compare prior Promotion-only measurements as context, not identical workload or invented threshold. Use controlled test-only lifetime (e.g. 3600s) and restore settings; no production default or public activation. Keep worker disabled except isolated authorized evidence; scope fixtures and remove only test-owned data; preserve receipts outside fixtures. Execute existing relevant architecture gates, all eight AQ checks with proof; report unrelated debt separately. One preflight, one consolidated connected matrix, only protocol-permitted narrow mechanical/test-harness corrections with separate evidence commit, at most one final rerun. Architect owns semantic fixes. Collect actual elapsed times, commands, TRX, SQL/HTTP logs, evidence hashes, manifest and checker negative self-tests; record PASS/FAIL/NOT_RUN for each immutable issued ID. No unexecuted proof labeled PASS.

Exit READY_FOR_ARCHITECT_REVIEW only with mandatory evidence complete; otherwise scoped BLOCKED_PREFLIGHT, BLOCKED_IMPLEMENTATION or BLOCKED_EVIDENCE. Do not self-approve or start S08.4. Return candidate/source/evidence SHA and verified push, architecture and test results, blockers and cleanup status. Independent architect review and machine gate required before acceptance.

Pre-issue caveat: this is a prepared task and matrix, not an approved formal dispatch. Worker identity/model, exact protocol manifest schema and task hash/gate validation still require completion; do not execute from this draft as a formal task. No runtime proof has been collected.

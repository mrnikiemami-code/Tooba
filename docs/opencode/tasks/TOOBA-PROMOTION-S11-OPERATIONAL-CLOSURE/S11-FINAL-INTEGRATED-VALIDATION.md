# S11 Final Integrated Validation Evidence

- Task: `S11 — Final Integrated Validation`
- Branch: `opencode/iso-agents-002`
- Expected / fetched base candidate SHA: `787d84a3bc79e55250817010b62c82020131de30`
- Validation changes are committed on top of that candidate on the same branch.
- Scope: Promotion only. No S12 work started.

## 1. Git and SHA verification

Commands (through the orchestration lane, with fenced `integrate` reserved for the final commit/push):

```text
git fetch origin
git merge --ff-only origin/opencode/iso-agents-002
git rev-parse HEAD
```

Result: fast-forward `837b03a6c..787d84a3b`, `HEAD` matched the expected SHA
`787d84a3bc79e55250817010b62c82020131de30` before validation changes.

The remote handoff commit `6874ee50cf04a2c7c9b9d2fe67f7832c4dc6559b`
(`docs(promotion): publish integrated S11 validation handoff for Claude`) was fetched after the
validation run. It adds only `VALIDATE-INTEGRATED-PROMOTION.md`, leaving the tested Promotion
source tree unchanged; the validation commit was replayed on top of it for remote parity.

## 2. Mechanical and test changes in this validation pass

- `src/frontend/app/admin/promotions/design-preview/preview-funding-plans.mount.test.tsx`:
  updated the stale test-only HTML select interaction to the approved `SearchableSelect`
  trigger/option click flow. The legacy design-preview duplicate component is unchanged.
- `src/frontend/app/admin/promotions/design-preview/preview-request-identity.mount.test.tsx` (new):
  mounted R1 negatives for explicit null operational transport (zero ambient fetch), immediate
  invalidation of old same-key ready scope/price state on request change, ignoring stale in-flight
  responses from the previous request, seller-lane routes/ownership, and captured-request
  forwarding for scoped price reads.
- `src/frontend/features/admin-promotions/operational/f08-fixture-isolation.test.ts`:
  added R1 tests proving explicit null operational transport never invokes ambient admin fetch in
  the gift selection adapter or participation roster query, and seller-lane gift selection uses
  only `/v1/seller/offers/query` with the captured request.
- `src/frontend/features/admin-promotions/api/campaign-reference-admission.test.ts`:
  added ambient-fetch spy assertions to the existing F04 explicit-restriction/missing-transport test.
- `src/frontend/features/admin-promotions/index.ts`:
  exported the existing `PromotionReferenceRequest` type through the approved public feature
  boundary so the new mounted test does not deep-import `api/`. This was required to remove a new
  `FE-BOUNDARY` violation caught during the first architecture-guard run.
- No guard files or baselines were modified, weakened, or suppressed.

## 3. TypeScript typecheck

```text
node src/frontend/node_modules/typescript/bin/tsc --noEmit -p src/frontend/tsconfig.json
```

Result: exit code 0, no diagnostics, final run after all test/index changes.

## 4. Backend Promotion tests

```text
dotnet test src/backend/Modules/Promotion/Tooba.Promotion.Tests/Tooba.Promotion.Tests.csproj --nologo
```

Result: exit code 0.

```text
Passed!  - Failed:     0, Passed:   194, Skipped:     7, Total:   201, Duration: 1 s - Tooba.Promotion.Tests.dll (net8.0)
```

The 7 skipped tests are the existing DB-gated `CampaignCustomerProviderTests` (not failures; not
silently reported as PASS):

- `All_matching_rollback_and_concurrent_retry_preserve_exact_membership`
- `Workspace_rolls_back_customer_selection_rule_and_contract_after_downstream_fault`
- `Fifteen_thousand_selected_are_staged_paged_and_committed`
- `Large_sparse_selection_uses_one_promotion_reader_and_bounded_admission`
- `Tree_delta_replay_scope_confirm_cancel_and_independent_reread`
- `First_typed_save_persists_market_and_conflicting_market_cannot_replace_it`
- `Five_hundred_thousand_selected_are_staged_paged_and_committed`

The suite includes the F01/F02 campaign contract/workspace behavior tests and the committed F07
`ItemScopeCommittedReferenceTests`.

## 5. Frontend Promotion validation groups

Runner: `node .tmp-dev-dual-edition/run-promotion-validation.mjs` (local scratch runner, not
committed). Machine-readable actual summary is recorded in
`S11-FINAL-FRONTEND-VALIDATION.json`.

| Group | Files | Tests | Pass | Fail | Skip | Test duration | Group elapsed | Exit |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| promotion-features-pure | 32 | 171 | 171 | 0 | 0 | 589.9723 ms | 632 ms | 0 |
| promotion-design-preview-pure | 31 | 270 | 270 | 0 | 0 | 744.5298 ms | 783 ms | 0 |
| vendor-panel-seller | 3 | 18 | 18 | 0 | 0 | 123.3778 ms | 162 ms | 0 |
| promotion-i18n-related | 12 | 53 | 53 | 0 | 0 | 229.5786 ms | 267 ms | 0 |
| supporting-design-system | 3 | 18 | 18 | 0 | 0 | 102.0781 ms | 139 ms | 0 |
| promotion-design-preview-mounts | 5 | 21 | 21 | 0 | 0 | 5483.7817 ms | 5589 ms | 0 |
| **Total** | **86** | **551** | **551** | **0** | **0** | — | **7572 ms** | **0** |

- Pure tests use `node --experimental-strip-types --test`; mount tests use
  `tsx --tsconfig tsconfig.mount-tests.json --test` with `cwd=src/frontend`.
- `promotion-i18n-related` includes all three files in `test:promotion-i18n`:
  `registry-locale-model.test.ts`, `promotion-economic-messages.test.ts`, and
  `promotion-limits-form-messages.test.ts`.
- The mount group includes the new `preview-request-identity.mount.test.tsx` and the mechanically
  updated `preview-funding-plans.mount.test.tsx`.
- Final totals after the boundary-import fix: **PASS 551 / FAIL 0 / SKIP 0**.

## 6. Live DEV validation (Marketplace, rebuilt from final source)

Environment: existing local DEV Docker Postgres `postgres-db`, canonical
`scripts/dev/switch-edition.ps1`, Marketplace database `tooba_marketplace`; PostgreSQL system id
`7644592530349551654`, Marketplace OID `180368`.

Canonical lifecycle commands (exit code 0 for each):

```text
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/dev/switch-edition.ps1 -Action Stop
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/dev/switch-edition.ps1 -Action Prepare -Edition Marketplace
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/dev/switch-edition.ps1 -Action Switch -Edition Marketplace -NoBrowser
```

Prepare record:

- Host build succeeded (`Tooba.Host.csproj`) and MigrationRunner build succeeded.
- Host SHA-256: `585D0F29223F9C9028152A1CD15F0810ED5F464823AA558A61F1D4AE432B5A95`
- Runner SHA-256: `55FB74DB7A2CF6C4EA739B08455DCE0512B35A2F9BCE2CE9145798EBDC0E670A`
- Backups created under ignored `.tmp-dev-dual-edition/` (not committed):
  - `tooba_alpha-9c8403f47f0848e08f1191edd55be3dc.dump`
    SHA-256 `AAC8C1200D038291F5D63E78DBE5727873CCBCA6C124E5D3466ADF7F557BBD7D`
  - `tooba_marketplace-b4228f29cc8542368ef9e9fa5f080eba.dump`
    SHA-256 `394628A2B9C8EFE6F4F2307355A29F9F10A557C9323B8E993B1C3A3F3F2F0AD3`
- Migration Apply and Status succeeded for both `tooba_alpha` (SingleStore) and
  `tooba_marketplace` (Marketplace), all modules `succeeded: true` with empty
  `pendingMigrations`; Promotion current migration is
  `20261225010000_PromotionConditionSetAdoptionIdentity`.
- Managed Host started: runId `71f19a0dfca243b5b674dff9a263e13b`, wrapper pid 26636, Host pid
  15892, host SHA matching the prepared binary above.
- A temporary Next dev server was started only to satisfy `switch-edition.ps1` readiness checks
  (`/fa` 200) and was stopped (by its session-started process tree) before the Fast Build.

Live proof command:

```text
node .tmp-dev-dual-edition/f01-f02-proof.mjs
```

Result: exit code 0.

- Proof run ID: `my2dwroy`; base `http://127.0.0.1:5088`
- Started `2026-12-25T02:41:45.778Z`; finished `2026-12-25T02:41:53.382Z`
  (7.604 s)
- **Total 123 / Passed 123 / Failed 0 / Skipped 0**
- Created records (DEV): seller A campaign
  `40b6ad24-030f-496c-a9d1-6879492585f4`, platform campaign
  `4273dd5a-64aa-46ce-8162-622e5cb02cb7`, rollback workspace campaign
  `e9ddd179-9bae-45d2-ab31-d44361cdd900`, seller B workspace campaign
  `5479f53e-0752-44dd-8955-1d9286717937`.
- Per-check actual ledger: `S11-FINAL-DEV-PROOF-LEDGER.json`.

Coverage evidenced in the live DEV run:

- Atomic workspace save rollback and valid save with independent HTTP and DB readback
  (`campaign` revision/name intact, zero partial contract/rule/tree rows on rollback; one
  tree/rule/revision on valid save).
- Stale contract/workspace saves rejected with `409 revision_conflict` and no mutation;
  wrong-opened-revision saves rejected.
- Versioning: confirm transitions the draft to confirmed revision 1, creating a new version
  produces revision 2 draft, prior approved revision 1 is preserved as superseded with its
  confirmation transition recorded in the DB.
- Seller separation: seller B cannot read/write seller A campaign routes (404
  `promotion.missing`); seller A cannot read/write seller B routes; actor/header spoofing rejected
  with 403 `seller.authorization.denied`; list results are owner-scoped.
- Seller lifecycle authority: seller A confirm transition succeeds (200 confirmed revision 1);
  seller B transition on A is rejected 404; admin-seller and platform item routes isolate
  seller-owned campaigns.
- Replay/cache isolation: same `creationId` same payload is idempotent 201, different payload is
  409, and other owners cannot replay another owner's creation.

## 7. Architecture guards

Command (working directory `src/frontend`):

```text
node --experimental-strip-types --test \
  lib/architecture/frontend-source-size.guard.test.ts \
  lib/architecture/frontend-import-boundary.guard.test.ts \
  lib/architecture/frontend-flat-folder.guard.test.ts \
  lib/architecture/frontend-feature-boundary.guard.test.ts \
  lib/architecture/frontend-test-discovery.guard.test.ts \
  lib/architecture/seo-rendering.guard.test.ts
```

Result: exit code 1 because of the three known pre-existing out-of-scope legacy failures only.

```text
ℹ tests 11
ℹ suites 0
ℹ pass 8
ℹ fail 3
ℹ cancelled 0
ℹ skipped 0
ℹ todo 0
ℹ duration_ms 198.4625
```

- PASS (8): `FE-BOUNDARY`, `FE-BOUNDARY-001`, architecture guard files / package wiring,
  canonical test discovery, storefront critical-suite wiring, and all three `FE-SEO-001`
  characterization checks.
- FAIL (3), matching the baseline debt recorded in
  `ARCHITECT-S11-GUARD-SCOPE-REVIEW.md`, with no Promotion path and no new violation:
  - `FE-FOLDER-001`: 23 pre-existing flat files under `src/frontend/app/admin/` (same 23
    baseline files).
  - `FE-FOLDER-002`: 9 pre-existing exports on `src/frontend/app/admin/admin-api.ts` (same 9
    baseline names).
  - `FE-SIZE`: 15 pre-existing oversized files/growth entries (same 15 baseline files, e.g.
    `admin-api.ts 1399 > baseline 1002`, `admin-order-operational-delivery.mount.test.ts 4276 > 800`,
    `StoryManagementScreen.tsx 3541 > 800`).
- Full sanitized candidate output is recorded in `S11-FINAL-ARCHITECTURE-GUARDS.txt`.
- The first candidate guard run transiently reported one new `FE-BOUNDARY` violation from the new
  mounted test deep-importing `features/admin-promotions/api/condition-reference-api.ts`. It was
  fixed mechanically by exporting the type through `features/admin-promotions/index.ts`; the
  final run above has zero new violations. No legacy failure was fixed.

## 8. Fast Build (run once, after all other validation)

Command:

```text
node scripts/orchestration/tooba-orch.mjs lane --resources res:node -- node src/frontend/node_modules/next/dist/bin/next build src/frontend
```

Result: exit code 0, Next.js `15.5.23`.

- Started `2026-12-25T02:43:40.064Z`; finished `2026-12-25T02:45:15.643Z`
  (~95.6 s).
- `✓ Compiled successfully in 13.2s`
- `✓ Generating static pages (133/133)`
- `Finalizing page optimization` completed; route table emitted with shared First Load JS
  `103 kB`.
- Lint/type-check completed with warnings only (the existing warnings in unrelated admin files);
  no build failure.
- The build was invoked directly with the AGENTS.md Fast Build command; it does not trigger the
  `prebuild` npm hook, but the same three `test:promotion-i18n` test files were executed and
  passed in the `promotion-i18n-related` group above.

## 9. Graphify offline update

Command (offline, `GRAPHIFY_BACKEND=none` via local scratch wrapper, `res:graph`):

```text
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .tmp-dev-dual-edition/graphify-offline.ps1
```

Result: exit code 0; graph updated at final source state: **68,626 nodes, 267,728 edges,
1,014 communities** (`graphify-out/` is gitignored; not committed).

## 10. Observed validation totals and open items

Actual run counts (excluding TypeScript/build which are exit-code gates):

- Frontend tests: 551 PASS / 0 FAIL / 0 SKIP (7,572 ms runner elapsed)
- Backend Promotion tests: 194 PASS / 0 FAIL / 7 SKIP (1 s test duration)
- Architecture guards: 8 PASS / 3 FAIL (all three legacy out-of-scope) / 0 SKIP
- Live DEV proof checks: 123 PASS / 0 FAIL / 0 SKIP (7.604 s)
- Combined raw check count: **876 PASS / 3 FAIL / 7 SKIP**; all 3 FAIL are the pre-existing
  non-Promotion guard failures and there are no new guard violations.

Measured validation window from the first recorded frontend run (`2026-12-25T02:35:33Z`) to
Fast Build completion (`2026-12-25T02:45:15Z`): **~9 min 42 s**. Key measured components:
frontend runner 7.57 s, backend tests 1 s, architecture guards 0.24 s, DEV proof 7.60 s,
Fast Build ~95.58 s. TypeScript typecheck and DEV Prepare times were not separately timed beyond
their exit codes and build/prepare receipts.

Open / semantic / architectural items (reported, not silently resolved):

- The three architecture-guard failures above are pre-existing out-of-scope debt and were not
  modified per task instruction; whole-repo `npm run test:architecture` therefore remains exit 1
  and AQ-07 is not reported as PASS.
- F04–F09 remain source-integrated pending independent architect acceptance; the architect
  F04–F09 review lists open evidence items (F04 bundle/revision/reference/inventory/financial
  proof, F05 paged frozen roster/exclusion/historical terms, F06 aggregate/dynamic/tier/scoped/
  cap proof, F07 full materialization/paged summaries/500k proof, F09 broader localization
  evidence, and AQ gates not certified). This validation proves the executed Promotion tests,
  guards, build, and the live DEV F01/F02 checklist above, not independent F04–F09 acceptance.
- The 7 DB-gated backend tests remain SKIP in this run and are not claimed as PASS.
- Live DEV proof is HTTP/API + DB readback, not a browser-driven end-to-end UI session; mounted
  jsdom tests cover the request-identity/UI-adapter negatives.

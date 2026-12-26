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

---

## 11. Post-merge validation — 2026-12-26 (`S11-POST-MERGE-VALIDATION.md`)

This section is appended after the handoff task
`docs/opencode/tasks/TOOBA-PROMOTION-S11-OPERATIONAL-CLOSURE/S11-POST-MERGE-VALIDATION.md`.
All prior sections above are retained unchanged as historical evidence. Do not infer final S11
acceptance from this section; independent architect acceptance remains required.

### 11.1 SHA chain and commit separation

- Handoff base SHA: `662c0e1051161b4fb4d743200cbf29527e377c87`.
- Merge candidate: `e0e2752abd4b70756509b77d08604f5a66904fbc`; parents: worker
  `0609bcd2d246ae28c48062d771ed3b93accf33dc`, architect
  `4c0ffb04443a003389869995ceb9f4e4d67a651`.
- Owned post-merge source fixes are separate commits on `opencode/iso-agents-002`:
  - `2ea9869a63a965243665ae4a8b2004db9fc6f74b` — `fix(promotion): repair post-merge compile and snapshot parity`.
    Fixed typed validator calls/reference-row typing, aligned Promotion contract check constraints
    in the snapshot (`ck_ccr_description`, `ck_ccr_profile`), and repaired the parent-corrupted
    Pricing model snapshot required for Host/MigrationRunner compilation. The Pricing snapshot
    repair is an out-of-scope required dependency change (no product behavior); report separately.
  - `7c301b8867d76946a3134266420bfeb26b0712c1` — `fix(promotion): repair post-merge validation suites`.
    Promotion code-style resolver exceptions; route dispatch count updated to the merged 23
    commercial-campaign routes (Platform owner 9, AdminSeller owner 9, seller 5); Catalog labels
    preserved on unavailable reference rows; exact scoped-price scale/amount fixture; benefit key
    count 42; strip-only-incompatible parameter properties avoided.
  - `f9cdf70cce3a7f193a0e32e2004953b1a042ceff` — `fix(promotion): validate incomplete participation query parameters`.
    Two endpoint files only (`CommercialCampaignEndpoints.cs`, `SellerParticipationEndpoints.cs`;
    7 insertions, 6 deletions). Omitted seller scope-member and roster revision parameters now bind
    as nullable and flow to existing validators returning `promotion.campaign.validation` instead
    of minimal-API binding failures (`500 platform.unexpected`). Host was rebuilt/restarted with
    these edits; live requests missing `termsFingerprint`, missing `selectionSetId`, and roster
    without `revision` now return 4xx `campaign.validation`.
- Tested/frozen source tree content is committed as `f9cdf70cce3a7f193a0e32e2004953b1a042ceff`.
  Backend unit test runs recorded below occurred at `7c301b886` before the final endpoint
  parameter-binding fix; the fix was compiled by Host Prepare and verified by live HTTP and the
  final frontend typecheck/Fast Build. This evidence document is a separate commit on top of
  `f9cdf70c`; its SHA and remote parity are returned in the completion handoff.
- Parent diffs for `CampaignContractStore.cs`, `CampaignGiftValuationTests.cs`,
  `campaign-contract-api.ts`, and `preview-contract-mapper.ts` were inspected and reconciled:
  exact revision reads, monetary string handling, immutable shares, step validation, and benefit
  funding overrides agree; the rejection code versus actual quantity-policy path and negative
  assertions remain meaningful.

### 11.2 Compile and focused tests

All commands were run through the fenced lane
`node scripts/orchestration/tooba-orch.mjs lane --resources res:read,res:node[,res:dotnet] -- <argv...>`.
Recorded raw evidence is under `.tmp-dev-dual-edition/validation-20261226-post-merge/`.

| Check | Command / scope | Result | Exit | Elapsed |
| --- | --- | --- | --- | --- |
| Frontend typecheck (AGENTS noEmit) | `node src/frontend/node_modules/typescript/bin/tsc --noEmit -p src/frontend/tsconfig.json` | PASS, no diagnostics | 0 | 4,249 ms |
| Promotion tests (final post-fix) | `dotnet test src/backend/Modules/Promotion/Tooba.Promotion.Tests/Tooba.Promotion.Tests.csproj --nologo` | PASS: 245 passed, 0 failed, 8 skipped, 253 total | 0 | 10,101 ms |
| Pricing changed tests | changed test scope | PASS: 18 passed, 0 failed, 0 skipped | 0 | 9,610 ms |
| Offer changed tests | changed test scope | PASS: 5 passed, 0 failed, 0 skipped | 0 | 12,517 ms |
| Host changed tests | changed test scope | PASS: 11 passed, 0 failed, 0 skipped | 0 | 103,607 ms |
| F07 named 500k authored-letter test | `dotnet test ... --filter FullyQualifiedName=Tooba.Promotion.Tests.Behavior.CampaignCustomerProviderTests.F07_half_million_authored_members_return_only_exact_seller_letter_pages` (DEV opt-in) | PASS: 1 passed, 0 failed | 0 | 11,394 ms |
| Frontend focused pure | `node --experimental-strip-types --test <15 promotion test files>` (cwd `src/frontend`) | PASS: 103 passed, 0 failed, 0 skipped | 0 | 399 ms |
| Frontend focused mount | `node node_modules/tsx/dist/cli.mjs --tsconfig tsconfig.mount-tests.json --test app/admin/promotions/design-preview/preview-request-identity.mount.test.tsx` (cwd `src/frontend`) | PASS: 5 passed, 0 failed, 0 skipped | 0 | 5,113 ms |

- The initial Promotion run exposed 2 failures; they were repaired in `7c301b886` and were not
  suppressed. The final run is 245/0/8/253 above.
- The 8 skipped backend tests are the DB-gated `CampaignCustomerProviderTests` cases:
  `All_matching_rollback_and_concurrent_retry_preserve_exact_membership`,
  `Workspace_rolls_back_customer_selection_rule_and_contract_after_downstream_fault`,
  `Fifteen_thousand_selected_are_staged_paged_and_committed`,
  `F07_half_million_authored_members_return_only_exact_seller_letter_pages` (default gate off;
  run explicitly above and PASSED),
  `Large_sparse_selection_uses_one_promotion_reader_and_bounded_admission`,
  `Tree_delta_replay_scope_confirm_cancel_and_independent_reread`,
  `First_typed_save_persists_market_and_conflicting_market_cannot_replace_it`, and
  `Five_hundred_thousand_selected_are_staged_paged_and_committed`. These are **SKIP**, not PASS.
- The earlier candidate evidence in `.tmp-dev-dual-edition/validation-20261225/` remains valid
  prior evidence; its `frontend-promotion-summary.json` records 592 passed/0 failed across the
  six candidate groups (the §10 figure of 551 was the earlier run). The post-merge focused rerun
  after source freeze is 103 pure + 5 mount = 108 passed/0 failed.
- Changed test files absent from older receipts were included in the focused pass.

### 11.3 Schema and migrations

- Both DEV databases (`tooba_marketplace`, `tooba_alpha`) have the same applied forward migration
  history (`provider-test-residual.json`, checked `2026-12-26T01:39:29.240Z`):
  - Promotion (`promotion.__ef_migrations_history`): latest
    `20261226012000_PromotionTypedBundleScope`, preceded by
    `20261226011000_PromotionTypedScopedPriceTargets` and
    `20261225235900_PromotionGiftCommitmentCurrencyScale`; through the required
    `20261226012000` target.
  - Pricing (`pricing.__ef_migrations_history`): latest
    `20261226010000_PricingAuthoredBundleBasePrices`, preceded by
    `20261128120000_OfferPriceRetirementFact` and `20261126170000_R10PriceChangeFacts`.
- Snapshot parity: EF `has-pending-model-changes` (EF CLI 9.0.16) reported no pending model
  changes for Promotion and Pricing after `2ea9869a6`.
- Data/model review: one complete mapping per entity, currency scale, six-place quantities,
  typed Offer/bundle targets, consent immutability, and historical rows were verified in the
  DEV schema. Historical gift commitments: 13 retained with 0 `currency_decimal_places`;
  `ck_gift_commitments_currency_scale` present with `convalidated=f`; 55 historical condition
  nodes retained; consent snapshots 2 / consent members 28; 0 set-price targets.
- Only forward DEV migrations were applied through the canonical DEV Prepare flow; no reset,
  no duplicate/edited migration history, and no unrelated migration changes. Blocked migration
  cases remain marked rather than forced.

### 11.4 Live DEV HTTP + independent DB readback

Environment: `http://127.0.0.1:5088`, edition Marketplace, database `tooba_marketplace`,
prepared `2026-12-26T04:54:30+03:30`, systemId `7644592530349551654`, marketplaceOid `180368`,
managed Host runId `100e4cc53a9645c58fbde4e3c5dd290d`, hostSha
`CDC6BFC63D1C1EF00A44265B87B4EE0797EF3CD7A77D6071DD1A90E4BAC57B2E`, runnerSha
`F8C04866951DD9881817CAC0F4169361FC58114904B0DA72946DA414E8B3E2F6`; backups
`tooba_alpha-7a286755c79b47efacbb2bf438addc36.dump` and
`tooba_marketplace-af0da91957e54514a744fe390556423a.dump` were prepared before migration/apply.
All checks below used live save → independent GET → DB readback → confirm → successor flows with
no operational fixture fallback; GUIDs and exact amounts are sanitized identifiers only.

| Suite | Checks | Elapsed | Key sanitized results |
| --- | --- | --- | --- |
| Fixtures | 14/14 PASS | 16,040 ms | 40 published products, bundle price DB fixture, zero-stock bundle fixture |
| Product quantities | 34/34 PASS | 10,250 ms | quantities 1 and 40 accepted/read back; 41 rejected `400 campaign.validation` atomic; duplicate rejected `400 campaign.validation` atomic; stale revision `409 promotion.authoring.revision_conflict` atomic; stale scope `400 campaign.validation` atomic; withdraw 200 |
| Nested price AND/OR/NOT | 33/33 PASS | 5,500 ms | S1 3 products/3 offers/2 sellers; S2 4/5/2; missing-facts scope 1/1/1; 4 invalid initial; 16 stored checks; 3 DB checks; 1 GET; 2 invalid; no widening on missing facts |
| Scoped mixed matrix | 157/157 PASS | 73,748 ms | offer 1 confirmed (successor rev 2); offer 60 targets/17 sellers confirmed; mixed 1 confirmed (successor rev 2) with exact typed offer target (`special_price_minor 100000`) and typed bundle target (`bundle_id 9232df6d…`, rev 1, `special_price_minor 2500000`); mixed 60 targets/16 sellers confirmed; 61/outside/short/duplicate rejected `400 campaign.validation` atomic; stale binding `400 promotion.campaign.confirm_rejected` atomic; 11 mixed negatives `400 campaign.validation`; legacy bundle-only path cannot bypass (`promotion.campaign.confirm_rejected`; legacy items/zero/third/rev2 `campaign.validation`; unpriced `promotion.benefit_selection.invalid`); foreign offer/bundle/mixed ownership rejected `campaign.validation`; caps money `400000`, quantity `2.500001` dp6, zero `0.000000`, absent `null`; 7 cap negatives `campaign.validation` + 1 `promotion.campaign.confirm_rejected`; gift offer commitment quantity `2.500000`, unit `500000`, total `1250000`, `currency_decimal_places 0`; gift bundle commitment quantity `1.000000`, total `500000`; gift negatives 4 `confirm_rejected` + bundle fractional 1.5/0.5 `campaign.validation`; 10 cleanup actions |
| F04/F05 integration | 182/182 PASS | 33,989 ms | selected reference, supplier, correct funding, bundle/choice/tier stock semantics, frozen amounts/shares after price change (probe price `500000.0000` restored Active in 1 attempt; `frozenDuringEqual/frozenAfterEqual true`), seller letter complete terms, one authorized response/exclusion with independent reread, stale/expired/incomplete/foreign rejection, successor leaves commitments/consent immutable, actor switch, no operational fixture fallback; final cleanup: all six campaign families latest lifecycle `withdrawn` with `withdrawn_at` set |

Post-merge live total: **420/420 PASS / 0 FAIL / 0 SKIP** across the five suites above.

### 11.5 F07

- Named 500k authored-letter provider test was rerun once against `tooba_marketplace` with
  `TOOBA_CUSTOMER_PROVIDER_OPT_IN=CONFIRMED_DEV`: **PASS** (1 passed, exit 0, 11,394 ms; test
  duration 6 s). Evidence: 500,000 members, zero inline IDs, 279 ms summary; `summaryUtf8Bytes`
  2,489; first/last 20-row pages and negatives 1,428 ms; same page number equal; 230 read-path
  queries total, 23 member commands, 0 unbounded member commands; memory elapsed 1,707 ms,
  allocated 7,409,000 bytes, working set 138,452,992 → 140,668,928 bytes, managed heap
  11,779,320 → 12,346,416 bytes.
- Earlier valid F07 measurements in `.tmp-dev-dual-edition/validation-20261225/` were reused
  rather than replaying the full suite: `f07-backend-result.json` (13 passed including the named
  500k case in 22,825 ms) and `f07-residual-dynamic-proof-result.json` (24/24 checks against
  503 active offers/26 candidate pages/502 shared sellers; explicitly not 500k dynamic
  eligibility).
- **500k dynamic eligibility is BLOCKED** without an authorized fixture; it is not claimed as
  PASS. Provider-test residual campaigns after the run: **0** (`provider-test-residual.json`).
- No blanket 123-check replay and no repeated browser suite were run, per task constraints.

### 11.6 Architecture guards and AQ-01..08

- Frontend architecture guards (`src/frontend`, command in
  `architecture-guards-post-merge.json`): exit 1; **11 tests: 8 PASS / 3 FAIL** in 298 ms
  (`duration_ms 258.27`). All 3 failures are legacy/pre-existing baseline debt; no guard or
  baseline was modified:
  - `FE-FOLDER-001`: 23 flat admin files (`23 !== 0`), matching prior baseline 23 — **unchanged**.
  - `FE-FOLDER-002`: 9 `admin-api` exports (`9 !== 0`), matching prior baseline 9 — **unchanged**.
  - `FE-SIZE`: **16 entries**, compared with 15 in the prior candidate log — **delta +1**.
    The additional entry is `NEW_OVERSIZED_FILE src/frontend/app/vendor-panel/seller-participation-api.ts: 811 > 800`.
    The file is unchanged since handoff base `662c0e105` and was not touched by post-merge
    fixes; it is pre-existing S11 merged-source baseline debt, not a new violation from these
    commits. The other 15 entries are the prior baseline: `OVERSIZED_GROWTH` on `admin-api.ts`
    (1399 > baseline 1002), `admin-order-items-shipping-panel.tsx` (1210 > 884),
    `storefront-shipping.tsx` (1427 > 945), `AppDataGrid.tsx` (1096 > 1086), plus 11 prior
    `NEW_OVERSIZED_FILE` entries. Report honestly: whole-repo architecture guard exit 1; AQ-07
    is not PASS repo-wide.
  - Passing: FE-BOUNDARY, FE-BOUNDARY-001, guard-files/package wiring, canonical test discovery,
    critical storefront suite wiring, and 3 FE-SEO-001 checks.
- Host architecture boundary tests (`Tooba.Host.Tests.ArchitectureBoundaryTests`): exit 0,
  **8 PASS / 0 FAIL** in 57,494 ms, covering all eight Host guards.
- AQ-01..08 for the owned post-merge changes:
  - **AQ-01**: PASS — no new visible strings, locale keys, digits, dates, or currency formatting;
    the endpoint fix reuses existing error codes/contracts.
  - **AQ-02**: PASS — Promotion module owns the behavior; Domain/Application orchestration is
    unchanged; endpoints remain thin parameter routing to existing queries/validators.
  - **AQ-03**: PASS (unchanged) — routes compose existing feature behavior; no new route or
    transport adapter introduced.
  - **AQ-04**: PASS — existing `Endpoints -> ISender -> handler -> port -> Infrastructure` chain
    and DI wiring are used; Host composition tests pass.
  - **AQ-05**: PASS — existing queries, validators, error codes, contracts, and policies reused;
    no new shared UI or contract abstraction added.
  - **AQ-06**: PASS — capability-first paths and namespaces align; no cross-feature deep
    imports; no empty folders introduced.
  - **AQ-07**: PASS for the owned diff (2 files, 7 insertions, 6 deletions, within cohesion;
    no artificial splitting). Whole-repo guard status remains FAIL with the legacy 23/9/15
    baseline plus the pre-existing 16th FE-SIZE entry above; do not report repo-wide PASS.
  - **AQ-08**: PASS — no foreign module access or Host business behavior added; Host
    ArchitectureBoundaryTests 8/8 and FE boundary guards pass.

### 11.7 Fast Build (single integrated build after source freeze)

Command (fenced lane): `node src/frontend/node_modules/next/dist/bin/next build src/frontend`.
Result: **PASS**, exit 0, started `2026-12-26T01:37:46.710Z`, elapsed **52,647 ms** (52.6 s).
Log evidence: `✓ Compiled successfully in 14.8s`, `✓ Generating static pages (133/133)`,
route line `├ ƒ /admin/promotions/campaigns 307 B 1.24 MB` (the `/fa`-prefixed user route
`/fa/admin/promotions/campaigns` maps to this app route), middleware 34.9 kB, First Load JS
shared 103 kB. Stderr contained only the existing Next pages-directory warning. The scratch
`fast-build.json` has `routeFound:false` only because its regex looked for the literal `/fa/`
prefix; the build log confirms the route line. No full-solution build was run.

### 11.8 Cleanup and residual state

Cleanup used only supported procedures (`s11-cleanup-run.mjs`, elapsed 4,412 ms; started
`2026-12-26T01:33:14.748Z`), with no direct DB deletes or destructive shortcuts:

- Campaigns: 93 S11 campaigns considered; 73 already closed; 20 withdraw transitions attempted,
  all 200. Final lifecycle: 64 `withdrawn` + 29 revision-less drafts (`(no revision)`);
  `nonWithdrawnWithRevision: []`.
- Bundle prices: 2 retire attempts, both 200; rows remain with `retired_at` set (known bundle
  price `7b0709af…` at `2026-12-26T01:33:16.038727+00:00`; zero-stock bundle price `59b3fcb5…`
  at `2026-12-26T01:33:16.10207+00:00`).
- Offers: 43 delete attempts; 1 disposable seller-B offer (`b42f9e04-b3a1-a3f1-face-e9238c2b8ad3`)
  returned 200; 42 returned 409 `offer.delete.protected` and remain Active (39 seller-A priced
  products + probe offer + 2 seller-B priced offers).
- Products: 40 admin DELETE attempts returned `workspace.product.delete.referenced` (HTTP 409;
  product archived); DB readback shows 40 `Archived`, with all 40 recent products accounted for.
  The cleanup script's raw summary omits the numeric status key and reports `productDeleteOk: 0`.
- Residuals intentionally retained (no supported delete API): 22 gift commitments; 192 pending
  non-current participation requests in scope; probe price `01a2af67-0af0-7000-ad96-96ee58dc27d8`
  restored `"500000.0000"` IRR `Active` `Base`; 2 retired bundle price rows; 1 recent bundle
  revision (`ed0aadcf-cf51-4ce7-91b2-a3c43d041abe` rev 1 `fixed_all_of` seller A); 42 Active
  protected offers; 40 Archived products; 29 revision-less draft campaigns.
- Provider-test residual campaigns: 0. The temporary Next dev server on port 3000 was stopped
  before the final build (`s11-stop-temp-dev.mjs`, listener list `[]`). The managed DEV Host on
  `127.0.0.1:5088` prepared for validation remains available; cleanup did not modify its data
  outside the supported API calls above.

### 11.9 Status summary and remaining blockers

| Area | Status |
| --- | --- |
| Frontend typecheck / focused FE tests | PASS |
| Backend Promotion + changed Pricing/Offer/Host tests | PASS (Promotion 245/0/8/253; changed suites green) |
| Schema/migrations/snapshot parity/historical rows | PASS |
| Live DEV fixtures + quantities + nested price + matrix + F04/F05 | PASS (420/420) |
| F07 named 500k authored-letter provider test | PASS (1 rerun) |
| Earlier F07 backend/residual evidence reused | PASS as earlier evidence; not re-run |
| 500k dynamic eligibility | BLOCKED — no authorized fixture; not PASS |
| Frontend architecture guards | FAIL — exit 1; 8 PASS / 3 legacy-preexisting FAIL; FE-SIZE delta +1 (`seller-participation-api.ts: 811 > 800`, unchanged since handoff) |
| Host architecture boundary tests | PASS (8/8) |
| AQ-01..AQ-08 | AQ-01/02/03/04/05/06/08 PASS; AQ-07 owned diff PASS but repo-wide guard FAIL due legacy/pre-existing debt |
| Fast Build (single integrated) | PASS (exit 0, 52.6 s) |
| Cleanup | Completed via supported APIs; enumerated residuals above remain by API limits |
| Full-solution build | NOT_RUN (forbidden) |
| Blanket 123-test replay / repeated browser suite | NOT_RUN (forbidden by task) |
| Final S11 acceptance | NOT_RUN — architect decision; not inferred here |

Remaining blockers/open items: the three frontend architecture-guard failures (legacy 23/9/15
baseline plus the pre-existing 16th FE-SIZE entry) are not resolved and must not be suppressed;
F04–F09 still require independent architect acceptance; 500k dynamic eligibility remains
BLOCKED without an authorized fixture; the 8 DB-gated tests remain SKIP in the default suite
(with the named F07 case separately PASS above); cleanup residuals are constrained by available
supported APIs. Both source-fix and evidence commits are pushed fast-forward to
`origin/opencode/iso-agents-002` using the fenced integrate procedure; exact evidence commit
SHA and remote parity are reported in the completion handoff.

### 11.10 Architect review of post-merge evidence and focused follow-up

Remote source and ledger reviewed at 21e8b922afcf4018a2c430d3da317cac04615e6e. The evidence commit adds only this ledger after f9cdf70cce3a7f193a0e32e2004953b1a042ceff. The reported 420 live checks, build, schema checks and named 500k authored-letter test are accepted as executor evidence for that source. The architect did not rerun DEV. Default DB skips remain skips. Retain protected cleanup residuals. No additional deletion attempts.

AQ-07 correction: seller-participation-api.ts grew from 671 split lines at 0609bcd2d246 to 811 at e0e2752abd4b (+172/-32), unchanged through the handoff and evidence commit. The 16th size entry is in the merged S11 scope. This commit extracts eight existing benefit interfaces verbatim into a sibling type-only file, retaining the API type exports. Runtime statements are unchanged. Source count after extraction is 717. Guard execution against this correction remains NOT_RUN.

**Claude — focused verification only on opencode/iso-agents-002.** Follow AGENTS.md and use the existing checkout. Verify the corrected ref, run frontend tsc --noEmit, seller-participation-api.test.ts and the existing npm run test:architecture in src/frontend. Check actual entries against the 23/9/15 baseline, including absence of both seller participation files. Preserve all guards. Append SHA, commands, exits, counts and delta here and push the evidence. No backend, migration, 420-check, 500k or build replay solely for this type extraction. Stop for architect review.

S11 remains open pending verification and applicable acceptance gates. The separate 500k dynamic eligibility workload remains blocked on a suitable authorized fixture. No S12 or release authorization.

### 11.11 Focused guard follow-up verification — 2026-12-26

Verified ref: `dd1dbe3cc65655344e1aea553d60206a57138776` on `opencode/iso-agents-002`, fast-forwarded from `21e8b922afcf4018a2c430d3da317cac04615e6e` (`21e8b922a..dd1dbe3cc656`, 3 files changed, +141/-113); working tree clean before this ledger append. Commit `dd1dbe3cc656` touches only the new `src/frontend/app/vendor-panel/seller-participation-benefit-types.ts` (113 split lines including trailing newline), `src/frontend/app/vendor-panel/seller-participation-api.ts` (717 split lines after moving eight benefit interfaces verbatim and re-exporting their types; runtime unchanged), and this ledger. No guard, baseline, `.claude/**`, or orchestration file was modified by the extraction or by this verification.

Commands (all run via the fenced lane at the verified ref; raw logs in ignored scratch `.tmp-dev-dual-edition/validation-20261226-guard-followup/`):

| Check | Command (cwd) | Exit | Result |
| --- | --- | --- | --- |
| Frontend TypeScript | `node src/frontend/node_modules/typescript/bin/tsc --noEmit -p src/frontend/tsconfig.json` (repo root) | 0 | PASS — no diagnostics; elapsed 3,917 ms |
| Focused seller test | `node --experimental-strip-types --test app/vendor-panel/seller-participation-api.test.ts` (`src/frontend`) | 0 | PASS — 10 tests / 10 pass / 0 fail / 0 skipped / 0 todo; duration_ms 124.867; elapsed 163 ms |
| Architecture guards | `npm run test:architecture` (`src/frontend`) | 1 | 11 tests / 8 pass / 3 fail / 0 skipped / 0 todo; duration_ms 205.7338; elapsed 506 ms |

Passed guards (8): FE-BOUNDARY, FE-BOUNDARY-001, guard-file/package-wiring check, canonical test discovery, critical storefront suite wiring, and the 3 FE-SEO-001 characterization checks. Failed guards (3) are the unchanged legacy baseline debt, reported by ID:

- FE-FOLDER-001: `New flat admin business files: 23 !== 0` — baseline 23, delta 0.
- FE-FOLDER-002: `New admin-api exports: 9 !== 0` — baseline 9, delta 0.
- FE-SIZE: `oversized frontend files are shrink-only against baseline`: `15 !== 0` — exactly the 15 legacy baseline entries (4 `OVERSIZED_GROWTH` + 11 `NEW_OVERSIZED_FILE`), delta 0 against the 23/9/15 baseline. Previous post-merge run had 16 entries (legacy 15 plus `seller-participation-api.ts: 811 > 800`); extraction removes that 16th entry. Neither `seller-participation-api.ts` nor `seller-participation-benefit-types.ts` appears in any guard entry.

Guard counts vs baseline: 23/9/15 → 23/9/15 (delta 0/0/0). The repo-wide `test:architecture` command still exits 1 because those three legacy baseline failures are preserved unsuppressed; no new violation was introduced and no baseline was raised or altered. No guard file was edited. A check-script parser omission (first run parsed 14 of 15 FE-SIZE lines because the first entry carries an `AssertionError` prefix) was corrected and the checks rerun; the results above and raw logs are from the rerun.

Per the focused follow-up instruction, Backend tests, migrations, the 420 live checks, the 500k workload, and Fast Build were NOT_RUN for this type-only extraction. S11 remains open pending this focused verification and applicable architect acceptance gates; the separate 500k dynamic eligibility workload remains BLOCKED without an authorized fixture. No S12 or release authorization. Stop for architect review.

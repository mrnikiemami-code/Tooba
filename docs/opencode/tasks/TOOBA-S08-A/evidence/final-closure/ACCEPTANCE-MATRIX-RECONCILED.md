# S08-A final closure — reconciled acceptance matrix

Date: 2026-12-09. Branch `opencode/iso-agents-002`.
Source SHA (required HEAD): `e2cbd702a30e2df524ad242b87e23e1008f401e1` (`origin/opencode/iso-agents-002` equal at start).
Architect corrective commits verified present: `5e6546558`, `e6e99f8a2`, `493ae51ae`, `7bc8fa930`, `6f931db5e`, and the
handover `e2cbd702a`. The evidence commit created after this matrix is recorded in the §9 report.

The original matrix (`docs/opencode/tasks/TOOBA-S08-A/ACCEPTANCE-MATRIX.md`, source `20cb5c203`) and `EVIDENCE-INDEX.md`
are preserved unchanged; this file reconciles every outstanding item with fresh raw evidence or explicit
FAIL/NOT_RUN/BLOCKED. Legend: PASS (executed and asserted), FAIL (executed, failed), NOT_RUN (not executed),
BLOCKED (unmet prerequisite). Mechanical execution fixes are in `MECHANICAL-FIXES.md`.

## Backend build and affected suites (source `e2cbd702a`)

| Gate | Result | Evidence |
| --- | --- | --- |
| Dedicated backend build `dotnet build src/backend/Tooba.slnx` | PASS — Build succeeded, 0 Error(s), 546 Warning(s), 11.54 s (locked run preserved separately) | `backend/solution-build.log`; `backend/solution-build-locked-output.log` |
| `Tooba.Promotion.Tests` | PASS — 143 passed, 6 skipped, 0 failed of 149 | `backend/tests/promotion.log`, `promotion/promotion.trx` |
| `Tooba.CustomerAudience.Tests` (recorded suite) | PASS — 51 passed, 0 failed of 51 | `backend/tests/customer-audience.log` |
| CustomerAudience offline subset (duplicate recording) | 52 passed, 0 failed of 52 — same suite one test wide (`Maintenance_registration_is_explicit_and_disabled_by_default`); not counted as additional coverage | `customer-audience/customer-audience-offline.trx` (superseded recording) |
| Host Promotion-scoped guard suite (corrected run, focused `--filter`) | PASS — 42/42, including the two repaired guards `Promotion_manifest_certification_truth_and_schema_host_lock_are_current` and `Promotion_has_no_single_file_use_case_request_leaf_folders` plus `Promotion_host_closure_and_evidence_are_preserved`, `Promotion_endpoint_and_validator_matrix_is_exhaustive` | `backend/tests/host-promotion-guards.log`, `backend/tests/host-promotion-guards.trx` |
| Host affected-subset run (earlier, before the corrective build) | 1371 passed, 94 failed, 1465 total; **all 94 are unrelated `Tooba.Host.Tests.Architecture` guards pre-existing at the original source head** (97-failure baseline minus the two repaired Promotion guards and the ProductVariantMatrix case) — reported, not waived. In the current HEAD run the same two Promotion guards pass; 26/26 `Architecture.*Promotion*` pass. | `host/host-architecture.trx`; baseline `evidence/tests/host-affected-final.trx` |

Skipped Promotion tests (6, all real-PostgreSQL provider cases requiring explicit opt-in): `All_matching_rollback_and_concurrent_retry_preserve_exact_membership`,
`First_typed_save_persists_market_and_conflicting_market_cannot_replace_it`, `Tree_delta_replay_scope_confirm_cancel_and_independent_reread`,
`Five_hundred_thousand_selected_are_staged_paged_and_committed`, `Large_sparse_selection_uses_one_promotion_reader_and_bounded_admission`,
`Fifteen_thousand_selected_are_staged_paged_and_committed`.

## Frontend

| Gate | Result | Evidence |
| --- | --- | --- |
| `npm run typecheck` (`tsc --noEmit`) | PASS — exit 0, no diagnostics | `fe-typecheck.log`, `frontend/typecheck.log` |
| `npm run test:customer-targeting` (includes reference + registry tests) | PASS — 14/14 | `fe-customer-targeting.log` |
| `npm run test:grid` | PASS — 101/101 | `fe-grid.log` |
| `npm run test:customer-selection-s07` | PASS — 5/5 | `fe-customer-selection-s07.log` |
| `npm run test:architecture` | **FAIL (exit 1, pre-existing)** — 8 pass, 3 fail: `FE-FOLDER-001` (23 new flat admin files, unrelated modules), `FE-FOLDER-002` (9 admin-api exports, unrelated), `FE-SIZE` (shrink-only baseline). All 3 failures are in the original source head's baseline; same primitives at HEAD remain unaffected. `AppGridSelectionDialog.tsx` is NEW_OVERSIZED at 835 vs 800; 799 lines at `ab958c1b5` and did not grow in `7bc8fa930`—the guard's baseline predates that pre-existing file. | `fe-architecture.log`, `frontend/architecture.log` |

## 500K lifecycle — `AudienceBulkProviderTests` on the two existing DEV databases (real CustomerAudience PostgreSQL + controlled synthetic Order stream; schema-1 economic execution not run)

| Requirement | Alpha (`tooba_alpha`) | Marketplace (`tooba_marketplace`) | Evidence |
| --- | --- | --- | --- |
| Preview 500000 | PASS | PASS | `alpha-500k/ca-alpha-500k.trx`, `marketplace-500k/ca-marketplace-500k.trx` |
| Stage 500000 | PASS | PASS | same |
| Select-all / confirm 500000 | PASS — peak working set ≤ 137.3 MB, managed heap ≤ 12.8 MB | PASS — peak ≤ 135.8 MB, heap ≤ 12.2 MB | same |
| Exact independent reread | PASS | PASS | same |
| Idempotent replay (same receipt, no extra stream calls) | PASS (in-body before teardown) | PASS | same |
| Member pagination 499999 (intentional: one admitted ID removed via negative admission; 19 rows on last page) | PASS | PASS | same |
| Receipt + revision recorded | PASS | PASS | same |
| **Bounded automatic in-test teardown** (`Fixture drain` / periods / states, `CleanupBatchSize=5_000`, measured rounds) | PASS — staged 0/0/7 ms; periods 500000 rows/100 batches/4313 ms; states 500000 rows/100 batches/5554 ms | PASS — staged 0/0/7 ms; periods 500000/100/4256; states 500000/100/3105 | same |
| Independent fresh-context zero-residual verification (all six owned tables + prepared xacts, both DBs) | PASS — `system_identifier 7644592530349551654`, counts 0 | PASS | `backend/independent-zero-residual.txt`; `alpha-500k/independent-residual-check.txt`, `marketplace-500k/independent-residual-check.txt` |
| 15K smoke with measured rounds | PASS (`Stage_confirm_and_replay_15000`; drain 15000/3/46 ms) | n/a | `backend/alpha-500k/ca-15000-alpha.trx` |
| Overall, "PASS only if teardown and independent verification succeed" | **PASS** (previously FAIL) | **PASS** (previously FAIL) | above |

**LIMITATION / NOT_RUN — supplementary closure cases.** This window executed exactly `Stage_confirm_and_replay_500000`
(alpha + marketplace) and `Stage_confirm_and_replay_15000`. The supplementary closure cases in
`AudienceBulkClosureSupplementTests` (`Scale_cleanup_drains_15000_and_500000_with_measured_rounds`,
`Worker_drains_only_owned_tenant_in_bounded_passes`, `Interruption_*`, `Expiry_race_*`) and the other provider cases
(`All_matching_rollback_*`, `First_typed_save_*`, `Tree_delta_*`, `Large_sparse_*`, `Five_hundred_thousand_*`) are
`[AudienceProviderFact]` cases that require the same `TOOBA_CUSTOMER_PROVIDER_OPT_IN` and were not individually
executed in this window. This is reported as NOT_RUN, not PASS.

Count reconciliation: the three recorded `Tooba.CustomerAudience.Tests` summaries (51 and 52 of 52) differ only by
`Maintenance_registration_is_explicit_and_disabled_by_default`; the supplementary closure cases do not appear in any
of the recorded summary TRX files, so they are not counted as covered by those counts.

## Order provider (real DEV population)

| Edition | Result | Evidence |
| --- | --- | --- |
| alpha | PASS — 1/1 | `order-alpha/test.log`, `order-alpha/order-provider.trx` |
| marketplace | PASS — 1/1 on the actual checkout scope `seller_party_id=22222222-…` (two other seller scopes had no checkout customers; preserved) | `order-marketplace/test.log`, `order-marketplace/SCOPE-CORRECTION.txt` |

## `ProductVariantMatrixTests` and unrelated failures

| Item | Result | Evidence |
| --- | --- | --- |
| `ProductVariantMatrixTests.Matrix_generation_…` | FAIL (pre-existing — identical failure at `20cb5c203`) | `evidence/baseline/matrix-at-source-head-20cb5c203.trx`, `host/host-merchandising.trx` |
| `CatalogWorkspaceInactiveAxisDevTests` | NOT_RUN — DEV-opt-in skip (by policy) | `host/host-merchandising.trx` NotExecuted |
| 94 Host Architecture guard failures (EOL/other modules) | FAIL (pre-existing) — not touched or weakened | `host/host-architecture.trx` |

## Browser acceptance (real persisted, `acceptance-r7.json`, campaign `72033bac-fb25-40c0-a44f-2a73a38d224b`)

| Item | Result | Detail |
| --- | --- | --- |
| Real persisted workspace | PASS — `?s08Workspace=1` platform scope + real Next `:3000` proxying Host `:5088` | `00-workspace-seller-r7.png` |
| Real creation (no duplicates) | PASS — POST 201 `campaignId`, list 6 (new) | `01-create-form-r7`, `02-created-open-r7` |
| Duplicate prevention | PASS — exact replay returned the same campaign (201, list total still 6); same creationId + changed payload 409 `promotion.authoring.revision_conflict`, list total 6 | `acceptance-r7.json` checks |
| All-mode / dynamic / exclude / direct selection | partial — all/exclude/dynamic nodes created and saved (exclude-side `membership_level` attempt, tree saved) | `04-tree-saved-r7` |
| Direct-customer real membership picker (large) | PASS — `AppGridSelectionDialog` dialog; edit-session created (expectedCampaignRevision 2), server search "9" candidates/query 200 + matching/preview 200, server select-all 200 (`expectedMatchingCount: 8`, confirmed fingerprint), confirm 200 (expectedRevision 2), committed reread `memberCount 8 setRevision 2 campaignRevision 3`, tree PUT 200, editor "۸ مشتری انتخاب‌شده" | `05-picker-dialog-r7`…`11-after-picker-r7`, `acceptance-r7.json` network |
| Reopen with `?s08Campaign` (independent context) | PASS — saved direct-customer criterion present | `09-reopen-r7` |
| Stale revision rejection | PASS — PUT with revision 1 → 409 `promotion.authoring.revision_conflict` | `acceptance-r7.json` |
| Authorization | PASS — no actor 401 `admin.actor.missing`, unrelated actor 403 `admin.authorization.denied`, headerless 401, no-actor create 401 | `acceptance-r7.json` |
| RTL 1440/768/480/360 (headers/tabs usable) | PASS — tabs 44 px high at widths 341/213/125/85, all 3 tabs present, horizontal overflow 0 | `11-rtl-{1440,768,480,360}-r7.png`, `rtl_*` checks |
| Localization via shared control / active prefixes | PASS for registry delivery — fa (rtl, fa-IR), en (ltr, en-US), ru (ltr, ru-RU) all via `/v1/languages` active prefixes; editor head line renders in en/ru but its **admin-registry copy** shows the Persian fallback where English/Russian admin translations are not activated in the registry (fallback resource, not a fake active language) | `10-locale-{fa,en,ru}-r7`, `browser/languages.json` |
| **Real owner reference list/resolve (membership level / customer group)** | **BLOCKED** — `Program.cs:520` deliberately does not map CustomerAudience reference routes; `GET /v1/admin/customer-audience/references/MembershipLevel` → 404 and `audience_masters` count = 0 in both DEV DBs. The browser picker shows the honest failure state ("دریافت مرجع ناموفق بود.") with no criterion added (`treeNodesAfterExcludeAttempt []`) | `reference-registry-state.txt`, `03-exclude-reference-picker-r7.png` |
| **Small AppMultiSelect (≤20 reference) state** | **BLOCKED** — same prerequisite (no masters). Mounted-unit tests in `test:customer-targeting`/`test:customer-selection-s07` exercise the small component; no real persisted ≤20 reference set exists in DEV | feature test logs |
| **Committed picker detail (row rendering, per-row toggle, search, cancel)** | PASS — fresh-context reopen of the committed campaign (`picker-evidence-pk3.json`): large dialog `s08-select-<id>-dialog` renders 8 customer rows + header with columns راه ارتباطی / تعداد سفارش / آخرین فعالیت / وضعیت, count label "مشتریان انتخاب‌شده: ۸", server-backed per-row checkbox toggled 200 and the label updated in place; search `9` returned matching/preview 200; "انصراف" leaves the editor with "۸ مشتری انتخاب‌شده" unchanged. Pagination within the dialog is NOT_RUN for evidence (only 8 committed members, single page) | `picker-evidence-pk3.json`, `12-picker-open-pk3.png`…`14-picker-row-picked-pk3.png` |

## AQ-01 … AQ-08 dispositions (runtime)

| AQ | Disposition |
| --- | --- |
| AQ-01 | **PASS (runtime)** — registry culture/direction/LanguageId path corrected; fa/en/ru active registry prefixes served to the editor with correct `dir`/`lang`; legacy text fallback separate; no fake active language. English/Russian admin copy where translations are unseeded falls back to the Persian resource (reported, not claimed as translated). |
| AQ-02 | **PASS (runtime)** — 500K provider lifecycle cleanup now completes in-test with bounded rounds and fresh-context zero residual; synthetic market/scope isolated; unrelated state unchanged. |
| AQ-03 | **PARTIAL** — typecheck 0, targeted suites pass; `test:architecture` FAIL with three pre-existing guard failures (unrelated modules + shrink-only baseline). No new Architecture failure attributable to S08-A; the pre-existing `AppGridSelectionDialog` size item is the only S08-adjacent line and was not introduced by S08-A. |
| AQ-04 | **PASS** — Promotion inventory/architecture guards execute and pass (26/26 Host Promotion architecture tests; 143 Promotion suite); the previously failing two explicit Promotion guards pass. |
| AQ-05 | **PASS** — `AppMultiSelect` small-server/large-grid behavior exercised in `test:customer-selection-s07` (5/5) and `test:grid` (101/101); real large dialog select-all path verified in browser. |
| AQ-06 | **FAIL (pre-existing, unrelated)** — `test:architecture` FE folder/structure guards fail for non-S08 files; no S08 file/folder move performed. |
| AQ-07 | **PARTIAL** — dialog did not grow in the corrected commit; suite reproduces the pre-existing shrink-only baseline failures; reported. |
| AQ-08 | **PASS** — no cross-module access or Host production change added; the 94 Host architecture failures remain pre-existing and are explicitly listed. |

## Remaining blockers (explicit)

1. `BLOCKED` — Real membership-level/customer-group reference list, resolve, retire (CustomerAudience routes unmapped in Host; zero masters in DEV).
2. `BLOCKED` — Small AppMultiSelect (≤20) real reference-picker path (depends on 1).
3. `NOT_RUN` — Supplementary 500K/15K closure supplement cases (plus other `[AudienceProviderFact]` opt-in cases) not individually executed this window; only the two `Stage_confirm_and_replay` lifecycle tests + 15K smoke ran.
4. `FAIL (pre-existing)` — 94 unrelated Host architecture guards, 3 FE architecture guards, `ProductVariantMatrixTests`.
5. `NOT_RUN` — `CatalogWorkspaceInactiveAxisDevTests` (DEV opt-in skip).

## Schema-0 / schema-1

- Schema-1 economic execution was **not** run; no economic execution. Schema-0 guards unchanged (no schema-0 source diff in the S08-A source range; `git diff --name-only 20cb5c203..e2cbd702a` excludes schema-0 tables).

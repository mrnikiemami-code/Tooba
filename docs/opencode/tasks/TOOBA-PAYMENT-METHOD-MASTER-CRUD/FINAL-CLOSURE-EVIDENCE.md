# TOOBA-PAYMENT-METHOD-FINAL-CLOSURE — evidence

Candidate: `69344f4cc2fc93e1ad22256da71e6900b156c002` (fast-forwarded).
Worker decision: **FAIL / NOT ACCEPT** — one substantive concurrency defect and one security matrix item remain NOT_RUN. Worker PASS is not Architect ACCEPT.

## Localization — PASS (39/39 checks)
`payment-final-localization-tooba_alpha.json` / `.log`
- PostgreSQL `localization.languages` on `tooba_alpha` was read directly and compared to `/v1/admin/languages`: 3 active languages, real IDs, sort 0/1/20, RTL fa and LTR en/ru.
- Actual UI create opened the shared Dialog, showed 3 registry-backed language tabs in registry order, and each input carried the registry `dir`/`lang`.
- Entered FA/EN/RU names, switched tabs and keyboard-navigated (Arrow/Home/End) without losing values; saved; Toast; independent API and PostgreSQL translation rows reread 3/3.
- Edit modal loaded values, saved RU change, API reread confirmed; MessageBox delete and independent 404 reread passed.
- Fallback: method with only FA translation displayed its fallback name in the EN grid.
- Inactive registry proof: ru-RU was patched inactive; UI tabs dropped from 3 to 2; restored to active.
- Registry outage proof: `/v1/admin/languages` returned 503; create disabled, no fabricated tabs/values.
- 390px/mobile: no horizontal overflow; tabs remained present.
- Keyboard support required a local shared-`Tabs` accessibility repair (Arrow/Home/End + roving tabindex); it is built and verified.

## UI — PASS
- `payment-method-crud-v153-result.json` (SingleStore, before final localization run): 26/26 checks for edit Dialog, form loading, save, Toast, grid refresh, create, delete, MessageBox, optional accounting, stale guard, FA/EN, RTL/LTR, mobile.
- Marketplace: `payment-final-marketplace-ui-result.json` 26/26 PASS on `http://localhost:3000`; Marketplace language probe shows 2 registry tabs, `tabIndex` roving and ArrowRight switching.
- Shared DS reused: Dialog, ToastRegion, MessageBox, AppDataGrid, Field/Input/Select/Checkbox, Tabs; no parallel modal/grid.

## Payment integrity — FAIL (14 PASS, 1 FAIL)
`payment-final-integrity-tooba_alpha.json`
- PASS: POST/GET/PUT `CanDelete` true for dependency-free custom rows; real PostgreSQL payment + attempt + hold-override dependencies made GET/PUT `CanDelete=false`; DELETE returned 409 `payment.method.has_dependencies`; row/payment preserved.
- PASS: after removing real dependencies, physical DELETE 204; system method `canDelete=false` and DELETE 409; stale write/delete protections remain.
- **FAIL — concurrent dependency insertion/deletion safety**: with a custom method's dependency transaction held uncommitted, DELETE returned **204** and removed the method; after the dependency transaction committed, the historical payment row remained (`paymentRows=1, methodRows=0`). The handler's check and delete are not atomic; this is a substantive Payment/architecture defect and remains architect-owned.
- SingleStore and Marketplace migrations are current; migration identity unchanged.

## Security — PARTIAL
- Authorized admin GET 200; unauthenticated GET 401; seller GET/POST/PUT 401/403: PASS in both editions (`payment-final-security-basic.txt`, `payment-final-marketplace-auth.txt`).
- `payment.methods.manage` exists in the canonical catalog. The attempted view-only fixture was **NOT_RUN**: synthetic platform roles do not acquire the tenant membership tuple in the running authorization projection, while removing the system platform-admin permission is re-seeded by bootstrap. No authorization bypass was used or accepted as a security PASS.
- Full view-only actor positive-read/negative-write evidence remains required.

## Architecture and tests
- Payment backend tests: **179/179 PASS** (`payment-tests-final-closure.log`), including newly added aggregate/dependency/API tests.
- Frontend typecheck/build: PASS (`next-build-final-closure.log`, `BUILD_EXIT=0`).
- OpenSpec `payment-method-master-crud --strict`: valid.
- Frontend architecture command: **exit 1**, 3 pre-existing failing suites (`FE-FOLDER-001/002`, `FE-SIZE` 26 actual) — exact identities contain no Payment method feature files; no baseline/guard was weakened. Worker cannot accept AQ-07 while the command fails.
- No Host business changes, no new port/database/branch, no migration recreation.

## AQ map
- AQ-01 Localization authority: **PASS** (39/39; DB→API→UI, 3 languages, inactive/outage/fallback).
- AQ-02 Security/data integrity: **FAIL** (concurrent dependency race; view-only NOT_RUN).
- AQ-03 Frontend ownership: **PASS** (canonical feature boundary; UI; no new flat admin payment files; architecture exact identities show no payment violation).
- AQ-04 Backend CQRS/contracts: **PASS** (179 tests plus compile/architecture suite).
- AQ-05 UI/DS/accessibility: **PASS** (Dialog/Toast/MessageBox/grid; keyboard; 390px; both editions).
- AQ-06 Docs/OpenSpec: **PASS** (strict validation; recovery/evidence retained).
- AQ-07 Guards/exact identities: **FAIL command** (3 pre-existing suites; no new payment identity; no baseline change).
- AQ-08 Runtime/edition/recovery: **PARTIAL / independent gate NOT_RUN** (both editions API/UI exercised; official eight-AQ architect receipt not run).

## Counts
Executed worker checks:
- **PASS:** 39 localization + 26 SingleStore UI + 26 Marketplace UI + 14 integrity + 6 basic security = **111**
- **FAIL:** **1** (concurrent dependency race)
- **NOT_RUN:** **1** (view-only actor matrix; AQ official receipt separately NOT_RUN)
- Backend tests: **179 PASS / 0 FAIL**; frontend architecture command: **8 pass / 3 pre-existing fail**, no Payment identity.

## Remaining blockers
1. Concurrent dependency insertion vs physical deletion is not atomic; direct evidence above.
2. View-only authorization matrix not executable with the current authorization projection.
3. Frontend architecture suite still exits 1 due unrelated pre-existing flat-folder/export/size debt; exact identities recorded.
4. Official eight-AQ architect gate and independent acceptance not run.

Preview restored to SingleStore: `http://127.0.0.1:3000/fa/admin/settings` → «روش‌های پرداخت». Host 5088 and Next 3000 preserved.

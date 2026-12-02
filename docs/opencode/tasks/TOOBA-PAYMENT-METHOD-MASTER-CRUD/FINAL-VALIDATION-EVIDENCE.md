# TOOBA-PAYMENT-FINAL-VALIDATION — evidence

Exact checkout: worktree `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`; branch `opencode/iso-agents-002`; candidate `0128056482e4b3f29e5b48613e66e546e74eddc7` (HEAD after fast-forward). Working tree had pre-existing unrelated untracked/modified files (`.opencode/opencode.json`, promotion lane logs, old browser scratch files); none were reverted or staged. No new branch/worktree/port/Host/DB.

Runtime: existing canonical DEV launcher; edition SingleStore restored at end; Host `:5088` executable `.tmp-dev-dual-edition/host/Tooba.Host.exe`; Next `:3000`; database container `postgres-db`; DBs `tooba_alpha` and `tooba_marketplace`. Pre-migration backups from `prepared.json`:
- `tooba_alpha`: `.tmp-dev-dual-edition/tooba_alpha-77d4f02bfd65479ea90d19ffb5e180d0.dump`, SHA-256 `C7F3212B3CC6175D66A90E33101DD073FA12E6384812F79A12ED8360942D57D6`
- `tooba_marketplace`: `.tmp-dev-dual-edition/tooba_marketplace-0803eecc02d3408a8bdc711d313b4f19.dump`, SHA-256 `8BE41ABADD3DB691B24144364AD8EC8CD80A3E84A87C984201982168FF0BD83C`

## Preflight and migration
`payment-method-reference-preflight.sql` was run read-only on both DBs before migration:
- `tooba_alpha`: payments/attempts/overrides `fake`→`gateway`; manual override→`manual`; 0 attempt identity mismatches; seeded gateway/manual/wallet present.
- `tooba_marketplace`: payments/attempts `fake`→`gateway`; 0 attempt identity mismatches; seeded gateway/manual/wallet present.
No unmapped or ambiguous history and no unknown writer was found. Migration `20261202110000_EnforcePaymentMethodReferences` was applied by canonical `switch-edition.ps1 -Action Prepare` to both DBs.
Post-migration both: history current `20261202110000`; 3 validated restrictive FKs; 0 null `payment_method_id`; 3 reference triggers. Historical provider snapshots were preserved; test fixtures were rolled back/cleaned.

## Results

| Lane | Result | Evidence |
|---|---|---|
| Backend Payment tests | **179/179 PASS** | `payment-tests-final-validation.log` |
| Frontend typecheck | PASS (`TYPECHECK_EXIT=0`) | console |
| Next build | PASS (`BUILD_EXIT=0`) | build output/identity |
| Strict OpenSpec | PASS | explicit run in validation |
| Payment integrity v2, SingleStore | **71/71 PASS** | `payment-integrity-v2-162b4907-*.json` |
| Payment integrity v2, Marketplace | **71/71 PASS** | `payment-integrity-v2-e80f7829-*.json` |
| Localization, SingleStore, 3 languages | **39/39 PASS** | `payment-final-localization-tooba_alpha.json` |
| Marketplace UI, Dialog/Toast/MessageBox/CRUD | **26/26 PASS** | `payment-ui-final-validation-marketplace-result.json` |
| Authorized/anonymous/seller auth | PASS: 200/401/403 in both editions | `auth-final-validation-ss.txt`, `auth-final-validation-mp.txt` |
| View-only v2 | **NOT_RUN** — independently provisioned real user did not receive tenant membership in the running projection; viewer list 403 before fixtures; no authorization bypass, no system-role edit | `payment-view-only-v2-tooba_alpha.log` |
| Fulfillment/Returns/Stories/Composition frontend | PASS | `frontend-*-regression.log` |
| Admin focused frontend | **FAIL** — 4 restored-refactor source expectations (`category-admin-form`, landing composition, product workspace projection, product core) | `frontend-admin-regression.log` |
| Critical storefront | **FAIL** — 1 restored-refactor raw-color violation `storefront-landing-blocks.tsx:257 bg-white` | `frontend-storefront-regression.log` |
| Frontend architecture | **FAIL command**; exact debt 23 flat paths / 9 admin-api exports / **13** size identities (down from 26); no Payment feature identity in failures | `frontend-architecture-current.log` |

## AQ status
- AQ-01 Localization: **PASS** (39/39; DB→API→3-tab UI; active/inactive/outage/fallback/RTL-LTR).
- AQ-02 Backend layering/integrity/security: **NOT_RUN** (concurrency/referential integrity 71/71 both editions; authorized/anonymous/seller PASS; real view-only matrix missing).
- AQ-03 Frontend layering/restored refactors: **FAIL** (4 admin and 1 critical-storefront restored-refactor regressions).
- AQ-04 CQRS/contracts: **PASS** (179 backend tests; migration/contracts compiled).
- AQ-05 Shared Payment UI: **PASS** (39 localization + 26 Marketplace; Dialog/Toast/MessageBox/AppDataGrid/Tabs, 390px).
- AQ-06 Ownership/OpenSpec: **PASS** (strict OpenSpec; feature paths; Payment migration).
- AQ-07 Guards/LOC: **FAIL** (23/9/13 exact debt; no baseline reduction or waiver; no Payment identities).
- AQ-08 Runtime/recovery/official gate: **NOT_RUN** (both editions runtime executed; official independent eight-AQ receipt not run).

## Counts
- Payment matrices: **142 PASS** (71 v2 checks × 2 editions) / **0 FAIL** / **1 NOT_RUN** (view-only matrix; both-edition view-only not executable).
- Localization + Marketplace UI: **65 PASS**.
- Backend: **179 PASS / 0 FAIL**.
- Auth: **6 PASS / 0 FAIL** (admin/anonymous/seller × 2 editions).
- Restored-refactor focused tests: **5 FAIL** (4 admin + 1 storefront); other focused suites PASS.
- AQ gates: **4 PASS / 2 FAIL / 2 NOT_RUN**.

## Remaining blockers
1. View-only authorization matrix cannot be executed: a real independent view-only tenant member was not available/projected; system-admin grants were not edited.
2. Restored frontend refactors have 5 focused regressions (admin source contracts and storefront raw-color guard).
3. Frontend architecture command still fails on pre-existing 23 flat paths / 9 exports / 13 size identities; exact identities do not name Payment but the global gate is FAIL.
4. Official eight-AQ architect receipt remains NOT_RUN; worker evidence is not acceptance.

Preview restored: SingleStore `http://127.0.0.1:3000/fa/admin/settings` → «روش‌های پرداخت». Host 5088/Next 3000 preserved.

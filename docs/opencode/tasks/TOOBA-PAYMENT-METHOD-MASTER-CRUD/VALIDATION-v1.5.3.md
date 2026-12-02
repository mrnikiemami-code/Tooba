# Validation after architect candidate c0ed1384

Candidate: `c0ed1384dfc75e1d8015b757b6e15cf4e66dcb43` (fast-forwarded; architect source correction 8e848219b + c0ed1384d). Historical worker and architect evidence preserved; `ARCHITECT-REVIEW.md` untouched.

## Build and restart

- Backend Payment tests: **169/169 PASS**.
- Focused architect/domain/selection/architecture tests: **46/46 PASS** (`payment-focused-v153.log`).
- Frontend typecheck: PASS.
- Frontend Next build: PASS (`frontend-build-v153.log`).
- Existing Host 5088 rebuilt from candidate via canonical `switch-edition.ps1 -Action Prepare` and restarted; no schema delta pending. Next 3000 restarted on the current build.
- Both permanent DEV databases report Payment current `20261202090000_AddPaymentMethodReference` with 0 pending; backups and identity remain in `.tmp-dev-dual-edition`.

## Owner bug: edit button

**PASS — 23/23 real Playwright checks** (`payment-method-crud-v153-result.json`):
- Edit button click opens the shared Dialog modal; code/name/accounting/type values load from the selected row.
- Stable code and execution type are disabled in edit.
- Name/accounting/FA translation edit saves, success Toast appears, grid refreshes, and independent API GET rereads the new values.
- Create with blank accounting code, MessageBox cancel/delete, independent delete 404, and EN/LTR settings are covered.

## Architect corrections

- **Inactive method** deactivation removed `manual` from storefront; restoration returned it: PASS (`payment-invariants-v153-result.json`, 15/15).
- **Immutable execution type** changed-type PUT returned 400 `payment.method.type_invalid`: PASS.
- **Stale write**: stale PUT/DELETE returned 409 `payment.method.concurrency_conflict`; two independent Playwright editors proved the first writer persists and the second receives a localized conflict: PASS (`payment-stale-ui-v153-result.json`).
- **Optional accounting code** null/blank path: PASS.
- **Central localization**: FA/EN component copy, FA RTL and EN LTR settings, registry language IDs and translation save/reread: PASS. No feature-local locale object is used in the component; invalid language id is rejected 400.
- **MessageBox**: delete uses the shared MessageBox with cancel and confirm; no native `confirm`: PASS.
- **Live selectors**: promotion condition editor offers active reference labels (`درگاه بانکی`, `کارت به کارت`) and omits an inactive test row: PASS (`payment-selector-v153-result.json`).
- **Storefront**: authoritative projection returns localized `label/description` plus legacy `labelFa/descriptionFa` compatibility and `walletLabel`; PASS on SingleStore and Marketplace.

## Editions and remaining verification

- SingleStore: UI CRUD/edit/MessageBox/localization PASS; API PASS; storefront PASS.
- Marketplace: payment-method Admin API and storefront PASS (`marketplace-v153-evidence.txt`). Marketplace Admin settings UI initially hit `admin.invalid-response` because the operator profile existed but had an empty `displayName`; the authorized `/v1/admin/operator/profile` PUT was used to set a real display name (no auth bypass). The full 23/23 CRUD/edit/MessageBox/localization Playwright suite then PASSed on `http://localhost:3000` (`payment-method-crud-v153-marketplace-result.json`).
- Dependency guard: built-in system delete and stale delete are 409-proven. A non-system row with a real historical payment dependency was not created; that specific dependency branch is NOT_RUN.
- Retry/idempotency regression: **22/22 PASS** focused tests (`payment-retry-regression-v153.log`); full 169 test run also PASS.
- Frontend architecture guard: actual 26 pre-existing / expected 0; no new payment-method violation (`frontend-architecture-v153.log`).
- OpenSpec `payment-method-master-crud --strict`: valid (`openspec-validate-v153.log`).
- All eight AQ gates are not independently accepted here; worker source/build/test evidence only. Marketplace operator-profile failure remains an architect/owner environment issue; no auth bypass applied.

## Preview

`http://127.0.0.1:3000/fa/admin/settings` → «روش‌های پرداخت»; Host 5088/Next 3000 on SingleStore after the final switch.



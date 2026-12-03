# TOOBA-PAYMENT-FINAL-REMOVE-TYPE-AND-DIALOG — evidence

Candidate: `9ee8da8d142bc8e2e6974353eac1fa147087d1c2` (ancestor of checked-out `f30217622`; integrated candidate preserved). Worker status: **PASS for the requested removal/dialog scope**, with view-only/browser and independent AQ receipt NOT_RUN.

## Removal
- Source/UI/API/Domain/EF no longer expose `MethodType`/`methodType`; only historical migration and error-code definitions remain.
- Migration `20261203120000_RemovePaymentMethodExecutionType` is current on both `tooba_alpha` and `tooba_marketplace`; migration was applied once via canonical `Prepare`.
- Pre-migration backups verified byte-for-byte:
  - `tooba_alpha-e74459817a814abcab7f92e9452bd838.dump` SHA-256 `374B87C9C70ACF9D925B143622B2F065CC918D6CB5E33379137ADAD1D78E1A6F`
  - `tooba_marketplace-aa054bc6efbc41ed99e722bb86b5148b.dump` SHA-256 `948C65FD42EE62705B02939F86DAB5642A139B049F57E7D8D41FCD04AFA8FDB3`
- Both DBs post-migration: 3 method identities preserved (`gateway`, `manual`, `wallet` and IDs), 3 validated restrictive FKs, 3 triggers, no `method_type` column. Payment history counts preserved (SingleStore 9, Marketplace 3).
- Cash/cheque/cash-cheque were not introduced as execution workflows.

## Dialog
- Native `<dialog>` retained; inline positioning:
  `position:fixed; inset:0; margin:auto; height:fit-content; maxHeight:calc(100dvh - 2rem)`.
- Conflicting `left/top/translate` and fixed max-height classes removed; internal `overflow-y-auto`, Escape/onClose and existing focus/dirty-form behavior retained.
- Playwright center checks:
  - FA/RTL desktop 1440: dialog center exactly `(720,450)`, dx=0/dy=0 → PASS.
  - EN/LTR desktop 1440: dx=0/dy=0 → PASS.
  - EN/LTR mobile 390x844: dx=0/dy=0 → PASS.
- Actual UI CRUD without MethodType: PASS — no type control, create Toast, grid row, API has no `methodType`, MessageBox delete and cleanup (`no-type-crud-final.json`).

## Build / tests
- Payment tests: **184/184 PASS**.
- Frontend typecheck: PASS; Next build: PASS; Next restarted on current build.
- Strict OpenSpec `payment-method-master-crud`: valid.
- Architecture guards: unchanged command FAIL due pre-existing TF-013 debt **23 flat paths / 9 admin-api exports / 13 size identities**; no Payment identity; no baseline/guard change.

## AQ
- AQ-01 Localization: **PASS** (unchanged, prior 39/39).
- AQ-02 Backend/integrity/security: **NOT_RUN** (removal/migration verified; current view-only browser not rerun).
- AQ-03 Frontend/CRUD/Dialog: **PASS** (actual CRUD and center checks above).
- AQ-04 CQRS/contracts: **PASS** (184 tests).
- AQ-05 Shared UI: **PASS** (native Dialog centered RTL/LTR/mobile; scrolling/Escape retained).
- AQ-06 OpenSpec/ownership: **PASS**.
- AQ-07 Guards/LOC: **FAIL** (23/9/13 pre-existing; no new Payment identity).
- AQ-08 Runtime/official gate: **NOT_RUN** (runtime/migration healthy; official eight-AQ receipt not run).

## Counts
- PASS: 184 backend + 1 actual CRUD suite + 3 center checks + migration/backup checks + typecheck/build + OpenSpec.
- FAIL: 0 in requested functional scope; AQ-07 global guard FAIL.
- NOT_RUN: current view-only browser, official AQ receipt.
- AQ: **5 PASS / 1 FAIL / 2 NOT_RUN**.

## Residual
- View-only browser acceptance after the type removal was not rerun (historical 36 API/SQL + UI evidence retained).
- Official AQ-08 receipt and TF-013 debt remain.

Preview: `http://127.0.0.1:3000/fa/admin/settings`; Host 5088/Next 3000 healthy, SingleStore restored.

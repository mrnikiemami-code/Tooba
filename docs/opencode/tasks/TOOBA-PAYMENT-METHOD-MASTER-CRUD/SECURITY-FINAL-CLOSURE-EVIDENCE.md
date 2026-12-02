# TOOBA-PAYMENT-FINAL-SECURITY-CLOSURE — evidence

Candidate: `b04f59267747fa84f658fdb6975b0024bde24972`; branch `opencode/iso-agents-002`; worktree `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`. Pre-existing unrelated dirty files preserved; no branch/worktree/port/Host/DB created; migration not reapplied.

## Build / preflight
- Both DBs still current at `20261202110000`; no pending; 3 restrictive FKs, 3 triggers, 0 null method references.
- Payment backend: **179/179 PASS** (`payment-tests-security-final.log`).
- AccessControl/Host focused: **63/63 PASS** (`accesscontrol-projection-tests.log`, `accesscontrol-regression-final.log`).
- Frontend typecheck: PASS; Next build: PASS; Next restarted on the current build.
- Existing Host/Next and SingleStore restored; no new environment.

## Landing / restored frontend
- Complete `app/admin/landing-pages/*.test.ts`: **130 tests, 129 PASS / 1 FAIL**; failure is `locale options come from language configuration API` in `admin-builder-ux-r7.guard.test.ts` expecting `fashionPreviewPath` in the composer (`landing-complete-final.log`). This is one of the six targeted contracts and remains a real failure.
- Critical storefront full suite: **27/27 PASS** (`storefront-complete-final.log`).
- Targeted admin regression retained: **36/36 PASS** (`focused-regressions-final.log`), source unchanged between candidates.
- Actual browser: create blank draft → publish-issues modal → save draft → first-section wizard opened; full route-remount persistence, first/null insertion and dark/light Hero-dot proof was **NOT completed** because the source suite remains red. No PASS claimed for that browser acceptance.

## AccessControl / security
- Canonical AccessControl APIs were used to create a disposable view-only role and assign a **real non-admin** existing principal; ordinary managed restart; no direct authorization-table writes, no system-role modification, no bypass.
- View-only v2 API/SQL:
  - SingleStore: **18/18 PASS** (viewer list/detail 200; manage probe and POST/PUT/DELETE 403; SQL unchanged; cleanup).
  - Marketplace: **18/18 PASS** (same checks; real seller principal distinct from admin).
  - Evidence: `payment-view-only-v2-0ef0ee18-*.json`, `payment-view-only-v2-250c4485-*.json`.
- Admin 200, anonymous 401, seller 403 on Payment Admin in SingleStore; Marketplace admin/anon/seller evidence retained.
- Anonymous bootstrap 401, seller bootstrap 403, anonymous role create 401, seller assignment create 403 (`accesscontrol-runtime-denials-ss.txt`). New Host unit tests cover bootstrap self-enrollment denial, explicit capability allow/deny/outage and both-edition projection.
- **Browser read-only controls NOT_RUN**: with the real viewer actor the Admin settings payment-methods tab did not render (timeout), so no positive read-only grid/detail or “no mutation controls” browser proof exists. No unauthorized write was observed; no PASS claimed.
- Test roles/assignments were cleaned/archived through canonical APIs; no system-role grants changed.

## Architecture
- Unchanged frontend guard: **FAIL** with exact TF-013 debt **23 flat paths / 9 admin-api exports / 13 size identities**; no Payment identity in failures; no baseline/guard change (`frontend-architecture-security-final.log`).
- Strict OpenSpec: **PASS**.
- Payment integrity v2 71/71 both editions remains historical evidence for the unchanged Payment source; Payment tests rerun current 179/179.

## AQ status
- AQ-01 Localization: **PASS** (historical unchanged Payment source, 39/39).
- AQ-02 Backend/integrity/security: **NOT_RUN** (API/unit security PASS both editions; browser read-only UI and permission-outage proof not executed).
- AQ-03 Frontend/landing: **FAIL** (1 of 130 complete landing tests failing; browser wizard/light-dark acceptance incomplete).
- AQ-04 CQRS/contracts: **PASS** (179 backend tests).
- AQ-05 Shared Payment UI: **PASS** (historical 39+26; current storefront 27/27).
- AQ-06 Ownership/OpenSpec: **PASS**.
- AQ-07 Guards/LOC: **FAIL** (23/9/13 exact debt; no Payment identity; no baseline change).
- AQ-08 Runtime/recovery/official gate: **NOT_RUN** (both editions exercised; official receipt not run).

## Counts
- PASS: AccessControl/Host 63; Payment 179; view-only 36; landing 129; storefront 27; targeted admin 36; auth base evidence; localization/UI historical 39+26.
- FAIL: landing 1.
- NOT_RUN: browser read-only UI 2 editions; browser wizard/light-dark acceptance; Marketplace runtime bootstrap-denial matrix; official AQ receipt.
- AQ: **4 PASS / 2 FAIL / 2 NOT_RUN**.

## Remaining blockers
1. `admin-builder-ux-r7`/`fashionPreviewPath` landing contract remains failing (129/130).
2. Browser wizard route-remount persistence, first/null insertion and light/dark Hero indicators remain unproven; source suite red.
3. Real viewer sees API list/detail but no Admin settings payment-methods UI, so read-only/no-mutation browser acceptance is NOT_RUN.
4. AQ-07 debt is unchanged at 23/9/13; official AQ receipt not run.
5. Worktree has pre-existing unrelated changes; preserved but not clean-tree proof.

Preview: SingleStore `http://127.0.0.1:3000/fa/admin/settings`; Host 5088/Next 3000 healthy after final restart.

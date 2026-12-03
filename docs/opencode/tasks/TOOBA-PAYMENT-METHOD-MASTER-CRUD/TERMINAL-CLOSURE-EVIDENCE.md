# TOOBA-PAYMENT-TERMINAL-CLOSURE — evidence

Candidate: `9c502ffd72ca72b37799fd37783a4d147a32e705`; branch `opencode/iso-agents-002`; worktree preserved. No new branch/worktree/port/Host/DB; migration not reapplied and remains current on both DBs. Pre-existing unrelated dirty files preserved.

## Frontend
- New settings-visibility tests + complete Landing suite: **134/134 PASS** (`final-settings-landing.log`; 4 visibility + 130 Landing).
- TypeScript PASS; Next build PASS; Next served current build; no rebuild after this point.
- Unchanged architecture guard: **FAIL global command**; exact TF-013 debt **23 flat paths / 9 api exports / 13 size identities**; no Payment identity, no baseline change (`final-architecture.log`).
- Existing authorized Admin Payment list remains 200; Payment feature CRUD evidence retained.

## View-only browser — both editions
- Real admitted non-admin principals with canonical AccessControl role/assignment and ordinary managed restart.
- SingleStore and Marketplace: Payment settings tab/panel rendered independent of operator profile; grid visible; **0 create/edit/delete controls**; no page errors; Payment-only fallback, no other forms exposed.
- Evidence: `terminal-viewer-ui-final.log` (SingleStore), `terminal-viewer-ui-final-mp.log` (Marketplace), `terminal-viewer-ui-final.json` (Marketplace payload; SingleStore log retained).
- Screenshots were not captured because the first screenshot attempt ran after the fixture role had been archived; this remains an evidence gap, not a product PASS/FAIL claim.
- API/SQL view-only evidence retained: 18/18 per edition (list/detail 200, manage/POST/PUT/DELETE 403, SQL unchanged, cleanup).

## Security runtime
- Admitted viewer runtime in both editions: bootstrap 403, role create 403, assignment create 403, grant update 403; independent AccessControl row counts unchanged before/after (`terminal-viewer-security-ss.txt`, `terminal-viewer-security-mp.txt`).
- AccessControl/Host focused tests: **63/63 PASS**. Authorized Admin Payment 200. Unauthenticated 401 and seller admin-denial 403 retained.
- Actual server authorization-outage fail-closed remains **NOT_RUN** (only unit/fault coverage exists).
- Authorized Seller workflow was not rerun in this terminal pass (historical evidence only).

## Landing browser
- Two attempts, each bounded to 30s: create blank draft and wizard opened; clicking the RichText type card did not set the selection, wizard remained at “یک نوع بخش انتخاب کنید”, so save/route-remount/persistence could not complete. `terminal-landing-browser.json` is FAIL. No PASS claimed. The exact blocked interaction is wizard section-type selection; all 134 source tests pass.

## Preserved Payment evidence
- Payment backend **179/179 PASS** (unchanged source).
- Payment integrity 142/142, localization 39/39, Marketplace UI 26/26, auth 6/6, AccessControl 63/63 retained as prior exact-source evidence; no repeated migration.

## AQ
- AQ-01 Localization: **PASS** (historical unchanged source, 39/39).
- AQ-02 Backend/integrity/security: **NOT_RUN** (API/UI/runtime mutation negatives PASS; actual server authorization-outage proof missing; seller authorized flow not rerun).
- AQ-03 Frontend/landing: **FAIL** (browser wizard/route-remount/light-dark not completed; exact blocked interaction above).
- AQ-04 CQRS/contracts: **PASS** (179 tests).
- AQ-05 Shared Payment UI: **PASS** (viewer both editions; historical 39+26).
- AQ-06 Ownership/OpenSpec: **PASS** (strict valid).
- AQ-07 Guards/LOC: **FAIL** (23/9/13 exact debt; no Payment identity; no baseline change).
- AQ-08 Runtime/official gate: **NOT_RUN** (official receipt not run).

## Counts
- PASS: settings+Landing 134; AccessControl 63; view-only API 36; view-only browser 2; viewer runtime negatives 8; Payment 179; targeted prior admin 36; historical integrity/localization/UI/auth.
- FAIL: browser wizard/landing 1.
- NOT_RUN: screenshots, server authorization outage, seller authorized replay, official AQ receipt.
- AQ: **4 PASS / 2 FAIL / 2 NOT_RUN**.

## Remaining blockers
1. Browser wizard section-type selection did not advance; route-remount persistence, first/null insertion and light/dark Hero indicator proof remain FAIL/NOT_RUN.
2. Viewer screenshots and actual server authorization-outage fail-closed proof missing.
3. Authorized Seller flow not re-executed in this pass.
4. AQ-07 debt 23/9/13 and official AQ receipt remain.
5. Pre-existing unrelated dirty worktree preserved.

Preview: `http://127.0.0.1:3000/fa/admin/settings`; Host 5088/Next 3000 healthy on SingleStore after final restart.

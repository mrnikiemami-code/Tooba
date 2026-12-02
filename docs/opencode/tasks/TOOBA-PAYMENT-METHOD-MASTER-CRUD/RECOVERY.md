# TOOBA-PAYMENT-METHOD-MASTER-CRUD — recovery / handoff

## Current state

- Candidate branch: `opencode/iso-agents-002` (worktree preserved; commit SHA recorded in the final chat block).
- Existing managed DEV Host on 5088 and Next on 3000; SingleStore (`tooba_alpha`) restored for preview after Marketplace verification.
- Payment migration current: `20261202090000_AddPaymentMethodReference` on both `tooba_alpha` and `tooba_marketplace`, 0 pending.
- Prepared candidate SHA, runner SHA, PostgreSQL system ID, Marketplace OID and restorable backups are recorded in `migration-prepared.json`.
- Backups remain local in `.tmp-dev-dual-edition/` (outside Git); do not delete while recovering.

## What changed

- `src/backend/Modules/Payment/Tooba.Payment.Domain`: `PaymentMethod`, `PaymentMethodTranslation`, `PaymentMethodType`.
- `src/backend/Modules/Payment/Tooba.Payment.Infrastructure`: Payment EF mapping, migration, `PaymentMethodStore`, DI registration.
- `src/backend/Modules/Payment/Tooba.Payment.Application`: admin CQRS/validators/ports and storefront active-method projection.
- `src/backend/Modules/Payment/Tooba.Payment.Endpoints`: `/v1/admin/payment-methods` CRUD routes.
- `src/frontend/app/admin`: payment-method API client, settings CRUD UI and settings tab.
- `src/frontend/app/payment` path consumes the unchanged storefront method projection contract.
- OpenSpec `payment-method-master-crud`; architecture `11-payment.md` §M1.

## Recovery actions

1. Inspect `git status`, `git log -1`, `payment-tests.log` and `payment-methods-playwright-result.json`.
2. If the Host is unhealthy, use `scripts/dev/switch-edition.ps1 -Action Status`, then `-Action Switch -Edition SingleStore` (no rebuild) or restore via the recorded backups with the canonical DB procedure.
3. If Marketplace Admin settings is needed, fix the pre-existing Marketplace operator-profile `admin.invalid-response` separately; do not weaken the Payment authorizer or settings gate.
4. Do not create a new Host/DB or run a parallel migration path.
5. Do not delete `.tmp-dev-dual-edition/*.dump` or `prepared.json` before architect review.

## Known residual

- Marketplace Admin UI verified after an authorized `/v1/admin/operator/profile` PUT supplied the missing display name; no authorization bypass was used.
- Storefront uses the central registry language id to project localized labels with `Name` fallback.
- Full eight-AQ independent Architect review is not claimed by this worker PASS.





## 2026-12-02 architect recovery continuation
Worker candidate `ced8a326473c5b0892d12e0808cf42b654b49771` verified from GitHub; active branch `opencode/iso-agents-002`. See ARCHITECT-REVIEW.md latest checkpoint. Canonical frontend owner is features/admin-payment-methods (not flat app/admin). Language tabs now use shared Tabs, dynamic active localization.languages IDs and per-language direction/culture. Prior worker evidence still applies only to its exact build; do not claim current candidate was built. Local bridge unavailable. Remaining independent eight-AQ gate, real third-language persistence/mobile/keyboard, real dependency deletion and write-permission negative tests, central admin prefix mapper and delete response contract defects. Existing DEV endpoints and databases only; no new environment. Status REPAIR_REQUIRED, no Architect ACCEPT.


## Latest architect correction
After `12e9fcffa06c3cd23b8cd0a5a338991883887f90`: central admin registry prefix preservation and fail-closed language list, Payment create/update/list/get consistent CanDelete, explicit true only in UI, regression tests. Existing shared tab change retained. No Host/DB/port/main/branch/baseline changes. Full build, both editions, authorization negatives, real dependency PostgreSQL, third language persistence, official eight-AQ receipt remain unverified; no Architect ACCEPT. See latest ARCHITECT-REVIEW.md.

## 2026-12-02 FINAL-CLOSURE checkpoint (candidate 69344f4)

- Candidate `69344f4cc2fc93e1ad22256da71e6900b156c002` fast-forwarded; no new branch/worktree/port/Host/DB.
- Build/restart: Payment tests 179/179; frontend typecheck/build PASS; Host 5088 and Next 3000 restarted; SingleStore preview restored.
- Localization PASS 39/39: PostgreSQL languages → admin API → 3-tab UI; real IDs/order/directions; FA/EN/RU persistence; keyboard; fallback; inactive language and registry outage; 390px.
- UI PASS 26/26 on both editions (Dialog/Toast/MessageBox/AppDataGrid, create/edit/delete, mobile, RTL/LTR). Shared Tabs keyboard navigation was locally repaired and verified.
- Payment integrity: 14 PASS, 1 FAIL. Real PostgreSQL payment/attempt/hold dependencies correctly block DELETE and preserve rows. Concurrent uncommitted dependency insertion allowed DELETE 204 and left an orphan payment after commit — substantive defect, architect-owned.
- Security: authorized/unauth/seller PASS both editions. View-only matrix NOT_RUN because synthetic platform role has no tenant membership tuple in the running projection; no bypass accepted.
- Frontend architecture exits 1 with 3 pre-existing suites (FE-FOLDER-001/002, FE-SIZE 26); exact identities contain no Payment feature file; no baseline weakened. OpenSpec strict PASS.
- AQ: 01 PASS, 02 FAIL, 03 PASS, 04 PASS, 05 PASS, 06 PASS, 07 FAIL (pre-existing), 08 PARTIAL/NOT_RUN. Official architect gate not run.
- Evidence: `FINAL-CLOSURE-EVIDENCE.md`, `payment-final-*.json|log|txt`, `next-build-final-closure.log`, `payment-tests-final-closure.log`.
- Remaining blockers: concurrent dependency deletion atomicity; view-only authorization projection; pre-existing frontend architecture failures; independent AQ/architect receipt.

## 2026-12-02 TOOBA-PAYMENT-FINAL-VALIDATION (candidate 0128056482e4)

- Exact branch/worktree/candidate verified; pre-existing unrelated dirty files preserved.
- Preflight read-only passed on both DBs; canonical `Prepare` applied `20261202110000_EnforcePaymentMethodReferences` to both; post-check 3 validated restrictive FKs, 0 null reference columns, 3 triggers, zero pending.
- Backend tests 179/179; frontend typecheck/build PASS; strict OpenSpec PASS.
- Payment v2 integrity 71/71 on both editions, including sealed insert/delete ordering and foreign-key rejection of concurrent orphan creation.
- Localization 39/39 on SingleStore; Marketplace UI 26/26; admin/anonymous/seller auth 200/401/403 in both editions.
- View-only v2 NOT_RUN: independent real viewer did not obtain tenant membership in the running projection; no system-role edit/bypass.
- Restored frontend refactors: fulfillment/returns/stories/composition pass; admin 4 failures and critical storefront 1 failure remain.
- Frontend architecture command FAIL: exact debt 23 flat-path/9 export/13 size identities; no Payment identity; no baseline change.
- AQ: 01 PASS, 02 NOT_RUN, 03 FAIL, 04 PASS, 05 PASS, 06 PASS, 07 FAIL, 08 NOT_RUN. Official gate not run.
- Evidence: `FINAL-VALIDATION-EVIDENCE.md`, `payment-integrity-v2-*.json`, `payment-final-localization-tooba_alpha.json`, `payment-ui-final-validation-marketplace-result.json`, `frontend-*-regression.log`, `frontend-architecture-current.log`, `migration-final-validation.log`, `preflight-*.log`.
- Final state: SingleStore preview restored on 3000/5088; no new branch/port/Host/DB; backups retained.

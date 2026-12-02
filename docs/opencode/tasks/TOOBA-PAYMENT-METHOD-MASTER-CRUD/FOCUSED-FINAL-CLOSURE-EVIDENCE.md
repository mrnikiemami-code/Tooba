# TOOBA-PAYMENT-FOCUSED-FINAL-CLOSURE — evidence

Candidate: `94ada137e9891b9a42a61a10f03d6ab3188b99bf` (fast-forwarded; branch `opencode/iso-agents-002`).
Worker status: **FAIL / NOT ACCEPT** — five source regressions are repaired and pass; the independent view-only prerequisite remains unavailable, AQ-07 global debt persists, and the official gate is not run.

## Checkout / runtime
- Exact worktree `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`; branch `opencode/iso-agents-002`; HEAD `94ada137e9891b9a42a61a10f03d6ab3188b99bf`.
- Pre-existing unrelated modified/untracked files were preserved; no source rollback, branch, worktree, port, Host or DB created.
- Existing launcher: SingleStore restored, tenant `store-alpha`, Host `:5088`, Next `:3000`, DB container `postgres-db` (`tooba_alpha` / `tooba_marketplace`).
- Migration not re-applied. Both DBs still report `20261202110000_EnforcePaymentMethodReferences` current; 3 validated restrictive FKs, 0 null reference columns, 3 triggers.

## Five focused frontend regressions — PASS
- `node --test category-admin-form.test.ts product-catalog-admin.test.ts`: **36/36 PASS**, including actual extracted `workspaceStatusLabel` (Draft/Published/Archived Persian) and product public Host projection with camelCase/PascalCase fields.
- `admin-landing-pages.guard.test.ts`: **7/7 PASS**, including actual Persian `اسلایدر اصلی`, chooser labels, no technical leakage, create-wizard handoff scoped/consume-once/invalid-intent behavior.
- `npm run test:critical-storefront`: **20/20 PASS**, including semantic-color guard; no `bg-white` violation remains.
- Evidence: `focused-regressions-final.log`, `landing-focused-final.log`, `storefront-regressions-final.log`.

## Build and unchanged architecture
- Frontend TypeScript: PASS (`TYPECHECK_EXIT=0`).
- Next build: PASS (`BUILD_EXIT=0`); Next restarted on current build.
- Unchanged frontend architecture guard: **FAIL global command**; exact debt **23 flat paths / 9 admin-api exports / 13 size identities**. No Payment identity appears in failures; no baseline/guard change.
- Backend Payment tests (unchanged Payment source): **179/179 PASS** historical/current source.
- Strict OpenSpec remains valid from prior evidence; no guard edits.

## Payment / security historical evidence (source unchanged)
- Payment integrity v2: **71/71 PASS on both editions** at the worker source; atomic insert/delete orderings, FK rejection, method references, hooks/attempts and cleanup.
- Localization: **39/39 PASS** at the worker source; Marketplace UI **26/26 PASS**.
- Admin/anonymous/seller auth: 200/401/403 both editions.
- These are historical evidence for the unchanged Payment source, not rerun against the five unrelated frontend repairs.

## View-only prerequisite — NOT_RUN
- Created a canonical view-only platform role and assigned the real mobile-operator test principal through AccessControl APIs (no direct authorization-table writes, no system-role edits); then restarted the existing Host.
- `payment-final-view-only-v2.cjs` observed viewer list **403 vs 200** before any fixture creation. The actor lacks the tenant#view membership tuple in the running projection; this is not a payment-manage denial. No system-admin role or authorization tables were changed and no bypass was used.
- All view-only API/SQL/browser negatives and read-only controls remain **NOT_RUN** in both editions.

## AQ status
- AQ-01 Localization: **PASS** (historical unchanged Payment source; 39/39).
- AQ-02 Backend integrity/security: **NOT_RUN** (integrity 142/142 historical; real view-only matrix unavailable).
- AQ-03 Frontend layering/refactors: **PASS** (all five affected regressions pass; typecheck/build).
- AQ-04 CQRS/contracts: **PASS** (179 backend tests current source).
- AQ-05 Shared UI: **PASS** (historical payment UI 39+26; affected landing/storefront pass).
- AQ-06 Ownership/OpenSpec: **PASS** (strict valid; no ownership edits).
- AQ-07 Guards/LOC: **FAIL** (23/9/13 exact debt; no Payment identity; no baseline change).
- AQ-08 Runtime/recovery/official gate: **NOT_RUN** (both editions historical; official receipt not run).

## Counts
- Focused frontend regressions: **63 PASS / 0 FAIL** (36 + 7 + 20).
- Payment validation historical: **213 PASS** (integrity 142 + localization 39 + Marketplace UI 26 + auth 6).
- Backend: **179 PASS / 0 FAIL**.
- View-only: **2 NOT_RUN** (single-store attempt blocked before fixtures; Marketplace not executed).
- AQ: **5 PASS / 1 FAIL / 2 NOT_RUN**.

## Remaining blockers
1. Real independent view-only tenant member is unavailable in the running projection; view-only API/SQL/browser acceptance remains NOT_RUN.
2. Global frontend architecture command remains FAIL with 23/9/13 debt identities; no Payment identity and no baseline change.
3. Official eight-AQ architect receipt remains NOT_RUN; worker evidence is not acceptance.
4. Working tree had pre-existing unrelated changes; preserved but not a clean-tree proof.

## Preview
`http://127.0.0.1:3000/fa/admin/settings` → «روش‌های پرداخت» on SingleStore; Host 5088 / Next 3000 healthy.

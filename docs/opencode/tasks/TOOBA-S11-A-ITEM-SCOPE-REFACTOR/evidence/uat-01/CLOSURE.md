# TOOBA-S11-A-ITEM-SCOPE-UAT-01 — Final Owner Items/Conditions Correction — Closure

- Task: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-UAT-01.md` (including U09 amendment)
- Repository: `mrnikiemami-code/Tooba`
- Branch: `opencode/iso-agents-002`
- Required baseline: `91099f0bd7594dafcf97e010453e652b8459151d` (verified ancestor of delivery)
- Frontend build: `36BfxyRZpUr0pGPsQayW2` (`next start` official build)
- Environment: Host `http://localhost:5088`, Next `http://127.0.0.1:3000`, preview `/fa|en|ru/admin/promotions/design-preview`
- Browser evidence: `evidence/uat-01/browser-evidence.json` (33/33 gates pass, 0 console errors) + `screenshots/`
- Final status: **READY_FOR_OWNER_ITEMS_RETEST**

## Independent readback (PostgreSQL, owner-module tables only)

| Scope | Products | Offers | Sellers |
|---|---|---|---|
| All authorized goods (platform) | 567 | 3123 | 6 |
| Dynamic brands Adidas+Apple | 65 | 409 | 5 |
| Dynamic brands Apple+Bosch | 61 | 361 | 5 |
| Dynamic brand ASUS | 9 | 144 | 4 |
| Dynamic brand Canon | 0 | 0 | 0 |
| Direct offers select-all (server-owned set) | 567 | 3123 | 6 |
| Seller-safe scope (`01a030d1-…`, API vs SQL) | 567 | 780 | 1 |

Eligibility CTE (identical rule to resolver): Active Marketplace offer, active Base price in IR/IRR valid now, and an existing `catalog.variants` row (excludes 102 orphan offers).

## Gate results

| Gate | Result | Evidence |
|---|---|---|
| U01 Items exactly three modes, no “undefined”, no clutter, counts + view only | PASS | `browser-evidence.json` U01-*; `screenshots/items-all-fa-1440.png`; rule label shows friendly “قانون بدون نام”/“RULE-B”, no technical RuleId |
| U02 Explicit selection buttons, central dialog, no inline invalid-reference text, real actionable errors | PASS | U02-two-real-brands, U03-U02-replace-add-remove-and-cancel, U02-invalid-selection-rejected-and-delta-bound (400 `promotion.benefit_selection.offer_ineligible`, >200 delta 400) |
| U03 Real counts, recompute on changes, latest request wins, one resolver | PASS | U01-all-real-counts, U03-zero-vs-unavailable, U03-rule-switch-isolation, U03-direct-cancel-preserves-count; independent SQL table above |
| U04 Read-only matched viewer (matched only, server paging 20, search inside result, total, close only) | PASS | U04-readonly-viewer-all (rows 20, page 2 differs, search 851 = SQL, 0 checkboxes/tabs/confirm, no selection mutations), U04-readonly-viewer-dynamic, U04-viewer-direct-readonly |
| U05 Remove total 200 cap; ≤200 IDs per request; server-owned membership | PASS | U05-large-direct-server-owned (3123 selected server-side, max request array 20, no large browser arrays), U05-direct-product-real-counts, U05-seller-isolation-real |
| U06/U09 Quantity condition 1..20 distinct eligible products, per-product rows, sync, block >20/unknown/zero, explicit legacy repair | PASS | U09-quantity-available-9-products (9 ASUS rows), U09-22-products-hides-and-blocks (22 Samsung blocked + option hidden + review block), U09-sync-preserves-values-after-return; model tests 0/1/20/21 in `preview-quantity-condition.test.ts` |
| U07 SetPrice simplification, real price eligibility, participation invalidation, locales/responsive | PASS | U06-setprice-value-only-and-eligible (342 eligible above 1,000,000 IRR), U06-percentage-fixed-regression, U06-price-edit-does-not-mutate-common-scope, U06-participation-real-sellers, U06-customer-targeting-invalidates, U07-en/ru/fa at 1440/390 (+fa 768) |
| U08 Central language registry/shared UI, legacy compact read-only | PASS | `promotion-i18n.log` 10/10; U07-* gate; U07-legacy-readonly-compact |
| U09 | PASS | See U06/U09 rows |

## Test / build evidence

- `backend-promotion-tests.log` — Promotion tests: **143 passed, 6 skipped, 0 failed**
- `backend-guard-tests.log` — architecture guards: **29 passed, 0 failed**
- `typecheck.log` — `tsc --noEmit` clean
- `focused-tests.log` — frontend focused tests: **180 passed, 0 failed**
- `promotion-i18n.log` — locale parity: **10 passed**
- `frontend-build.log` — official `npm run build` succeeded (build id above)
- `health-host-5088.json`, `health-next-3000.json` — both healthy at closure

## Fixes applied during this closure (root causes)

1. `preview-owner-condition-editor.tsx` — quantity input rejected every digit because the guard regex was `/^d*$/`; corrected to `/^\d*$/`, restoring per-product quantity persistence and sync preservation.
2. Catalog candidate queries (`CatalogItemScopeQuery.cs`) — EF Core could not translate `Contains`/`Where`/`OrderBy` over the projected `NamedCandidate` record, causing HTTP 500 on product/variant picker open; filters and ordering now run on the entity query before projection.
3. Items rule header and rule selector — no longer render the technical RuleId; friendly name or the central “unnamed rule” label only.
4. Participation — removed the visible seller UUID and replaced the raw-ID fallback with the central localized seller label.

## Known limits (unchanged product scope)

- Preview campaign authoring stays in browser memory; only item-scope selection sets, sessions and operations persist server-side (new generic tables).
- Resolver reads live Catalog/Offer/Pricing data; selection membership is capped at 500,000 server-side (no live 500k load test was run).
- No production checkout/settlement integration was added or exercised.

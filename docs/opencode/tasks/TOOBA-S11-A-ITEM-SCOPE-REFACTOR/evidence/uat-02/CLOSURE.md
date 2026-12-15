# TOOBA-S11-A — OWNER-UAT-02 Final Closure

- Task: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-UAT-02-DIRECT-FIX.md`
- Repository: `mrnikiemami-code/Tooba` · Branch `opencode/iso-agents-002`
- Required architect commit: `b4b3de907aad9ad2129832cfc40ba5258e7532bf` (verified ancestor of HEAD after fast-forward)
- Previous accepted baseline: `d9dc6638c325b8ed71668bec4ae86dcdc5b78cb7` (UAT-01 evidence untouched)
- Frontend build: `wDKZYpEWJ7hmtXM2qq5GK` (`npm run build` + `next start`)
- Browser: Chromium against `http://127.0.0.1:3000`, Host `http://localhost:5088`
- Browser evidence: `browser-evidence.json` — **20/20 checks pass, 0 console errors**

## Residual defect fixed during closure

`preview-set-price-fields.tsx` destructured a `scopeState` prop that was missing from its TypeScript props type, so the architect's source did not compile (`tsc --noEmit` errors in `preview-benefit-type-editor.tsx` and `preview-set-price-fields.tsx`). Added the missing `scopeState?: ItemScopeResolutionState` prop type; no behavioural redesign. One model assertion was added for the 20-target boundary.

## Acceptance matrix

| Gate | Result | Evidence |
|---|---|---|
| G01 Synchronization: fast-forward, architect ancestor, changes since `d9dc6638c` reviewed, prior evidence preserved | PASS | `git merge-base --is-ancestor b4b3de907 HEAD`; UAT-01 directory unchanged; 19-file architect diff reviewed |
| G02 Selection grid: button contrast, selected/unselected states, 20+ consecutive toggles, no candidate reload/scroll/pager/session reset, search/paging/selected-only/bulk/clear/confirm/cancel, shared grid compatibility | PASS | `G02-mode-contrast-and-empty-direct-zero`, `G02-checkbox-toggles-stable`, `G02-search-page-selected-bulk-clear-cancel`; clear button contrast **6.47:1 (AA pass)** in `clear-button-contrast.json`; shared-grid suite 114 pass |
| G03 SetPrice availability 0/1/20/59/60/61, real Offer identities + bundles, no silent execution/disappearance, no stale-draft bypass | PASS | Browser: 0 (`G03-zero-targets-hidden`), 1 (`G03-G04-one-target-editor-no-pickers`), 60 (`G03-G04-sixty-actual-rows`), 61 (`G03-61-hidden-and-blocked-and-preserved` — catalog entry hidden, direct edit blocked, review blocked, both benefits preserved); model 20/59/60/61 in `preview-model-item-scope.test.ts` |
| G04 Price editor: Items-only selection, no pickers in authoring, auto rows with product/variant/seller/current/special, individual + group pricing, invalid group leaves rows, valid-before-save, strict reduction, save revalidation, scope never expanded/narrowed, no catalog reload on keystrokes | PASS | `G03-G04-one-target-editor-no-pickers` (0 picker controls), `G04-group-individual-no-reload` (0 reloads, skipped-row feedback, individual preserved), `G04-valid-save-one-row`, `G03-G04-sixty-actual-rows` (60 real rows), `G03-61-hidden-and-blocked-and-preserved` (stale scope blocked at review), save path re-reads resolver rows and `scopedPriceDraftMatches` |
| G05 Bundles: Items-exclusive selection, central paginated dialog, rows in special-price table, individual/group pricing, gift-bundle untouched, no fabricated live bundle contract | PASS | `G05-bundle-items-and-price-row-preview-only` (3 preview bundles, 1 selected, 0/0/0 live counts, 1 bundle price row, explicit preview-only label, review fail-closed), `G05-gift-bundle-unaffected`; reference kinds audited: seller/brand/category/product/variant/market/offer only — no bundle read contract |
| G06 Fixed amount: once/repeating, labeled quantity «به ازای هر چند عدد کالای مشمول؟», total eligible units, authored cap, never above eligible subtotal, per-unit removes repeat/stale step and cap | PASS | `G06-fixed-ui-once-repeat-per-unit` (label exact, repeat hidden at per-unit, once+cleared on return); mandatory 2+3+4=9 / 50k per 3 → 50k, 150k, cap 2 = 100k, per-unit 450k and non-eligible exclusion in `preview-model-item-scope.test.ts` (model test); authored cap UI exists in Limits (`benefit-repeat-limit-*`) and compute caps by `repeatCap` |
| G07 Architecture: stale responses guarded, independent RuleId scopes, seller authorization/participation invalidation preserved, bounded payloads, 20-product quantity regression, central i18n/components | PASS | 0 candidate requeries and bounded payloads (`G07-bounded-payloads-and-no-reload`: max array 20, max request 811 bytes); quantity gate still available on 9-product ASUS scope (`G07-quantity-regression-and-dynamic-counts`); resolution hook dedupes unchanged rules and aborts stale requests (debounced 150 ms, latest key wins); locales/responsive `G07-en/ru/fa-1440/390` |
| G08 Verification/deployment: typecheck, focused + shared-grid tests, i18n, Chromium acceptance, network counts, locales, official build, preview refresh, health, commit/push | PASS | See test table below; build `wDKZYpEWJ7hmtXM2qq5GK`; Host `{"status":"ok"}`, Next 200; evidence pushed; remote SHA equals HEAD |

## Network measurements (`browser-evidence.json`)

- 42 consecutive selection writes (20 select + 20 deselect + 2 single-row probes) produced **42 `/delta` POSTs and 0 candidate requeries**.
- Max request array in any item-scope payload: **20** (2,000-ID cap far below the 200/request API bound); max request body **811 bytes**.
- Price input typing produced **0 `/resolve` or `/matched` requests**; price editor reads are keyed on commercial scope identity + fingerprint + culture, not price values.
- Session totals across all flows: 109 delta, 19 candidates queries (page/search/dialog opens), 11 resolve, 8 matched (price table pages), 1 select-all (3,123 offers server-side), 3 clear, 19 probe.
- Bulk select-all of **3,123 real offers** inserted server-side; browser payload stayed bounded; clear and cancel restored 0 without leaking membership.

## Test and build results

| Item | Result | Log |
|---|---|---|
| `tsc --noEmit` | clean | `typecheck.log` |
| Focused promotion + i18n tests | **183 passed / 0 failed** | `focused-tests.log` |
| Shared grid/data-grid/condition tests | **114 passed / 0 failed** | `shared-grid-tests.log` |
| Promotion i18n parity | **10 passed / 0 failed** | `promotion-i18n.log` |
| Official `npm run build` | success, build `wDKZYpEWJ7hmtXM2qq5GK` | `frontend-build.log` |
| Host health | `{"status":"ok"}` | `health-host-5088.json` |
| Next preview | HTTP 200 | `health-next-3000.json` |

## Explicit limitations (unchanged, reported separately)

- **500K scale**: membership is server-owned with a 500,000 cap and 200 IDs per request, but no live 500K load test was executed; measurements above are bounded real-data flows (3,123 offers).
- **Seller pagination**: participation candidates remain a bounded first-page sample (max 20) until server seller paging is connected; the affected-seller derivation itself is real.
- **Bundle catalog**: no authoritative bundle read contract exists in the audited reference adapters; selection and prices remain explicitly preview-only and review fails closed. No bundle settlement is claimed.
- Preview campaign authoring remains browser-memory; only item-scope selection sets/sessions persist. Mixed UOM and cross-seller settlement are outside preview. No production checkout/settlement integration.

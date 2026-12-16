# TOOBA-S11-A — OWNER-UAT-03 Final Closure

- Task: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-UAT-03.md`
- Repository: `mrnikiemami-code/Tooba` · Branch `opencode/iso-agents-002`
- Required baseline: `7caa9f2f1dda6af6920d6fdbbefaed605c8cd317` (verified ancestor; the task doc's implementation baseline `52fcf45c3` is also an ancestor)
- Frontend build: `rwbRJUYrrY2j3xgBIBy9K` (official `npm run build` + `next start`)
- Browser evidence: `browser-evidence.json` — **29/29 checks pass, 0 unexpected console errors** (1 expected injected 500 during the explicit retry check)
- Preview: `http://127.0.0.1:3000/fa/admin/promotions/design-preview` · Host `http://localhost:5088` healthy
- Final status: **READY_FOR_OWNER_UAT_03**

## What changed

### U01 — Stable selection dialog (shared component)
`AppGridSelectionDialog` now serializes ordinary server-backed selection writes through a coalescing queue:
- Checkbox intent is owned optimistically by the shared grid while pending; authoritative membership is applied only on external loads (probe, bulk, clear, page change), so late reconciliations cannot drop rapid clicks.
- A delta ack acknowledges only the intent actually sent; newer queued intent is flushed next against the acknowledged revision (single writer, revision guards intact, deltas remain chunked ≤200).
- Ordinary deltas no longer toggle `serverBusy`; toolbar/buttons keep their disabled state, geometry, color and position. The clear button always renders (reserved layout) and a fixed-size subtle sync dot indicates pending writes without layout shift.
- Confirm, cancel, clear, selected-tab switch, bulk preview and select-all all await the pending flush in explicit order; a failed write reverts to the acknowledged page and surfaces one explicit retry action (no automatic retry beyond the adapter's idempotent operation id). Fixed a state-setter bug where the retry callback was auto-invoked as a React updater.
- Regression covered by the unmodified shared-grid suite and the browser measurements below.

### U02 — Paginated special-price editor
- 60 real Offer rows render as **3 pages × 20** with localized total (`60 مورد`) and pager (`صفحهٔ 1 از 3`), separate columns for **item, variation, seller, current price, special price**.
- Edits persist across pages by stable row key; group price applies to every row in the bounded set (including off-page rows); invalid group price leaves rows untouched with central feedback; off-page invalid rows block saving; scope change blocks stale save with the central stale-scope message; 61 targets remain hidden/blocked while preserving the existing benefit.
- No refetch on price typing or page navigation (`priceRefetch=0`).

### U03 — Central localized money input
New central `design-system/primitives/money-input.tsx` + `lib/i18n/money-input.ts` (registry culture digits/separators, grouping while editing and on blur, paste normalization for Persian/Arabic/ASCII digits and separators, caret-anchored edits, trusted-display grouping vs strict paste, trusted currency `decimalPlaces`, canonical numeric value internally, invalid text stays visibly invalid and never becomes another amount). Applied to: group special price, per-row special price, fixed amount, limits individual-cap, shipping fixed amount, cashback fixed amount and tier fixed component. Smoke evidence in `extra-money-smoke.json`.

### U04 — Fixed amount: three direct modes and complete-combination repeat
- Exactly three direct choices when eligible: `مبلغ ثابت روی مجموع کالاهای مشمول`, `به ازای هر واحد کالا`, `تکرارشونده (ترکیب کامل کالاها)`; the separate receipt selector and scalar repeat-step input are removed.
- Repeating mode appears only for a known valid authorized scope of 1..50 distinct eligible products (resolver product list raised to a bounded 50); hidden at 0, >50 (Nestle 52 actual), loading/unknown/invalid, and for variant-specific or bundle-mixed scopes (fail closed).
- One required quantity input per distinct product keyed by stable product id, paginated 20 rows (actual 41-product Adidas scope → 20/20/1 pages with values preserved across pages). Scope changes preserve unchanged quantities by product id, require new entries and block save until complete; >50 scope hides repeating and blocks the preserved configuration without dropping or converting it.
- Formula: `repetitions = min_i floor(purchased_i / required_i)` across eligible Offer lines (same product across multiple eligible Offers accumulates), fixed amount × repetitions, capped by authored Limits repeat cap and eligible subtotal, deterministic line allocation; missing product → 0 repeats; extras do not add repetitions. Legacy aggregate repeat configurations remain distinguishable, keep historical read computation only, and are blocked with an explicit repair prompt (never implicitly translated into product rows). Participation material-terms fingerprint already includes rule rewards/scope fingerprints, so new quantities and mode invalidate consent.

## Gate matrix

| Gate | Result | Evidence |
|---|---|---|
| U01 stable selection dialog | PASS | `U01-burst-stable-no-flicker` (10 rapid toggles → count 10, 6 coalesced delta writes, 0 candidate queries, 0 button flicker mutations, identical confirm/cancel/clear rects & styles), `U01-sequential-toggles-and-same-row` (22 toggles + same-row double → count 10, 0 candidate queries during toggles), `U01-selected-only-view` (10 rows), `U01-clear-during-pending`, `U01-confirm-awaits-pending` (5/5/3), `U01-cancel-safe-ordering` (base preserved 5), `U01-error-retry` (explicit retry → 4), `U01-bulk-and-cancel-base` (3,123 server select-all, clear, cancel) |
| U02 special-price pagination | PASS | `U02-sixty-pagination-columns-money`, `U02-cross-page-edits-preserved` (priceRefetch=0), `U02-off-page-invalid-blocks-save`, `U02-scope-change-blocks-stale-save`, `U02-61-hidden-blocked-preserved` |
| U03 central money | PASS | `U03-money-fa` (`۱٬۲۰۰٬۰۰۰`), `U03-money-en` (`1,200,000`), `U03-money-ru` (`1 200 000`), Persian paste normalization, malformed paste `12,34` kept invalid with `aria-invalid=true`; `U03-limits-money-input-central`; `extra-money-smoke.json` (shipping/cashback); model tests for precision, caret, overflow, zero/empty |
| U04 three fixed modes | PASS | `U04-three-direct-modes-and-money` (3 options, `۵۰۰٬۰۰۰`, no scalar step input), `U04-combination-authoring-two-products`, `U04-scope-change-preserves-blocks-new` (values `2`,`3` preserved, new row empty blocks save, reward retained), `U04-over-fifty-hides-blocks-preserves` (52 products → 2 modes, blocked, review error), `U04-forty-one-product-pages-preserve`, `U04-zero-hidden-nine-available`; model tests for 0/1/20/21/50/51/unknown/invalid/ambiguous, mandatory 2+3+1 complete-combination example (1,000,000; cap 1 → 500,000; missing → 0), duplicate Offers, non-eligible lines, legacy repair, fingerprint invalidation |
| U05 acceptance/delivery | PASS | typecheck, focused 192, shared grid 114, i18n 10 (previous 183/114/10 preserved and extended), official build `rwbRJUYrrY2j3xgBIBy9K`, preview refreshed, Host/Next health, Chromium evidence 29/29, remote SHA verified |

## Actual vs model-only boundaries

- **Browser with real resolver data**: 0 products (Canon), 2 and 3 products (direct product selection, scope change), 9 (ASUS), 41 (Adidas, 3 pages), 52 (Nestle, hidden); 59/60/61 special-price targets.
- **Model-only (clearly labelled)**: repeat-mode product boundaries 1, 20, 21, 50, 51 and unknown/invalid/ambiguous states — no real catalog scope with those exact distinct-product counts existed; complete-combination arithmetic, cap, missing product, duplicate Offers, legacy repair and fingerprint invalidation are model-verified; the browser sample cart cannot represent real product UUIDs, so live numeric simulation remains model-only.

## Network measurements (`browser-evidence.json`)

- 10-click burst: **6 `/delta` writes, 0 candidate queries**; 22-toggle window: 22 `/delta`, 0 candidate queries during toggles; max request array **20**, max request body **811 bytes** (UAT-02 baseline was 42 serialized writes for 42 toggles).
- Clear during pending: 5 delta + 1 clear; confirm during pending: 5 delta + 1 commit; cancel during pending: 3 delta then cancel preserving base.
- Bulk selection: 1 select-all (3,123 offers server-side) + 1 clear; no browser ID arrays.
- 60-row pagination: 47 deltas for 60 individual toggles across 3 pages, 4 page candidate reads, 3 matched pages for table load; **0 matched/resolve requests during price typing or page switching**.
- Seeded error check: one 500 response, reverts to acknowledged page, explicit retry sends the same idempotent operation and succeeds.

## Test and build results

| Item | Result | Log |
|---|---|---|
| `tsc --noEmit` | clean | `typecheck.log` |
| Focused promotion + i18n tests | **192 passed / 0 failed** | `focused-tests.log` |
| Shared grid/data-grid/condition tests | **114 passed / 0 failed** | `shared-grid-tests.log` |
| Promotion i18n parity | **10 passed / 0 failed** | `promotion-i18n.log` |
| Backend Promotion tests | 143 passed / 6 skipped / 0 failed | captured at host rebuild |
| Official `npm run build` | success, build `rwbRJUYrrY2j3xgBIBy9K` | `frontend-build.log` |
| Host health | `{"status":"ok"}` | `health-host-5088.json` |
| Next preview | HTTP 200 | `health-next-3000.json` |

## Explicit remaining limitations

- 500K live scale is still not load-tested (server-owned membership cap unchanged; measurements above use 3,123 real offers).
- Seller participation pagination remains a bounded first page.
- No authoritative bundle catalog contract exists; bundle selection remains explicitly preview-only and fail-closed.
- Campaign authoring remains in browser memory; durable campaign persistence and production checkout/settlement integration are out of scope and not declared complete.
- Mixed-seller settlement and mixed-unit conversion policies are not invented; unsupported contexts fail closed.

# TOOBA S11-A — Owner Final Tier Correction: Authoritative Quantity Precision

- Task: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-TIER-QUANTITY-PRECISION.md`
- Baseline / verified HEAD: `f35f0156d87cfc206b7c9bf978491347eb85f2d3` (fast-forward check: repository already at required SHA)
- Branch: `opencode/iso-agents-002`
- Frontend build: `I6VJJc4mQgKdzsKoHStSm` (one official `npm run build`; refreshed Next `:3000`; Host `:5088` rebuilt and healthy)
- Status: **READY_FOR_OWNER_TIER_QUANTITY_PRECISION_UAT**

## Backend — authoritative precision over full eligible paid scope

- `ICatalogItemScopeQuery.GetQuantityPrecisionAsync` computes one aggregate maximum effective supported quantity decimal precision over **every distinct variant/product** in the resolved eligible scope (chunked; no 50-row cap), never from names/currency/samples.
- Trusted source contract: `CatalogProduct.QuantityDecimalPlaces` (0..6) + `CatalogProduct.QuantityStep` + existing `Catalog.UnitOfMeasure` record. Effective product precision = `min(DecimalPlaces, scale(QuantityStep))` when a step exists; step scale > decimal places, invalid step, out-of-range precision, missing variant/product/UOM records all return **unknown** (`Authoritative=false`, null) — never fabricated as whole-unit.
- `PromotionItemScopeResult.QuantityDecimalPlaces` is nullable; `ItemScopeResolver` adds it to the existing fingerprint (`q<precision>` / `qunknown`) so changed precision terms invalidate resolution.
- Empty valid scope resolves 0 (whole), invalid scopes expose null; existing scope modes, authorization, pagination and selection endpoints unchanged.
- Live DEV verification: all-scope `567 products / 3123 offers` returns `quantityDecimalPlaces: 2` (566 whole products + 1 fractional `kg` product beyond the 50-row display cap); whole-only Nestlé brand `52 products` returns `quantityDecimalPlaces: 0`.

## Frontend — conditional fractional tier quantities

- `item-scope-api.ts` parses `quantityDecimalPlaces` (safe integer 0..6) else `null`; never defaults missing metadata to whole.
- `preview-tier-v2.ts`:
  - `previewTierQuantitySupport` maps ready authoritative scope precision, pending/unavailable/unknown fail-closed states.
  - Bounds validate exactly at allowed precision (min of stored design precision and live scope precision), inclusive; `2.5` rejected for whole-only scope; excess precision/malformed/zero/negative rejected.
  - Overlap uses scaled-integer inclusive comparison (`1..2.500` vs `2.501..5` at precision 3 non-overlapping; shared boundaries overlap).
  - Evaluator computes covered quantity in actual quantum `10^-precision` with scaled safe integers and cross-reduced exact minor allocation (no IEEE boundary drift); integer `+1` convention preserved for precision 0. Mandatory integer 800k/850k fixture unchanged; amount basis unchanged.
  - Explicit `design.quantityPrecision` stores validated precision; existing tierVersion 2 data without it defaults to whole units. Scope change to whole-only blocks prior decimal tier with stored values preserved (no rounding/dropping).
  - New issues `tier-v2-quantity-pending/unavailable/precision` enforced at editor finish, benefit save, campaign review and evaluator fail-closed check.
- Editor passes `itemScope`/`scopeState` through the existing benefit editor; `inputMode="decimal"` only when authoritative precision > 0 else `numeric`; locale-aware digits/decimal separators (FA `۲٫۵`, EN `2.5`, RU `2,5`) with raw editing preserved, per-field invalid state; existing segmented radio groups and card borders untouched; localized FA/EN/RU messages added centrally.
- No shared design-system/grid/modal/pager component changed.

## Actual verification results

| Check | Result | Evidence |
|---|---|---|
| Backend build (Host full build before restart; module re-build log) | 0 errors | `backend-build.log`; Host `:5088` healthy |
| Frontend `tsc --noEmit` | clean | `typecheck.log` |
| Focused promotion/design-preview/admin-promotions/i18n tests | **201 passed / 0 failed** | `focused-tests.log` |
| Promotion i18n parity | **10 passed / 0 failed** | `promotion-i18n.log` |
| Official fast build (`npm run build`) | success, build `I6VJJc4mQgKdzsKoHStSm` | `frontend-build.log` |
| Host `:5088` / Next `:3000` | `{"status":"ok"}` / 200 on preview | `health-host-5088.json`, `health-next-3000.json` |
| Browser precision acceptance (Chromium) | **15/15 pass, 0 console errors** | `browser-evidence.json`, `screenshots/` |
| Existing quantity 40/10 browser regression | 4/4 pass, 0 console errors | `quantity-40-regression-browser-evidence.json` |
| Repeating fixed 50-product cap / 8-row pages | model tests pass in focused suite (`preview-fixed-combination.test.ts`) | `focused-tests.log` |

Browser checks: all-scope authoritative precision 2 beyond 50 products; Persian raw typing `۲٫۵`; fractional tiers `1..2.5` and `2.51..5` saved; whole-only Nestlé scope returns precision 0, marks retained `2.5` invalid without dropping it, blocks finish, rejects fresh `2.5`; missing metadata pending state shows local message, numeric input and blocks save; segmented native hidden radios with arrow-key navigation and single borders verified FA/EN/RU; EN `2.5` and RU `2,5` save correctly.

## Notes / scope limits

- No missing source contract: Catalog/Offer/UOM precision metadata existed and was used authoritatively; no fabrication was needed.
- Existing separately identified gift Offer contract blocker and funding/legacy precision limitations remain unchanged and out of scope.
- No new branch/worktree/port/database/Docker rebuild; no shared component changes.
- Stop for owner UAT.

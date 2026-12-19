# TOOBA S11-A — Owner Final Tier Correction: Authoritative Quantity Precision

- Task: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-TIER-QUANTITY-PRECISION.md`
- Branch: `opencode/iso-agents-002`
- Verified HEAD: `9159d61f50f468d99a0ecfe10aa031f3d0607fc5` (contains required architect SHA `f35f0156d` and the precision commit `f6d2d23e1` as ancestors; source tree clean — precision implementation unchanged since `f6d2d23e1`)
- Frontend build: `n4sbyxYsb_BayRZluUPhy` (one official `npm run build`; refreshed Next `:3000`; Host `:5088` started from existing Debug output, healthy)
- Status: **READY_FOR_OWNER_TIER_QUANTITY_PRECISION_UAT**

## Implementation summary (already committed at HEAD)

- **Backend authoritative precision**: `ICatalogItemScopeQuery.GetQuantityPrecisionAsync` computes one aggregate maximum effective quantity decimal precision over the FULL eligible paid scope (chunked, no 50-row cap) from `CatalogProduct.QuantityDecimalPlaces` (0..6), `QuantityStep` and existing `UnitOfMeasure` records. Effective = `min(DecimalPlaces, scale(Step))`. Missing/invalid metadata returns **unknown** (`Authoritative=false`, null) — never fabricated as whole. `PromotionItemScopeResult.QuantityDecimalPlaces` is nullable; `ItemScopeResolver` includes it in the fingerprint (`q<precision>` / `qunknown`) so precision changes invalidate resolution.
- **Frontend conditional fractional bounds**: `item-scope-api.ts` parses `quantityDecimalPlaces` (safe int 0..6 else null). `preview-tier-v2.ts` maps authoritative/pending/unavailable, validates at exact precision (inclusive), computes overlap and covered quantity with scaled safe integers and exact minor allocation (no IEEE drift, integer +1 convention preserved for precision 0), stores validated `design.quantityPrecision` (tierVersion-2 default whole), and exposes `tier-v2-quantity-pending/unavailable/precision` issues enforced at editor finish/save/review/evaluation. Benefit editor passes `scopeState`, uses `inputMode=decimal` only when precision > 0 else `numeric`, locale-aware digits/separators, per-field invalid marking without rounding/dropping retained values on scope change. No shared design-system/grid/modal/pager changes.

## Actual verification results (this round)

| Check | Result | Evidence |
|---|---|---|
| Focused promotion tests (`preview-tier-v2`, `preview-model-item-scope`, `preview-quantity-condition`) | **35 passed / 0 failed** | `01-focused-tests.log` |
| Frontend `tsc --noEmit` | clean (exit 0) | `02-typecheck.log` |
| Official fast build (`npm run build`) | success, BUILD_EXIT=0, i18n 10/10, build `n4sbyxYsb_BayRZluUPhy` | `03-official-fast-build.log` |
| Next `:3000` refreshed | Ready, 200 on preview | `04-next-3000.log`, `health-next-3000.json` |
| Host `:5088` started (existing Debug output) | `{"status":"ok"}` 200 | `05-host-5088.log`, `health-host-5088.json` |
| Browser precision acceptance (Chromium) | **15/15 pass, 0 console errors** | `06-browser-acceptance.log`, `browser-evidence.json`, `screenshots/` |
| Existing quantity 40/10 regression | **4/4 pass, 0 console errors** | `07-quantity-40-regression.log` |
| Repeating fixed 50-product cap / 8-row pages | **8/8 pass** | `08-fixed-combination-50x8.log` |

## Browser checks (from `browser-evidence.json`)

- All-scope (567 products / 3123 offers) resolves `quantityDecimalPlaces: 2` (one fractional product beyond the 50-row display cap); whole-only Nestlé scope (52 products) resolves `0`.
- FA: decimal input mode; raw Persian typing `۲`→`۲٫`→`۲٫۵` preserved; fractional tiers `1..2.5` and `2.51..5` saved without overlap.
- Whole-only scope change: prior `2.5` retained in input but marked `aria-invalid`, numeric input mode, finish blocked with local error; fresh `2.5` rejected.
- Unknown precision (field stripped from response): local pending note shown, numeric input, save blocked.
- EN `2.5` and RU `2,5` saved correctly.
- Two compact segmented groups: 2 basis + 2 mode radios, native radios visually hidden, single 1px border (fieldsets 0px), ArrowRight/ArrowLeft keyboard navigation works — FA/EN/RU.

## Notes / scope limits

- No missing source contract: Catalog/Offer/UOM precision metadata existed and was used authoritatively; no fabrication needed.
- Pre-existing separately identified gift Offer contract blocker and funding/legacy precision limitations remain unchanged and out of scope.
- No new branch/worktree/port/database or Docker rebuild; no shared component changes. The only environment action taken was recovering a crashed Docker Desktop (removed corrupt local IPC socket directories under `%LOCALAPPDATA%\Docker\run` and `%LOCALAPPDATA%\docker-secrets-engine`); no images, containers or the database were rebuilt.
- Stop for owner UAT.

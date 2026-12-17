# TOOBA-S11-A — Final Gift Polish & Shipping Benefit Acceptance

- Repository: `mrnikiemami-code/Tooba`
- Branch: `opencode/iso-agents-002`
- Architect SHA (required): `46a0299101c641bb0a7e11030188b3e93b3c764e`
- Owner baseline SHA: `495901ff1` (gift/shipping specification document commit line)
- Source SHA delivered (HEAD): `33bb77bad311cdbed5831871188b0e2334aeeffe`
  - Single source commit on top of architect SHA: fail-closed mixed-seller shipping quote guard + fee caps + regression tests (`preview-model-rewards.ts`, `preview-model-simulation.ts`, `preview-model-shipping-financial.test.ts`).
  - All requested UI source corrections were already implemented by the architect in commits `6cda20ac8..46a029910`.
- Spec: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-GIFT-FINAL-AND-SHIPPING-UAT.md`
- Final status: **READY_FOR_OWNER_GIFT_AND_SHIPPING_UAT** (with separate contract blockers below)
- Preview: `http://localhost:3000/fa/admin/promotions/design-preview`

## Runtime / Delivery

- ONE official Fast Build (`npm run build`, exit 0): `fast-build.log`
  - Build ID: `e4-kKDIEZGoK24xHANVrx` (`src/frontend/.next/BUILD_ID`)
  - `prebuild` ran i18n tests; build compiled successfully.
- Existing Next :3000 refreshed on this build; `GET /fa/admin/promotions/design-preview` → 200.
- Existing Host :5088 left running and healthy; `GET /health` → 200.
- No new branch, worktree, port, database, or Docker rebuild.
- No shared component, style, selection grid, pager, modal, or global i18n changes beyond the architect's design-preview scope. `src/frontend/design-system` untouched.
- Pre-existing dirty logs and untracked files in the working tree were preserved untouched and not staged. Prior accepted evidence under `evidence/unified-gifts/` was restored to its committed state after re-running its scripts.

## Automated Tests (recorded in this evidence directory)

| Suite | Command (from `src/frontend`) | Result | Log |
|---|---|---|---|
| Typecheck | `npm run typecheck` | exit 0, clean | `typecheck.log` |
| Gift-focused tests | `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-model-gifts*.test.ts ...` | 14/14 pass | `focused-gift-tests.log` |
| Shipping model/financial tests | `preview-model-shipping-financial.test.ts` | 4/4 pass | `shipping-financial-tests.log` |
| Shipping model subset | shipping-related preview tests | 30/30 pass | `shipping-model-tests.log` |
| Full design-preview suite | `node --experimental-strip-types --test app/admin/promotions/design-preview/*.test.ts` | 181/181 pass | `full-preview-tests.log` |
| Promotion i18n tests | `npm run test:promotion-i18n` | 10/10 pass | `i18n-tests.log` |

New financial/model guards covered by `preview-model-shipping-financial.test.ts`:
- Free = eligible fee; percentage = fee × rate (bps); fixed = min(amount, fee); never negative.
- Zero fee, unmatched method, empty selected scope, stale/retired method identity (with or without `design.methodMode`) → 0 (never collapse to "all").
- Invalid quote (`NaN`, `Infinity`, negative), invalid rate (`0`, `-100`, `>100%`, non-integer bps), invalid amount (`0`, negative) → no discount.
- Stacked shipping discounts capped at the fee; funding reconciliation `platform + seller + partner = benefit = awarded`; goods subtotal, line discounts, line payable unchanged; simulation consistency holds.
- Mixed-seller scoped quotes without authoritative per-shipment attribution fail closed (`PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER`); platform/all-method and true single-seller cases preserved.
- Marketplace participation admits only sellers that accepted terms and still fails closed for unattributed mixed-seller quotes.

## Actual Browser Evidence (real Chromium, refreshed build)

All sections run against `http://127.0.0.1:3000`; viewport 1440×1000 desktop and 390×844 mobile; locales FA/EN/RU. Zero console/page errors recorded in every suite.

| Suite | Script | Result | Log / evidence |
|---|---|---|---|
| Final gift + shipping gates (new) | `verify-gift-final-and-shipping.cjs` | **27/27 pass**, consoleErrors 0 | `gift-shipping-browser-run.log`, `gift-shipping-browser-evidence.json`, `screenshots/` |
| Prior sample isolation gates | `verify-gift-sample-selection.cjs` | **10/10 pass**, consoleErrors 0 | `prior-gift-sample-selection.log` |
| Prior unified gift gates | `verify-unified-gifts.cjs` | **28/28 pass**, consoleErrors 0 | `prior-unified-gifts.log` |

### Gift gates (actual browser, labelled design-sample mode)

- Weighted sample tea shows individual trusted precision 2: inputmode `decimal`; FA accepts and keeps `۰٫۲۵` / `۲٫۵`; EN `0.25` / `2.5`; RU `0,25` / `2,5`; `2.555`/`2,555`, `0`, negative, and malformed values are marked `aria-invalid` and retained raw.
- Whole product offer and complete bundle inputs are `numeric` and reject fractions (`1.5` invalid, integers valid).
- Invalid raw quantity survives page changes; save is blocked by the sample-save block message and the editor cannot hide a hidden last valid quantity; once fixed (`۲٫۵`) the field recovers.
- Combined limit 20 with 12 offers + 8 bundles, selected list paginates 8/8/4 (`صفحه 1 از 3|صفحه 2 از 3|صفحه 3 از 3`).
- Trash2 remove action in both gift-product and gift-choice editors: `BUTTON`, no text, single `aria-hidden` SVG, localized `aria-label` "حذف …" and `title="حذف"`, `tabIndex=0`, red hover color change `rgb(113,113,122) → rgb(185,28,28)`; keyboard Enter (product editor) and Space (choice editor) remove the focused row while preserving remaining rows, order, and quantities (`rows 8/8/3`, count 19/20, clamp to `صفحه 2 از 2` with 16/20 and 8 rows).
- Modal cancel and reopen preserve selection, row order, and quantities in both editors.
- Customer-choice editor: 5 columns, fixed note, no repeat section, mixed offer+bundle selection in labelled sample mode, no quantity inputs, cancel keeps selection.
- Sample isolation: saving either editor is blocked with the localized sample-prohibition message and persists zero benefits (no real Offer/Bundle/Inventory contract claimed).

### Shipping gates (actual browser)

- Exactly two segmented radiogroups (discount type / method scope), zero `<select>` elements, default free + all, no amount/rate inputs or method options in default state, full-width editor body (1021/1021), same two footer buttons, no extra card.
- Discount modes: free saves `رایگان`; percentage uses localized MoneyInput with `%` suffix/title, max 2 decimals (`12.5`/`12,5` valid; `12.345`/`12,345` invalid raw retained), `101` blocked, `0` blocked, valid `۱۲٫۵` saves `12.5%`; mode switch clears the irrelevant input and its error so free saves.
- Fixed mode: campaign currency suffix rendered separately (`ریال` FA / `Iranian Rial` EN/RU) after campaign currency is selected in Basic; fractional amount `1.5` invalid and blocked; localized `۲۰۰۰۰۰` valid and saves as `200000 ریال`; selected scope shows 3 compact checkbox labels with sample note and zero non-checkbox inputs; empty selected blocks save; selecting methods then switching to all clears the selection (switching back shows none checked); selecting pickup saves.
- Existing selected identities preserved on editing a duplicated fixture with `targetMethods ["express","standard"]`: selected+free initially, unchanged across percentage/free toggles.
- Mobile 390 FA shipping: no document horizontal overflow (373/390), editor width 283, both radiogroups visible, 3 checkboxes.
- FA/EN/RU method labels and sample notes localized; EN and RU fixed+selected saves succeed.

### Actual vs model-only evidence

- **Actual browser evidence:** all gift selection/precision/delete/pagination/modal/choice/sample-blocked gates and all shipping editor control/localization/invalid/empty/identity/mobile gates above.
- **Model-only evidence:** shipping quote arithmetic (free/percentage/fixed over eligible fee, caps, zero/unmatched/stale methods, stacked discount cap, funding reconciliation, goods unchanged, mixed-seller fail-closed, marketplace participation) is verified by unit tests in `preview-model-shipping-financial.test.ts` (4 tests, 30 shipping model tests, 181 full preview tests). The simulator tab is fixture/design-only and the preview does not execute live checkout quotes, so no browser claim is made for quote arithmetic.

## Contract Blockers (separate from UI acceptance)

1. **BLOCKED_SHIPPING_AUTHORIZED_METHOD_READ_CONTRACT** — No store-level read contract for authorized, seller/market-scoped active shipping methods exists in the current source. Preview preserves three clearly labelled sample methods (FA «پست پیشتاز/پست عادی/تحویل حضوری», EN "Express post/Standard post/Pickup", RU "Экспресс-почта/Обычная почта/Самовывоз") with explicit sample note ("روش‌های ارسال نمونه برای پیش‌نمایش طراحی." / "Sample shipping methods for design preview." / "Пример способов доставки для предпросмотра."). No method IDs invented, no logistics schema change.
2. **BLOCKED_SHIPPING_QUOTE_SCOPE_CONTRACT** — Existing preview quote carries a single `cart.shippingCostMinor`, not per-shipment seller attribution. Mixed-seller scoped quotes now fail closed in the model (`PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER`) instead of discounting unrelated sellers' shipping; no proportional allocation invented; production checkout/settlement out of scope; single-store preview examples preserved. Operational multi-seller shipment pricing/settlement remains blocked.
3. **BLOCKED_GIFT_OFFER_CONTRACT** — Real gift Offer catalog selection unavailable; labelled design-sample offers only.
4. **BLOCKED_GIFT_BUNDLE_CONTRACT** — Real gift Bundle catalog selection unavailable; labelled design-sample bundles only.
5. **BLOCKED_GIFT_INVENTORY_CONTRACT** — Real gift inventory/quantity contract unavailable; real gift save/review/award remain blocked.

No Offer/Bundle/Inventory production contracts were modified; no operational readiness is claimed.

## Unrelated architecture findings (reported separately, not changed)

- `preview-model-rewards.ts` is 879 lines (over the 800-line file-size guideline), pre-existing; only a small blocker-guard addition was made in this task.
- `preview-model-simulation.ts` is 480 lines; `preview-unified-gift-fields.tsx` 416 lines; `preview-benefit-fields.tsx` 307 lines. No refactor performed.

## Reproduction

```
cd src/frontend
npm run typecheck
npm run test:promotion-i18n
node --experimental-strip-types --test app/admin/promotions/design-preview/*.test.ts
node ../../docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/verify-gift-final-and-shipping.cjs
node ../../docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/verify-gift-sample-selection.cjs
node ../../docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/verify-unified-gifts.cjs
```

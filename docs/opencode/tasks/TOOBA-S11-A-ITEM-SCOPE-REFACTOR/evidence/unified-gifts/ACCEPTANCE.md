# TOOBA-S11-A — Unified Gift Benefits Acceptance Evidence

Architect SHA: `b1bb3b3b349fcedba55269069c6fc42771a54038`
Build ID: `yPca3zn4vJtKS4b0Pa7E5`
Branch: `opencode/iso-agents-002`
Runtime preserved: Host `:5088` (`SingleStore / dev-singlestore / store-alpha / tenant-alpha`), Next `:3000`.

## Automated checks (architect SHA `b1bb3b3b3`)

- Typecheck (`npm run typecheck`): PASS (0 errors) — `typecheck.log`
- Focused unified gift tests (`preview-model-gifts-unified.test.ts`, `preview-model-gifts-unified-evaluation.test.ts`): 13/13 PASS — `focused-gift-tests.log`
- Preview model focused suite (`preview-model-*.test.ts` + quantity/tier/currency/fixed/owner suites): 175/175 PASS — `focused-model-tests.log`
- Promotion i18n suite (`npm run test:promotion-i18n`): 10/10 PASS — `i18n-tests.log`
- Official Fast Build (`npm run build`): PASS, prebuild i18n tests passed — `fast-build.log` (single build for this refresh; Host build unchanged from prior run — `backend-build.log`)

## Browser verification (Playwright, refreshed Next :3000, build `yPca3zn4vJtKS4b0Pa7E5`)

### Labelled design-sample selection — `verify-gift-sample-selection.cjs`: 10/10 PASS, 0 console errors

`sample-selection-browser-evidence.json`, `sample-selection-browser-run.log`, `screenshots/sample-*.png`.

- Default owner preview opens the labelled sample catalog (note: design samples only; saving/awarding not allowed) with «فهرست واقعی» / "Real catalog" toggle.
- Actual browser selection through the central `AppGridSelectionDialog`: 12 sample products from 32 samples (20/page) + 8 sample bundles from 24 samples (20/page) = combined `20 / 20`.
- 8/8/4 selected-table pagination: page 1 rows 0–7 offers, page 2 rows 8–15 (4 offers + 4 bundles), page 3 rows 16–19 bundles; page status 1/3…3/3, prev/next disabled states correct.
- Quantity retention: row 0 quantity 5 and row 8 quantity 3 persist across page navigation, modal reopen/re-confirm (existing 12 offers preserved and checked), limit rejection, and blocked save attempt.
- Combined 20-item limit: adding a 13th offer to 8 bundles (21 total) is rejected with the maximum-20 message; existing `20 / 20` selection and quantities remain intact after dismiss/cancel.
- Blocked real save: saving sample items shows the design-sample save-blocked message; editor stays open, quantities remain, and no benefit is persisted after cancel.
- EN smoke: sample product + sample bundle selected (`2 / 20`), mixed kinds retained, save blocked with English sample message.

### Full unified gifts acceptance — `verify-unified-gifts.cjs`: 28/28 PASS, 0 console errors

`browser-evidence.json`, `browser-run.log`, `screenshots/`.
Verified FA/EN/RU desktop (1440) and FA mobile (390):

- Benefit catalog has exactly 8 visible cards; exactly 2 gift cards («هدیه», «هدیه انتخابی»); no standalone gift-bundle card.
- Labelled design samples visible in the dialog for FA/EN/RU; real-list toggle switches to the fail-closed production catalog with `BLOCKED_GIFT_OFFER_CONTRACT` / `BLOCKED_GIFT_BUNDLE_CONTRACT` plus `BLOCKED_GIFT_INVENTORY_CONTRACT` note.
- All-gift editor: header «کالاهای هدیه», count `0 / 20`, «انتخاب کالاها», source selector کالا/بسته, 6 selected-table columns, empty state, pager hidden at 0 rows, repeat segmented control default once, repeating reveals interval/cap inputs, no legacy sample select/fake default.
- Central `AppGridSelectionDialog` opens for both sources; production adapter fails closed; confirming an empty pending list adds no fabricated rows; cancel/confirm leave selection empty.
- Choice editor: 5 columns (no quantity column), fixed customer-choice note, no repeat controls, no quantity inputs, no editable chooseCount, count `0 / 20`.
- Save blocked when no authorized items exist.
- Mobile 390: no document horizontal overflow; selected table scrolls inside its wrapper.
- Percentage/fixed/tiered cards remain present and open.
- Legacy compatibility: no auto-migration path; explicit repair confirmation only (checked where existing legacy records are reachable; fresh campaigns have none).

Previous tier precision regression (`verify-tier-precision.cjs` rerun): 15/15 PASS — `tier-precision-browser-rerun.log` and updated `evidence/tier-precision/browser-evidence.json`.

## Model-covered acceptance gates (browser blocked by real contracts)

- Mixed product+bundle selection, combined cap 20, duplicate/pending/unauthorized/fixture rejection, provenance/bundle revision preservation.
- Selected-table pagination exactly 8 rows (8/8/4 at 20) and page clamping.
- Gift quantity precision preservation and fail-closed unsupported metadata.
- Once/repeating calculation (`completed intervals`, cap, fractional quantities, no-silent-rounding).
- Customer choice exactly one available product or one complete bundle; reservation-time revalidation model; incomplete/out-of-stock/unauthorized/stale rejection; alternative eligible candidate; explicit no-available-gift.
- Funding/valuation authority and material fingerprint coverage.
- Shared components untouched: no diff under `src/frontend/design-system` or global styles.

## Real contract blockers (not fabricated)

- `BLOCKED_GIFT_OFFER_CONTRACT` — authoritative gift-capable Offer catalog/authorization/valuation contract is absent; production adapter returns pending empty page.
- `BLOCKED_GIFT_BUNDLE_CONTRACT` — authoritative BundleId+revision/composition source and gift bundle APIs are absent.
- `BLOCKED_GIFT_INVENTORY_CONTRACT` — authoritative gift inventory availability and reservation revalidation contract is absent.

No operational gift selection or inventory reservation is claimed. The labelled design samples (`ISOLATED_LABELLED_GIFT_HARNESS`) exercise selection/pagination/quantity in the design preview only; they are explicitly marked, rejected by normal benefit validation, and real save remains blocked. The production adapter fails closed until real contracts exist.

## Notes

- `npm run test:architecture` retains pre-existing branch source-size violations (e.g. `AppGridSelectionDialog`/shared files, `promotion-preview-messages.ts`, prior rewards/design-preview files over 800 LOC); all files introduced in this task were split to stay under 800 LOC. No shared component/style changes were made.

Final status: `READY_FOR_OWNER_GIFT_PRODUCT_UAT`

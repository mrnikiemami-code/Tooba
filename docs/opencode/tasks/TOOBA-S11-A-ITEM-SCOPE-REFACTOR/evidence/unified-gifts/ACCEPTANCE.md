# TOOBA-S11-A — Unified Gift Benefits Acceptance Evidence

Build ID: `CQU9tRXKpxHr14zC1iABT`
Branch: `opencode/iso-agents-002`
Runtime preserved: Host `:5088` (`SingleStore / dev-singlestore / store-alpha / tenant-alpha`), Next `:3000`.

## Automated checks

- Typecheck (`npm run typecheck`): PASS (0 errors) — `typecheck.log`
- Preview model focused suite (`node --experimental-strip-types --test app/admin/promotions/design-preview/preview-model-*.test.ts ...`): 174/174 PASS — `focused-model-tests.log`
- Promotion i18n suite (`npm run test:promotion-i18n`): 10/10 PASS — `i18n-tests.log`
- Preview mount smoke (`preview-target-customers.mount.test.tsx`): 4/4 PASS — `mount-tests.log`
- Official Fast Build (`npm run build`): PASS, prebuild i18n tests passed — `fast-build.log`
- Backend Host build (`dotnet build ... -o .tmp-dev-host-out-5088`): 0 errors — `backend-build.log`

## Browser verification (Playwright, running Next :3000)

`verify-unified-gifts.cjs`: 25/25 PASS, 0 console errors — `browser-evidence.json`, `browser-run.log`, `screenshots/`.
Verified FA/EN/RU desktop (1440) and FA mobile (390):

- Benefit catalog has exactly 8 visible cards; exactly 2 gift cards («هدیه», «هدیه انتخابی»); no standalone gift-bundle card.
- All-gift editor: header «کالاهای هدیه», count `0 / 20`, «انتخاب کالاها», source selector کالا/بسته, 6 selected-table columns, empty state, pager hidden at 0 rows, repeat segmented control default once, repeating reveals interval/cap inputs, no legacy sample select/fake default.
- Central `AppGridSelectionDialog` opens for both sources; production adapter fails closed with `BLOCKED_GIFT_OFFER_CONTRACT` / `BLOCKED_GIFT_BUNDLE_CONTRACT` plus `BLOCKED_GIFT_INVENTORY_CONTRACT` note; confirming an empty pending list adds no fabricated rows; cancel/confirm leave selection empty.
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

No operational gift selection or inventory reservation is claimed; the production UI fails closed and only the isolated labelled test harness exercises selectable fixtures.

## Notes

- `npm run test:architecture` retains pre-existing branch source-size violations (e.g. `AppGridSelectionDialog`/shared files, `promotion-preview-messages.ts`, prior rewards/design-preview files over 800 LOC); all files introduced in this task were split to stay under 800 LOC. No shared component/style changes were made.

Final status: `READY_FOR_OWNER_GIFT_PRODUCT_UAT`

# TOOBA-S11-A — acceptance evidence (design preview)

- Baseline: `86254993c173c1f8429b162669cc5c109f3c03b4` (ancestor of the tip; fast-forward only)
- Task commit / verified source: `bd86ea9ca80f79773e89e7af5c9e783a4149657f`
- Existing environment: Host :5088 and Next :3000 (both healthy; Next rebuilt from this source), PostgreSQL `tooba_alpha` / `tooba_marketplace`
- Changed product files (frontend preview only — no backend, Host, schema, migration, route or economic runtime change):
  - modified `app/admin/promotions/design-preview/design-preview-screen.tsx`, `preview-model-rewards.ts`
  - new `preview-economic-bundle.tsx`, `preview-benefit-status.tsx`, `preview-model-economic-bundle.ts`, `preview-model-benefit-status.ts`, `lib/i18n/promotion-economic-messages.ts` + 3 test files
- Preview: `http://localhost:3000/fa/admin/promotions/design-preview` (Benefits tab = «مزایا» of an opened campaign or standalone rule)

## S11A-01..12 matrix

| Case | Status | Evidence |
|---|---|---|
| S11A-01 baseline and source recovery/reuse table | PASS | Fast-forward to the task commit; `REUSE-GAP.md` lists existing components, reused items, corrections and gaps |
| S11A-02 Conditions/Customers preserved; no production source/schema changes | PASS | Diff contains only the preview feature and one new i18n resource; no Conditions/Customers files, no backend/schema/migration change |
| S11A-03 stable rule reference + multiple benefits + clear incomplete state | PASS | Status strip shows `campaign-draft-bundle:rule`; multiple reward cards per rule (existing model); standalone rule shows the actionable «no benefit» warning (`benefits-incomplete-fa-1440.png`, `browser-evidence.json` S11A-03) |
| S11A-04 nine benefit families, deferred benefits and dependency gates | PASS | Existing family mapping tests (77/77 preview model tests); cashback/points keep the post-order/deferred badge and never reduce payable; paid bundle is now `set-price`, not a gift family |
| S11A-05 paid economic bundle separate from GiftBundle and catalog SKU | PASS | Dedicated «بستهٔ اقتصادی پرداختی» section with components (Offer, required qty, UOM, unit price, sample cart qty, availability), registered currency badge `IRR`; gift modes unchanged in the reward editor |
| S11A-06 complete/incomplete, fixed/choose-N, repeat, overlap/availability, unresolved not silently fixed | PASS | all-of/choose-N controls, repeat mode/cap, overlap toggle, per-component availability, issue list; six open owner decisions rendered (`S11A-06` in `browser-evidence.json`) |
| S11A-07 illustrative 230k→180k→50k and 30–40 => 20% + gift; every 30 => gift; gifted qty excluded | PASS | fa RTL screen renders `۲۳۰٬۰۰۰ / ۱۸۰٬۰۰۰ / ۵۰٬۰۰۰` and tier/repeat gift counts `۱ / ۳`; unit tests assert 230/180/50k, allocations `[21,739, 10,870, 17,391]` summing to 50k, `floor(95/30)=3`, cap behavior, and purchased-only trigger |
| S11A-08 scalable selector reuse; fixtures identified | PASS | Reuses shared DS controls and the bounded fixture catalog; no ID arrays, no page chasing, no new production API; preview fixture badges/labels present |
| S11A-09 fa RTL / en LTR / registered language; desktop + narrow | PASS | `benefits-bundle-fa-1440.png` (rtl), `benefits-bundle-en-1440.png` (ltr, English), `benefits-bundle-ru-1440.png` (Russian resolved from registry), `benefits-bundle-fa-390.png` (390 wide; bundle section `scrollWidth 309 = clientWidth 309`, page 373/390) |
| S11A-10 typecheck/tests/build and actual browser evidence | PASS | `typecheck.log` exit 0; `unit-tests-new.log` 10/10; `preview-model-tests.log` 77/77; `architecture.log` 8 pass / 3 pre-existing fails; `frontend-build-final.log` compiled successfully; 9/9 browser checks in `browser-evidence.json` |
| S11A-11 decision register, SHAs, baseline violations, remote verified | PASS | `DECISION-REGISTER.md`; baseline comparison below; remote verified after push |
| S11A-12 no production economic activation/migration/checkout/financial writes | PASS | No runtime/economic/schema change; STOP_FOR_OWNER_DESIGN_APPROVAL |

## Baseline comparison (actual violations, not names)

`npm run test:architecture` remains 8 passed / 3 failed with the same names and the same actual violation sets as the S10 baseline: `FE-FOLDER-001` (pre-existing flat admin fulfillment/returns files), `FE-FOLDER-002` (pre-existing admin-api exports), `FE-SIZE` (13 pre-existing oversized unrelated files). None of the new S11-A files appears in any violation list; all new files are 66–255 lines (limit 800). No guard, baseline or package change.

## Method notes (mechanical only)

- One frontend build was performed for the design; a later build was needed after a test-id-only markup fix (the shared `Card` does not forward `data-testid`, so the policy card test id was wrapped in a `div`). No behavior, copy or layout changed by that fix.
- The reward model's `bundle-price` family mapping was corrected from `gift-bundle` to `set-price` and the paid bundle no longer reports a gift mode; this is the documented P14 proposal, not a silent reclassification of the nine approved families.

## Owner decisions required

See `DECISION-REGISTER.md` section C (choose-N semantics, bundle repetition, overlapping component reuse, mixed sellers, unavailable gift/stock behavior, stacking/best-deal and contract-price precedence, coupon policy, funding/budget release, tax/shipping/payment ordering, refund allocation, loyalty owner, gift–trigger exclusion confirmation). Owner design approval remains **PENDING_OWNER**.

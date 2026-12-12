# TOOBA-S11-A-BENEFITS-V2 — Acceptance

- Branch: `opencode/iso-agents-002`; baseline `4d0d8aeec7ab188bcac9b607daf0873db3534c28` verified ancestor.
- Environment: existing Next `:3000` (production build of final source), Host `:5088`; no new infrastructure.
- Status: **STOP_FOR_OWNER_FINAL_UAT**

## D1–D4 completion

- **D1 Unified workspace** — the three competing blocks (`PreviewBenefitStatus`, `PreviewRewardEditor`, `PreviewTierEditor`) were replaced by `PreviewBenefitsWorkspace`: title, count, one primary add action, neutral empty state, compact vertical list (type icon, localized type, economic summary, target/scope, completion badge only when needed, edit/delete). The obsolete components were deleted. No sample panels, no separate tier section, no rule terminology.
- **D2 Catalog and editors** — shared `Dialog` catalog with the three groups (price / gifts / other) and all ten entries. Selecting one opens a single dedicated editor in the same dialog with Save/Cancel/Back; state is a transactional local draft (cancel leaves the campaign unchanged, editing preserves the benefit id and type). Forms reuse the approved economic field components via `PreviewBenefitTypeEditor`; tiered benefits use the compact `PreviewTierBenefitEditor` inside the same dialog.
- **D3 Campaign integration** — `PreviewCampaign.rewards` remains the only benefits collection consumed by Funding, Limits, Read-only, duplication and the scenario simulator. Campaign duplication now uses `previewCloneBenefitsForCampaign` (independent IDs) + `previewRemapBenefitFunding` (override keys remapped) and resets only usage/reservation counters; deleting a benefit removes only its own funding override (`previewRemoveBenefit`).
- **D4 Acceptance** — real-browser assertions, regression suites, typecheck, one consolidated production build, preview refresh and evidence (below).

## Ten benefit editors

| UI type | Model kind | Editor result |
|---|---|---|
| Percentage | line-percentage | PASS — rate + 3 targets (matched gated), no repeat |
| Fixed amount | line-fixed | PASS — 3 targets, per-unit/total bases, currency label, repeat |
| Special price | line-target-price / bundle-price | PASS — explicit Offer rows with current/special, increase blocked, bundle mode, no broad target |
| Tiered | quantity-tier / spend-tier | PASS — basis, mode, ranges + Include-upper, combined per-tier benefits, repeat, help examples |
| Product gift | gift-line (different) | PASS — explicit Offer/variant, fixed qty, repeat |
| Gift bundle | gift-line (pack) | PASS — shared catalog bundle selection (read-only composition), qty |
| Gift choice | gift-line (choice) | PASS — choose-N distinct options, duplicate guard, unavailable states, repeat |
| Shipping | shipping | PASS — free/percentage/fixed, all/selected methods, no product target |
| Cashback | deferred-credit | PERCENTAGE/FIXED with target, deferred destination, never reduces payable |
| Loyalty points | loyalty-points | PASS — fixed or per-increment, platform deferred/P2 note |

Legacy kinds (`nth-item`, `referral`) are recognized as «مزیت قدیمی», show their payload unchanged, expose no economic editing, and are not relabeled as a catalog type (verified through template P15).

## Acceptance matrix

| Gate | Result | Evidence |
|---|---|---|
| B01 | PASS — one add action, neutral empty state, no sample/warning clutter | `benefits-v2-evidence.json` B01-1; `empty-benefits.png` |
| B02 | PASS — compact populated list, all types identifiable, no permanent forms, no Rule layer | B02-1/2; `populated-benefits.png` |
| B03 | PASS — ten catalog entries in three groups; legacy kind explicit and safe | B03-1/2/3; `benefit-catalog.png`, `legacy-benefit-row.png` |
| B04 | PASS — all ten forms exercised via real add/save; cancel preserves state; delete removes only the target | B04-1/2/3; editor screenshots |
| B05 | PASS — percentage/fixed targets, matched disabled without item condition, two bases, inherited currency label | B05-1; `matched-target-gating.png` |
| B06 | PASS — unit price above current blocked; valid saved; no broad target selector | B06-1; `invalid-price-validation.png` |
| B07 | PASS — product/bundle/choice identities, choose-count and duplicate-variant guards | B07-1 |
| B08 | PASS — quantity tiers, combined components, overlap guard, repeat controls, no main tier section | B08-1; `combined-tiers.png` |
| B09 | PASS — shipping free scope, deferred cashback, deferred platform points | B09-1 |
| B10 | PASS — acknowledgement IDs, duplication remaps funding overrides, delete clears only its override | B10-1/2 |
| B11 | PASS — funding rows mirror benefits, 100% guard intact, limits bound, read-only lists benefits | B11-1/2/3; `funding-integration.png`, `readonly-benefits.png` |
| B12 | PASS — shared dialog, central blocked MessageBox and success toast, one scroll region, focus inside | B12-1/2; `benefit-catalog.png` |
| B13 | PASS — FA/EN/RU at 1440/768/390, no horizontal overflow, all three ownership contexts | locale evidence B13-*; `benefits-fa-1440/768/390.png`, `benefits-en-1440.png`, `benefits-ru-1440.png` |
| B14 | PASS — condition regression 16/16, rule-layer regression 18/18, UAT-01 compact PASS + currency 17/17, shared-grid 37/37, header filters 5/5; guards unchanged (pre-existing debt) | `evidence-regression-*.log/json` |
| B15 | PASS — typecheck, 123/123 focused model tests, 5/5 mount tests, production build | `evidence-typecheck.log`, `evidence-focused-tests.log`, `evidence-mount-tests.log`, `evidence-frontend-build.log`, `evidence-architecture-guards.log` |
| B16 | PASS — preview deployed once; screenshots for empty/list/catalog/all ten editors/tiers/invalid/gating/funding/locales | `evidence-git-scope.log`; screenshot list below |

## Screenshots (this task)

`empty-benefits.png`, `populated-benefits.png`, `benefit-catalog.png`, `editor-percentage.png`, `editor-fixed.png`, `editor-set-price.png`, `editor-tiered.png`, `editor-gift-product.png`, `editor-gift-bundle.png`, `editor-gift-choice.png`, `editor-shipping.png`, `editor-cashback.png`, `editor-loyalty.png`, `combined-tiers.png`, `invalid-price-validation.png`, `matched-target-gating.png`, `funding-integration.png`, `legacy-benefit-row.png`, `readonly-benefits.png`, `benefits-fa-1440.png`, `benefits-fa-768.png`, `benefits-fa-390.png`, `benefits-en-1440.png`, `benefits-ru-1440.png`.

## Remaining issues

- Pre-existing architecture debt only (FE-FOLDER-001/002, FE-SIZE including the architect's `AppDataGrid` oversize growth); no new violations from this work.
- No backend/API/database changes; simulator remains scenario-based; execution integration deferred to S11-B.

# TOOBA-S11-A-BENEFITS-V2 — Architect design and implementation plan

Status: DESIGN_PROPOSED — owner visual approval pending; no application changes.
Baseline: 69dda98005881db044e75b2c49d99cbfc60922c2; branch: opencode/iso-agents-002.
Scope: S11-A design preview only. No S11-B, backend/API/database changes, new branch/worktree/port/host/database or Docker rebuild. Host 5088 and Next 3000 unchanged.

## 1. Problem and design decision

Owner rejected the current Benefits tab. Source audit: design-preview-screen mounts PreviewBenefitStatus, PreviewRewardEditor and PreviewTierEditor as separate competing blocks. The reward editor maps quantity/spend tiers and nth-item into percentage, while tiers have their own separate editor. The result is duplicate status, unrelated sample scenarios, disconnected creation paths and unclear benefit identity. Remove this composition, not the economic features.

One campaign, one authoritative rewards collection; no Rule authoring. A unified benefit workspace renders one list, one primary add action, one editing workflow, one validation summary. No example panels or separate tier section on the main screen. Keep examples in contextual help, optional and clearly marked as illustrative. Preview remains design-only.

## 2. Layout contract

Empty: title "مزایای تخفیف", count 0, neutral empty state with one primary "افزودن مزیت" action; no error before interaction. Existing: compact header, count, add action; vertical list of benefit summaries. Each summary: type/icon, human-readable economic effect and scope, incomplete/complete status only when useful, edit/delete actions. No raw IDs, no fake validity, no nested permanent form, no empty table sections. Compact spacing and responsive logical RTL/LTR layout. At narrow widths stack actions without horizontal overflow.

Add action opens shared dialog with keyboard-accessible benefit catalog. Group: price (percentage, fixed, special price, tiered); gifts (product, bundle, choice); other (shipping, cashback, loyalty). Selecting a type opens the same dialog's configuration step. One editor at a time, primary save/add, cancel, back to catalog for new item; editing locks type. Dialog uses shared modal/focus/scroll and central notifications. New/edit state is a transactional local draft; cancel discards it, save updates campaign.rewards once. Delete confirms centrally and removes only that benefit plus its orphan funding override, not other benefits. Switching tabs while an editor is open must not silently commit. No fabricated sample benefit on add; explicit selection/amount before commit. Existing incomplete drafts remain visible and repairable.

## 3. UI family mapping (10 catalog choices, nine existing families plus tier authoring entry)

| UI type | Existing model | Required editor |
|---|---|---|
| Percentage | line-percentage/cart-percentage | target matched/cart/selected, rate, optional cap per approved contract |
| Fixed | line-fixed/cart-fixed | target; per-unit vs total only where semantically valid; amount, approved cap/repetition |
| Special price | line-target-price/bundle-price | explicit Offer per unit with current/special price; or fixed/choose-N bundle with total price; above-current guard, broad-target prohibition |
| Tiered | quantity-tier/spend-tier | basis quantity or amount; quantity scope; compact ranges and ordered tier benefits; repeat policy, overlap/invalid bounds checks |
| Product gift | gift-line different | explicit Offer with seller/variant identity, gift quantity, inventory policy; approved repeat |
| Gift bundle | gift-line pack | select shared catalog bundle, number of bundles, inventory/eligibility feedback; approved repeat |
| Gift choice | gift-line choice | choose N distinct eligible options, Offer/variant/quantity; availability and count guards |
| Shipping | shipping | free/percentage/fixed; all or selected shipping methods; amount only if applicable |
| Cashback | deferred-credit | percentage/fixed, permitted target, destination and deferred status; not checkout discount |
| Loyalty | loyalty-points | fixed or points per spend increment; platform scope; deferred, not money |

Tier is an authoring entry, not a new runtime reward kind. Legacy nth-item/referral and any other existing kind must be explicitly recognized in list/read-only flows, preserve payload unchanged if unsupported, and never masquerade as percentage or silently lose fields; document approved edit capability and existing limits. Existing nine family semantics remain unchanged. Do not expand scope into new economic rules.

## 4. Editor form rules

Order fields: target (where applicable), economic value, type-specific settings, optional limits/repetition only when supported. Use the existing central Field/Input/select and AppMultiSelect for bounded lists (<=20), AppGridSelectionDialog for large reference sets; no bulk ID arrays. Real reference wiring is NOT authorized by this design-only task; distinguish sample references. All currency displays inherit campaign Basic, localized name, no picker, no IRR hardcoding or unit reinterpretation. Preserve language registry and ownership constraints. Matched target only when a qualifying item-selecting condition exists; when it ceases to qualify, show invalid state and require explicit correction, never silently broaden. Price and gifts must use explicit Offer identity, not ambiguous product-only selection. Gift items excluded from purchased quantity. Preserve approved per-benefit repeat matrix and exact financial guards.

Tier editor within same dialog: choose quantity or spend once; compact ranges with from/to and inclusive boundary clarity, ordered non-overlapping ranges, one or more supported benefit components per tier, add/remove tier. Existing threshold/repeat/marginal modes preserved where supported; do not imply cumulative tier rewards unless mode explicitly allows it. Example 30–40 units -> 20% + one gift; 95 units / every 30 -> 3 gifts, excluding gifted units. Examples only in help. No duplicate tier entry in main tab. Never offer unsupported tier component types as working.

## 5. Data and validation contract

Keep PreviewCampaign.rewards canonical. Preserve benefit IDs on edit; stable independent IDs on duplication. Remap benefitFunding keys when cloning campaign and clear only usage/reservation counters, not economic caps or agreements; no shared mutable nested state. Test this as the known pre-existing duplicate defect. No actual runtime simulator claim: current PreviewSimulator uses scenario fixtures; keep clearly labeled, actual connection deferred to S11-B. Funding/limits tabs reflect committed rewards; do not change ownership/agreements/100% funding. Existing benefit removal must clean up only associated override. No raw Rule wording in any benefit messages (including "no benefits for this rule"). Use existing validation functions with explicit complete/incomplete semantics; separate blocking invalid input from known future execution warnings. Validate only appropriate inputs; neutral empty state until add/review intent; one concise aggregate status, detailed field errors within active editor, central feedback for operations. Preserve ability to save draft outside editor and existing publication gates.

## 6. Implementation sequence (architect-owned design; one consolidated delivery after approval)

D1: inventory every reward kind, family mapping, fixture, data field, existing tests and copy; produce explicit coverage matrix. Establish shared benefit workspace, catalog and summary; remove three-block composition and obsolete headings. D2: extract/reuse family-specific field components, transactional modal, central feedback, typed initialization, compact tier subeditor, contextual help; remove duplicated tier UI. D3: adapt campaign shell, funding/limits/read-only/duplication mappings; fix override remap; localize all touched UI; retain scenario-only simulator. D4: targeted model/component and browser acceptance, production frontend fast build and refresh existing preview; one final evidence commit, remote SHA verification. No autonomous redesign, no S11-B.

## 7. Acceptance gates

B01 empty state one primary action, no sample/example/warning clutter.
B02 populated list compact, every type identifiable, one add/edit flow, no independent Rule layer.
B03 catalog includes all ten choices with correct mapping; legacy kinds preserved without misleading labels.
B04 all ten forms exercised through actual add/save/edit/cancel/delete; no mutation on cancel.
B05 percentage/fixed targets, matched gate and currency names verified; no independent currency.
B06 unit and bundle SetPrice explicit Offer, invalid price blocked; no broad-target price.
B07 product/bundle/choice gifts preserve identities/quantities, choose-count and repeat guards.
B08 tier quantity/spend creation, combined benefits, invalid overlaps, repeat boundaries; no separate main tier section.
B09 shipping/cashback/loyalty scopes and deferred status accurate.
B10 stable IDs, campaign duplication remaps funding overrides and resets usage only; delete clears only relevant override.
B11 funding/limits/read-only integration; 100% and agreement checks preserved.
B12 central modal/toast, focus keyboard, single dialog scroll; no early validation errors or duplicates.
B13 registry language, FA/EN/RU, 1440/768/390, all three owner contexts; no overflow.
B14 prior S11-A regressions intact, no new architecture violations; report existing debt.
B15 focused tests, typecheck, production build PASS; preserve evidence from earlier runs.
B16 deploy existing preview once, capture screenshots empty/list/catalog/all ten forms/tier/invalid/cancel; report runtime acceptance honestly.

No implementation or runtime test performed in this planning commit. Owner reviews the design first.

## Owner amendment 2026-12-14 — mandatory for remaining benefit designs

Read [PROMO-GIFT-OFFER-VALUATION-001](../../../architecture/ADR-PROMOTION-GIFT-OFFER-AND-VALUATION.md) before tiered or gift design. Gift targets are explicit authorized gift-capable Offer/Bundle, including gift-only without Base price. Benefits defines identity and quantity, Funding defines participants and resolves gift valuation authority: Marketplace only when funding that particular gift, otherwise authorized supplier. Do not add gift price input to Benefits or force a sale price. Keep missing production capabilities clearly gated/preview-only. No changes to prior accepted SetPrice or percentage/fixed design, no production implementation authorized by this documentation amendment alone.

## Owner amendment — campaign participation prerequisite (2026-12-14)

Read [PROMO-CAMPAIGN-PARTICIPATION-001](../../../architecture/ADR-PROMOTION-CAMPAIGN-PARTICIPATION.md). Before finalizing subsequent benefit authoring (including SetPrice redesign or tiers), prepare the common participation/Funding design and review it with the owner. Campaign-first, automatic affected-seller discovery, uniform versioned terms, accept-all or decline, deadline and exclusion of declined/nonresponding sellers, independent external financial commitments. No new tab, contract-bank workflow or seller-specific negotiation. Preserve existing accepted benefit designs and test evidence; resolve mixed-seller qualification and scope in the next design. This documentation amendment alone authorizes no production implementation or relaxation of SetPrice guards.

## Owner amendment — mandatory centralized Items scope (2026-12-15)

The next executable task is [TOOBA-S11-A-ITEM-SCOPE-REFACTOR / GOAL](../TOOBA-S11-A-ITEM-SCOPE-REFACTOR/GOAL.md). The owner supersedes seven-tab/no-items and duplicate benefit target selection decisions: eight tabs, dedicated rule-scoped Items tab as sole purchase/discount goods selector, non-item eligibility remains in Conditions, Benefits only type/value and reward outputs. Preserve gift/participation ADR semantics and existing SetPrice safety; no production runtime or unapproved pricing policy. Run one integrated authoring-preview closure before subsequent tier work.

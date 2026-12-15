# TOOBA-S11-A-ITEM-SCOPE-REFACTOR — dependency plan & closure notes

Baseline: `d924ba91b2ddb68e214d38347fcac2c62d9d0b6e` (contains GOAL-doc baseline `df67a4cf` as ancestor)
Branch: `opencode/iso-agents-002` | Worktree/Host/Next reused unchanged (Host :5088, Next :3000)

## Critical path (executed serially in one worktree; no conflicting parallel edits)
1. **Model first** — `preview-model-item-scope.ts` (explicit scope: none/all/direct/dynamic, bounded selector reuse, validation, distinct counts, SetPrice Offer guards), `preview-model-rules.ts` (stable `RuleId` rules, mirror to legacy campaign fields, additive/duplicate/delete/clone with funding remap), `preview-model-participation.ts` (derived seller candidates + roles, deadline, material-terms fingerprint, consequence lists, gift funding plan + valuation authority).
2. **Campaign/rule compatibility** — `preview-model-campaign.ts` (`rules?`, `activeRuleId?`, `participation?`, rule-aware mirror), `preview-owner-conditions.ts` (`usesItemScope`, exported selector validity), `preview-model-rewards.ts` (`scopeOfferIds` context), `preview-model-set-price.ts` (canonical common-price fallback for scope-managed rewards), `preview-model-eval.ts` (rule-scoped eligibility-only owner-condition eval + `scopeQuantity`), `preview-model-simulation.ts` (per-rule scope resolution, participation admission, per-rule reward contexts), `preview-model-benefits-v2.ts` (`scopeManaged` validation).
3. **UI** — 8-tab shell (`design-preview-screen.tsx`), new `preview-items-tab.tsx` (server-owned SetPrice selection moved here via existing `benefit-offer-selection-*` client + `AppGridSelectionDialog`), new `preview-rule-bar.tsx` in Conditions, non-item `OwnersConditionSelect/Editor` + Items-scope qualifying quantity (`preview-owner-condition-editor.tsx`, `preview-condition-builder.tsx`), Benefits target pickers removed/legacy read-only (`preview-benefit-type-editor.tsx`, `preview-set-price-fields.tsx`, `preview-benefits-workspace.tsx`), Participation & Funding + gift valuation (`preview-funding.tsx`), Simulator participation/scope consequence card (`preview-simulator.tsx`).
4. **Localization** — central `lib/i18n/promotion-preview-messages.ts` fa/en/ru keys for all new copy; no new binary language branches; guard test added for new sources.
5. **Verification** — `tsc --noEmit`; 174 focused tests (incl. 15 new item-scope tests); `npm run test:promotion-i18n` (10 guard tests); official `npm run build` (build id in `evidence/browser-evidence.json`); refreshed Next :3000 from that build; actual Chromium flow `verify-item-scope.cjs` (22/22 checks, 0 console errors, 31 screenshots); Host `/health` ok.
6. **Delivery** — evidence committed, pushed to existing branch, remote SHA verified. Backend untouched (no new migration / error codes / guard updates).

## Affected files
- New: `preview-model-item-scope.ts`, `preview-model-rules.ts`, `preview-model-participation.ts`, `preview-items-tab.tsx`, `preview-rule-bar.tsx`, `preview-model-item-scope.test.ts`.
- Modified: `design-preview-screen.tsx`, `preview-benefit-type-editor.tsx`, `preview-benefits-workspace.tsx`, `preview-condition-builder.tsx`, `preview-funding.tsx`, `preview-model-benefits-v2.ts`, `preview-model-campaign.ts`, `preview-model-eval.ts`, `preview-model-rewards.ts`, `preview-model-set-price.ts`, `preview-model-simulation.ts`, `preview-owner-condition-editor.tsx`, `preview-owner-conditions.ts`, `preview-set-price-fields.tsx`, `preview-simulator.tsx`, `src/frontend/lib/i18n/promotion-preview-messages.ts`.

## Gate mapping
- **G01** rules/ids/isolation: model test `G01:*`; browser `G01-tabs-order-fa`, `G01-rules-isolated`, `G10-save-duplicate-reopen` (copy rule ids `campaign-copy-*-r*`).
- **G02** items only in Items / conditions non-item / legacy read-only: model test `G02:*`, `G06: conditions...`; browser `G02-conditions-non-item`, `G02-no-targets-in-benefits`, `G02-legacy-readonly-pending`.
- **G03** explicit all/direct/dynamic, empty/unavailable/limit validation, distinct counts, synthetic 1,000×50 leaf, server-owned bounded counts, payload bounds: model tests `G03:*`; browser `G03-all-explicit-counts`, `G07-setprice-selection-in-items` (live grid page ≤20, request max 810B, max ID array 20, response max 825B).
- **G04** seller/platform/SingleStore isolation, inactive/currency filtering, SetPrice Offer guards: model test `G04:*`; single-store mode browser `G09-single-store-implicit`.
- **G05** Samsung 30%, per-unit vs total, dedup, all-goods, excluded seller: model test `G05:*` (explicit IRR).
- **G06** weekday/cart/first purchase/qualifying quantity vs total, incomplete scope no benefit: model test `G06:*`; browser `G02-conditions-non-item`.
- **G07** SetPrice 1M example, strict-below-current, no fake base, server-owned selection in Items, price revalidation, bundle guard: model test `G07:*`; browser `G07-setprice-selection-in-items`, `G07-price-revalidate-through-scope`.
- **G08** gift outputs + valuation authority matrix + per-benefit funding override: model test `G08:*`; browser `G08-gift-valuation-authority`.
- **G09** derived sellers/roles, deadline, responses, exclusion, material-change invalidation, 100% funding, simulator consequence: model test `G09:*`; browser `G09-derived-participation`, `G09-material-change-invalidates`, `G09-simulator-consequence`, `G09-single-store-implicit`.
- **G10** save/reopen/cancel/duplicate campaign+rule/funding remap: model test `G01:*` (duplicate/delete/funding remap), `G11` draft validation; browser `G10-save-duplicate-reopen`, `G10-cancel-preserves`.
- **G11** FA/EN/RU central copy, RTL/LTR, 1440/768/390, no overflow, guard tests, typecheck/tests/build: browser `G11-*` (7 locale/viewport checks), model test `G11:*`, `evidence/typecheck.log`, `evidence/promotion-i18n.log`, `evidence/focused-tests.log`, `evidence/build.log`.
- **G12** browser evidence + refreshed URL + health + commit/remote SHA: `evidence/browser-evidence.json`, `evidence/browser-run.log`, `evidence/screenshots/`, `evidence/health-host-5088.json`, `evidence/health-next-3000.json`.

## Known limitations / pending production dependencies (preview only)
- Campaign save, rules, scopes, participation responses and funding are **in-memory preview state**; no production campaign persistence, no real consent/notifications/contracts/activation, no checkout/settlement integration.
- Server-owned SetPrice Offer selection uses the real Host endpoints from the prior task (`/v1/admin/promotion-benefit-offer-selections`); browser run created preview selection sets by selecting existing offers (no fixtures/DDL/truncate were added).
- Legacy campaigns/templates stay legacy read-only pending in Items/Conditions; old item predicates are displayed read-only; no silent conversion. Legacy independent trigger/reward role migration policy remains pending.
- Product-level SetPrice per-Offer pricing preview, seller-specific SetPrice pricing/negotiation, late responses, post-acceptance new Offers, post-activation withdrawal, mixed-seller cross-qualification remain pending/fail-closed.
- Scope evaluation counts/dynamic matching use the sample item catalog in preview (explicitly labelled sample); server-owned selection distinct Product/Seller counts are intentionally not expanded in the browser (`—` + server-owned note). `clock`/`cartWeight` owner conditions stay unknown/fail-closed in preview evaluation.
- G03 1,000×50 is a synthetic model-scale check only (not a new live 500K run); prior SET-PRICE-FINAL-CLOSURE scale evidence remains applicable as regression context.
- Funding agreement select carries the previous accepted preview fixture semantics; participation responses are visibly labelled fixture simulations.

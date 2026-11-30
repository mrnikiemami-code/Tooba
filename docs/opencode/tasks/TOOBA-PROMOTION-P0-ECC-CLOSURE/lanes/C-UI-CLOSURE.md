# Lane C — seven-tab preview UI closure (design preview only)

Repo: `SarvNewVer-opencode-iso-002` · branch `opencode/iso-agents-002` · base `3db5f935`.
Scope: route-local UI under `src/frontend/app/admin/promotions/design-preview/` only.
No production backend/DB/migration/Host/API/network, no screenshots, no new branch/worktree.

## Model contract read-only observations (not edited)

The Lane B model (`preview-model.ts`) is the contract. Where it lacks a field, the UI keeps the
value presentation-local and documents it here instead of editing the model:

1. `PreviewCampaign` has no `owner`, `description`, `currency` or display time-zone field.
   - Owner is mapped to `campaign.scope.sellerIds` via the shared searchable seller picker.
   - Currency is the read-only store currency `PREVIEW_STORE_CURRENCY` (`IRR`), no conversion.
   - Schedule uses `validFrom`/`validTo` as ISO instants; the `datetime-local` input treats the
     value as UTC and the tab labels it as a display time zone.
   - Description is UI-local draft state only (not persisted, even to the in-memory list).
2. `PreviewSimulationInput` accepts `nowIso` (used for validity) but has no `unknownFields`.
   The simulator computes its tri-state condition view with `previewEvaluateTree` on
   `previewCartFacts(...) + unknownFields`; `previewSimulate` itself uses declared facts only.
   Unknown never grants eligibility, and the simulation is never presented as if unknown were used.
3. `PreviewTierBenefit.funding` exists but `previewComputeReward` uses the reward-level funding.
   Tier-benefit funding is therefore editable/visible as design intent only; runtime tier funding
   would need a model extension (outside this lane).
4. Gift "same/different" uses `giftVariantId` as the bound gift item; the UI select uses the sample
   offer catalogue for readable labels. No model field was added.
5. Templates have no `phase` field. Phase is a UI-local presentation (P32/P33/P34 = P2, others P1)
   combined with the model's `PREVIEW_PATTERN_DEPENDENCIES`; dependency states are real.

## Implemented preview requirements (FD06–FD17)

- **FD06** compact `AppDataGrid` list (search/sort/filter/paging via the existing client adapter),
  New / standalone / template entry, fresh draft, read-only View, pause/resume preview lifecycle,
  duplicate with fresh rule/reward identities and reset usage, delete only for unreferenced draft.
- **FD07** seven owner tabs (`اطلاعات پایه`, `کالاها و مشتریان`, `شرایط دریافت`, `مزایای تخفیف`,
  `تأمین مالی`, `محدودیت‌ها`, `آزمایش تخفیف`), meaningful base fields, multiple independent rules,
  shared draft across tabs, clean New, validation, explicit review/publish gate.
- **FD08** independent qualifying vs benefit scopes, all/filter/direct modes, typed filter rows,
  shared searchable multi-select (no comma/raw-id input), exclusions, dynamic/frozen state.
- **FD09** typed AND/OR/NOT builder with nested groups, NOT unary, typed operator/value, eval scope,
  depth/node limits, and a human-readable parenthesised summary; ids hidden from normal view.
- **FD10** nine plain-language benefit families, searchable benefit picker, compact reward list,
  multiple rewards per rule, same/different/pack/choice gift shapes, gift components/choices,
  duplicate values, per-benefit funding summary.
- **FD11** tier editor with explicit lower/upper bounds and inclusive flags, AllUnits/Marginal,
  multiple benefits per tier, repeat every/cap, decimal quantities, overlap detection.
- **FD12** seller/platform/authorized partner/shared funding; only shared opens the three shares;
  partner gate shown; per-reward and per-tier-benefit funding; budget/usage separate and usage read-only.
- **FD13** limits tab separate from funding/scope: caps, price floor, stacking/priority/group,
  claim/coupon policy; open commercial decisions rendered disabled with a “needs approval” badge.
- **FD14** editable cart (items, quantity, customer segment/membership/history, shipping method/cost,
  payment, day, market, channel, coupon, evaluation time), hypothetical label, exact allocations,
  unknown-fact tri-state view.
- **FD15** all 35 canonical templates in a searchable/filterable picker with usable drafts and
  phase/ownership dependency states.
- **FD16** Offer tab mirrors the real seven-tab order (identity, pricing, discounts, inventory,
  shipping, conditions, history), with condition/benefit/effective-date summaries, plus
  authoring-permission/read-only gates and a view action.
- **FD17** shared DS controls, RTL logical layout, FA/EN preview-only dictionaries, responsive
  1440/1024/390 grids and wrapping tab strip, no native giant list, no comma ID inputs, no raw
  technical ids in normal labels, single page scroll.

## Cohesion / guard note

`preview-i18n.ts` was split into `preview-i18n.ts` (type + helpers) plus `preview-i18n-fa.ts` and
`preview-i18n-en.ts` dictionaries. Each is well under the 800-line guard. No guard was edited or
weakened. `preview-model.ts` / `preview-fixtures.ts` / `preview-model.test.ts` were not modified.

## Verification actually run

- `npm run typecheck` in `src/frontend`: **exit 0** (tsc --noEmit, no diagnostics).
- `npx tsx app/admin/promotions/design-preview/preview-model.test.ts`: **50/50 pass** (re-run after
  the i18n split to confirm re-export parity).
- Not run in this lane (coordinator owns): full build, architecture suite, Playwright, served-build
  verification.

## Open/gated owner policies (unchanged, not implemented)

B2B/Pricing precedence; coupon security/rate limits; manual admin adjustment; tax adjustment
ownership; refund allocation; payment-method promotion; shipping-charge authority; stacking
winner/tie-break; Offer discount tab display-only vs authorized authoring; loyalty/referral P2.
The UI shows these as disabled “needs approval” items and invents no policy.

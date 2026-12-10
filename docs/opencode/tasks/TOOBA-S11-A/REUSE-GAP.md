# TOOBA-S11-A — source recovery, reuse and gap audit

Baseline `86254993c`, task commit/source `bd86ea9ca`. The existing Promotion design preview at `src/frontend/app/admin/promotions/design-preview` already contains most of the canonical authoring surface; this task extends it rather than rebuilding it.

| Existing capability | Where | Decision in S11-A |
|---|---|---|
| Preview shell, tabs, workspace, rule selection (`PreviewRuleManagement`) | `design-preview-screen.tsx`, `preview-rule-management.tsx` | Reused unchanged; active rule identity is the stable `campaign:rule` reference shown in the new status strip |
| Nine benefit families + reward union | `preview-model-rewards.ts`, `preview-reward-editor.tsx` | Reused; family picker stays at nine; multiple rewards per rule already supported per active rule |
| Gift modes same/different/pack/choice | `preview-model-rewards.ts` (`previewGiftMode`) | Reused; **corrected**: a paid bundle no longer reports gift mode `pack` |
| `bundle-price` reward (P14) | `preview-model-rewards.ts`, templates P14 | Reused; **corrected**: benefit family is now `set-price` (P14 is a SetPrice on a multi-Offer set), documented as a proposal; it was previously mislabeled `gift-bundle` |
| Tier schedule with multi-benefit rows, inclusive/exclusive bounds, marginal/all-units, repetition | `preview-model-tiers.ts`, `preview-tier-editor.tsx` | Reused; new helper counts tier gifts and the every-N repetition without counting gifted quantities |
| Funding split per reward; deferred credit/points models | `preview-model-money.ts`, `preview-model-rewards.ts` | Reused read-only; deferred rewards keep their existing post-order badge and never reduce payable |
| P01–P35 template seeds | `preview-model-patterns.ts`, `preview-fixtures-templates.ts` | Reused unchanged |
| Fixture catalog, bounded selectors, shared `SearchableSelect`, `PreviewMultiChoice`, formatting helpers | `preview-fixtures-catalog.ts`, `preview-choice.tsx`, `preview-i18n.ts` | Reused; offer choices are a bounded fixture list; no ID arrays or production API added |
| Registry locale context (`useRegistryLocale`) | `lib/i18n/locale-context.tsx` | Reused by the new sections for culture, direction and formatting |
| Registry resource maps with fallback | `lib/i18n/messages.ts`, `promotion-customer-messages.ts` | New `promotion-economic-messages.ts` follows the same `baseName ?? language ?? en` pattern |

## Gaps addressed by S11-A

1. **Paid economic bundle was not authorable/visible separately**: the `bundle-price` reward existed in the model but had no family entry in the editor and was labeled/ushered as gift. Added a dedicated editor and evaluation model (`preview-model-economic-bundle.ts`, `preview-economic-bundle.tsx`) with components (Offer, required quantity, UOM, unit price, sample cart quantity, availability), all-of/choose-N, bundle price in the registered currency, per-order/all-sets repetition with cap, largest-remainder allocation, overlap/mixed-seller/availability issue surface and an open-decision list.
2. **No clear completeness state in the benefits tab**: added `preview-model-benefit-status.ts` and `preview-benefit-status.tsx` (stable rule reference, issue codes, tier-gift examples).
3. **Illustrative combined examples were not computable/visible**: added gift-count helpers (30–40 range → 1 gift; every 30 purchased units → floor(q/30), gifted quantity excluded) and rendered them as explicitly labeled illustrative examples.
4. **New text resolved only through the preview's legacy fa/en dictionary**: new sections resolve fa/en/ru through the registry-backed resource map with English fallback and self-contained direction.

## Retained gaps / explicitly out of scope

- Preview draft save remains local preview memory (existing design); no publication or persistence claim.
- No production economic runtime, no new API, no migration, no checkout/publish/stock/funding/wallet/points write.
- GiftBundle component UOM remains a proposal (not silently applied to approved gift semantics); the paid bundle carries UOM.
- Choose-N quantity semantics, choose-N repetition, component reuse across overlapping bundles, unavailable-gift policy, mixed-seller funding, stacking/best-deal and refund allocation remain owner decisions (see `DECISION-REGISTER.md`); the UI shows them as unresolved instead of defaulting.
- Legacy preview shell/chrome localization (its existing fa/en interface toggle and `preview-i18n` dictionaries) is untouched; it is pre-existing and outside this task's new-resource scope.

## PROMO-LANG-001 amendment

- The preview header's independent Persian/EN buttons were removed. The legacy `previewMessages` fa/en dictionaries remain only as fallback text selected by the registry language; registry culture/direction/formatting are authoritative.
- Campaign display names in Basic now render one input per active registry language keyed by the stable registry language ID (fixture pseudo-keys remain a read fallback). The paid bundle has a registry-keyed display-title input; no economic field is localized. The preview's single campaign description remains one preview field (retained preview-model limitation; the shared multilingual contract applies to display name and bundle title in this task).

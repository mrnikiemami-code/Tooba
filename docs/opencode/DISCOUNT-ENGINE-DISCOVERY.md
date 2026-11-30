# Discount engine — architecture discovery (not implementation task)
2026-11-30. Owner requested transition from TB-297 to discount engine. Source baseline 5129729d4fd9a7e7b62421e02db7ddc7c5501741. No dependent implementation issued; independent design/audit may proceed under delivery §0A. Reuse existing Promotion, no parallel engine.
## Confirmed assets and gaps
- docs/architecture/22-promotion-discount.md and 50-promotion-discount-foundation.md: Pricing owns price, Promotion owns conditional adjustment, Tax/Order/Payment remain separate; deterministic versioned outcomes via contracts. Foundation awaiting architecture acceptance.
- PromotionDefinition and PromotionDiscountKind: single typed benefit, PercentageOff/FixedAmountOff only; minimum quantity int vs checkout decimal. Audit fractional units.
- CheckoutPromotionContracts/CheckoutPromotionAdapter: one-line evaluation, two kinds and default mapping unknown kind to percentage. Cart/bundle evaluation needs explicit contract expansion, no unsafe fallback.
- DeferredPromotionRedemptionLedger returns true; no actual atomic quota proven. First purchase, loyalty, funding, reservation/release require owned contracts and real evidence.
- Existing admin-promotions screen fixed/percentage, fixed display hardcoded IRR. Inspect actual feature and Offer discount integration before design. Merchandising campaign content remains separate.
## Requested envelope
Percentage, fixed amount, tiered/progressive, range (30–40 => 20% + gift), quantity, buy N get item or pack, first purchase, loyalty, seller/platform co-funding, combinations. Typed composable conditions/benefits. Decide all-unit vs marginal tiers, repeatability, reward availability, target scope, exclusive/stack limits, currency and rounding, caps, funding and returns allocation. These are proposed design decisions, not approved implementation rules.
## Three proposed phases
1. Source audit, OpenSpec, reusable contract/UX design preview and owner approval; immutable full case-level acceptance matrix before coding.
2. Promotion core for typed numerical/range/volume/tier and buy-N-get-Y/bundle/combinations; versioned cart/line evaluation; preserve Pricing → Promotion → Tax → Order.
3. First purchase/loyalty, funding, atomic redemption reservation/commit/release, refunds/snapshots, approved existing admin/seller UI and Offer integration; connected tests, both DEV editions; migrations on both applicable databases.
## Remaining dependencies
TB297 operational closed in RECOVERY-OPERATIONAL-DISPOSITION.json; formal historical gate still blocked. TB296 residual ledger C03/C04/C05/C06/C07/C08 scoped and D10/D06 remain open absent exact evidence. Both editions now remove prior environment limitations for relevant seller/Marketplace cases. Finish only those residuals, no broad replay; do not claim TB297 evidence automatically passes TB296. Design discovery independent; dependent implementation requires applicable gates. No new branches.


## Superseding design planning checkpoint — 2026-11-30
Owner expanded target to all 35 composable templates. Read docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md, docs/opencode/DISCOUNT-ENGINE-SOURCE-AUDIT.md and docs/opencode/DISCOUNT-ENGINE-PLAN.md as current design recovery pointers. Preserve historical discovery above; no implementation dispatch or acceptance waiver.

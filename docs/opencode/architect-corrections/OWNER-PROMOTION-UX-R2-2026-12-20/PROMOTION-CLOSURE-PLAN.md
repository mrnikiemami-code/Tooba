# Promotion closure audit — 2026-12-21

Branch: `opencode/iso-agents-002`  
Audited revision: `027ff25916a67db2c24024e0bb8030070889e4d8`  
Latest promotion UX revision: `2218276adafe8131f9af7d2b304d3fe4f6c38c2b`

## Scope and evidence

This is a source/contract audit, not a local execution receipt or production release.
Owner explicitly deferred browser/design acceptance; do not generate or run visual browser tests for this closure. No new UI redesign, test-only workstream, repeated full-suite/fast builds, branch, worktree, port or database. Preserve approved central selectors/dialogs and existing architectural guards. Reuse earlier accepted S01–S10 evidence; do not represent earlier technical acceptance as S17 production readiness.

R2 source is present. A full R2 typecheck, guard and fast-build receipt was not found in the audited revision. Use the existing checks once when closing the design source, comparing existing architecture violations against baseline (do not weaken guards). Record visual acceptance as DEFERRED_BY_OWNER, not PASS; do not claim visual alignment or readiness without evidence.

## Material remaining gaps at audited revision

| Gap | Evidence / consequence |
| --- | --- |
| New-rule economics not executable | `PromotionDefinition.cs` and `ScopedPromotionCandidateSource.cs` explicitly restrict economic execution to rule schema 0. Keep this protection until the new engine is complete; do not simply remove the filter. |
| Authoring preview is not operational economic publication | Existing authoring and commercial campaign endpoints, seller/customer/item scope infrastructure are reusable. Design preview saves local draft state; the full versioned commercial aggregate, validation and publish lifecycle must be joined to execution. |
| Partner reference | `preview-funding-model.ts` uses preview partner fixtures. Implement approved Party partner capability and actual operator-maintained registry outside campaigns, with authorization, active eligibility, stable identities, server search/page size 20, common SearchableSelect and scroll loading. No partner consent workflow; actual settlement support for multiple partners is separately necessary. |
| Gift and bundle references | `preview-gift-candidates-base.ts` explicitly gates missing authoritative offer/bundle/inventory contracts. Use the same Offer identity with independent sale/gift capability; gift-only offers need no normal sale price. Require authorized supplier and available inventory. Marketplace sets gift valuation only when it positively funds that same benefit; otherwise supplier sets it. Gift value is not sale price; calculate effective funding on awarded quantity and authorized value. Use Catalog-owned versioned bundle definition, valid offer and atomic component stock reservation. Do not silently fake or enable unsupported fulfillment variants. |
| Incomplete evaluation surface | `PromotionEvaluationRequest.cs` is single-offer/scalar based; `CheckoutPromotionAdapter.cs` maps legacy percentage/fixed rewards. Need indexed candidates and cart-level authoritative facts, typed conditions, real reward evaluation, deterministic composition, and a single backend evaluator shared by simulator and checkout. |
| Limits and financial correctness | `DeferredPromotionRedemptionLedger.cs` returns true. Need real transactional reservation, consumption and release for coupons, usage/customer limits, budget, concurrency/idempotency and effective funding against the evaluated benefits. |
| Participation and simulation | Existing seller roster/requests/inbox and scope work are reusable. Enforce versioned seller consent for platform marketplace campaigns independently from payer type; pending/rejected sellers are not economically admitted; seller-owned/single-store campaigns avoid redundant consent. Simulator currently relies on fixtures and explicitly unsupported facts; use central selectors and real Offer, customer, shipping and payment facts. Unknown critical facts must stop evaluation, not yield a fake quote. Shipping costs require authoritative shipment/seller attribution, not an invented split. |
| Commercial integration | Cart, checkout, inventory, order/payment, tax, returns/refunds and settlement need authoritative versioned snapshots, financial attribution and reservation/reversal flows. Wallet/loyalty/referral rewards must remain gated wherever owner contracts are absent. |

## Fixed execution order (existing S11–S17 roadmap; no additional stages)

1. **S11:** Freeze design. Close current source checks once. Implement and wire real authoring persistence/versioned publish, Party partner registry and approved gift/bundle reference contracts; reuse central selection UI. Preserve all approved campaigns, scopes, 19 conditions, quantity precision, benefits, funding defaults and limits. Keep unsafe economic publication gated. Do not reopen previously approved layout.
2. **S12 + S13:** Implement indexed candidate lookup and typed authoritative conditions/customer facts; build reward economics (percentage/fixed/target, tiered, quantity, eligible gift/bundle, shipping and supported other benefits). One canonical evaluation flow; no duplicate legacy/new economic engines. Retain owner-approved fixed amount non-repeat, tier final/cumulative modes, gift choice exactly one, selected gift cap 20 and existing precision rules.
3. **S14 + S15:** Complete deterministic stacking (default off), funding shares, seller consent admission, versioned publish, durable claim/quota/coupon/budget lifecycle; integrate cart/checkout and admin simulator with the same evaluator. No fake presets/prices/results in operational mode; expose intelligible reasons for blocked evaluation.
4. **S16 + S17:** Integrate inventory/order/payment/returns/tax/settlement, verify cancellation/partial refund/reversal and scale for 1,000 sellers / 500,000 products, both editions and FA/EN/RU. Close the existing P01–P35 roadmap item by item against evidence. Unsupported financial/product contracts remain explicitly blocked rather than presumed ready.

Do not reopen already approved decisions. Resolve only still-missing domain policies that affect correctness (e.g. unsettled composition conflicts, tax/refund attribution, authoritative shipment allocation or unsupported reward contracts) with the actual domain owners; no fabricated data or invented settlement rules.

## Definition of done and efficient checks

- Design source: existing relevant typecheck/architecture checks and a single fast build; visual QA explicitly deferred by owner. No design browser tests.
- Each operational batch: run only relevant existing checks and narrowly necessary executable acceptance for real business invariants (especially money, tenant boundaries, concurrency, stock and refund/reversal). Reuse earlier evidence; no unrelated suite or repetitive screenshots. Every blocked/NOT_RUN gate remains identified.
- Final release: only after existing S11–S17 gates and real supported economic flows are demonstrated. Do not silently remove schema protection, guess values, falsely report PASS, or activate incomplete production flows.
- Commit/push scoped changes to the existing branch and report exact remote SHA and evidence.

References: `docs/opencode/tasks/TOOBA-PROMOTION-S11-S17-COMPLETION-PLAN.md`, `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md`, and the approved owner contracts in `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/`. This plan does not supersede approved owner decisions or the canonical roadmap.

Current status: S11-A source present; R2 runtime checks unverified in repository; design visual QA deferred by owner; operational S11–S17 not complete.

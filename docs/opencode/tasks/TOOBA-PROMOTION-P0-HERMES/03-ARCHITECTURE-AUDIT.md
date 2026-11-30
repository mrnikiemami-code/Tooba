# 03 — Architecture audit: what the Promotion module actually is

> Scope: read-only audit of `src/backend/Modules/Promotion` (100 `.cs` files excluding `bin`/`obj`),
> its consumers under `src/backend/Host`, `Catalog` and `Order`, and the admin surface
> `src/frontend/features/admin-promotions`. Every claim below cites `file:line`.
> Binding inputs: `02B-DESIGN-KERNEL.md` (names/boundaries), `02-PATTERN-CATALOG.md` (P0-01…P0-35),
> `docs/architecture/22-promotion-discount.md` (§A–§BF).
>
> Headline: the module today is a **deterministic single-line, single-reward, two-kind discount
> calculator with an in-memory read of one table**. It has no condition tree, no reward set, no
> limits, no funding, no version identity, and no coupon aggregate. Of the seven engine axes,
> four are PARTIAL (T, C, R, S — each in a narrow, scalar-only form) and three are ABSENT (F, L, X);
> nothing reaches IMPLEMENTED.

---

## 1. Type inventory (what exists)

| Type | File | Lines | Role today |
| --- | --- | --- | --- |
| `PromotionDefinition` (aggregate root) | `Tooba.Promotion.Domain/Aggregates/PromotionDefinition.cs` | 498 | 23 scalar fields, 4 state transitions, two query predicates (`IsEffectiveAt`, `IsEligible`), one calculator (`ComputeDiscount`) |
| `PromotionDiscountKind` | `Domain/ValueObjects/PromotionDiscountKind.cs` | 21 | `PercentageOff=0`, `FixedAmountOff=1` — exactly two |
| `PromotionStackingPolicy` | `Domain/ValueObjects/PromotionStackingPolicy.cs` | 19 | `Stackable=0`, `Exclusive=1` — exactly two |
| `PromotionStatus` | `Domain/ValueObjects/PromotionStatus.cs` | 24 | `Draft`, `Active`, `Expired` — no `Paused`/`Scheduled` |
| `PromotionEligibilityFacts` | `Domain/ValueObjects/PromotionEligibilityFacts.cs` | 20 | flat 12-field record (the "13-field record" in `01-RECOVERY-VERIFICATION.md` counts the request's `RoundingMode`) |
| `PromotionCouponNormalizer` | `Domain/Policies/PromotionCouponNormalizer.cs` | 22 | trim + `ToUpperInvariant` + remove whitespace; no coupon entity |
| `PromotionRounding` | `Domain/Policies/PromotionRounding.cs` | 33 | scale 0 for IRR/JPY/KRW else 2; `FinancialRounder.Round` |
| `PromotionDecisionEngine` (static) | `Application/Promotions/PromotionDecisionEngine.cs` | 109 | filter → order → select → subtract; no persistence |
| `CheckoutPromotionAdapter` | `Application/Checkout/CheckoutPromotionAdapter.cs` | 60 | maps v1 contract ⇄ `PromotionEvaluationRequest/Result` |
| `ICheckoutPromotionPort` + contract records | `Contracts/Checkout/CheckoutPromotionContracts.cs` | 56 | the only module-public evaluation contract |
| `PromotionDirectory` | `Infrastructure/Directories/PromotionDirectory.cs` | ~374 | the only `IPromotionDirectory`/`IPromotionEvaluator` implementation: CRUD + `EvaluateAsync` |
| `ScopedPromotionCandidateSource` | `Infrastructure/Directories/ScopedPromotionCandidateSource.cs` | 31 | one table read per DI scope, invalidated by local mutation |
| `DeferredPromotionRedemptionLedger` | `Infrastructure/Directories/DeferredPromotionRedemptionLedger.cs` | 12 | `CanRedeemAsync` returns `true`, always |
| `OpenPromotionUseCaseGuard` | `Infrastructure/Directories/OpenPromotionUseCaseGuard.cs` | 12 | `EnsureCanMutateAsync` returns `Task.CompletedTask` |
| `PromotionDbContext` | `Infrastructure/Persistence/PromotionDbContext.cs` | ~205 | schema `promotion`: `promotions`, 5 merchandising tables, `outbox_messages` |
| Migrations | `Persistence/Migrations/20260823210000_InitialPromotion.cs`, `20260919134400_MerchandisingCampaignFoundation.cs` | — | `promotion.promotions` + merchandising + outbox; **no** coupon, version, redemption, budget, funding table |
| `MerchandisingCampaign` (separate aggregate) | `Domain/Merchandising/MerchandisingCampaign.cs` | 145 | store-scoped campaign with `StoreId`, lifecycle, membership, authored promo price |

Absent entirely (grep over the module): `PromotionVersion`, `Coupon`, `PromotionRedemption`,
`CampaignBudget`, `FundingSplit`, `ConditionNode`, `Reward`, `GiftLine`, any `IInventoryReservationFacts`
or `ICustomerHistoryFactsReader` port. The kernel's aggregate list (`02B` §Aggregates) has 1 of 5
aggregates present as code.

## 2. Invariants the code actually enforces

| # | Invariant | Evidence |
| --- | --- | --- |
| I1 | A promotion evaluates only when `Status == Active` and `EffectiveFrom <= at < EffectiveTo` (start inclusive, end exclusive) | `PromotionDefinition.cs:394-398`; pinned by `PromotionBatchEvaluationTests.Effective_window_is_inclusive_from_and_exclusive_to` |
| I2 | Exactly one economic shape per promotion: percentage in `(0,1]` with `FixedAmount==0`, **or** `FixedAmount>0` with a currency and `PercentageRate==0` | `PromotionDefinition.cs:197-236` (throws `DefinitionPercentInvalid` 201, `DefinitionFixedAmountInvalid` 213); same block re-checked on edit 333-356 |
| I3 | `EffectiveTo > EffectiveFrom` when set | `PromotionDefinition.cs:194`, `326` |
| I4 | An `Active` promotion is economically immutable; only `Draft`/`Expired` can be edited | `PromotionDefinition.cs:316` (`DefinitionActiveImmutable`) |
| I5 | Eligibility is a pure function of an input fact record — no repository/clock/DbContext inside the predicate | `PromotionDefinition.cs:402-465` takes only `PromotionEligibilityFacts`; guarded by `PromotionArchitectureGuardTests.cs:62-74` (no `OfferDbContext`/`PricingDbContext`) |
| I6 | Fixed-amount reward in a non-matching currency yields 0, never a converted amount | `PromotionDefinition.cs:487-490`; engine surfaces `CURRENCY_MISMATCH` at `PromotionDecisionEngine.cs:88-92` |
| I7 | Cumulative discount never exceeds the line's tax-exclusive amount (no negative line) | `PromotionDefinition.cs:475-477`, `496`; `PromotionDecisionEngine.cs:105-107` |
| I8 | Selection order is deterministic: priority desc, then `PromotionId` asc | `PromotionDecisionEngine.cs:48-52` |
| I9 | An `Exclusive` promotion suppresses all `Stackable` ones | `PromotionDecisionEngine.cs:65-73` |
| I10 | Money is `decimal` only; no `double`/`float` in the domain | `PromotionDefinition.cs:66,71,136`; `PromotionRounding.cs:23-33` |

Invariants that are **not** enforced although the architecture requires them: one reward set per
version (`02B` §Reward set), version identity on evaluation/order (`§I`, `§Z`), currency on the
result money (`§AU`: the result is a bare `decimal`, `CheckoutPromotionContracts.cs:40-44`),
reserve→consume→release (`02B` §Limits; today `DeferredPromotionRedemptionLedger.cs:11-12`), and
funding sum equality (`02B` §Funding: no funding field exists).

## 3. Evaluation flow, end to end

There are exactly two production callers of the port (grep `ICheckoutPromotionPort` outside the
module returns only these two plus tests):

**(a) Storefront card estimate — Catalog**

1. `StorefrontComposer.BuildProductCardAsync` calls `_promotions.EvaluateForCheckoutAsync` once per
   product card (`Modules/Catalog/Tooba.Catalog.Infrastructure/Storefront/StorefrontComposer.cs:1071`).
2. Request: `Quantity: 1`, `CustomerPartyId: null`, `CouponCode: null`, channel literal `"storefront"`,
   `CategoryId` = the product's category, `At: now` (`StorefrontComposer.cs:1072-1083`).
3. Result is used only for display: label from `Applied` names (`:1087-1089`), amount from
   `PostDiscountTaxExclusiveAmount` (`:1090-1092`), then `Math.Min` against the merchandising campaign
   amount (`:1096-1098`). Nothing is persisted. This matches `§X` (cart/PLP display is an estimate).

**(b) Authoritative checkout — Order module**

1. `CheckoutDirectory` loops `cart.Lines.GroupBy(x => x.SellerPartyId)` and, inside, per cart line:
   price/quote resolution, quote-vs-cart equality check (`PRICE_CHANGED`), inventory reservation
   check, then `_promotions.EvaluateForCheckoutAsync` (`Modules/Order/Tooba.Order.Infrastructure/
   Checkout/Persistence/CheckoutDirectory.Reservations.cs:225-241`).
2. Request arguments: `cartLine.OfferId`, `cartLine.CatalogVariantId`, **`null` for `CategoryId`**
   (third positional argument, `:229`), seller, `cart.Market`, `cart.Channel.ToString()`,
   `quote.Currency`, `cartLine.Quantity`, `lineExclusive = quote.Amount * cartLine.Quantity`,
   `command.BuyerPartyId`, `null` organization, `command.CouponCode`, `now`, `rounding`
   (`:226-240`).
3. The coupon lives on the cart draft only (`Order/Tooba.Order.Domain/Checkout/CartShippingDraft.cs:107,257`);
   it is passed straight through as a string. `couponAppliedAnywhere` is set if any applied promotion
   echoes a coupon code back (`CheckoutDirectory.Reservations.cs:244`), and later a supplied coupon that
   applied nowhere fails the checkout (`:330`).
4. Tax is then computed on `promotion.PostDiscountTaxExclusiveAmount` (`:246-262`), i.e. Promotion
   sits before Tax in this composition and Tax sees a post-discount base.
5. `OrderLine.FromCheckout` (`:270`) snapshots **one** promotion: `Applied.FirstOrDefault()?.PromotionId`,
   `?.Name`, `?.CouponCode`, `?.DiscountKind.ToString()` plus `now` (`CheckoutDirectory.Reservations.cs:286-292`
   → `Order/Tooba.Order.Domain/Aggregates/OrderLine.cs:129-159, 271-277`). Extra applied promotions in
   a stackable chain are silently dropped from the snapshot.

**Inside Promotion**

`PromotionDirectory.EvaluateAsync` (`PromotionDirectory.cs:328-339`) reads the candidate snapshot once
per scope (`:333`), then delegates to `PromotionDecisionEngine.EvaluateAsync` (`:334-338`) passing a
closure over `IPromotionRedemptionLedger.CanRedeemAsync` (`:337`). The engine:

1. Rejects invalid input → `INPUT_INVALID` (`PromotionDecisionEngine.cs:29-32`).
2. Builds `PromotionEligibilityFacts` from the request (`:34-46`).
3. Filters `IsEffectiveAt && IsEligible`, orders by priority/id (`:48-52`).
4. If nothing matches and a coupon was supplied → `COUPON_NOT_APPLICABLE` (`:58`).
5. Picks the single highest-priority `Exclusive`, else **all** `Stackable` (`:65-73`).
6. Per selected promotion: `canRedeem` gate → `REDEMPTION_BLOCKED` (`:79-83`); `ComputeDiscount`;
   0 → `CURRENCY_MISMATCH` for fixed amounts (`:85-94`); subtract from `remaining` (`:96`); append
   `AppliedPromotion` (`:97-102`).
7. Returns `totalDiscount = base - remaining`, `PostDiscount = remaining`, `Applied`, `Rejections`
   (`:105-107`).

**What is persisted:** only the mutated `PromotionDefinition` row (`promotion.promotions`) and its
outbox events. Evaluation writes nothing: there is no redemption row, no counter, no reservation, no
evidence record. The ledger that is supposed to gate this returns `true` unconditionally
(`DeferredPromotionRedemptionLedger.cs:11-12`), so `REDEMPTION_BLOCKED` is unreachable in production.

**Write path:** the only create/update surface is seller-scoped
(`Endpoints/Seller/PromotionSellerEndpoints.cs:14-20`), whose handler normalizes input
(`CreateSellerPromotionCommand.cs:28-36`) and calls `PromotionDirectory.CreateForSellerAsync`, which
**hardcodes** `priority: 100` and `PromotionStackingPolicy.Exclusive`
(`PromotionDirectory.cs:188-191`) and defaults a fixed amount's currency to `IRR` (`:204`).
`PromotionMutationNormalizer` rejects an empty coupon (`Models/PromotionMutationInput.cs:46-49`), so
today **no automatic (codeless) promotion can be created through the API**, even though the domain
`Create` accepts `couponCode: null` (`PromotionDefinition.cs:252-254`) and `IsEligible` treats null
coupon as "no coupon requirement" (`:459-462`). The admin surface is list/get/deactivate only
(`Endpoints/Admin/PromotionAdminEndpoints.cs:14-18`), mirrored by a single read-mostly grid
(`src/frontend/features/admin-promotions/components/promotions-screen.tsx`, `api/promotions-api.ts`).

## 4. Capability matrix over the seven engine axes

Verdict scale: **IMPLEMENTED** / **PARTIAL** / **ABSENT**.

| Axis | Verdict | What exists (evidence) | What is missing |
| --- | --- | --- | --- |
| **T — Targeting** | **PARTIAL** | 9 nullable scalar filters: `OfferId` (`PromotionDefinition.cs:86`), `CatalogVariantId` (`:91`), `CategoryId` (`:96`), `SellerPartyId` (`:101`), `Market` (`:106`), `SalesChannel` (`:111`), `Currency` (`:116`), `CustomerPartyId` (`:121`), `OrganizationPartyId` (`:126`), applied in `IsEligible` (`:402-465`) | No scope *set* (multi-offer/multi-category/multi-seller); no `BrandId`; no variant/brand/seller selector union; no cart/line **set** to target — the request carries exactly one line (`PromotionEvaluationRequest.cs:8-22`), so nothing cart-scoped can be expressed |
| **C — Eligibility tree** | **PARTIAL** | A flat conjunction of 9 nullable equality filters + 2 numeric thresholds (`MinimumQuantity` `:131`, `MinimumSubtotal` `:136`; comparisons `:449-457`), evaluated as early-return `false` (`:404-457`); time window outside it (`:394-398`) | No `ConditionGroup All/Any/Not`; no typed leaf records; no negation; no `Brand`, `CustomerSegment`, `MembershipTier`, `FirstPurchase`, `LifetimeOrderCount`, `LifetimeSpend`, `PriorUses`, `ShippingMethod/Zone`, `PaymentMethod`, `DayOfWeek`, `TimeOfDayWindow`; no depth/node-count validation |
| **R — Rewards** | **PARTIAL** | One reward per promotion, two variants: `PercentageOff` (rate) and `FixedAmountOff` (amount + currency) (`PromotionDiscountKind.cs:8-20`; calculation `PromotionDefinition.cs:470-497`); implicit cap = remaining amount (`:496`) | No reward **set**; no explicit cap; no target-price, quantity/spend tiers, nth-item, gift line, bundle, shipping, deferred credit, points, referral; no per-reward target selector; reward is line-scoped only |
| **S — Stacking** | **PARTIAL** | Two policies (`PromotionStackingPolicy.cs`), deterministic order (`PromotionDecisionEngine.cs:48-52`), exclusive-first (`:65-70`), sequential subtract on remaining (`:72-102`) | No `BestOf`/`GroupExclusive`/`Priority` policy; no exclusive *groups*; exclusive winner is "highest priority", **not** "largest customer benefit"; no coupon×automatic compatibility dimension; no `ConflictPolicyFailClosed` evidence code — ties fall back to `PromotionId` ordering (`:51`) |
| **F — Funding** | **ABSENT** | — nothing on the aggregate (`PromotionDefinition.cs:26-146`), nothing on `AppliedPromotion` (`PromotionEvaluationResult.cs`), nothing on the order snapshot (`OrderLine.cs:129-159`) | Whole axis: `FundingSplit`, per-reward/per-line attribution, `Σ funding == benefit` |
| **L — Limits** | **ABSENT** | Thresholds only (`MinimumQuantity`, `MinimumSubtotal`) which are eligibility, not usage; ledger seam returns `true` (`DeferredPromotionRedemptionLedger.cs:11-12`; port doc `PromotionUseCaseSeams.cs:16-22` "does not lock quota") | No redemption counter, no per-customer/per-org/per-coupon scope key, no budget, no reservation, no idempotency key, no concurrency control |
| **X — Execution/claim** | **ABSENT** | Coupon presence is a single string equality (`PromotionDefinition.cs:459-464`); evaluation is a pure read | No claim policy (auto vs code ownership), no `Reserve/Consume/Release` (`02B` §Limits), no idempotency key, no post-order reward, no re-evaluation rule object, no `Paused` state |

Corollary: patterns requiring cart context, multiple rewards, funding, or limits cannot be expressed
by configuration because the **request shape itself** caps the engine at one line
(`CheckoutPromotionContracts.cs:16-30`, `PromotionEvaluationRequest.cs:8-22`).

## 5. Gap table — P0-01 … P0-35 as configuration of *this* engine

`Class` is measured against the **types that exist today**:
`CONFIG` = expressible with existing fields/enum values and new configuration data only;
`NEWTYPE` = requires adding a typed artifact (reward variant, predicate leaf + fact, aggregate, or
request shape). All 35 are configuration of the *target* kernel by construction — none requires a
second engine.

| ID | Pattern | Missing axis | Minimum delta on the existing engine | Class |
| --- | --- | --- | --- | --- |
| P0-01 | % off one offer | — (C cap) | `OfferId` + `PercentageOff`: data only; blocked operationally by coupon-required normalizer | CONFIG |
| P0-02 | % off a category | — | `CategoryId` + `PercentageOff`: data only; caller passes `null` category at checkout (`CheckoutDirectory.Reservations.cs:229`) | CONFIG |
| P0-03 | % off a brand | T | Add `BrandId` target predicate + `BrandId` fact to request/facts | NEWTYPE |
| P0-04 | Seller-funded seller % | F | `FundingSplit { SellerShare: 1 }` on the reward + attribution in result | NEWTYPE |
| P0-05 | Fixed amount off line | — | `FixedAmountOff` + `FixedAmountCurrency`: data only | CONFIG |
| P0-06 | Fixed amount off cart | R, T(cart) | `CartFixedAmountOff` reward + cart-level (multi-line) request shape | NEWTYPE |
| P0-07 | Capped % | R | Add `cap` to the percentage reward (`LinePercentageOff`), clamp after rounding | NEWTYPE |
| P0-08 | Fixed target price | R | `LineTargetPrice` reward (`price - payable`), currency-bound | NEWTYPE |
| P0-09 | Quantity break | R | `QuantityTier` reward with `(minQty, %)` tiers | NEWTYPE |
| P0-10 | Spend tier | R, C | `SpendTier` reward with `(minSubtotal, %)` tiers | NEWTYPE |
| P0-11 | Nth / cheapest item | R | `NthItemDiscount` reward + per-line selection over the cart | NEWTYPE |
| P0-12 | BXGY same product | R, L | `GiftLine` reward (triggerQty, giftVariant, qty) + inventory policy fact | NEWTYPE |
| P0-13 | BXGY other product | R | `GiftLine`/award with target selector on a *different* variant | NEWTYPE |
| P0-14 | Bundle fixed price | R | `BundlePrice` reward (`completeness: AllOf`) + bundle-set selector | NEWTYPE |
| P0-15 | Choose-N bundle | R, C | `BundlePrice` with `ChooseN(n)` + count predicate over the set | NEWTYPE |
| P0-16 | Free shipping over threshold | R | `ShippingDiscount { Free }` reward; threshold already possible via `MinimumSubtotal` | NEWTYPE |
| P0-17 | Scoped free shipping | R, F, T | `ShippingDiscount` + seller/category selector set + funding | NEWTYPE |
| P0-18 | Shipping % / fixed | R | `ShippingDiscount { percentage \| amount }` on the shipping charge | NEWTYPE |
| P0-19 | Free-shipping coupon | X, R | `Coupon` aggregate bound to a version + `ShippingDiscount` | NEWTYPE |
| P0-20 | Single-use coupon | L, X | `Coupon` + `PromotionRedemption` with `total=1` limit | NEWTYPE |
| P0-21 | Multi-use capped coupon | L, X | Limit rows scoped `(version, coupon)` with concurrency-safe counter | NEWTYPE |
| P0-22 | Per-customer-limited coupon | L | Limit row scoped `(version, CustomerPartyId)` | NEWTYPE |
| P0-23 | First-purchase coupon | C, L | `FirstPurchase/PriorUses` leaves fed by a history contract + per-customer limit | NEWTYPE |
| P0-24 | Stackable coupon + automatic | S, X | Explicit combination policy (coupon vs automatic) + group partitioning | NEWTYPE |
| P0-25 | Gift over threshold | R, F, L | `GiftLine` + funding + budget/quota | NEWTYPE |
| P0-26 | Wallet credit / gift card | R, X | `DeferredCredit` reward applied post-order | NEWTYPE |
| P0-27 | Loyalty tier / points | C, R | `MembershipTier` leaf + `LoyaltyPoints` reward | NEWTYPE |
| P0-28 | Referral | R, X | `ReferralReward` (two recipients) + claim key | NEWTYPE |
| P0-29 | Co-funded campaign | F | `FundingSplit { Platform, Seller }` per reward, reversible per line | NEWTYPE |
| P0-30 | Platform cross-seller | F, T | Funding `Platform=1` + multi-seller target set (seller-agnostic scope) | NEWTYPE |
| P0-31 | Exclusive best-of | S | `BestOf`/`GroupExclusive` over groups with benefit comparison and fail-closed code | NEWTYPE |
| P0-32 | Budget-capped campaign | L, X | `CampaignBudget` + reserve→consume→release + idempotency key | NEWTYPE |
| P0-33 | Scheduled flash campaign | — | Validity window already drives evaluation (`IsEffectiveAt`); need only activation scheduling + codeless authoring | CONFIG |
| P0-34 | B2B org / contract | T, C, F | `OrganizationPartyId` exists; add contract-exclusion leaf + funding | NEWTYPE |
| P0-35 | Payment-method conditional | C | `PaymentMethod` leaf + payment-method fact on the request | NEWTYPE |

**Count: 4 patterns are configuration-only (P0-01, P0-02, P0-05, P0-33); 31 need a new type.**

## 6. The 11 `NEEDS_LATER_P00_DETAIL` items (§BF) — closed or owner-policy

| # | Item (`22-promotion-discount.md` §BF) | Status after this P0 design | Closed by |
| --- | --- | --- | --- |
| 1 | Exact first-release benefit-type subset | **CLOSED** | Kernel reward set: 14 typed variants (`02B` §Reward set); P0-01…P0-35 are configurations of it |
| 2 | Combinability / conflict-resolution strategy | **CLOSED** | `StackingPolicy { Stackable, Exclusive, BestOf, GroupExclusive, Priority }` + 5-step deterministic resolution + fail-closed code (`02B` §Stacking) |
| 3 | Pricing/Contract vs Promotion precedence (B2B) | **OWNER-POLICY** | Commercial precedence; kernel only supplies the contract-exclusion predicate. Engineering cannot decide which wins |
| 4 | Limited-redemption reservation | **CLOSED** | reserve-at-commit / consume-on-order / release-on-cancel, idempotency key `(cartId|checkoutSessionId, attempt)` (`02B` §Limits) |
| 5 | Coupon entropy / format policy | **OWNER-POLICY** | Entropy, alphabet, rate limits and anti-enumeration UX are product/security policy; the aggregate shape is defined, the numbers are not |
| 6 | Manual Admin adjustment capability | **OWNER-POLICY** | Whether ad-hoc overrides exist at all (§M); not in the kernel, deliberately |
| 7 | Tax ordering vs discount / shipping-discount tax treatment | **OWNER-POLICY** (Tax module) | §AW; Promotion only guarantees a post-discount base is handed over (today observed at `CheckoutDirectory.Reservations.cs:246-262`) |
| 8 | Money allocation / rounding algorithm | **CLOSED** | Single policy: half-away-from-zero at minor-unit scale, largest-remainder to largest line, `Σ allocations == discount` (`02B` §Money) |
| 9 | Refund / partial-cancellation allocation policy | **PARTIAL → OWNER-POLICY** | Per-line funding/reward allocation is closed (the precondition); the refund *rule* belongs to Returns (§AB) and remains a policy decision |
| 10 | Payment-method incentive product/legal policy | **OWNER-POLICY** | Kernel supplies a `PaymentMethod` leaf only; legality/permission is §W product policy |
| 11 | Exact shipping-charge composition authority (with T022) | **OWNER-POLICY** (Fulfillment/Checkout architect) | Not closed here; Promotion only produces a shipping *benefit*, never a carrier rate (§V) |

**Closed by this design: 4 (items 1, 2, 4, 8). Remains owner policy: 7 (items 3, 5, 6, 7, 9, 10, 11).**

## 7. Current-code defects that block a composable engine

| # | Defect | Evidence | Rating |
| --- | --- | --- | --- |
| D1 | **Single-kind, single-reward aggregate.** One `DiscountKind` + scalar `PercentageRate`/`FixedAmount`; no reward set, no per-reward target selector | `PromotionDiscountKind.cs:8-20`; `PromotionDefinition.cs:61-76`; `ComputeDiscount` `:470-497` | **BLOCKER** |
| D2 | **Flat facts record, no condition tree.** 12 flat fields; conjunctions only; cannot express `Any`, `Not`, sets, history, payment, logistics | `PromotionEligibilityFacts.cs:8-20`; `IsEligible` `PromotionDefinition.cs:402-465` | **BLOCKER** |
| D3 | **Two-value stacking with "first exclusive wins".** No groups, no best-of comparison, no fail-closed; ties broken by Guid order | `PromotionStackingPolicy.cs`; `PromotionDecisionEngine.cs:65-73`, `:51` | **BLOCKER** |
| D4 | **Redemption ledger is a no-op.** `CanRedeemAsync` returns `true`; `REDEMPTION_BLOCKED` is dead code; no table, no counter, no race control | `DeferredPromotionRedemptionLedger.cs:11-12`; gate `PromotionDecisionEngine.cs:79-83` | **BLOCKER** |
| D5 | **Coupon is a string column, not an aggregate.** Normalizer + `coupon_code` index; no code identity, no binding to a version, no redemption state, no revocation | `PromotionCouponNormalizer.cs:11-22`; `PromotionDefinition.cs:81, 459-464`; `PromotionDbContext.cs` `HasIndex(x => x.CouponCode)`; migration `20260823210000_InitialPromotion.cs:85-89` | **BLOCKER** |
| D6 | **Per-line, flat v1 invocation.** Checkout calls the port once per cart line and passes `null` category; result money is a bare `decimal` with no currency; no version, no funding, no evidence beyond `Applied` | `CheckoutDirectory.Reservations.cs:225-241` (`null` at `:229`); `CheckoutPromotionContracts.cs:16-45` | **BLOCKER** |
| D7 | **No version identity.** Mutable `PromotionDefinition` with `Active` immutability as the only guard; order snapshot stores id/name/code/kind but no version number, so an edited draft→re-activated row silently changes meaning | `PromotionDefinition.cs:316`; `OrderLine.cs:129-159`; migration `Order/.../20260823210000_OrderPromotionSnapshots.cs` | **BLOCKER** |
| D8 | **Order snapshot keeps only the first applied promotion** (`FirstOrDefault()`), dropping stacked rewards | `CheckoutDirectory.Reservations.cs:286-292` | CONSTRAINS |
| D9 | **No funding anywhere** — not on the aggregate, the result, or the snapshot | `PromotionDefinition.cs:26-146`; `PromotionEvaluationResult.cs`; `OrderLine.cs:129-159` | CONSTRAINS (blocks P0-04/29/30 attribution only) |
| D10 | **Only write path is seller-scoped and structurally narrow**: coupon mandatory at the HTTP layer, `Exclusive` and `priority 100` hardcoded, no admin create | `PromotionMutationInput.cs:46-49`; `PromotionDirectory.cs:188-191`; `PromotionAdminEndpoints.cs:14-18` | CONSTRAINS |
| D11 | **Tenant argument is accepted and ignored** in every directory method (`_ = tenantId;`); isolation rests entirely on per-edition connection resolution | `PromotionDirectory.cs:141, 157, 180, 229, 255, 270, 284, 304, 316`; `ToobaNpgsql.cs:53-64` | CONSTRAINS |
| D12 | **Authorization is panel-level only**: the write guard is a no-op and admin endpoints check `IAdminPanelAccess`, not a SpiceDB relationship for the specific promotion | `OpenPromotionUseCaseGuard.cs:11`; `Admin/IPromotionAdminAuthorizer.cs:13-20` | CONSTRAINS |
| D13 | **Candidate snapshot is process-local** — one read per DI scope, invalidated only by a mutation in the same scope; no version/tenant key, no cross-node invalidation | `ScopedPromotionCandidateSource.cs:18-30` | CONSTRAINS |
| D14 | **Unknown discount kinds are mapped to `PercentageOff`** by a silent default arm instead of failing closed | `CheckoutPromotionAdapter.cs:55-58` | COSMETIC |
| D15 | **Duplicated rounding-scale branch** (same 5-line expression twice) and a broken comment (`حروف راInvariant`) | `PromotionRounding.cs:9-20` vs `:26-33`; `PromotionCouponNormalizer.cs:8` | COSMETIC |

**BLOCKER-rated: D1–D7 (7 defects).**

## 8. What I could NOT verify

1. **Nothing was built, run, or migrated.** No `dotnet test`, no Host start, no database access. The
   five module test files and the Host guard tests were read as source, not executed, so I cannot
   assert the suite is green at this HEAD.
2. **No runtime trace.** The two call paths were established statically (grep + source reading).
   Whether the storefront or checkout endpoints actually exercise them in the DEV Host was not observed.
3. **No live data inspection.** Whether any existing `promotion.promotions` row has a `category_id`
   set (which would make D6's `null` category observable as a silent no-match) is unknown.
4. **Host-side authorization internals.** I read only the seam (`IPromotionAdminAuthorizer`,
   `PromotionAdminAuthorizer`) and the registration of `HostPromotionSellerAuthorizer`; the SpiceDB
   schema for promotion permissions was not inspected, so I cannot say which relationships exist.
5. **Merchandising internals were read at the boundary only** (aggregate fields, directory store
   checks, campaign price authority). I did not audit its 20 admin command handlers line by line.
6. **Full-file review is partial by necessity:** I read every file on the evaluation, persistence,
   contract, endpoint and test surface and grepped the rest; the 41 Application files include query
   DTOs I did not read exhaustively.
7. **The 35-pattern catalog is CONSTRUCTED, not recovered** (`02-PATTERN-CATALOG.md` header;
   `01-RECOVERY-VERIFICATION.md` §"there is no 35 documented promotion patterns artifact"), so the
   pattern IDs are design inputs awaiting owner confirmation, not recovered requirements.
8. **No claim about performance**, cache hit behaviour, or outbox dispatch was made beyond what the
   source states.

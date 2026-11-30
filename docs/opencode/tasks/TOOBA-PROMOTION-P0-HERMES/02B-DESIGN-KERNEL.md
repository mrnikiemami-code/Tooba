# 02B — Design kernel (binding for every specialist in this campaign)

Every specialist works against these names and boundaries. Do not rename, do not restructure, do not
introduce a competing aggregate. You may *extend* (add fields/types) but must not silently contradict.

## Ownership boundary (non-negotiable)

`Promotion` module owns: promotion rule, benefit/reward, coupon as trigger, redemption/usage,
funding attribution, evaluation evidence. It does **not** own: base price formation (Pricing), cart
truth (Cart), order snapshot (Order), payable acceptance (Checkout), money movement (Payment),
carrier rates (Fulfillment), customer history (Party/Order projections — consumed via Contracts).

Merchandising campaigns (`MerchandisingCampaign`, `AMAZING`) stay a **separate aggregate in the same
module**. The composable engine must not absorb merchandising, and merchandising must not gain a
second discount engine. Where a merchandising campaign needs a discount, it references a promotion.

## Aggregates

| Aggregate | Aggregate root | Responsibility |
| --- | --- | --- |
| **Promotion** | `PromotionDefinition` (existing, extended) | identity, scope, status, validity, versions, stacking participation, funding default |
| **PromotionVersion** (owned by Promotion) | `PromotionVersion` | immutable published rule: condition tree + reward set + limits + funding split |
| **Coupon** | `Coupon` | code identity, binding to promotion version, claim/redemption policy |
| **Redemption** | `PromotionRedemption` | one claimed usage: promotion version, scope keys, idempotency key, state |
| **CampaignBudget** | `CampaignBudget` | budget/quota pool, reservations, consumption, release |

Draft edits mutate `PromotionDefinition` and its working version. Publishing freezes a
`PromotionVersion`. An `Order` snapshots `(PromotionId, PromotionVersionNumber, rewards, funding,
evidence)`. Historical orders never re-evaluate.

## Condition tree (typed boolean)

```text
ConditionNode =
    ConditionGroup { Operator: All | Any | Not, Children: ConditionNode[] }
  | Predicate<TFacts>
```

`Predicate` leaves are typed, closed-set, data-only. **No expression strings, no script, no arbitrary
code** (§BF.15). Leaf families and their fact source:

| Family | Leaves | Fact source |
| --- | --- | --- |
| Target | OfferId, VariantId, CategoryId, BrandId, SellerPartyId | Cart/Checkout line facts |
| Context | Market, SalesChannel, Currency, Tenant | request context |
| Party | CustomerPartyId, OrganizationPartyId, CustomerSegment, MembershipTier | Party/Identity contract |
| History | FirstPurchase, LifetimeOrderCount, LifetimeSpend, PriorUses(promotionId, window) | Order/Party projection contract |
| Money | LineSubtotal, CartSubtotal, ItemCount, Quantity | composed quote |
| Logistics | ShippingMethod, ShippingZone | Fulfillment contract |
| Payment | PaymentMethod | Payment contract |
| Time | ValidFromUtc, ValidToUtc, DayOfWeek, TimeOfDayWindow | promotion validity + request clock |
| Trigger | CouponCodePresent, CouponBinding | Coupon aggregate |

Cardinality bound: depth ≤ 8, node count ≤ 256 per version, groups may not be empty, `Not` has
exactly one child. Validation rejects anything outside the bound at publish time, not at evaluation.

## Reward set

A version carries `1..n` rewards. Each reward is a typed variant with an explicit target selector:

```text
Reward =
    LinePercentageOff   { percentage, cap?, targetLines }
  | LineFixedAmountOff  { amount(Money), targetLines }
  | LineTargetPrice     { price(Money), targetLines }
  | CartFixedAmountOff  { amount(Money), minSubtotal }
  | CartPercentageOff   { percentage, cap?, minSubtotal }
  | QuantityTier        { tiers[(minQty, percentage|fixed)], targetLines }
  | SpendTier           { tiers[(minSubtotal, percentage|fixed)] }
  | NthItemDiscount     { n, selector: Cheapest|MostExpensive, percentage }
  | GiftLine            { triggerQty, giftVariant, giftQty, inventoryPolicy }
  | BundlePrice         { bundleSet, price, completeness: AllOf|ChooseN(n) }
  | ShippingDiscount    { percentage|amount|Free, targetMethods }
  | DeferredCredit      { amount|percentage, destination: Wallet|GiftCard }
  | LoyaltyPoints       { multiplier|fixedPoints }
  | ReferralReward      { referrerReward, refereeReward }
```

Each reward declares `funding` (see below). Reward `targetLines` uses the same typed selector set as
Target predicates — no ad-hoc string matching.

## Stacking & conflict resolution

Version carries `StackingPolicy` (extend the existing enum, don't replace):

```text
Stackable | Exclusive | BestOf | GroupExclusive | Priority
```

Resolution order, always deterministic: (1) drop ineligible; (2) partition by exclusive group;
(3) within a group apply `BestOf` comparison on customer benefit; (4) order the survivors by
(explicit priority desc, promotion id asc — never database row order); (5) apply in order, respecting
per-reward caps and the promotion's `MinPriceFloor`. Any unresolved tie → **fail closed** to
`no-apply` with a recorded `ConflictPolicyFailClosed` evidence code (§O).

## Money

All money is `Money { decimal Amount, string Currency }`. No `double`, no `float`. Percentage is a
`decimal` rate in `[0,1]`. Rounding is a single centralised policy applied once per allocation step,
half-away-from-zero at the currency's minor-unit scale, with the remainder assigned by largest-
remainder to the largest line so that Σ allocations equals the order discount exactly.

## Funding

```text
FundingSplit = { PlatformShare, SellerShare, PartnerShare }  // decimal ratios, sum = 1
```

Per reward, per line. `Σ funding over lines == customer benefit` is an invariant, asserted in a
financial-reconciliation case for every money-bearing pattern.

**Funding is authorized, not merely recorded.** A funding split is an authorable field, so it is also
an attack surface: without a constraint, a seller-scoped author can declare `PlatformShare = 1` and
have the platform pay for their own campaign. The design therefore requires, at publish time:

| Rule | Enforced where |
| --- | --- |
| A seller-scoped author may declare only funding drawn from a budget pool whose owner is that same seller party | publish authorization |
| Any non-zero `PlatformShare` or `PartnerShare` requires platform funding authority on that pool | publish authorization |
| A campaign's total funding ratio must sum to exactly 1; a fraction that does not is not publishable | publish validation |
| A budget pool carries an explicit owner (`platform`, or a specific seller party) and can only be attached by an actor holding that pool's authority | schema + authorization |
| Funding ratios on a **published** version are immutable | publish freeze |

Consequently a budget pool is not a free-floating number: it has an owner, and attaching it is an
authorized act. This closes the "seller drives platform budget" path at configuration time rather than
detecting it at settlement.

## Limits & concurrency

| Limit | Scope key | Mechanism |
| --- | --- | --- |
| Total redemptions | promotion version | `PromotionRedemption` row with unique constraint on `(PromotionVersionId, IdempotencyKey)` |
| Per customer | `(PromotionVersionId, CustomerPartyId)` | counter row, `SELECT … FOR UPDATE` |
| Per organization | `(PromotionVersionId, OrganizationPartyId)` | counter row |
| Per coupon | `(CouponId)` | counter row |
| Budget | `CampaignBudgetId` | reservation → consumption → release, transactional |

Claim protocol: **reserve at checkout commit, consume on order placed, release on cancel/payment
failure/expiry**. Reservation is the only correct answer to §AD; "check only" is rejected because it
loses the race. Idempotency key = `(cartId|checkoutSessionId, attempt)`, generated by the caller and
unique-constrained in the redemption table.

## Contracts (module-public, versioned)

`Tooba.Promotion.Contracts` gains a versioned evaluation contract:

| Contract | Direction | Stability |
| --- | --- | --- |
| `IPromotionEvaluationPort.EvaluateAsync(EvaluationRequest) → EvaluationResult` | Checkout → Promotion | v2, additive |
| `IPromotionQuoteContributor` | Pricing/Checkout composition | v2, additive |
| `IPromotionClaimPort.Reserve/Consume/Release` | Checkout/Order → Promotion | v1 |
| `IPromotionAdminContract.*` | Endpoints → Application | v1 |
| `ICustomerHistoryFactsReader` | Party/Order → Promotion | v1, read-only |
| `IInventoryReservationFacts` | Fulfillment/Inventory → Promotion (gift lines) | v1, read-only |
| `IMerchandisingCampaignDirectory` (existing) | Merchandising → Promotion reference | unchanged |

The existing `ICheckoutPromotionPort` (v1, flat request) must remain **working and behaviourally
unchanged**. v2 is additive and returns a superset; v1 is served by projecting v2. Legacy
compatibility is proven by the existing tests, which must stay green.

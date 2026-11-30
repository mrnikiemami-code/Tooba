# 02B — Design kernel (binding for every specialist in this campaign)

Rebuilt on the owner-registered model in `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` (§1–§7) and
the canonical catalog `P01`–`P35` (§4). Supersedes the earlier constructed kernel: the former 14-reward
set and the single-promotion shape are withdrawn.

Every specialist works against these names and boundaries. Do not rename, do not restructure, do not
introduce a competing aggregate.

## Ownership boundary (non-negotiable, §7 of the owner document)

`Promotion` owns: promotion rules, the economic campaign, coupon/limits/funding commitment, and decision
evidence. It does **not** own: base/contract/authored prices (Pricing), seller ownership and offer
lifecycle (Offer), product/variant/UOM (Catalog), stock and gift holds (Inventory), rates and eligibility
(Shipping), accepted snapshots and paid-order history (Order), payment method and payable confirmation
(Payment), tax basis (Tax), refund decisions (Returns), accrual/reversal (Settlement), wallet credit
(Wallet), loyalty/referral program ownership (**not established** — must be chosen in the design phase,
not assumed).

Merchandising campaigns stay separate. A merchandising campaign may reference a promotion; it may not
carry discount arithmetic. There is one engine.

## Aggregates (fix 3: campaign → rules layer)

| Aggregate | Root | Responsibility |
| --- | --- | --- |
| **CommercialCampaign** | `CommercialCampaign` | economic campaign: identity, owner (seller party or platform), translatable name, purpose, validity, budget/approval, membership rules. Owns 1..n rules |
| **PromotionRule** | `PromotionRule` | a rule inside a campaign, or standalone (a rule may exist with no campaign). Owns its revisions |
| **RuleRevision** | `RuleRevision` | immutable published revision: condition tree, qualifying selector, reward selector, benefit set, tiers, limits, funding, combinability. State: `Draft / Published / Scheduled / Paused / Expired / Archived` |
| **Coupon** | `Coupon` | code identity, binding to a revision, claim/redemption policy |
| **Redemption** | `PromotionRedemption` | one claimed usage: revision, scope keys, idempotency key, state |
| **CampaignBudget** | `CampaignBudget` | money/unit pool with an **explicit owner**, reservations, consumption, release |

`campaign_id` is a nullable parent on the rule; `rule_revision` is what evaluation resolves. The active
economic revision is never edited in place: publishing creates a new revision atomically with optimistic
concurrency, and historical orders and returns keep referring to the revision they used.

The existing `PromotionDefinition` aggregate becomes the `Draft` state of a rule and keeps its
`PromotionId`; existing rows are not renumbered.

## Condition tree (typed boolean, §2)

```text
ConditionNode =
    ConditionGroup { Operator: All | Any | Not, Children: ConditionNode[] }
  | Predicate<TFacts>
```

Bounds: depth ≤ 8, nodes ≤ 256 per revision, no empty groups, `Not` has exactly one child. Validation is
server-side at publish, not at evaluation. Predicates are typed with operand type and unit/currency; no
expression strings, no script, no SQL, no arbitrary code.

| Family | Leaves | Fact source |
| --- | --- | --- |
| Target | Offer, Product, Variant, Brand, Category, Seller, Group | evaluation request + owner contracts |
| Context | Edition, tenant, store, market, channel, currency | request context |
| Geography | verified destination | selected destination fact |
| Party | Customer, group, organization, segment, membership tier | Party/Identity contract |
| History | first order, nth order, cumulative paid net spend over window, last eligible purchase | Order paid-order history contract |
| Money | line / cart / seller subtotal, quantity, unit | Pricing quote, explicit units |
| Logistics | shipping group, selected rate revision | Shipping contract |
| Payment | verified payment method | Payment contract |
| Time | window, day-of-week, timezone-explicit UTC instant | revision validity + request clock |
| Trigger | coupon claim | Coupon aggregate |

**Unknown is not false.** A missing/unavailable fact yields `Unknown`; only `True` is eligible and
`Not(Unknown)` must never produce eligibility.

**Leaf scope is quantified (fix 8).** Every predicate declares an evaluation scope:

| Scope | Semantics |
| --- | --- |
| `line` | evaluated per line; the leaf yields the multiset of per-line results |
| `line.Any` | existential: at least one line satisfies |
| `line.All` | universal: every line satisfies |
| `cart` | evaluated once against cart-level aggregates |
| `shippingGroup` | per shipping group |
| `giftSet` | over the selected gift candidates |

`P13` (mixed purchase) requires `line.All` over distinct qualifying groups; `P17` requires `cart` over
Order history. A leaf whose quantifier is undeclared is not publishable.

## Benefits (fix 2 — the owner's 9, §2)

A revision carries **one or more** benefits with an explicit application order. Each benefit has a
`QualifyingSelector` (what earns it) and a separate `RewardSelector` (what receives it).

| Benefit | Semantics |
| --- | --- |
| `PercentageOff` | rate in `[0,1]` on the reward-selector amount |
| `FixedAmountOff` | explicit-currency amount |
| `SetPrice` | conditional adjustment only; must not mutate or raise the Pricing base price |
| `GiftProduct` | one gift product from a **supplyable Offer** (not a priceless/ownerless product), with inventory hold |
| `GiftBundle` | a multi-component gift pack, each component with its own ownership/reservation |
| `GiftChoice` | one or a limited selection from candidate gifts; selection stored on the redemption |
| `ShippingDiscount` | up to 100% of the customer shipping charge; never mutates the carrier raw rate |
| `Cashback` | deferred Wallet credit obligation — **not** a current-payable reduction |
| `LoyaltyPoints` | deferred owner points obligation — **not** a current-payable reduction |

Deleted as benefits and re-expressed as compositions (they were never benefit types): `QuantityTier`,
`SpendTier`, `NthItemDiscount`, `BundlePrice`, `ReferralReward`. Quantity and spend tiers are
`TierSchedule` on a benefit; nth-item/cheapest is a `RewardSelector` over eligible units; bundle price is
`SetPrice` over a bundle `RewardSelector` with a total allocation; referral is eligibility plus an ordinary
benefit (it is not a multi-recipient benefit).

### TierSchedule (§2)

```text
TierSchedule {
  Basis:   Quantity | Subtotal | Repetition
  Mode:    AllUnits | Marginal          // never ambiguous; the two are different money
  Bounds:  [ (from, to, inclusiveFrom, inclusiveTo, rate|amount) ]
}
```

Bounds must not overlap and must not leave a gap under the declared policy; marginal tiers must not
double-count. Quantity is decimal in the declared unit; countable things (gift count) are integers.
Incompatible units are never summed without a conversion contract.

## Money (§6)

Centralised currency scale and rounding; IRR is integral; no implicit FX; no floating point. Allocation
sum equals the total, and funding shares sum exactly to the benefit, with a deterministic remainder keyed
by line/benefit id. Caps guarantee no negative item, shipping or payable total. Deferred credit (cashback,
points) is never counted as a current payment reduction.

Rounding is one step per allocation at the currency scale, away from zero, with the largest-remainder
distribution so the parts sum to the whole.

## Funding (§2, and fix 4 of the review)

```text
FundingShare = { Party: Seller(sellerPartyId) | Platform | Partner(partyId), Ratio | Amount, Currency }
```

Owner kinds are `Seller`, `Platform`, `co-funded`. A benefit may carry several shares with explicit
amounts or percentages, plus the agreement and the authorising revision.

`15% + 5% of the base` and `20% × 75/25 split of the discount` are equal in money but **must not be
mixed in one contract** — the contract states which basis it uses.

Funding is **authorized, not merely recorded** (closes SEC-01 structurally):

| Rule | Enforced where |
| --- | --- |
| `campaign_budgets` carries `owner_kind ∈ {platform, seller, partner}` and `owner_party_id` (NOT NULL; a seller-owned pool must name a seller) | schema `CHECK` |
| A seller-scoped author may attach only a pool owned by that same seller | publish authorization |
| Any non-zero platform or partner share requires platform funding authority on that pool | publish authorization |
| Shares must sum to exactly 1 of the benefit | publish validation |
| Funding on a published revision is immutable | publish freeze |

## Limits (§2)

Each of: per order, per customer, per group, per coupon, per campaign, per product; as unit count or
money amount; with window, total budget in an explicit currency, reward quantity cap and TTL. States
`reserve / consume / release`. A limit is never delegated to cache or to the UI.

Limit values live on the revision (`max_total_redemptions`, `max_per_customer`, `max_per_organization`,
`max_per_coupon`). The usage-counter row is a fast projection and carries **no limit column**; the check
reads the revision, the counter supplies the counts (fix 7).

Claim protocol: **reserve at checkout commit, consume on order placed, release on cancel/payment
failure/expiry**. "Check only" is rejected because it loses the race. The idempotency key is generated by
the caller and unique per tenant.

## Combinability (§2, fix 7)

Priority, stack/exclusive group, compatibility, a best-deal objective and a **bounded** search.
Eligibility and capacity are validated before the final selection; ties break on stable ids/revision;
the legacy policy is preserved with an explicit version. `BestDeal` compares only compatible money
objectives inside the permitted set — a gift's or point's notional value is never converted to money.

`Priority` is defined explicitly as: a total order over candidate revisions by
`(exclusiveGroup asc, priority desc, ruleId asc, revision asc)`, applied only inside a group of mutually
compatible candidates, and it **never** selects a winner by itself — it orders application. Every member
of the evaluated group is recorded in the ranking, not only the winner. An unresolved tie fails closed to
`no-apply` with `ConflictPolicyFailClosed`.

## Contracts

Versioned, additive-only inside a major. `Promotion.Contracts` exposes evaluation, claim, admin and
read-only fact ports; no other module imports `Promotion.Domain` or `Promotion.Infrastructure`.

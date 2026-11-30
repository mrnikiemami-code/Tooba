# 07 — P0 Promotion engine specification

Status: `DESIGN_ONLY`. Nothing here is applied, compiled, executed or migrated. No production code is
proposed; this is the normative behavioural specification the implementation must satisfy, plus the
worked numbers that make it checkable by two independent engineers.

Binding inputs, read in this order:

| # | Document | What it binds here |
| --- | --- | --- |
| 1 | [`02B-DESIGN-KERNEL.md`](02B-DESIGN-KERNEL.md) | aggregate names, condition-tree shape and bounds, 14 reward variants, stacking vocabulary, money law, funding split, limits table, claim protocol, idempotency key |
| 2 | [`02-PATTERN-CATALOG.md`](02-PATTERN-CATALOG.md) | P0-01…P0-35 and the five acceptance families |
| 3 | [`06-CONTRACTS.md`](06-CONTRACTS.md) | contract names and versioning law (`PromotionMoney`, `IPromotionEvaluationPort`, `IPromotionClaimPort`, `EvaluationMode`, `ClaimState`) |
| 4 | [`03-ARCHITECTURE-AUDIT.md`](03-ARCHITECTURE-AUDIT.md) | what exists today, and every defect this spec has to route around |
| 5 | [`05-DOMAIN-MODEL-AND-SCHEMA.md`](05-DOMAIN-MODEL-AND-SCHEMA.md) | tables, columns, lock order, reserve/commit/release, idempotency storage, `rule_schema_version` |
| 6 | `docs/architecture/22-promotion-discount.md` §N, §O, §P, §Q, §R, §AC, §AD, §AT, §AU, §AV, §AW, §BC | stacking, guardrails, funding, marketplace, limits, reservation, budget, currency, rounding, tax, failure matrix |
| 7 | live source | `Money.cs`, `AuthoredCurrency.cs`, `PromotionRounding.cs`, `PromotionDecisionEngine.cs`, `PromotionDefinition.cs`, `CheckoutDirectory.Reservations.cs`, `OrderLine.cs`, `SellerOrder.cs`, `OrderPaymentSucceededHandler.cs`, `ReturnRequest.cs`, `OrderReturnContracts.cs` |

Commercial questions this document deliberately does not answer are in
[`08-FINANCIAL-POLICY-TABLES.md`](08-FINANCIAL-POLICY-TABLES.md), referenced by row id (`POL-Txx.y`).

---

## Section map — where each required topic lives

Section numbers inside this file refer to **this file**. When another document is meant, it is named
explicitly (`05` §10.3 = the schema document, `06` §C1 = the contract document, `22` §BC = the
architecture section).

| Required topic (task order) | Section in this file |
| --- | --- |
| 1 — evaluation pipeline as ordered stages | §0 (vocabulary) → §1 (stage overview) → §2 (stage-by-stage) |
| 2 — condition-tree semantics, typed `UNKNOWN` | §3 |
| 3 — reward allocation mathematics, 14 variants | §4 |
| 4 — stacking / conflict pseudocode | §5 |
| 5 — multi-line allocation and largest remainder | §6 |
| 6 — funding allocation and the no-leak rule | §7 |
| 7 — limits and claim lifecycle | §8 |
| 8 — integration paths end to end, refunds | §9 |
| 9 — legacy compatibility and the shadow gate | §10 |
| 10 — determinism and evidence | §11 |
| — what could not be determined | §12 |

**Citation note.** [`09-DECISION-CLOSURE-REGISTER.md`](09-DECISION-CLOSURE-REGISTER.md) cites this
file by the *task-order* column above, not by the section numbers printed here: its `07 §3` (reward
benefit types) is this file's §4, its `07 §4` (combinability) is §5, its `07 §5` (rounding) is §6, its
`07 §7` (limits) is §8, and its `07 §8` (refund) is §9. Use this table to resolve either direction.

---

## R2 amendment — reconciliation with the owner's 9-benefit model

This specification was written against a constructed set of 14 reward variants. The owner-registered
model (`COMPOSABLE-PROMOTION-ENGINE.md` §2, and `02B-DESIGN-KERNEL.md` as rebuilt) has **nine benefits**.
The allocation mathematics in §4 is sound and is retained; what follows is the mapping, so no reader
mistakes §4's vocabulary for the contract vocabulary.

| §4 subsection (retained maths) | Owner benefit | Note |
| --- | --- | --- |
| `LinePercentageOff`, `CartPercentageOff` | `PercentageOff` | one benefit; line vs cart is the `RewardSelector`, not a separate type |
| `LineFixedAmountOff`, `CartFixedAmountOff` | `FixedAmountOff` | one benefit; same selector rule |
| `LineTargetPrice` | `SetPrice` | conditional adjustment only; must not mutate or raise the Pricing base |
| `GiftLine` | `GiftProduct` | gift must resolve to a supplyable Offer |
| `BundlePrice` | `SetPrice` over a bundle `RewardSelector` | not a benefit |
| `QuantityTier`, `SpendTier` | `TierSchedule` on a benefit | `AllUnits` vs `Marginal` is explicit and they are different money |
| `NthItemDiscount` | `RewardSelector` over eligible units | not a benefit |
| `ShippingDiscount` | `ShippingDiscount` | up to 100%; never mutates the carrier raw rate |
| `DeferredCredit` | `Cashback` | deferred Wallet obligation, never a current-payable reduction |
| `LoyaltyPoints` | `LoyaltyPoints` | deferred owner obligation, same rule |
| `ReferralReward` | **deleted** | referral is eligibility plus an ordinary benefit; it is not a multi-recipient benefit |

Two consequences the implementer must honour, both already reflected in §4.0.4 and §6:

1. Non-cart-reducing benefits (`Cashback`, `LoyaltyPoints`) are reported as `PostOrderBenefit` and never
   added to the cart total.
2. A gift's notional value is never converted to money for a `BestDeal` comparison.

§4's per-variant subsections remain the authoritative allocation maths for the mapped benefit.

## 0. Normative vocabulary

### 0.1 The two fact surfaces

| Surface | What it is | Who supplies it | Evidence |
| --- | --- | --- | --- |
| **Quote facts** | the priced, tax-exclusive lines the caller already accepted | Checkout/Cart composition, from Pricing | `CheckoutDirectory.Reservations.cs:224` builds `lineExclusive = quote.Amount * cartLine.Quantity` before evaluation; `OrderLine.cs:275-276` shows the line total is `unitPrice * quantity` |
| **Context facts** | tenant, market, channel, currency, instant, customer, organization, coupon, payment method, shipping quote ref, gift candidates | the request | `06-CONTRACTS.md` §C1 `PromotionEvaluationRequest` |

The engine never reads a database for a fact. It reads config (version, tree, rewards, limits,
budgets) and the request. This is the same discipline the current `IsEligible` already follows:
`PromotionDefinition.cs:402-465` takes only the facts record and is guarded against holding a
`DbContext` (`PromotionBatchEvaluationTests` / `PromotionArchitectureGuardTests`, cited at
`03-ARCHITECTURE-AUDIT.md:52`).

### 0.2 Truth values

```text
TruthValue = TRUE | FALSE | UNKNOWN(ReasonCode, Family, FactName)
```

`UNKNOWN` is a first-class value, never a synonym for `FALSE`. §3 fixes its propagation and §3.6 fixes
what each mode does with it.

### 0.3 Money primitive and scale

`PromotionMoney(decimal Amount, string CurrencyCode)` per `06-CONTRACTS.md` §C1, with the identical
rounding law to Pricing. Verified source:

| Fact | Evidence |
| --- | --- |
| Pricing `Money` is a Pricing-domain type wrapping `AuthoredCurrency` | `src/backend/Modules/Pricing/Tooba.Pricing.Domain/ValueObjects/Money.cs:9-25` |
| It rounds at construction: `decimal.Round(amount, currency.Scale, MidpointRounding.AwayFromZero)` | `Money.cs:38` |
| Rejects negative amounts | `Money.cs:32-35` |
| Scale is `0` for `IRR`, `JPY`, `KRW`, else `2` | `AuthoredCurrency.cs:39` |
| `TMN`, `IRT`, `TOMAN` are rejected as codes | `AuthoredCurrency.cs:25-28` |
| `IRR/JPY/KRW → 0` else `2`, and `Nearest` is half-away-from-zero | `PromotionRounding.cs:13-31`; `Tooba.BuildingBlocks/QuantityFoundation.cs` `FinancialRounder.MoneyPlaces` + `Nearest => decimal.Round(scaled, 0, MidpointRounding.AwayFromZero)` |

Promotion therefore mirrors the same two-valued scale table. **Consequence that must be stated
because it is a live trap:** a currency with three minor digits (`KWD`, `BHD`, `JOD`, `OMR`, `TND`) or
four (`CLF`) is silently quantised at `2` by *both* modules today. Promotion cannot fix this alone —
it must mirror Pricing or produce disagreeing amounts. Recorded as `POL-T04.6` (owner decision before
any 3-decimal market is onboarded).

### 0.4 Terms used throughout

| Term | Definition |
| --- | --- |
| `base_i` | tax-exclusive amount of line `i` **remaining** at the current step: `max(0, LineTotal_i − Σ benefits already allocated to i)`. Benefit allocation is monotone, so `base_i` never increases. |
| `cartBase` | `Σ base_i` over the lines in the reward's scope. |
| `unit_i` | authored tax-exclusive unit price of line `i` from the quote (`quote.Amount`, `CheckoutDirectory.Reservations.cs:276`), used only by `LineTargetPrice` and per-unit refund maths. |
| `benefit` | money the **customer** does not pay, in the request currency, tax-exclusive, **cart-reducing** unless a variant is declared post-order (§4.0.4). |
| `alloc(i)` | the part of a benefit attributed to line `i`. |
| `funding cell` | `(reward, line, funder)` triple with an amount; funders are `platform`, `seller`, `partner` in that fixed order. |
| `minor unit` | `10^-scale(currency)`; IRR → `1`, EUR → `0.01`. |
| `D` | the cart-scoped benefit total being distributed across lines. |

### 0.5 Modes

| Mode | May claim? | May reserve budget? | Unknown fact | Typical caller |
| --- | --- | --- | --- | --- |
| `Preview` | no | no | degrades, never grants | Cart, storefront card, Admin simulator |
| `Authoritative` | yes (Reserve) | yes | fails closed when the withdrawn benefit is part of what the customer was quoted | Checkout |

Current callers, for calibration: the storefront card evaluates one line with `Quantity: 1` and
`CustomerPartyId: null` (`StorefrontComposer.cs:1071-1086`); checkout evaluates **per cart line** and
passes `null` for `CategoryId` (`CheckoutDirectory.Reservations.cs:225-241`, `null` at `:229`). Both
are `Preview`-shaped facts used for a money decision today, which is one of the reasons the v2 shape
carries an explicit mode.

### 0.6 Invariants

Every stage is specified against these. A violation is a defect, not a rounding nuance.

| ID | Invariant |
| --- | --- |
| **INV-1** | No line's allocated benefit exceeds its `base_i`. No line total ever goes negative. |
| **INV-2** | `Σ_i alloc(i) == D` exactly, at currency scale, for every cart-scoped reward. |
| **INV-3** | `TotalCustomerBenefit == Σ over applied cart-reducing rewards of their quantised totals`. |
| **INV-4** | For every reward: `Σ_{lines} Σ_{funders} funding == that reward's benefit` exactly. |
| **INV-5** | Per reward per line: `platform + seller + partner == alloc` exactly. |
| **INV-6** | A seller-funded benefit allocates to **no** line of another seller. |
| **INV-7** | Identical request + identical version ⇒ identical result and byte-identical evidence (§11). |
| **INV-8** | No reward is ever granted whose deciding predicate is `UNKNOWN`. |
| **INV-9** | One claim per `(promotion_version_id, idempotency_key)`; a replay returns the stored claim and mutates nothing. |
| **INV-10** | A claim that is not `Reserved` cannot be committed, and a committed claim is never un-committed. |
| **INV-11** | Money is `decimal` only. No `double`, `float`, `real`, `money`. |
| **INV-12** | Evaluation performs no writes. Only `Reserve`/`Commit`/`Release` write. |
| **INV-13** | Order of promotions is `(explicit priority desc, promotion id asc)` — never row order, never insertion order. |
| **INV-14** | Every applied or rejected promotion carries a machine code plus the axis/stage that produced it. |

---

## 1. The pipeline

Nine ordered stages. Every stage is pure — **none of them writes** (INV-12). The claim (`Reserve`) is a
separate call the caller makes *after* S9 returns, and only in `Authoritative` mode; §8 specifies it.

| # | Stage | Turns | Fails closed by |
| --- | --- | --- | --- |
| **S0** | **Admit and bind** | raw request → validated `EvaluationContext` | `INPUT_INVALID`, `CurrencyMismatch`, `TenantMismatch` |
| **S1** | **Load version** | `EvaluationContext` → `CandidateSet` of `(PromotionDefinition, PromotionVersion, tree, rewards, limits)` | `InvalidRuleConfig` for a `rule_schema_version = 1` promotion with no current version; **never** for `= 0` |
| **S2** | **Filter scope** | `CandidateSet` → `ScopedCandidateSet` | nothing fails; exclusions are recorded, not thrown |
| **S3** | **Evaluate condition tree** | `ScopedCandidateSet` → `EligibleSet` with a `TruthValue` and witness per candidate | `EvaluationUnavailable` if a *required* fact source is down in `Authoritative` (§3.6) |
| **S4** | **Resolve stacking/conflicts** | `EligibleSet` → ordered `ApplicationPlan` (survivors with ranks) | `ConflictPolicyFailClosed` |
| **S5** | **Allocate rewards to lines** | `ApplicationPlan` → `RewardGrant[]` with exact (unquantised) `alloc(i)` | `RewardTargetEmpty`, `RewardExceedsBase`, `GiftUnavailable` |
| **S6** | **Apply caps and floors** | `RewardGrant[]` → clamped `RewardGrant[]` | guardrail clamp; never throws |
| **S7** | **Compute funding split** | clamped grants → funding cells per reward × line × funder | `FundingSplitInvalid` (publish-time guard should have caught it) |
| **S8** | **Round and finalise** | exact amounts → quantised `PromotionMoney` + totals | `AllocationResidual` (a bug, not an input error) |
| **S9** | **Emit evidence** | everything → canonical evidence document + hash | never; evidence is always emitted, including on failure |

Order matters. S6 before S7 because a cap changes the benefit and therefore the funding. S7 before S8
because funding is allocated **inside** the quantisation lattice: quantising after a ratio split
cannot preserve INV-4. S8's "round" is therefore `(a)` the single quantisation point for cart totals
and `(b)` the terminal assertion that S5/S7 already landed on whole minor units (they do — §6.1 and
§7.2 both distribute integer minor units by construction), which makes S8 a verifier, not a second
rounding pass.

---

## 2. Stage-by-stage specification

### S0 — Admit and bind

**Inputs:** `PromotionEvaluationRequest` (`06-CONTRACTS.md` §C1).
**Outputs:** `EvaluationContext { Mode, TenantId, Market, Channel, Currency, At, Customer, Org, CouponCode, Lines[], ShippingFacts, PaymentMethodCode, IdempotencyKey, Scale }`.

Validation, in this order — first failure wins, so the code is deterministic:

| # | Condition | Result |
| --- | --- | --- |
| 1 | `Lines` empty, or any `Quantity <= 0`, or any `TaxExclusiveLineTotal < 0` | `INPUT_INVALID` |
| 2 | `Currency` not a 3-letter uppercase code, or `TMN/IRT/TOMAN` | `CurrencyMismatch` (mirrors `AuthoredCurrency.cs:25-33`) |
| 3 | any line currency != request currency (the v2 request carries one currency; a mixed-currency cart must be split by the caller) | `CurrencyMismatch` |
| 4 | `At` outside the caller's clock policy — the request carries `At`, the engine never reads `DateTimeOffset.UtcNow` (§11) | `INPUT_INVALID` |
| 5 | `IdempotencyKey` empty in `Authoritative` | `INPUT_INVALID` |
| 6 | `Market`/`Channel` empty | `INPUT_INVALID` |
| 7 | `Mode` is `Authoritative` and `CustomerPartyId` is null while a bound coupon exists | not an error here; becomes `UNKNOWN` at S3 |

Failure behaviour: return `EvaluationResult { Kind = InvalidRequest, Applied = [], Rejected = [ one entry ], Evidence = minimal }`. Never throw for input. The current engine already models this as a return, not an exception (`PromotionDecisionEngine.cs:29-32` returns `INPUT_INVALID`).

**Nothing here is a claim.** S0 is safe to run for a storefront card.

### S1 — Load version

**Inputs:** context; the promotion directory.
**Outputs:** `CandidateSet`. For each candidate promotion (already filtered by status and window at the
store, per `05-DOMAIN-MODEL-AND-SCHEMA.md` §12.1 query E1):

| `rule_schema_version` | Version row | Loaded as | Result |
| --- | --- | --- | --- |
| `0` | none, or inert | legacy projection (§10.1) | applies exactly as today |
| `1` | `is_current`, `state='published'` | tree + rewards + limits + guardrails + funding default | normal |
| `1` | none / not published | — | that promotion fails closed with `InvalidRuleConfig`; the rest of the set continues (§BC "Invalid rule config: skip/fail that promotion") |
| other | — | — | impossible by `ck_promotions_rule_schema_version`; treat as corrupt → `InvalidRuleConfig` + admin alert |

Load is 6 set-based statements (`05-DOMAIN-MODEL-AND-SCHEMA.md` §12.1, E1–E6), no row locks: versions
are immutable config and an in-flight evaluation must not care that a concurrent publish flipped
`is_current` (§10.2 of the schema doc). The loaded version id is pinned for the whole evaluation and
is what a claim cites.

Failure: `InvalidRuleConfig` is per-promotion. Only if **every** candidate fails and a coupon was
supplied does the result become a coupon rejection rather than an empty success.

### S2 — Filter scope

**Inputs:** `CandidateSet`.
**Outputs:** `ScopedCandidateSet` — candidates that survive the cheap, non-semantic scope match.

Scope is `(tenant, market, channel, currency)` plus the promotion's own `stacking_group_code`. This
stage exists to keep S3's tree walk off candidates that cannot possibly match, and to make the
"scope" rejection reason distinguishable from "condition failed" in evidence.

| Check | Rule | On mismatch |
| --- | --- | --- |
| market | promotion market is null (any) or ordinal-equal | excluded, `EligibilityFailed.Market` |
| channel | null or ordinal-equal | excluded, `EligibilityFailed.Channel` |
| currency | null (percentage rewards are currency-agnostic) or ordinal-ignore-case equal | excluded, `EligibilityFailed.Currency` |
| tenant | request tenant == data tenant. With per-database isolation this is structurally true (`05` §2), so the check is an assertion, not a filter | excluded + `TenantMismatch` + **admin alert** (§BC "Cross-tenant promotion leak — deny") |

Nothing fails closed here: an exclusion is a recorded rejection, and the basket may still be valid
without any promotion. Note the current code does exactly this ordering-equivalent work inside
`IsEligible` (`PromotionDefinition.cs:424-437`), which is why the legacy projection is faithful.

### S3 — Evaluate the condition tree

Specified in full in §3. Output per surviving candidate:
`EligibilityVerdict { Value, Witness, FactsUsed[], Unknowns[] }`.

| Verdict | Meaning | Next stage |
| --- | --- | --- |
| `TRUE` | every deciding leaf was decidable and satisfied | candidate proceeds to S4 |
| `FALSE` | at least one deciding leaf was decidable and unsatisfied | rejected, `EligibilityFailed.<Axis>` with the failing node id |
| `UNKNOWN` | no leaf was decidable-and-false, and ≥ 1 leaf had no available fact source | mode-dependent (§3.6) |

Failure: a **required** fact source being unavailable is not a stage exception. It is an `UNKNOWN`
verdict and §3.6 decides. The only stage-level failure is `EvaluationUnavailable`, raised when the
fact-source registry itself is missing a provider the version needs — which is a deployment defect,
not a data condition, and it fails the whole evaluation in both modes.

This is a hard improvement over today: `ICustomerHistoryFactsReader` is specified to fail closed in
`Authoritative` (`06-CONTRACTS.md` §C3) but no equivalent rule exists for the other five families, and
the current engine has no tri-state at all (`PromotionDecisionEngine.cs:48-52` is a boolean filter).

### S4 — Resolve stacking and conflicts

Specified in full in §5. Output: `ApplicationPlan { Ordered[], Ranked[], Dropped[](with reason), ConflictFailClosed? }`.

Ordering is `(priority desc, promotionId asc)` — the same key the current engine uses
(`PromotionDecisionEngine.cs:48-52`) — but with one critical difference: the id is an **execution**
tie-break, never a **winner** decision (§5.4).

Failure: an unresolved tie inside an exclusive group removes **that group's** candidates and records
`ConflictPolicyFailClosed`. It does not fail the basket; it fails the group. The basket fails only if
a benefit the customer was already quoted disappears — which is the caller's check (`PROMOTION_CHANGED`,
`CheckoutDirectory.Reservations.cs:318-322`), not the engine's.

### S5 — Allocate rewards to lines

Specified per variant in §4, with the distribution algorithm in §6. Output per applied reward:
`RewardGrant { rewardId, kind, recipientRole, exactTotal, alloc[](exact), targetLines[] }`.

Application order inside the plan: promotions in S4 order; within a promotion, `sort_order` ascending
(a real column with a UNIQUE index, `ix_promotion_rewards_order`, so it is total). The engine **does
not** reorder by reward kind — a percentage after a fixed amount is a different, legitimate
configuration. Publication validation warns when a cart-scoped reward precedes a line-scoped one in
the same version, because it is almost always an authoring mistake, but it does not reject.

Failure per reward, each a recorded rejection and never an exception:

| Code | When |
| --- | --- |
| `RewardTargetEmpty` | the target selector matched zero lines, or a tier/`NthItem` selection had nothing to select |
| `RewardExceedsBase` | the computed benefit is `<= 0` after clamping to `base` (e.g. `LineTargetPrice` at or below the current unit price) |
| `GiftUnavailable` | `IGiftAvailabilityProbe` reported unavailable, or returned quantity < requested (`06-CONTRACTS.md` §C5) |
| `RewardRequiresIntegralQuantity` | an item-count reward met a non-integral line quantity |
| `CurrencyMismatch` | a fixed-amount reward's currency != request currency — mirrors `PromotionDefinition.cs:487-490` and `PromotionDecisionEngine.cs:88-91` |

One reward's failure never removes another reward of the same promotion: the version remains applied
with the surviving rewards, and the failing reward carries its own code. If **all** rewards of a
promotion fail, the promotion is reported as rejected with the first reward's code, so the customer
never sees an "applied" promotion worth zero.

### S6 — Apply caps and floors

Precedence is fixed by `POL-T03` and repeated here as executable order (first binding clamp wins, later
clamps still apply to the reduced amount):

```text
1  per-reward cap_amount            benefit = min(benefit, cap)
2  per-promotion max_benefit        benefit = min(benefit, promotion_max − already_granted_by_promotion)
3  per-unit min_price_floor         benefit = min(benefit, base_i − floor * qty_i) per line, then re-total
4  order max_order_discount         benefit = min(benefit, order_max − already_granted_in_order)
5  line base floor (hard)           alloc(i) = min(alloc(i), base_i)                  [INV-1]
6  final non-negativity assertion   every total >= 0                                 [INV-1]
```

Steps 3 and 5 are per line, so they re-enter the largest-remainder distribution (§6.1) — clamping a
line below its exact share redistributes the residue to the remaining lines, and if all lines are
clamped the reward's total reduces. That is the only correct behaviour: the alternative (keeping the
total and letting one line exceed its base) breaks INV-1.

Failure: none. S6 never throws and never rejects; it reduces. A reduction is recorded as
`GuardrailApplied { guardrail, requested, granted }` in evidence, because a silent reduction is
indistinguishable from a bug at settlement time.

### S7 — Compute funding split

Specified in §7. Output: funding cells `(rewardId, lineId|null, funder, amount)` plus per-reward
`FundedTotal`.

Failure: `FundingSplitInvalid` if a reward's shares are absent and the promotion default is absent, or
if `platform + seller + partner != 1` beyond 8-dp exactness. Today this is a `CHECK`
(`ck_promotion_rewards_funding_shares`), so it can only be a hand-written-SQL defect; it still fails
the reward, not the evaluation.

### S8 — Round and finalise

**Inputs:** clamped grants with exact decimal allocations and integer-minor-unit funding cells.
**Outputs:** `PromotionEvaluationResult` with `PromotionMoney` totals.

```text
for each reward grant:
    assert Σ_i alloc(i) == exactTotal                       // INV-2
    assert Σ_i Σ_f funding(i,f) == alloc(i) for all i       // INV-5
    assert Σ_f Σ_i funding(i,f) == exactTotal               // INV-4
quantise: TotalCustomerBenefit, PostDiscountTaxExclusiveAmount, PostDiscountShippingCharge
assert every quantised amount >= 0                          // INV-1/INV-11
```

Failure: `AllocationResidual` — an internal-consistency failure that aborts the evaluation
(`EvaluationUnavailable` to the caller) and emits evidence marked `InternalFault`. This is the one
place where "fail closed" means "do not hand a number to checkout": a result whose allocations do not
sum is worse than no result.

`PostDiscountTaxExclusiveAmount = Σ_i (LineTotal_i − alloc_i)` recomputed from the allocations, **not**
`cartBase − TotalCustomerBenefit`. The two are equal only when every benefit is cart-reducing; the
recompute is the one that stays correct if a post-order reward is added later.

### S9 — Emit evidence

Specified in §11. Always emitted, including for `InvalidRequest`, `PromotionUnavailable` and
`InternalFault`, because the failure itself is what support has to explain.

---

## 3. Condition tree evaluation

### 3.1 The tree

```text
ConditionNode =
    ConditionGroup { Operator: All | Any | Not, Children: ConditionNode[] }
  | Predicate<TFacts>
```

Bounds, enforced at publish and re-asserted at load (`05-DOMAIN-MODEL-AND-SCHEMA.md` §7.4): depth ≤ 8,
node count ≤ 256, groups non-empty, `Not` has exactly one child. A node that violates a bound at load
is `PredicateUnknown`-class corruption → the whole version fails closed (§S1 table), because a
partially-loaded tree would evaluate a rule the author never wrote.

### 3.2 Leaf semantics

**Every leaf declares an evaluation scope (fix 8).** Scope is part of the predicate, is validated at
publish, and is not inferable from the family:

| Scope | How the leaf is evaluated | Used by |
| --- | --- | --- |
| `line` | per line; yields the multiset of per-line verdicts | ordinary line targeting |
| `line.Any` | existential over that multiset: eligible if at least one line satisfies | "cart contains a category" |
| `line.All` | universal: eligible only if every line in the qualifying set satisfies | `P13` distinct qualifying groups, `P17` bundle completeness |
| `cart` | once, against cart-level aggregates | cart subtotal, item count |
| `shippingGroup` | per shipping group | shipping promotions |
| `giftSet` | over the selected gift candidates | `GiftChoice` limits |

Kleene semantics are preserved under quantification: `line.Any` over `{FALSE, UNKNOWN}` is `UNKNOWN`
(not `TRUE`), and `line.All` over `{TRUE, UNKNOWN}` is `UNKNOWN` (not `FALSE`). A leaf with no declared
scope is not publishable, which is what makes `P13` expressible rather than ambiguous.

A leaf is `(family, fact, comparison, operand…, scope)` compared against **one** observed value per
evaluation scope.

| Outcome | Condition |
| --- | --- |
| `TRUE` | the observed value satisfies the comparison |
| `FALSE` | the observed value is present and does not satisfy it |
| `UNKNOWN(reason, family, fact)` | the observed value is **not available**: provider returned null, provider threw, the fact was not supplied in the request, or the coupon aggregate could not be read |

A **null observed value is not `FALSE`.** A null `CustomerPartyId` on a guest cart does not mean "not
a member of tier gold" — it means the tier is unknown. This distinction is the entire reason for the
tri-state: today `PromotionDefinition.cs:439-447` treats "promotion targets customer X, cart has no
customer" as `FALSE` (correct for that leaf, since the *cart* genuinely has no customer) but the same
mechanical equality would wrongly answer a history leaf.

**Which nulls are `FALSE` and which are `UNKNOWN`** — this is the only place judgement enters, so it
is tabulated:

| Family | Fact | Null/missing input ⇒ | Why |
| --- | --- | --- | --- |
| target | offer, variant, category, brand, seller | `FALSE` | the line genuinely has no such value; a promotion targeting category C cannot apply to a line with no category |
| context | market, channel, currency, tenant | **request invalid** (S0) | never absent; absence is a defect |
| party | customer, organization | `FALSE` | the cart genuinely has no customer/organization |
| party | segment, membership tier | `UNKNOWN` | requires a Party read that may be down or simply not enrolled |
| history | first purchase, lifetime count, lifetime spend, prior uses | `UNKNOWN` | projection may be stale/unavailable; must not be read as "new customer" (`06-CONTRACTS.md` §C3) |
| money | subtotal, quantity, item count | never — always computable | derived from the request |
| logistics | shipping method, zone | `UNKNOWN` | `IShippingRateFactsReader` may be down |
| payment | payment method | `UNKNOWN` unless `POL-T09` blocks the predicate entirely (then `FALSE` with `PaymentMethodPromotionBlocked`) | |
| time | validity window, day of week, time-of-day | never — derived from `At` | |
| trigger | coupon present, coupon binding | `FALSE` when no code was supplied; `UNKNOWN` when a code was supplied but the coupon aggregate is unreadable | a supplied code that cannot be resolved to "exists / not" is not "no coupon" |

### 3.3 Truth tables (Kleene, order-independent)

`All`:

| | TRUE | FALSE | UNKNOWN |
| --- | --- | --- | --- |
| **TRUE** | TRUE | FALSE | UNKNOWN |
| **FALSE** | FALSE | FALSE | FALSE |
| **UNKNOWN** | UNKNOWN | FALSE | UNKNOWN |

`Any`:

| | TRUE | FALSE | UNKNOWN |
| --- | --- | --- | --- |
| **TRUE** | TRUE | TRUE | TRUE |
| **FALSE** | TRUE | FALSE | UNKNOWN |
| **UNKNOWN** | TRUE | UNKNOWN | UNKNOWN |

`Not` (exactly one child):

| child | result |
| --- | --- |
| TRUE | FALSE |
| FALSE | TRUE |
| UNKNOWN | UNKNOWN |

`Not(UNKNOWN) = UNKNOWN` is deliberate: "we could not prove eligibility" must not become
"we proved ineligibility" merely because an author wrapped the predicate in a negation. A
`Not`-wrapped history predicate still cannot grant a benefit on an unavailable projection.

### 3.4 Short-circuit

| Group | Stops at | Never stops at |
| --- | --- | --- |
| `All` | the first `FALSE` (decisive) | `UNKNOWN` |
| `Any` | the first `TRUE` (decisive) | `UNKNOWN` |
| `Not` | n/a (single child) | — |

`UNKNOWN` deliberately does not short-circuit. If it did, the result would depend on child order —
`All(UNKNOWN, FALSE)` would answer `UNKNOWN` under an order-dependent walk and `FALSE` under a
different one. Stopping only on a decisive value makes the verdict a function of the child *set*,
which is what INV-7 requires. This is why the iteration order of `Children` must still be
`sort_order` (§11): the *witness* (which node fired first) is order-dependent even though the verdict
is not, and the witness is part of the byte-identical evidence.

Empty group: rejected at publish (`ConditionGroupEmpty`, `06-CONTRACTS.md` error contract table) and
refused at load. It is **not** evaluated as vacuously true. An empty `All` would grant every basket;
an empty `Any` would grant nothing; both are configuration bugs that must never reach evaluation.

### 3.5 Unknown predicate (unmappable row)

A leaf whose `predicate_family`/`predicate_fact`/`comparison_operator` does not map to a known typed
predicate is `PredicateUnknown`. It is refused at **load**, not evaluated — the version fails closed
(`InvalidRuleConfig`), because an unmappable leaf has no safe default: treating it as `FALSE` silently
narrows the promotion, treating it as `TRUE` silently widens it, and treating it as `UNKNOWN` would
let a corrupt row degrade a live campaign quietly instead of alerting.

### 3.6 What each mode does with `UNKNOWN`

| Situation | `Preview` | `Authoritative` |
| --- | --- | --- |
| any candidate's verdict is `UNKNOWN`, and no benefit was quoted from it | exclude it; record `EligibilityUnknown.<Family>` with `provisional = true`; result `Kind = DegradedPreview` | exclude it; record the same code; if no quoted benefit is lost, the evaluation **succeeds** with that promotion absent |
| the `UNKNOWN` candidate is the promotion behind a **supplied coupon code** | exclude + `EligibilityUnknown.Trigger`; UI may say "could not verify" | **fail closed**: `Kind = PromotionUnavailable`, no claim, no reservation, checkout surfaces "temporarily unavailable" (§BC) |
| the `UNKNOWN` candidate is one whose benefit is inside `QuotedDiscountAmount` (the price the customer saw) | exclude; mark `quoteDrift = true` in evidence | **fail closed** with `PromotionUnavailable`; the caller's own check would otherwise throw `PROMOTION_CHANGED` (`CheckoutDirectory.Reservations.cs:318-322`) — failing earlier gives a better message |
| the `UNKNOWN` is on the `context` family | impossible (S0 rejects) | impossible |
| a required fact provider is not registered at all | `EvaluationUnavailable` (whole result unusable) | `EvaluationUnavailable` |

The rule in one line: **`UNKNOWN` never grants and never silently withdraws a quoted benefit; in
`Preview` it hides, in `Authoritative` it either hides (if nothing was quoted) or refuses (if
something was).** §BC's "do not invent or retain an unverified discount" is satisfied by both
branches; the branch choice only decides whether the customer sees a slightly worse estimate or a
retryable refusal.

### 3.7 Worked walk

Version: P0-23, first-purchase coupon, tree `All( trigger.coupon_present = "NOWRUZ20", history.lifetime_order_count = 0, money.cart_subtotal >= 5,000,000 IRR )`.

| Request | Leaf verdicts | Group verdict | Outcome (Authoritative) |
| --- | --- | --- | --- |
| code supplied, history reader up, cart 6,000,000 | TRUE, TRUE, TRUE | TRUE | applies |
| code supplied, history reader up, cart 4,000,000 | TRUE, TRUE, FALSE | FALSE | rejected `EligibilityFailed.Money`, `witness = node#3` |
| code supplied, history reader **down**, cart 6,000,000 | TRUE, UNKNOWN, TRUE | UNKNOWN | `PromotionUnavailable` (coupon-supplied branch) |
| no code supplied, history reader down | FALSE, UNKNOWN, TRUE | FALSE | rejected `EligibilityFailed.Trigger`; short-circuit at the first FALSE, so the UNKNOWN is never even observed |
| code supplied, history up (12 orders), cart 6,000,000 | TRUE, FALSE, TRUE | FALSE | rejected `EligibilityFailed.History` |

Row 4 is the short-circuit rule doing real work: the result is `FALSE` even though a sibling leaf is
`UNKNOWN`, because `All` has a decisive `FALSE`.

---

## 4. Reward allocation mathematics

### 4.0 Rules common to every variant

**4.0.1 Base.** Every variant computes against `base_i` (§0.4), never against the original line total.
That makes two stacked percentage rewards behave as `1-(1-a)(1-b)`, which is the arithmetic the
customer sees, and it makes INV-1 hold by construction.

**4.0.2 Targeting.** `targetLines` uses the same typed selector set as the Target predicate family:
`{ OfferId | VariantId | CategoryId | BrandId | SellerPartyId }` with `include`/`exclude` mode. No
string matching, no glob, no regex. A selector that matches nothing is `RewardTargetEmpty` — never a
silent zero.

**4.0.3 Ordering.** Rewards apply in `(promotion rank from S4, sort_order asc)`. Within one reward,
lines are processed in ascending `LineNumber` for computation, but the **result** is never
order-sensitive because every distribution is by largest remainder with an explicit tie-break (§6.1).

**4.0.4 Cart-reducing vs post-order.** Seven of the owner's nine benefits reduce what the customer pays
(`PercentageOff`, `FixedAmountOff`, `SetPrice`, `GiftProduct`, `GiftBundle`, `GiftChoice`,
`ShippingDiscount`). `Cashback` and `LoyaltyPoints` do not: they are instructions to Wallet / Loyalty
executed after the order, and they are reported separately as
`PostOrderBenefit`. `TotalCustomerBenefit` counts only cart-reducing money; a result that added a
wallet credit to the cart total would over-state the discount and break `Order`'s existing
`GrandTotalSnapshot` arithmetic (`SellerOrder.cs:144-146`).

**4.0.5 Rounding.** Two shapes only, and each amount is quantised **once**:

| Shape | Quantisation |
| --- | --- |
| line-scoped (benefit computed per line) | quantise each `d_i` at currency scale, half away from zero; `Σ d_i` is then exact by construction, no redistribution |
| cart-scoped (one total, then split) | quantise `D` once at currency scale, then distribute integer minor units by largest remainder (§6.1) |

There is never a "compute at 4 dp, round to 2, then re-split" path. Double rounding is how a
`numeric(19,4)` column and a `numeric(19,2)` display drift apart (`05-DOMAIN-MODEL-AND-SCHEMA.md` §4.1).

**4.0.6 Cap default.** Absent `cap_amount` means "cap is the line's remaining base" (INV-1), not
"unlimited". The current engine already behaves this way — `ComputeDiscount` clamps to
`remainingExclusive` (`PromotionDefinition.cs:496`) — and the v2 engine inherits it.

### 4.1 `LinePercentageOff { percentage, cap?, targetLines }`

| Aspect | Specification |
| --- | --- |
| Base | per line: `base_i` |
| Target selection | all lines matching `targetLines` |
| Computation | `d_i = percentage × base_i`, capped: `d_i = min(d_i, cap_i)` where `cap_i = cap` if set else `base_i` |
| Rounding | quantise each `d_i` at currency scale, half away from zero (`Money.cs:38` law) |
| Ordering | independent per line; ordering does not affect the result |
| Failure | `RewardTargetEmpty` if no line matches; no rejection for `d_i = 0` on a single line (other lines may still pay) |
| Example | 12.5% on `base_i = 500,000 IRR` → `62,500` |

### 4.2 `LineFixedAmountOff { amount(Money), targetLines }`

| Aspect | Specification |
| --- | --- |
| Base | per line: `base_i` |
| Target selection | all lines matching `targetLines` |
| Computation | `d_i = min(amount, base_i)` — the amount applies **per targeted line**, it is not split among them |
| Rounding | `amount` is already at currency scale; no further rounding. `min` of two scale-quantised values is scale-quantised |
| Currency | `amount.CurrencyCode` must equal the request currency, else `CurrencyMismatch` (`PromotionDefinition.cs:487-490` semantics, preserved) |
| Failure | `RewardTargetEmpty`; `CurrencyMismatch` |
| Note | identical to today's `FixedAmountOff` (`PromotionDefinition.cs:492-496`), which is why the legacy projection is exact |

### 4.3 `LineTargetPrice { price(Money), targetLines }`

| Aspect | Specification |
| --- | --- |
| Base | per line: `unit_i` (current unit price) and `base_i` |
| Target selection | all lines matching `targetLines` |
| Condition | `unit_i > price`, else `RewardExceedsBase` (target price already met or exceeded) |
| Computation | `d_i = (unit_i − price) × qty_i`, clamped to `base_i` |
| Rounding | compute exactly in decimal, then quantise once per line |
| Failure | `RewardExceedsBase`; `CurrencyMismatch` |
| Guard | target price below `min_price_floor` is a publish error, not an evaluation error (`POL-T03`) |
| Note | this is a *discount that produces a target price*; it does not rewrite `unit_i` and does not touch Pricing (§G, §U). The order line keeps `UnitPriceSnapshot` and gains `DiscountAmountSnapshot` — the pattern already used at `CheckoutDirectory.Reservations.cs:276-286` |

### 4.4 `CartFixedAmountOff { amount(Money), minSubtotal }`

| Aspect | Specification |
| --- | --- |
| Base | `cartBase` over all lines in scope |
| Gate | `cartBase >= minSubtotal`, else rejected `EligibilityFailed.Money` |
| Computation | `D = min(amount, cartBase)`, then distribute |
| Rounding | `D` quantised once; distribution by largest remainder (§6.1) |
| Cap | `cap` if present, else `cartBase` |
| Failure | `CurrencyMismatch`; if `cartBase = 0` → `RewardExceedsBase` |
| Worked | §6.3 |

### 4.5 `CartPercentageOff { percentage, cap?, minSubtotal }`

| Aspect | Specification |
| --- | --- |
| Base | `cartBase` |
| Gate | `cartBase >= minSubtotal` |
| Computation | `D = quantise(percentage × cartBase)`, then `D = min(D, cap)` if cap present, then `D = min(D, cartBase)` |
| Rounding | quantise `D` once, **before** the cap, then cap, then distribute — capping before quantising can produce a cap that is not reachable at currency scale |
| Failure | as §4.4 |
| Worked | §6.5 (cap binding) |

### 4.6 `QuantityTier { tiers[(minQty, percentage|fixed)], targetLines }`

| Aspect | Specification |
| --- | --- |
| Base | lines matching `targetLines`; quantity = `Σ floor(qty_i)` over those lines |
| Tier selection | sort `minQty` ascending; choose the **highest** tier with `quantity >= minQty`; none → `RewardTargetEmpty` |
| Monotonicity | publish rejects non-monotone tiers (`InvalidTierRange`) so "highest threshold" and "best benefit" cannot disagree |
| Computation | percentage tier: per line `d_i = p × base_i` (line-scoped rounding); fixed tier: `D = min(amount, cartBase)`, distributed by largest remainder over the targeted lines |
| Rounding | per the shape chosen above |
| Interaction with Pricing | this is a **promotion** quantity break and is never merged with a Pricing quantity price (§U). Both may exist; both may change payable; neither rewrites the other |
| Failure | `RewardTargetEmpty`; `RewardRequiresIntegralQuantity` never applies (quantities are floored, which is why `floor` is specified) |

### 4.7 `SpendTier { tiers[(minSubtotal, percentage|fixed)] }`

| Aspect | Specification |
| --- | --- |
| Base | `cartBase` (all lines — a spend tier is a basket threshold, so it has no `targetLines`) |
| Tier selection | highest tier with `cartBase >= minSubtotal`; the tier is chosen on the **pre-reward** `cartBase` at the moment this reward is reached, not on the original subtotal |
| Computation | percentage: `D = quantise(p × cartBase)`; fixed: `D = min(amount, cartBase)` |
| Rounding | quantise `D` once, distribute by largest remainder |
| Failure | `RewardTargetEmpty` if no tier reached |
| Note | choosing the tier on `cartBase` rather than the original subtotal matters for stacking: applying a 10% cart discount first can drop a basket below a spend tier, and the customer must not get a benefit computed from a subtotal they no longer pay |

### 4.8 `NthItemDiscount { n, selector: Cheapest|MostExpensive, percentage }`

| Aspect | Specification |
| --- | --- |
| Base | one **unit** of one line |
| Unit expansion | `units_i = floor(qty_i)`; total units `U = Σ units_i`; `U < n` → `RewardTargetEmpty` |
| Selection | order units by `(unit_i ascending for Cheapest, descending for MostExpensive, then LineNumber asc, then unit index asc)`; take unit number `n` (1-based) |
| Computation | `d = min(p × unit_i, base_i)` where `base_i` is the line's remaining base at that instant (a partially consumed line caps the benefit) |
| Rounding | quantise once, per selected unit |
| Failure | `RewardTargetEmpty` |
| Note | the ordering key includes `LineNumber` and unit index so two identical-priced lines resolve deterministically instead of by heap order — this is the difference between a test that passes on a developer machine and one that passes everywhere |

### 4.9 `GiftLine { triggerQty, giftVariant, giftQty, inventoryPolicy }`

| Aspect | Specification |
| --- | --- |
| Gate | `Σ floor(qty_i)` over the trigger selector `>= triggerQty` |
| Precondition | `IGiftAvailabilityProbe.ProbeAsync(tenant, giftVariant, giftQty)` must return `IsAvailable` and `AvailableQuantity >= giftQty` **before** the grant (`06-CONTRACTS.md` §C5). Unavailable → `GiftUnavailable`, reward not applied, no phantom line |
| Benefit | `giftValue = giftUnitPrice × giftQty`, where `giftUnitPrice` is supplied by the caller in `GiftCandidates` (§4.15.3 additive contract note) |
| Base | not a line discount: the gift becomes a **new order line at price 0**, so its benefit equals its value and it is excluded from `cartBase` of subsequent rewards |
| Rounding | `giftUnitPrice` is already scale-quantised by the caller; `giftQty` must be a whole number — publish refuses a fractional gift quantity (validation, not policy) |
| Funding | the gift's value is funded by the reward's split — a gift is not free, somebody pays the seller for it |
| Failure | `GiftUnavailable`, `RewardTargetEmpty` |
| Inventory | `inventoryPolicy` ∈ `{ReserveAtClaim, ReserveAtCommit}`; P0 default `ReserveAtClaim` so the probe result is then held by the reservation |

### 4.10 `BundlePrice { bundleSet, price, completeness: AllOf|ChooseN(n) }`

| Aspect | Specification |
| --- | --- |
| Base | the member lines' `base_i` |
| Completeness `AllOf` | every member present with `required_quantity` |
| Completeness `ChooseN(n)` | at least `n` **distinct** members present, each at or above its `required_quantity` |
| Eligible set | for `ChooseN`, if more than `n` members are present the cheapest `n` are the bundle (customer-favourable, deterministic by `(unit_i asc, LineNumber asc)`) |
| Computation | `D = min(Σ member base − price, Σ member base)`; `D <= 0` → `RewardExceedsBase` (the bundle price is not a discount) |
| Rounding | quantise `D` once, distribute across member lines by largest remainder |
| Failure | `RewardTargetEmpty` (completeness not met), `RewardExceedsBase`, `CurrencyMismatch` |
| Note | "bundle set membership" is a row table (`promotion_reward_targets` with `role='bundle_member'`), not an array column (`05-DOMAIN-MODEL-AND-SCHEMA.md` §8.1) |

### 4.11 `ShippingDiscount { percentage|amount|Free, targetMethods }`

| Aspect | Specification |
| --- | --- |
| Base | `ShippingRateFacts.CustomerShippingCharge` for the shipping quote in scope (`06-CONTRACTS.md` §C5) |
| Gate | `methodCode ∈ targetMethods` (empty set = any) |
| Computation | `Free`: `D = charge`; percentage: `D = quantise(p × charge)`; amount: `D = min(amount, charge)` |
| Rounding | quantise `D` once against the shipping charge; no line distribution |
| Output | `PostDiscountShippingCharge = charge − D`; never negative |
| Carrier rate | **never touched** (§V "do not mutate carrier raw rate"); the engine returns a customer-facing benefit only |
| Funding | `POL-T06` — default platform, seller only when the shipping method is seller-scoped and single-seller |
| Failure | `RewardTargetEmpty` (method not in set), `CurrencyMismatch` |
| Evidence | records `carrierRate`, `customerCharge`, `benefit` separately so settlement can see the difference |

### 4.12 `DeferredCredit { amount|percentage, destination: Wallet|GiftCard }`

| Aspect | Specification |
| --- | --- |
| Base | percentage: `Σ alloc` of the order's cart-reducing benefits (crediting a percentage of the *discount*), or `cartBase` when configured `basis = Subtotal`; both are stored explicitly, no default guess |
| Computation | `credit = quantise(p × basis)` or `min(amount, cap)` |
| Rounding | quantise once at currency scale |
| Order payable | **unchanged** — post-order instrument (§4.0.4) |
| Funding | platform or partner only (`POL-T06`); a seller cannot fund a wallet credit |
| Execution | emitted as an instruction; Promotion does not credit a wallet (§AA: "Promotion does not execute refunds"; §13 of the schema doc) |
| Failure | `RewardExceedsBase` if the computed credit is 0 |
| Refund | not reversed by a return; if the order is fully cancelled before payment, the instruction is simply never issued |

### 4.13 `LoyaltyPoints { multiplier|fixedPoints }`

| Aspect | Specification |
| --- | --- |
| Base | `multiplier`: the order's earned-points base as supplied by Loyalty in the request facts; `fixedPoints`: none |
| Computation | `points = round_half_away(multiplier × basePoints, 0)` or `fixedPoints` |
| Rounding | zero decimal places, half away from zero — points are integers and a fractional point cannot be stored |
| Order payable | unchanged (post-order) |
| Funding | platform only (`POL-T06`); points are a platform liability |
| Failure | `RewardTargetEmpty` if the base is 0 and no fixed points are configured |
| Note | the reward is an **instruction**; Promotion never writes a points balance (`05` §13) |

### 4.14 `ReferralReward { referrerReward, refereeReward }`

| Aspect | Specification |
| --- | --- |
| Precondition | `IReferralFactsReader` returns `ReferralFacts { IsConfirmed = true }` (`06-CONTRACTS.md` §C4); unconfirmed → `EligibilityUnknown.Referral` |
| Recipients | two rows of the same kind, `recipient_role ∈ {referrer, referee}` (`05` §8.1) |
| Referee | cart-reducing by default (a first-order discount) |
| Referrer | post-order by default (wallet credit); **never** cart-reducing, because the referrer is not the buyer |
| Base / computation | each half is its own reward (`amount` or `percentage` of that half's basis); the two halves are independent grants, never summed into one number |
| Rounding | each half quantised independently at currency scale |
| Funding | platform only (§4.13 reasoning: the platform owns the growth spend) |
| Failure | each half can fail independently; a failed referrer half must not cancel the referee half |
| Evidence | `BeneficiaryAllocation[]` with two distinct recipients (the only multi-recipient variant, `06-CONTRACTS.md` §C4) |

### 4.15 Cross-variant notes

**4.15.1 A version's reward set may mix shapes.** `[LinePercentageOff(target=category A), CartFixedAmountOff(50,000)]` is valid and is P0-07's capped-percentage-plus-cart variant. The engine applies them in `sort_order`; the author controls whether the cart reward sees the pre- or post-line-discount base.

**4.15.2 Two rewards of the same kind** are allowed (e.g. two `LinePercentageOff` on disjoint categories). They are distinct `reward_id`s and are never merged, because their funding may differ.

**4.15.3 One additive contract requirement this spec creates.** `GiftLine` needs a gift unit price, and `PromotionEvaluationLine` (`06-CONTRACTS.md` §C1) has no way to express a line that is not in the cart. The additive fix — permitted by the additive-only rule in `06-CONTRACTS.md` "Versioning law" — is an optional member on the request:

```text
GiftCandidates : IReadOnlyList<GiftCandidateLine> = []      // additive, default empty
GiftCandidateLine { CatalogVariantId, UnitPriceTaxExclusive (PromotionMoney), QuantityAvailableHint }
```

Default empty means every V2 consumer that never uses gifts compiles and behaves identically; a gift
reward with no matching candidate is `GiftUnavailable` (fail closed, no phantom line). This is
recorded in §12 as the one place where the engine needs a contract that §C1 does not yet have.

**4.15.4 Worked combination (2-decimal currency).** Cart: `A 33.33`, `B 33.33`, `C 33.34` (total
100.00). Version has two rewards, `sort_order 1`: `LinePercentageOff 10%` on A; `sort_order 2`:
`CartFixedAmountOff 10.00` on all.

```text
step 1  A: d = 0.10 × 33.33 = 3.333      → quantise  3.33          base A = 30.00
        bases now 30.00 / 33.33 / 33.34   cartBase = 96.67
step 2  D = min(10.00, 96.67) = 10.00
        exact  = 10.00×30.00/96.67 = 3.10335...
                 10.00×33.33/96.67 = 3.44780...
                 10.00×33.34/96.67 = 3.44884...
        floors = 3.10 / 3.44 / 3.44  = 9.98      R = 0.02 = 2 minor units
        rem    = .00335 / .00780 / .00884        order C, B
        alloc  = 3.10 / 3.45 / 3.45  = 10.00  ✓
total benefit = 3.33 + 10.00 = 13.33 ; post-discount = 100.00 − 13.33 = 86.67
```

This is the check that catches the most common implementation bug: computing the cart reward against
the *original* subtotal would produce `3.33/3.33/3.34` and a post-discount total of 86.66, one minor
unit from the truth, and no per-reward assertion would notice.

---

## 5. Stacking and conflict resolution

### 5.1 Inputs and the shape of the decision

Each eligible candidate carries: `stacking_policy ∈ {Stackable, Exclusive, BestOf, GroupExclusive, Priority}`,
optional `stacking_group_code`, `priority` (int, NOT NULL), `promotionId`, and its **already computed**
cart-reducing benefit (`benefitOf`). The benefit must be computed before comparison — a best-of
comparison on an uncomputed benefit is a comparison of intentions, not money.

`benefitOf` is the cart-reducing total of that candidate's whole reward set, after S6 caps and before
S7 funding, in the request currency. Post-order rewards are excluded (`POL-T02.1`) because they are not
comparable with a discount: 5,000 IRR off now and 5,000 points later are not the same thing to the
customer or to settlement.

### 5.1b `Priority` is fully defined (fix 7)

`Priority` is a **total order**, not a winner-picker, and it is stated once:

```text
key(r) = (r.stacking_group_code asc, r.priority desc, r.ruleId asc, r.revision asc)
```

- It orders *application* among mutually compatible candidates.
- It never selects a winner on its own; winner selection is `best_of` (§5.4) inside a group.
- Every member of the evaluated group appears in `Ranked`, including losers and riders — a ranking that
  omits members cannot be audited.
- The last key component (`revision`) is unique, so the order is total and no tie is possible at this
  level. A commercial tie (equal benefit under `best_of`) is a *different* failure and takes the
  fail-closed path (`ConflictPolicyFailClosed`).

### 5.2 Algorithm

```text
INPUT : E  = eligible candidates (verdict TRUE), each with policy, group, priority, benefitOf
OUTPUT: Ordered  = candidates to apply, in application order
        Ranked   = every candidate with a rank or an elimination reason
        failClosed = bool

# ---- step 1: immutable total order for application (never row order) ----------
key(p) = (-p.priority, p.promotionId)          # priority desc, then id asc
E = stable_sort(E, key)                        # id is an EXECUTION tie-break only

# ---- step 2: partition by exclusive group ------------------------------------
groups = group_by(E, p => p.stacking_group_code is null ? "#" + p.promotionId : p.stacking_group_code)

survivors = []
for g in sorted(groups, by group_code ordinal asc):        # deterministic iteration
    members = groups[g]

    # 2a. Exclusive: only one may apply, chosen by best-of within the group.
    if any(m.policy == Exclusive for m in members):
        contenders = members where m.policy == Exclusive and m.benefitOf > 0
        if contenders is empty:
            survivors += members where m.policy != Exclusive      # exclusives are dead, not blocking
            continue
        winner, tie = best_of(contenders)                          # §5.4
        if tie:
            failClosed = true
            Ranked += (all contenders, reason = ConflictPolicyFailClosed)
            # the exclusive group yields nothing; other groups are unaffected
            survivors += members where m.policy not in {Exclusive}
            continue
        survivors += winner
        Ranked += (others in contenders, reason = ConflictLost(best_of metric))
        survivors += members where m.policy == Stackable            # stackables may still ride along
        continue

    # 2b. GroupExclusive: exactly one per group, same comparison, but stackables
    #     inside the group are *members of the competition*, not riders.
    if any(m.policy == GroupExclusive for m in members):
        contenders = members where m.policy in {GroupExclusive, Stackable} and m.benefitOf > 0
        winner, tie = best_of(contenders)
        if tie: failClosed = true; Ranked += ConflictPolicyFailClosed; continue
        survivors += winner
        Ranked += (others, ConflictLost)
        continue

    # 2c. BestOf declared at group level: same as GroupExclusive without the flag.
    if any(m.policy == BestOf for m in members) and members.count > 1:
        winner, tie = best_of(members where m.benefitOf > 0)
        if tie: failClosed = true; Ranked += ConflictPolicyFailClosed; continue
        survivors += winner
        Ranked += (others, ConflictLost)
        continue

    # 2d. No exclusion declared: everything survives.
    survivors += members

# ---- step 3: final application order ----------------------------------------
Ordered = stable_sort(survivors, key)          # priority desc, id asc
if any(p.benefitOf <= 0 for p in Ordered):
    Ordered = [p in Ordered where p.benefitOf > 0]   # a zero-benefit promotion is not "applied"
```

### 5.3 The total order, and why id is not a winner

| Element | Role | May it decide a **winner**? |
| --- | --- | --- |
| `benefitOf` desc | the best-of metric (§5.4) | yes |
| `priority` desc | explicit commercial preference, authored | yes |
| `promotionId` asc | totalisation of the application order; makes `Ordered` a sequence even when priorities tie | **no** — it orders *application*, never *selection* |
| `sort_order` of rewards within a version | authored intra-promotion order | no |
| database row order / insertion order | nothing | **forbidden** (§N "Database row order must not determine discount outcome") |

The distinction is the fix for `03-ARCHITECTURE-AUDIT.md` D3: today a tie falls through to a Guid
comparison and *silently picks a winner* (`PromotionDecisionEngine.cs:51`). Under this spec a tie on
the commercial metric **and** on priority is unresolved and fails closed, because letting a random
identifier decide which funder pays is exactly the "guessed stack" §O forbids. Ordering by id is still
required — but for the sequence in which survivors apply, where any order that is deterministic and
published is acceptable.

To keep the fail-closed path rare, publish validation rejects two promotions in the same exclusive
group with the same priority and a **different** funding split (`POL-T02.4` default). A configuration
that could only resolve by Guid is refused at authoring time.

### 5.4 `best_of` — the comparison metric

```text
best_of(contenders):
    m(p)   = p.benefitOf                                  # cart-reducing, same currency, post-cap
    top    = max(m)
    at_top = [p in contenders where m(p) == top]           # exact decimal equality, both scale-quantised
    if at_top.count == 1: return (at_top[0], tie = false)
    hi     = max(priority of at_top)
    at_hi  = [p in at_top where priority == hi]
    if at_hi.count == 1: return (at_hi[0], tie = false)
    return (null, tie = true)                              # unresolved → ConflictPolicyFailClosed
```

Three properties this definition deliberately has:

1. **Exact equality, not tolerance.** Both values are quantised at currency scale before comparison, so `20.00 == 20.00` and there is no epsilon to get wrong.
2. **No id fallback at the top of the metric.** If two campaigns both give 20,000 IRR and both claim priority 100, the platform has not expressed a preference; refusing is safer than paying whichever Guid sorts first.
3. **Currency-homogeneous.** Mixed-currency candidates never reach the comparison — S0 rejects a mixed-currency request, and a fixed-amount reward in the wrong currency is dropped at S5 (`CurrencyMismatch`). §AU's "do not silently convert" is enforced before the metric exists.

### 5.5 Fail-closed semantics

| Aspect | Specification |
| --- | --- |
| Scope | the **exclusive group**, not the basket and not the evaluation |
| Result | no candidate from that group applies; every contender is `Rejected` with `ConflictPolicyFailClosed` |
| Other groups | unaffected |
| Basket-level effect | if a customer-quoted benefit lived in that group, the caller's `QuotedDiscountAmount` check fires `PROMOTION_CHANGED` (`CheckoutDirectory.Reservations.cs:318-322`). Promotion itself does not fail the basket — it reports, the caller decides |
| Evidence | `resolution_code = ConflictPolicyFailClosed`, with the contender list, both metrics, both priorities, and the group code |
| Admin | an alert, because a fail-closed that reaches production is an authoring defect that publish validation should have caught |

### 5.6 Worked example

Three seller promotions target the same category, `stacking_group_code = "NOWRUZ-SHOES"`:

| Promotion | Policy | Priority | benefitOf |
| --- | --- | --- | --- |
| P-A | Exclusive | 100 | 150,000 |
| P-B | Exclusive | 50 | 180,000 |
| P-C | Stackable | 100 | 40,000 |

`best_of` → `max = 180,000`, single at top → **P-B wins**, despite lower priority. P-A is
`ConflictLost`. P-C survives (stackable rider) and applies after P-B: its 40,000 is computed against
the *post*-P-B base, so its actual benefit is lower than its pre-comparison `benefitOf` — which is
correct, and is why `benefitOf` is used only for *selection* and the applied amount is recomputed in
S5 on the real remaining base. `P-C` therefore appears in `Applied` with its recomputed amount and in
evidence with both numbers (`selectionMetric`, `appliedBenefit`).

If P-A and P-B had both been 180,000 at priority 100, the group fails closed and the basket gets P-C
only, with `ConflictPolicyFailClosed` recorded — and the customer's quoted total (which had included
a 180,000 discount) triggers `PROMOTION_CHANGED` rather than a silent repricing.

---

## 6. Multi-line allocation and the largest-remainder method

### 6.1 The algorithm

```text
distribute(D, lines[], currency):
    pre:  D > 0, every base_i >= 0, Σ base_i > 0, D <= Σ base_i
    q  = 10^-scale(currency)                       # one minor unit
    B  = Σ base_i
    exact_i = D * base_i / B                       # decimal division, 28-digit precision, never rounded
    floor_i = floor(exact_i / q) * q               # truncate toward zero at minor-unit granularity
    rem_i   = exact_i - floor_i                    # 0 <= rem_i < q
    R = round( (D - Σ floor_i) / q )               # integer count of leftover minor units, 0 <= R < n
    order = sort indices by ( rem desc, base desc, LineNumber asc )
    for k in 0..R-1:
        alloc[order[k]] = floor[order[k]] + q
    for k in R..n-1:
        alloc[order[k]] = floor[order[k]]
    assert Σ alloc == D                            # INV-2
```

**The rule in one sentence:** give every line its exact pro-rata share, truncate each at the currency's
minor unit, then hand the leftover minor units out one each in descending order of fractional
remainder — ties broken by the larger base and then the lower `LineNumber` — so the allocations always
sum to the discount exactly.

Three facts that make this safe rather than merely plausible:

| Fact | Why |
| --- | --- |
| `R ≤ |{i : rem_i > 0}|` always | each truncation loses strictly less than one minor unit, so `R ≤ n−1`; more tightly, a line whose remainder is exactly zero is never owed a spare minor unit, so `R` can never exceed the number of lines with a non-zero remainder. One pass suffices; there is no loop-until-exhausted. |
| `alloc_i <= base_i` always | `exact_i <= base_i`, and `floor(base_i/q)*q = base_i` because `base_i` is a whole number of minor units. So `floor_i <= base_i` and `floor_i + q <= ceil(exact_i) <= base_i`. INV-1 is not "checked", it is impossible to violate. |
| Order-independence of the *sum* | `Σ floor_i` and `rem_i` are set functions of the inputs; the sort is total (three keys, the last unique). INV-2 holds for any line order, so a caller that reorders lines gets the same allocations. |

`R` uses `round` (not `floor`) only to defend against a 28-digit division artefact; `D − Σ floor_i` is
mathematically an exact multiple of `q`, and the assertion at the end turns any residual into a hard
failure rather than a silent one-unit drift.

**S6 re-entry.** When step 3 or 5 of S6 clamps a line, the algorithm re-runs with the clamped
`base_i` and the residual recomputed, so the redistribution is always from the *post-clamp* bases. It
runs at most `n` times (each run removes at least one line from the distributable set or settles),
and terminates because a run with an unchanged base set is a fixed point.

### 6.2 IRR worked example (scale 0)

Cart, all IRR:

| Line | Qty | Unit | `base_i` |
| --- | --- | --- | --- |
| L1 | 2 | 250,000 | 500,000 |
| L2 | 1 | 180,000 | 180,000 |
| L3 | 3 | 125,000 | 375,000 |
| | | Σ | **1,055,000** |

Reward: `CartFixedAmountOff 100,000`. `D = 100,000`, `q = 1`, `R` must be in IRR.

```text
exact  L1 = 100,000 × 500,000 / 1,055,000 =  47,393.3649289099...
       L2 = 100,000 × 180,000 / 1,055,000 =  17,061.6113744075...
       L3 = 100,000 × 375,000 / 1,055,000 =  35,545.0236966824...
floor     47,393          17,061          35,545        Σ = 99,999
rem        .364928         .611374         .023696
R = 100,000 − 99,999 = 1 IRR
order by rem desc: L2 (.611374) > L1 (.364928) > L3 (.023696)
allocate +1 to L2
```

**Final allocations: L1 = 47,393 · L2 = 17,062 · L3 = 35,545 · Σ = 100,000 IRR.** Post-discount line
totals 452,607 / 162,938 / 339,455; post-discount cart 955,000.

The naive alternatives are both wrong and both tempting: rounding each share half-away-from-zero gives
`47,393 / 17,062 / 35,545` here (correct by luck, 1 unit over in general) and a 2-decimal cart gives
`3.33/3.33/3.33 = 9.99` (one unit under). The largest-remainder step is the only method whose error is
zero by construction rather than by luck.

### 6.3 Two-decimal worked example with a tie

Cart, EUR: `A 33.33`, `B 33.33`, `C 33.34`; `D = 10.00`; `q = 0.01`.

```text
exact  3.3330    3.3330    3.3340
floor  3.33      3.33      3.33      Σ = 9.99
rem    .0030     .0030     .0040
R = 0.01 (1 minor unit)
order: C (.0040) first → done, R exhausted
```

**Final: A 3.33 · B 3.33 · C 3.34 · Σ = 10.00 EUR.** Post-discount: 30.00 / 30.00 / 30.00.

The tie between A and B is never exercised here because `R = 1`; it is exercised in the next example,
which is why the tie-break is specified rather than assumed.

### 6.4 Two-decimal worked example where the tie-break decides

Same cart. `CartPercentageOff 25%` with `cap 20.00`.

```text
D_raw  = quantise(0.25 × 100.00) = 25.00
D      = min(25.00, cap 20.00)   = 20.00
exact  6.6660    6.6660    6.6680
floor  6.66      6.66      6.66      Σ = 19.98
rem    .0060     .0060     .0080
R = 0.02 (2 minor units)
order: C (.0080) → +0.01   ; then A vs B tie at .0060, equal base 33.33
       → LineNumber asc → A → +0.01
```

**Final: A 6.67 · B 6.66 · C 6.67 · Σ = 20.00 EUR.** Post-discount: 26.66 / 26.67 / 26.67.

Note the shape of the answer: A and C tie on the final amount while B is lower, which looks arbitrary
until you see it is the exact consequence of "largest remainder, then larger base, then lower line
number". Any other tie-break (e.g. B first) produces a *different* allocation for the same order — so
this tie-break is part of the contract, not an implementation detail, and a case that asserts
`6.67/6.67/6.66` is asserting a bug.

### 6.5 Cap-binding interaction

If the cap reduces `D` below `Σ exact` computed against an earlier base set, the distribution must be
recomputed — not scaled. Example: `50%` capped at `18.00` on the same cart: `D_raw = 50.00`,
`D = 18.00`, distribute 18.00 → `6.00/6.00/6.00` exactly, no remainder. Scaling the 50% shares by
`18/50` instead would produce `5.9994/5.9994/6.0012` and a residual — a needless second rounding.

### 6.6 Failure modes this section rules out

| Failure | Ruled out by |
| --- | --- |
| Sum of allocations ≠ discount by one minor unit | §6.1 assertion; `R < n` lemma |
| Line total goes negative | §0.4 monotone base + `alloc_i <= base_i` lemma |
| Allocation depends on line order | total sort key + order-independent sum |
| Double rounding (4 dp → 2 dp → split) | one quantisation per step (§4.0.5) |
| Cap applied after distribution | §4.5 quantise-then-cap-then-distribute |
| Different results on x64 vs ARM or across `decimal` implementations | `decimal` only; no `double` anywhere in the path (INV-11) |

---

## 7. Funding allocation

### 7.1 Model

```text
FundingSplit  = { PlatformShare, SellerShare, PartnerShare }   // decimal ratios, sum == 1, scale 8
funding cell  = { rewardId, lineId | null, funder, amount }
```

Configuration lives at three levels and only the first is authoring input (`05` §8.2): per reward, per
promotion default, and actual per-claim amounts. Funding is **per reward, per line, per funder**; the
shipping cap and post-order instruments have no line dimension and use `lineId = null` with their own
scope key (`shipping_quote_ref` / `recipient_party_id`).

### 7.2 Algorithm — complement funder

```text
fund(reward, alloc[], split):
    total = Σ alloc
    # 1. funder totals, quantised by largest remainder over the three shares
    F_platform = quantise_half_away(split.Platform * total)
    F_seller   = quantise_half_away(split.Seller   * total)
    F_partner  = total - F_platform - F_seller            # complement, never independently rounded

    # 2. distribute each funder total across lines by largest remainder
    plat_i  = distribute(F_platform, alloc[], currency)   # §6.1, proportional to alloc_i
    sell_i  = distribute(F_seller,   alloc[], currency)
    part_i  = alloc_i - plat_i - sell_i                   # per-line complement
    # sell_i clamped: sell_i = min(sell_i, alloc_i - plat_i); residue moves to partner
    assert plat_i + sell_i + part_i == alloc_i            # INV-5
    assert Σ_i plat_i == F_platform, Σ_i sell_i == F_seller, Σ_i part_i == F_partner   # INV-4
```

Two complements, one per dimension, and the same fixed order `platform → seller → partner`:

| Dimension | Complement holder | Why |
| --- | --- | --- |
| funder totals | `partner` (last) | the partner share is 0 in P0 for almost every campaign, so the residual lands on a zero cell and cannot accumulate |
| per-line cell | `partner` (last) | guarantees INV-5 per line without a second redistribution pass |

If clamping makes `sell_i` exceed `alloc_i − plat_i` (only possible with a split whose seller share is
high and a very small line), the excess moves to partner for that line. The per-line sum still holds,
and the funder totals still hold because partner absorbs exactly the residue — a 1-minor-unit move
between two funders is visible in evidence and is the only acceptable place for it.

**Why not `round(share × amount)` per line.** With `alloc = [6.67, 6.66, 6.67]` and a 50/50 split,
per-line independent rounding gives platform `3.34 + 3.33 + 3.34 = 10.01` against a benefit of 20.00
and a seller total of 9.99 — a one-unit funding leak that reconciliation finds months later, in
settlement, after the money has moved. The complement method cannot produce it.

### 7.3 Worked example (2-decimal, 50/50 platform/seller)

From §6.4: `alloc = A 6.67, B 6.66, C 6.67`, `total = 20.00 EUR`, split `0.5 / 0.5 / 0`.

```text
F_platform = 10.00    F_seller = 10.00    F_partner = 0.00
platform shares of alloc: 3.335 / 3.330 / 3.335
floors 3.33 / 3.33 / 3.33 = 9.99 ; R = 0.01 ; rem .005 / .000 / .005
tie A vs C at .005 → base desc (6.67 = 6.67) → LineNumber asc → A gets +0.01
plat_i = 3.34 / 3.33 / 3.33   = 10.00 ✓
sell_i = 3.33 / 3.33 / 3.34   = 10.00 ✓
part_i = 0.00 / 0.00 / 0.00
per line: 3.34+3.33+0 = 6.67 ✓   3.33+3.33+0 = 6.66 ✓   3.33+3.34+0 = 6.67 ✓
```

**Funding cells (A): platform 3.34, seller 3.33. (B): platform 3.33, seller 3.33. (C): platform 3.33,
seller 3.34.** Every invariant holds exactly; no funder total was rounded independently.

### 7.4 The seller-funded no-leak rule, enforced structurally

§R: *"Seller-funded benefits must not leak onto other sellers' lines."* This is not a validation that
runs after allocation — it is a **target-scope restriction applied before allocation**, which makes a
leak unrepresentable:

```text
if reward.funding.SellerShare > 0 and reward.funding.PlatformShare + reward.funding.PartnerShare == 0:
    # pure seller-funded
    scope_lines = lines where line.SellerPartyId == funding_owner_seller
    if reward.targetLines selects any line outside that seller:
        → publish validation REFUSES the version (SellerFundingScopeLeak)
    if at runtime scope_lines is empty:
        → reward rejected, RewardTargetEmpty
    allocate(D, scope_lines)                    # other sellers' lines are not in the domain of the function
```

Three structural properties, each doing different work:

| Property | Effect |
| --- | --- |
| the allocation domain is restricted to the funding owner's lines | `alloc(i) > 0` for another seller's line is not expressible; the algorithm never sees those lines |
| `SellerPartyId` is a **line** fact, not a promotion-level flag | a cart with two sellers cannot partially satisfy a seller-funded cart-level reward, and the correct behaviour (reject, not pro-rata) falls out |
| a mixed split (`PlatformShare > 0` too) is **not** subject to the restriction | platform money may cross sellers; only the seller-funded portion is confined, and it is confined because the whole reward is |

For a **shared** campaign (P0-29) the seller share is confined per seller and the platform share is
not: the reward is applied per seller-scope slice, each slice allocating only within that seller's
lines and funding its own seller portion. That is why a shared cart-level reward on a two-seller cart
produces two grants, not one — recorded as two `RewardGrant`s with the same `reward_id` and different
`scope_key`, which is also how settlement wants it (settlement rows are per seller).

Evidence records `leak_check { scope_restricted: true, foreign_seller_lines_excluded: n }` on every
seller-funded reward, and a financial-reconciliation case (family `-AC05`) asserts that no funding cell
with `funder = seller` exists for a line whose seller differs from the campaign owner.

### 7.5 Invariants and the reconciliation case

| Check | Where it runs | What it proves |
| --- | --- | --- |
| per-reward `Σ cells == Σ alloc` | S8 assertion | INV-4 |
| per-line `Σ funders == alloc_i` | S8 assertion | INV-5 |
| shares sum to 1 at 8 dp | `ck_promotion_rewards_funding_shares` + publish validation | configuration cannot be born invalid |
| no seller cell on a foreign line | `-AC05` reconciliation case, independent query | INV-6 |
| claim `benefit_amount == Σ redemption_reward.funding_*` | `ck_promotion_redemption_rewards_funding_sum` (`05` §8.2) | the persisted claim agrees with the evaluated one |

The claim-time check is the one that catches an engine bug that only manifests under a particular
cart shape: evaluation asserts in memory, the database asserts on write, and a discrepancy is a
failed transaction rather than a settlement dispute.

---

## 8. Limits and the claim lifecycle

### 8.1 The five limit dimensions

From the kernel's table, with the storage each one uses (`05` §9.3):

| Dimension | Scope key | Storage | Limit lives on |
| --- | --- | --- | --- |
| total redemptions | `(version)` | `promotion_usage_counters` row `('version', version_id)` | `promotion_versions.max_total_redemptions` |
| per customer | `(version, customerPartyId)` | counter `('customer', party_id)` | `promotion_versions.max_per_customer` |
| per organization | `(version, organizationPartyId)` | counter `('organization', party_id)` | `promotion_versions.max_per_organization` |
| per coupon | `(couponId)` | counter `('coupon', coupon_id)` | `promotion.coupons.max_redemptions` |
| budget | `(budgetId)` | `promotion.campaign_budgets.reserved_amount / committed_amount` | `campaign_budgets.budget_amount` |

A limit is checked **only** at `Reserve`. `Preview` never checks a limit as a hard gate — it may read
the counter to render "3 left", but the number is advisory and the schema doc is explicit that
counters are not eligibility truth (`05` §9.3, §AC "Do not use Analytics counters as eligibility
truth" and its extension to counters as *pricing* truth).

### 8.2 The state machine

```text
                        Reserve (checkout submit)          Commit (economically final)
        (no row) ──────────────────────────► Reserved ──────────────────────────► Committed
                                               │  │                                   │
                          Release(Cancelled |  │  │  TTL sweeper                      │ terminal
                          PaymentFailed |      │  ▼  (reserved, expires_at < now)    │
                          Superseded)          │  Released                            ▼
                                               └──────────────► Expired          (nothing)
```

| From | To | Trigger | Guard | Counter effect | Budget effect |
| --- | --- | --- | --- | --- | --- |
| — | `Reserved` | `ReserveAsync` | every limit and budget has room; idempotency key unused | `reserved_count += 1` per scope | `reserved_amount += benefit` |
| `Reserved` | `Committed` | `CommitAsync(orderId)` | state is `Reserved`; `order_id` matches or is null | `reserved_count − 1`, `committed_count + 1` | `reserved_amount − benefit`, `committed_amount + benefit` |
| `Reserved` | `Released` | `ReleaseAsync(Cancelled \| PaymentFailed \| Superseded)` | state is `Reserved` | `reserved_count − 1` | `reserved_amount − benefit` |
| `Reserved` | `Expired` | sweeper | `expires_at < now` under `FOR UPDATE SKIP LOCKED` | `reserved_count − 1` | `reserved_amount − benefit` |
| `Committed` | — | terminal | — | unchanged | unchanged |
| `Released`/`Expired` | — | terminal | — | unchanged | unchanged |

`Committed` is terminal on purpose (`05` §9.2): after that point settlement has the money and un-doing
the budget would make the ledger disagree with settlement. A post-placement reversal is a
Returns/Settlement compensation (§9.6–9.7), not a state transition.

**Where `Reserve` and `Commit` actually attach in this codebase — a deviation that must be stated,
not discovered.** The kernel says "reserve at checkout commit, consume on order placed". In this
source, checkout submit *is* order placement: `SellerOrder.Open` creates the order as
`PendingPayment` in the same unit of work that evaluates the promotion
(`CheckoutDirectory.Reservations.cs:270-315`; status assignment at `SellerOrder.cs:129-131`). If
`Commit` fired there, a customer who never pays would consume the limit and the budget permanently,
and `Committed` is terminal. The kernel's own release list includes `PaymentFailed`, which is only
possible if the claim is still `Reserved` when payment can fail — so the only self-consistent reading
is:

| Step | Attaches to | Evidence |
| --- | --- | --- |
| `Reserve` | `SubmitCheckout` commits | `CheckoutDirectory.Reservations.cs:270-315` inserts the order and lines |
| `Commit` | the projection that makes the order economically final: `PaymentSucceeded` for `OnlinePurchase`, order acceptance for `RequestToReserve` | `OrderPaymentSucceededHandler.cs:88-92` calls `ApplyVerifiedSuccessAsync`; `SellerOrder.RecordVerifiedPayment` at `SellerOrder.cs:216-229` |
| `Release(Cancelled)` | transition out of `PendingPayment` | `SellerOrder.Cancel` allows exactly `PendingPayment`, `Submitted`, `ReservationRequested` (`SellerOrder.cs:162-169`) |
| `Release(PaymentFailed)` | `payment.failed.v1` | event exists (`PaymentFailedIntegrationEvent.cs:13`) but **no Order consumer is registered** — `OrderModule.cs:219` registers only the success handler |
| `Release(Expired)` | TTL sweeper on `promotion_redemptions` | `05` §10.4 sweeper query |

So "order placed" is interpreted as "the order became economically final", and the reservation is
what bridges the unpaid window. This is the interpretation that makes the kernel internally
consistent, and it is the only one under which `PaymentFailed` is a reachable release reason.

### 8.3 Reserve — exact protocol

```text
Reserve(request):
    # 0. idempotency fast path (read, no lock)
    existing = SELECT * FROM promotion_redemptions
               WHERE promotion_version_id = $v AND idempotency_key = $k
    if existing: return replay(existing, request)            # §8.4

    BEGIN
    # 1. budgets, ascending budget_id, one statement per row     [lock order §10.2 of 05]
    for b in sorted(budget_ids):
        SELECT ... FROM campaign_budgets WHERE budget_id = b FOR UPDATE
        if reserved_amount + committed_amount + benefit > budget_amount:
            ROLLBACK; return ClaimRejected.BudgetExhausted
    # 2. counters, ascending (scope_kind, scope_id), one statement per row
    for c in sorted(scopes):
        SELECT ... FROM promotion_usage_counters WHERE (...) FOR UPDATE   -- 0 rows: INSERT ON CONFLICT DO NOTHING, re-SELECT
        # the LIMIT lives on the revision, the COUNTER supplies the counts (fix 7)
        lim = revision_limit_for(scope.kind)   # max_total_redemptions | max_per_customer
                                              # | max_per_organization | max_per_coupon
        if lim is not null and c.reserved_count + c.committed_count + 1 > lim:
            ROLLBACK; return ClaimRejected.LimitReached(scope)
    # 3. the claim row
    INSERT promotion_redemptions (state='reserved', expires_at = now + ttl, ...) ON CONFLICT DO NOTHING
    if 0 rows inserted: ROLLBACK; return replay(SELECT existing)        # lost the idempotency race, not an error
    INSERT promotion_redemption_rewards × n
    UPDATE counters SET reserved_count = reserved_count + 1
    UPDATE budgets  SET reserved_amount = reserved_amount + benefit
    COMMIT
    return Reserved(claimId)
```

Every failure is a **result**, not an exception (`06-CONTRACTS.md` §C2). The transaction writes
nothing on a rejection, so no compensation is needed.

### 8.4 Idempotency

| Question | Answer |
| --- | --- |
| Key | caller-supplied `(cartId \| checkoutSessionId, attempt)`, ≤ 160 chars, ASCII, case-sensitive, stable across retries; unique per `(promotion_version_id, key)` |
| Who mints it | the caller. The engine never mints a key — a self-generated key cannot deduplicate an unknown-acknowledgement retry (`05` §10.5) |
| **Replay** — same key, same payload | return the stored claim with the same `claimId`, same state, same amounts, **zero writes**. Safe in any state: `Reserved`, `Committed`, `Released`, `Expired` |
| Replay after release | returns the `Released`/`Expired` claim. It does **not** re-reserve: re-reserving under the same key would grant a second benefit for one attempt. A genuine retry uses a new `attempt` |
| **Conflicting payload, same key** | `ClaimConflict`. The stored claim is never returned as if it matched, and no second row is created |
| How "same payload" is decided | canonical fingerprint over `(promotion_version_id, currency, benefit_amount, ordered reward ids and their amounts, coupon_id?, customer_party_id?, line ids + quantities)`, compared exactly |
| Where the fingerprint lives | recomputable from the stored `promotion_redemptions` + `promotion_redemption_rewards` rows, so **no schema change is required today**. Recommended follow-up: an additive `request_fingerprint varchar(64)` column so the comparison is one string, not a join (§12 item 3) |
| `Commit` replay | `UPDATE ... WHERE redemption_id = $1 AND state = 'reserved'`; 0 rows + same `order_id` = no-op success; 0 rows + different `order_id` = `ClaimConflict` (a claim is not transferable) |
| `Release` replay | conditional `UPDATE ... WHERE state = 'reserved'`; 0 rows on an already-terminal claim = no-op success, never an error |
| Transport duplicate | `23505` on `ix_promotion_redemptions_idempotency` → map to `ClaimConflict`, then re-read and return the existing row. Second net, not primary path |

A conflicting-payload replay is the one case where the caller has a bug worth surfacing: the same
attempt key is being reused for a different cart state, which means either the attempt counter did not
advance or the cart mutated under a fixed key. Returning the old claim would hand the customer a
benefit for a basket they no longer have.

### 8.5 The limit is reached mid-flight

Two distinct situations, with different answers:

| Situation | Behaviour |
| --- | --- |
| **Two concurrent reserves race for the last unit** | the loser's `SELECT ... FOR UPDATE` blocks, then re-reads the winner's committed value at READ COMMITTED and fails its guard. The loser gets `ClaimRejected.LimitReached` (or `.BudgetExhausted`), transaction rolled back, **no partial claim, no partial reward** (`05` §10.3 walks the exact interleaving) |
| **The limit is exhausted between Preview and Reserve** (the common real case: a cart showed the discount, then everyone else took the last units) | `Reserve` rejects; the caller must re-evaluate in `Authoritative` **without** that promotion and compare against `QuotedDiscountAmount`. The existing check throws `PROMOTION_CHANGED` when the totals diverge (`CheckoutDirectory.Reservations.cs:318-322`), which is the correct customer-visible behaviour: "the promotion changed", not a silent reprice and not a silent full-price charge |
| **A promotion's budget is exhausted after the claim but before Commit** | impossible: the budget was decremented at `Reserve` and is only released by `Release`/`Expired` |
| **The basket has several promotions and one is rejected** | the others still reserve. A stack is not atomic across promotions; each claim is its own exactly-once unit. If the caller wants all-or-nothing, it releases the successful ones on the first rejection — which is `Release(Superseded)` and is the recommended caller behaviour for a quoted-total mismatch |

`LimitReached` must carry the exhausted scope (`version` / `customer` / `organization` / `coupon`) so
the customer message can be precise (`§AL` distinguishes "usage exhausted" from "not eligible").

### 8.6 Expiry and the reaper

| Parameter | P0 default | Rationale |
| --- | --- | --- |
| `expires_at` on `Reserved` | `reserved_at + 30 min` | must exceed the payment session lifetime plus one PSP retry window, or a paid order can find its claim expired |
| sweeper cadence | every 60 s, batches of 100, `FOR UPDATE SKIP LOCKED` on the partial index `ix_promotion_redemptions_reserved_expiry` | `05` §10.4; the idiom already exists in this codebase (`NpgsqlOutboxDispatcherStore`, `CartExpiryScanner`) |
| per-item transaction | yes — one claim, one transaction, same lock order | a batch that fails on item 7 must not roll back items 1–6 |
| on expiry | `Reserved → Expired`, counter −1, budget `reserved_amount − benefit` | frees the unit for the next customer, which is the whole point of a reservation |
| counters after expiry | `reserved_count` −1 only; `committed_count` untouched | an expired reservation never became a use |
| `expires_at` on `Committed` | null | a committed claim has no TTL |

**Late payment after expiry — the one genuinely ugly case, and the policy is commercial.** A claim
expires at T, payment succeeds at T+2 min (PSP callback delay, or a resolved retry). The order now
says `Paid` at the discounted amount, the claim says `Expired`, and the budget has been handed to
someone else.

| Default P0 behaviour | Detail |
| --- | --- |
| `Commit` on an `Expired` claim | fails closed with `ClaimExpired`; the claim is **not** resurrected |
| the order | stays `Paid` at the discounted amount — the customer is never asked for more money after a successful payment, and never re-charged |
| the budget | the platform absorbs the difference: the redemption is recorded as `CommittedLate` in settlement's compensation ledger, attributed to platform funding, and counted in a `FundingGap` metric |
| why not "re-reserve if budget allows" | it would make the customer's most recent payment outcome depend on a race with other shoppers; the customer already paid |
| owner | `POL-T08.9` (owner-policy; the default protects the customer and the platform absorbs) |

The alternative (expire-and-reprice) is defensible only if the TTL is guaranteed longer than any
possible payment, which no PSP contract guarantees.

### 8.7 Reconciliation

The counter is a projection with a lock, and the redemption table is the evidence (`05` §10.6). Three
independent nets must agree after every settlement window:

| Net | Query | Owner |
| --- | --- | --- |
| counters vs redemptions | `05` §10.6 anti-join, `HAVING reserved_count <> actual_reserved OR committed_count <> actual_committed` | Promotion |
| claim benefit vs funding rows | `ck_promotion_redemption_rewards_funding_sum` on write, plus the same sum read back | Promotion |
| order discount vs claim benefit | per order line, `order_lines.discount_amount_snapshot` sum vs `Σ promotion_redemptions.benefit_amount` for that order | Order ↔ Promotion (read-only join, no FK) |

The third is the one that catches the snapshot defects described in §9.8. It is a read-only
reconciliation query and it must run in the `-AC05` acceptance family for every money-bearing pattern,
not only in an ops dashboard.

---

## 9. Integration paths, end to end

### 9.1 The eight paths

| # | Path | Trigger in this source | Promotion action | What the order/paid amount becomes |
| --- | --- | --- | --- | --- |
| 1 | **Checkout, authoritative** | `SubmitCheckout` → per-line `EvaluateForCheckoutAsync` (`CheckoutDirectory.Reservations.cs:225-241`) | v2 `Evaluate(Authoritative)` → `Reserve` in the same transaction | line `DiscountAmountSnapshot` (`OrderLine.cs:124`), `GrandTotalSnapshot = subtotal − discount + tax` (`SellerOrder.cs:144-146`) |
| 2 | **Preview** | storefront card (`StorefrontComposer.cs:1071-1098`), cart estimate | `Evaluate(Preview)`, no claim, no budget | nothing is persisted; display only |
| 3 | **Payment success** | `payment.succeeded.v1` → `OrderPaymentSucceededHandler` (`:57-100`) | `Commit(orderId)` | amount already verified against `GrandTotalSnapshot` + shipping (`:79-86`) |
| 4 | **Payment failure** | `payment.failed.v1` (`PaymentFailedIntegrationEvent.cs:13`) | `Release(PaymentFailed)` — **handler does not exist today** | order stays `PendingPayment`; nothing refunded |
| 5 | **Cancel before payment** | `SellerOrder.Cancel` (`:155-172`) | `Release(Cancelled)` | nothing was captured |
| 6 | **Cancel after payment, before shipment** | `SellerOrder.CancelPaidBeforeShipment` (`:177-191`) | claim stays `Committed`; refund reverses the captured amount | full refund of post-discount amount + tax + shipping paid |
| 7 | **Return, partial** | `ReturnRequest.Create` (`ReturnRequest.cs:193-261`) | claim stays `Committed`; reversal computed from the order snapshot | refund of returned units at **post-discount** unit value |
| 8 | **Full refund** | as 7, quantity = whole order | as 7, summing to the full paid amount | paid amount exactly, by construction |

### 9.2 Path 1 — checkout, authoritative, in order

1. `S0..S3` on the **whole cart** (v2 is a cart-level call; today it is per line —
   `CheckoutDirectory.Reservations.cs:225`). The per-line shape is why `CategoryId` is passed as
   `null` at `:229`: the request has no slot for a category that the caller does not have on the cart
   line. v2 takes the line set and each line's `CategoryId` (`06-CONTRACTS.md` §C1
   `PromotionEvaluationLine.CategoryId`), which closes that gap.
2. `S4..S7` produce the plan, the allocations and the funding.
3. `Reserve` in the same transaction as the order insert, with the claim's `idempotency_key` derived
   from `(checkoutId|cartId, attempt)`.
4. Tax is computed on `PostDiscountTaxExclusiveAmount` per line (`:246-262`). Promotion remains
   **before** Tax in this composition, which is the observed behaviour and the P0 default (`POL-T05.1`).
5. `OrderLine.FromCheckout` snapshots the discount (`:270-303`). Today it snapshots **one** promotion
   (`Applied.FirstOrDefault()`, `:287-292`), which silently drops a stack (`03-ARCHITECTURE-AUDIT.md`
   D8). v2 requires the full `Applied[]` plus the per-line allocation table to be snapshotted, because
   §9.6–9.7 cannot be computed from one promotion's id.
6. `QuotedDiscountAmount` is compared with the computed sum (`:318-322`) and a mismatch is
   `PROMOTION_CHANGED` — this is the preview→authoritative drift gate, and it must stay.
7. A supplied coupon that applied nowhere fails the checkout (`:330-333`). This is a caller rule, not
   an engine rule, and it must survive unchanged.

### 9.3 Path 2 — preview

Contract: `Evaluate(Preview)`. Differences from authoritative, exhaustively:

| Difference | Preview | Authoritative |
| --- | --- | --- |
| claim | never | always, in the same transaction |
| budget | never reserved, never decremented | reserved |
| limit | advisory read only | hard gate |
| `UNKNOWN` fact | hide the promotion, mark `DegradedPreview` | hide or refuse (§3.6) |
| gift probe | may be skipped; gift shown as "subject to availability" with `provisional = true` | must probe before granting |
| evidence | emitted with `provisional = true` on every field derived from an unavailable or unclaimed fact | emitted final |
| persistence | none (`05` §13 "Per-quote or per-cart evaluation results: not stored") | claim rows only |

The storefront card also takes `Math.Min(automaticPromotionalAmount, campaignPromotionalAmount)`
(`StorefrontComposer.cs:1095-1098`), i.e. it compares a promotion benefit against a merchandising
campaign benefit and shows the smaller one. That is a display rule in Catalog, not a Promotion rule;
it must not be moved into the engine, and the engine's `PostDiscountTaxExclusiveAmount` must remain
the promotion-only number so the comparison keeps meaning what it means today.

### 9.4 Path 3 — payment success

`OrderPaymentSucceededHandler` is idempotent on `EventId` (`:60-63`), verifies currency and amount
against the order snapshot before doing anything (`:79-86`), and only then projects `Paid`
(`:88-92`). Promotion's `Commit` attaches immediately after `ApplyVerifiedSuccessAsync` **inside the
same consumer transaction**, so an order cannot be `Paid` with a `Reserved` claim in a committed
state — either both land or neither does.

Commit payload: `orderId`, `claimId`, `committed_at`. Nothing else; the benefit is already on the
claim row and must not be re-derived. A re-delivered success event is absorbed by the inbox before
Promotion is reached, and a re-delivered `Commit` is a no-op (§8.4).

### 9.5 Path 4 — payment failure

`payment.failed.v1` carries `PaymentId`, `CheckoutId`, `FailureCode` — **not** the seller order ids,
so the consumer must resolve them from the checkout, and it must not assume the whole checkout failed
(a partial payment allocation is possible). For Promotion, the conservative and correct rule is:

| Condition | Action |
| --- | --- |
| the checkout's orders all remain `PendingPayment` | `Release(PaymentFailed)` on every claim of that checkout |
| a retry is expected within the TTL | **do not** release on the first failure; release on the *terminal* failure (session expired / retries exhausted), because releasing early gives the reservation away while the customer is still on the payment page and then their successful retry has no claim |
| the event is for an order that is already `Paid` | ignore (a later failure for a succeeded payment is a PSP anomaly, not a promotion fact) |

The P0 gap to record: no consumer exists (`OrderModule.cs:219` registers only `PaymentSucceeded`), so
today a failed payment leaves the order `PendingPayment` forever and a promotion claim (once claims
exist) would sit `Reserved` until the TTL reaper collects it. That is recoverable but slow, and it
means the unit is unavailable for up to the TTL. `POL-T07.1` records the release, and `T08` the
surface behaviour.

### 9.6 Path 5 and 6 — cancellation

**Before payment (path 5).** `SellerOrder.Cancel` moves `PendingPayment → Cancelled`
(`:155-172`). Promotion: `Release(Cancelled)`, one call per claim, idempotent. Money: nothing was
captured, nothing is refunded. Budget and counters return to their pre-reserve values exactly, so a
cancelled checkout is invisible to the limit ledger.

**After payment, before shipment (path 6).** `CancelPaidBeforeShipment` (`:177-191`) is only called
after the application has proven no shipment blocks it (`:174-176` comment). Money was captured at the
post-discount amount, so the refund is the **full captured amount** and the discount is not
"reversed" in the promotion ledger at all — the customer simply gets back what they paid. The claim
stays `Committed` (budget stays consumed) because the promotion *was* used to price an order that
existed; `POL-T07.2` records that distinction and `POL-T07.3` records the funding reversal, which is a
Settlement concern: the seller's share of the discount is reversed pro-rata to the refunded amount,
the platform's share likewise, per the funding cells on the order snapshot.

### 9.7 Path 7 and 8 — returns and refunds

**The rule.** A refund is computed from the **per-unit allocation table** on the order snapshot, never
from the line's aggregate discount and never from the gross unit price.

```text
for the returned quantity q of line i:
    unit_alloc[k] for k in 1..floor(qty_i)      # per-unit share of alloc(i), by largest remainder
    refund_i = Σ_{k in returned units} ( unit_i - unit_alloc[k] )
```

Per-unit allocation is the same largest-remainder method with the line's own discount as `D` and each
unit's `unit_i` as its base:

```text
distribute_line_to_units(alloc_i, qty_i, unit_i):
    exact_k = alloc_i / qty_i          # every unit identical
    floor_k = floor(exact_k / q) * q
    rem_k   = exact_k - floor_k        # identical for all k
    R = (alloc_i - Σ floor_k) / q
    order   = unit index ascending     # identical remainders → index decides
    first R units get +q
```

**9.7.1 Worked refund example (IRR, continuing §6.2).** Line L1: qty 2, `unit_i = 250,000`,
`alloc(L1) = 47,393`.

```text
exact per unit = 47,393 / 2 = 23,696.5 IRR      (scale 0 → must be an integer)
floor = 23,696 each      Σ = 47,392      R = 1
remainder = 0.5 each → tie → lower unit index wins
unit#1 alloc = 23,697          unit#2 alloc = 23,696
```

| Return | Refund |
| --- | --- |
| unit#1 only | `250,000 − 23,697 = 226,303` |
| unit#2 only | `250,000 − 23,696 = 226,304` |
| both (any order) | `452,607` = `500,000 − 47,393` = L1's post-discount total from §6.2 ✓ |

A naive `refund = qty × (line_total − discount) / qty` with half-away rounding would refund `226,304`
for either unit and then `226,304` again for the second — 452,608, one rial more than the customer
paid. One rial per line per return, across a marketplace, is a reconciliation break that never closes.

**9.7.2 Funding reversal.** Per refunded unit, reverse the funding cells proportionally: the seller
share is `Σ unit_alloc × seller_share_of_that_line`, and the platform share is the complement. Because
§7.2 already made `platform + seller + partner == alloc` per line, the reversal is exact per line and
the totals close.

**9.7.3 Refunded quantity exceeds the discounted quantity.** This is the case that a "discount ÷
quantity" shortcut cannot express, e.g. `NthItemDiscount` on a 3-unit line where only one unit carries
the discount:

| Line: qty 3 × 125,000, `NthItemDiscount 100%` on the cheapest unit | unit alloc |
| --- | --- |
| unit#1 (the discounted one) | 125,000 → refund 0 |
| unit#2 | 0 → refund 125,000 |
| unit#3 | 0 → refund 125,000 |

Returning units 2, 3, then 1 refunds `125,000 + 125,000 + 0 = 250,000`, which is exactly the line's paid
amount (`375,000 − 125,000`). Any return *sequence* and any subset sums to the paid amount, because the
per-unit table is a partition of the line's paid value. If a return requests more units than the line
has, that is a quantity-eligibility refusal in Returns (`ReturnRequest.Create` already validates
`Quantity > 0` and exact representability at `:213-226`), not a Promotion question.

**9.7.4 The full refund is the sum, not a special case.** Path 8 needs no separate rule: summing the
per-unit table over every unit equals the paid amount by construction, so "full refund = paid amount"
is a theorem, not a branch. That is the property to test first, because a full-refund branch that is
correct while partial refunds are wrong is the classic shape of this bug.

### 9.8 What the source does today, and where it disagrees with §9.7

These are findings, not proposals. Each is a real divergence that the engine design must not inherit.

| # | Finding | Evidence | Consequence |
| --- | --- | --- | --- |
| F1 | **Refunds ignore the promotion discount entirely.** `RefundAmount = Σ UnitPriceSnapshot × Quantity` | `ReturnRequest.cs:258` | a 20%-discounted line refunds 100% of gross: the platform loses the discount on every return. This is a live money leak, not a design gap |
| F2 | The returns snapshot carries **no discount field at all** | `OrderReturnContracts.cs:6-22`; mapping at `OrderReturnBridge.cs:49-60` passes `UnitPriceSnapshot` and nothing about discounts | Returns *cannot* compute a post-discount refund without a contract change; the per-unit table must be added to the Order snapshot and to `OrderReturnLineSnapshot` |
| F3 | The order snapshots only the **first** applied promotion | `CheckoutDirectory.Reservations.cs:287-292` (`FirstOrDefault()`) | a stack's second reward is invisible after checkout, so it cannot be refunded or settled correctly |
| F4 | Payment failure has **no consumer** | `OrderModule.cs:219` registers only `PaymentSucceeded`; `PaymentFailedIntegrationEvent.cs:13` exists | an unpaid order never releases its claim except by TTL |
| F5 | Promotion is evaluated **per line** at checkout, with `CategoryId = null` | `CheckoutDirectory.Reservations.cs:225-241`, `null` at `:229` | category-scoped promotions (P0-02) silently do not match at checkout even when the cart line has a category |
| F6 | The redemption ledger is a no-op | `DeferredPromotionRedemptionLedger.cs:11-12` returns `true` | `REDEMPTION_BLOCKED` is unreachable; limits do not exist in production today |

F1 and F2 are the pair that must be fixed together: fixing the arithmetic without the contract
change is impossible, and changing the contract without the arithmetic changes nothing. §12 records
that the Order-side per-unit table is a prerequisite the Returns module cannot supply for itself.

---

## 10. Legacy compatibility

### 10.1 `rule_schema_version = 0` routes to the legacy evaluator

| Row state | Path | Behaviour |
| --- | --- | --- |
| `0`, no version rows | legacy | applies exactly as today (`05` §11.3 first row) |
| `0`, version rows exist (backfilled) | legacy until flipped | version is inert; the flat columns rule |
| `1`, `is_current` exists | v2 | typed tree |
| `1`, no `is_current` | fail closed for that promotion | `InvalidRuleConfig`, admin alert |

The legacy evaluator is the code that exists: `PromotionDefinition.IsEffectiveAt`
(`:394-397`), `IsEligible` (`:402-465`), `ComputeDiscount` (`:470-497`), driven by
`PromotionDecisionEngine.EvaluateAsync` (`:18-108`). It is **not** reimplemented, not translated, and
not deleted. Its unit tests stay green unchanged (`PromotionBatchEvaluationTests`,
`PromotionCqrsNormalizationTests`, `PromotionArchitectureGuardTests` — `06-CONTRACTS.md` §C8).

Behaviour that must be preserved bit-for-bit for v0 rows, because each is observable:

| # | Legacy behaviour | Evidence | Risk if "improved" |
| --- | --- | --- | --- |
| L1 | window is start-inclusive, end-exclusive, `Status == Active` required | `PromotionDefinition.cs:394-397` | a promotion flips on/off at the wrong second |
| L2 | null coupon means "no coupon requirement"; a supplied code is normalised then compared ordinally | `:459-464` plus `PromotionCouponNormalizer` | a code that used to work stops working |
| L3 | any `Exclusive` present ⇒ only the **first** exclusive applies; otherwise **all** stackables | `PromotionDecisionEngine.cs:65-73` | a stack that used to apply now competes |
| L4 | each promotion is computed against the **remaining** amount, sequentially | `:75,96` | a second percentage changes value |
| L5 | a zero-or-negative computed discount skips the promotion, and records `CURRENCY_MISMATCH` **only** for `FixedAmountOff` | `:85-94` | rejection reasons change; UI text changes |
| L6 | `ComputeDiscount` returns `0` for a fixed amount in another currency, never a converted amount | `PromotionDefinition.cs:487-490` | silent FX conversion |
| L7 | discount is clamped to the remaining amount, never negative | `:496`, engine `:105-107` | negative line |
| L8 | no matches + a coupon supplied ⇒ `COUPON_NOT_APPLICABLE` | `:54-62` | the "code not applicable" message disappears |
| L9 | invalid input returns `INPUT_INVALID` with the base amount unchanged | `:29-32` | checkout would get a wrong base |
| L10 | rounding is `Nearest` at the currency scale, half away from zero | `PromotionRounding.cs:13-31` | off-by-one on every IRR line |

A v0 row therefore produces a one-reward, one-line result that is arithmetically identical to
`ComputeDiscount`. The v2 path is allowed to *also* produce funding and evidence for it (the version
is inert, but the funding default on `promotions.funding_*_share` may still attribute the benefit) —
funding output is additive and changes no amount.

### 10.2 `ICheckoutPromotionPort` (v1) keeps working

Per `06-CONTRACTS.md` §C8: the v1 types are not edited; an adapter maps v1 → v2 and projects v2 → v1.
The projection must be lossless for the fields v1 exposes:

| v1 field (`CheckoutPromotionContracts.cs`) | v2 source | Rule |
| --- | --- | --- |
| `DiscountAmount` (`:41`) | `TotalCustomerBenefit.Amount` | v1 has no currency; it is the request currency by construction |
| `PostDiscountTaxExclusiveAmount` (`:42`) | same field in v2 | must equal `base − DiscountAmount` exactly; asserted, not recomputed |
| `Applied[]` (`:43`) of `{PromotionId, Name, CouponCode, DiscountKind}` (`:33-37`) | `Applied[]` | order preserved (application order); `DiscountKind` is projected from the v2 reward kind through the closed legacy mapping, and an unmappable v2 kind maps to the **first** kind of the promotion's primary reward — with a telemetry counter, never a silent `PercentageOff` default (that is defect D14, `CheckoutPromotionAdapter.cs:55-58`) |
| `RejectionReasons[]` (`:44`) | `Rejected[].Code` | string codes preserved verbatim; new codes are appended, never renamed |
| single-line request (`:16-30`) | one-line v2 request | `Mode = Authoritative`, no shipping, no coupon aggregate, `Lines = [the one line]` |

**The one behavioural difference that needs a decision.** v1 is called **per cart line**
(`CheckoutDirectory.Reservations.cs:225`), so a cart-level reward cannot be expressed through it: a
`CartFixedAmountOff` evaluated on a one-line request would allocate the whole amount to that line, and
the next line would allocate it again. The adapter must therefore refuse to project a cart-scoped
reward into a per-line v1 call:

| Case | Adapter behaviour |
| --- | --- |
| version has only line-scoped rewards | project normally |
| version has a cart-scoped reward and the v1 request is a single line | return `RejectionReasons += ["CART_SCOPED_REQUIRES_V2"]`, `DiscountAmount = 0` |
| `rule_schema_version = 0` | always line-scoped (one reward, one line) — never hits the refusal |

That keeps v1 honestly limited instead of quietly wrong. Since `rule_schema_version = 0` rows are the
only ones v1 may serve until the checkout caller moves to v2, the refusal is unreachable in the
migration's supported states.

### 10.3 The shadow-comparison gate

The flag flip is proved by comparison, not by argument (`05` §11.1 step 5).

```text
corpus = { recorded (cart, context) fixtures } × { every live promotion } × { every v0 row's flat fields }

for each (request, promotion) in corpus:
    legacy = legacyEvaluator(request, promotion)
    shadow = v2Evaluator(request, promotion, forcedLegacyProjection = true)   # same version, projected
    assert legacy.Eligible           == shadow.Eligible
    assert legacy.DiscountAmount     == shadow.DiscountAmount        (exact decimal equality)
    assert legacy.PostDiscount       == shadow.PostDiscount
    assert legacy.RejectionCodes     == shadow.RejectionCodes        (set equality, order not significant)
    assert legacy.AppliedIds         == shadow.AppliedIds            (sequence equality)

gate passes iff every assertion holds for the WHOLE corpus, with zero exemptions
```

| Property | Requirement |
| --- | --- |
| Corpus | every live promotion (no sampling), each against a generated cart matrix: single line, multi-line, multi-seller, quantity 0.5 / 1 / N, subtotal at and either side of every configured threshold, coupon present/absent/whitespace-padded/wrong-case, guest and identified customer, two currencies (IRR and a 2-dp currency) |
| Duration | at least **7 consecutive days** of nightly runs (config changes overnight; a promotion that was not live on day 1 must be covered on day 8) |
| Exemptions | **none.** A single mismatch blocks the flip. An exemption list is how shadow gates rot |
| Provenance | the legacy result is produced by the compiled legacy path, not a re-implementation; if the code under test and the oracle share code, the gate proves nothing |
| Output | per-difference record: promotion id, request fingerprint, both amounts, both rejection sets → attached to the flip approval |

### 10.4 The flip

| Step | Action | Rollback |
| --- | --- | --- |
| 1 | deploy with `Promotion:VersionedEvaluation:Enabled = false` | n/a — no behaviour change |
| 2 | migrate (additive only, `05` §11.1) | tables dropped only when all counters are 0 (`05` §11.1 step 7) |
| 3 | run the shadow corpus per deployment/tenant | — |
| 4 | flip the flag for one tenant / one deployment | flag off returns to legacy for every row, including `rule_schema_version = 1` rows: the flag is the outer gate and the version is the inner gate |
| 5 | set `rule_schema_version = 1` per promotion, in batches, only after that promotion's shadow is green | setting it back to `0` re-routes to legacy, and the backfilled version becomes inert again |

Two independent gates (`Enabled` and `rule_schema_version`) is deliberate: the outer gate rolls back a
whole deployment in one config change, the inner gate rolls back one campaign. Neither can leave a
promotion in the "versioned but not evaluable" state, because `rule_schema_version = 1` with no
current version fails that promotion closed (§S1) rather than falling back to flat columns — a silent
fallback would make the two paths disagree about a promotion an order already cites.

---

## 11. Determinism and explainability

### 11.1 Evidence, per promotion

The evidence document is part of the result (`PromotionEvaluationResult.Evidence`) and is snapshotted by
Order for the accepted order (`§Z`), so what follows is a customer-facing financial record, not a log.

**Per candidate, applied or rejected:**

| Field | Content |
| --- | --- |
| `promotionId`, `promotionVersionId`, `versionNumber`, `payloadHash` | identity of the rule that decided |
| `stage` | last stage reached: `scope` / `condition` / `stacking` / `allocation` / `guardrail` / `funding` |
| `verdict` | `TRUE` / `FALSE` / `UNKNOWN` with the deciding node id and the comparison that failed |
| `witness` | the leaf or group that produced the verdict, plus the observed fact value |
| `unknowns[]` | family, fact, reason code for every `UNKNOWN` leaf encountered (even when the verdict was `FALSE` by short-circuit — the customer may ask why) |
| `resolutionCode` | `AppliedFirst`, `AppliedStacked`, `ConflictWon(best_of)`, `ConflictLost`, `ConflictPolicyFailClosed`, `EligibilityFailed.<Axis>`, `UnknownSuppressed`, `Ineligible`, `ZeroBenefit` |
| `selectionMetric` | the `benefitOf` used in best-of comparison |
| `rewards[]` | per reward: id, kind, exact total, quantised total, `capApplied`, `floorApplied`, per-line `alloc`, per-line-per-funder funding cells |
| `guardrails[]` | each clamp applied: which guardrail, requested, granted |
| `rank` | position in the final application order |

**Per evaluation:** `mode`, `resultKind`, `currency`, `scale`, `at`, request fingerprint, ordered
line ids, `TotalCustomerBenefit`, `PostDiscountTaxExclusiveAmount`, `PostDiscountShippingCharge`,
`PostOrderBenefit[]`, `quoteDrift`, `internalFault?`.

### 11.2 Canonicalisation — the rules that make "byte-identical" achievable

| Rule | Why |
| --- | --- |
| JSON with keys in ordinal-ascending order at every level | dictionary/reflection order is not stable across runtimes |
| every collection ordered by an explicit key, never by insertion or hash order: lines by `LineNumber`, rewards by `(promotionId, sortOrder)`, funding cells by `(lineNumber, funder ordinal)`, unknowns by `(family, fact)` | `HashSet`/`Dictionary` iteration order is an implementation detail and changes between .NET versions |
| decimals serialised as strings at the currency scale, `InvariantCulture`, no exponent | `decimal.ToString()` under a Persian or German culture emits `٫`/`,` and would make evidence differ per deployment |
| no `DateTimeOffset.UtcNow`, no `Guid.NewGuid()`, no `Random`, no `Stopwatch` | any of these makes the payload differ between two runs of identical inputs |
| only the request's `At` may appear as a timestamp | the request is the clock (§AE "do not depend on client clock" — but *do* depend on the injected `At`) |
| timestamps in ISO-8601 with `Z`, offsets normalised | two servers in different zones must emit the same bytes |
| no locale-dependent formatting anywhere in the path (`string.Join`, `ToString`, currency symbols) | a UI label belongs in the presentation layer, not in evidence |
| `payloadHash` = SHA-256 over the canonical bytes, hex lowercase | the version's own publish hash and the order's snapshot use the same recipe, so a divergence is detectable |
| evidence contains no environment data (host, version, deployment id) | those belong to telemetry, and would break comparison between two environments evaluating the same fixture |

### 11.3 The byte-identity test

```text
test: identical_inputs_produce_identical_evidence_bytes
  given  fixture F (cart, context, version V published)
  when   evaluate(F, V) twice in the same process
  and    evaluate(F, V) in a second process with a different CultureInfo
           ("fa-IR", "de-DE", "en-US") and a different machine
  then   SHA256(canonical(evidence)) is equal in all four runs
  and    SHA256(canonical(result without evidence)) is equal in all four runs
```

This is a test, not a code review item: culture-dependent formatting is invisible to review and
obvious to a hash. It is also the test that catches a `Dictionary` iteration leak, because a
two-line cart evaluated with the same key insertion order will pass by luck on one machine and fail on
another.

### 11.4 Explainability requirements that are not optional

| Requirement | Source | Satisfied by |
| --- | --- | --- |
| applied promotions, benefit amount, affected lines, funding source | §AK | `rewards[]` + funding cells |
| rejected coupon reason, and *why* | §AK, `AL` | `resolutionCode` + `witness` + machine code (`06-CONTRACTS.md` "Error contract": codes, not hardcoded strings) |
| conflict reason | §O, §AK | `ConflictLost` / `ConflictPolicyFailClosed` with the contender list and both metrics |
| do not leak abuse-prevention internals (rate limits, entropy, sibling-code existence) | §AK | the evidence codes are coarse (`CouponInvalid`, never "you are the 4th of 5 attempts"); rate limiting is an edge concern (`05` §9.1), and its state is never part of the evaluation payload |
| Admin simulator output identical in shape to production | `06-CONTRACTS.md` §C7 | the simulator calls `Evaluate(Preview)` and returns the same type; a separate calculator is forbidden |

The last row is the one that keeps the simulator honest: if the simulator had its own arithmetic, the
"why does the admin preview differ from checkout" ticket would be unfalsifiable. Same path, same
evidence, different mode only.

---

## 12. What this specification could not determine from source

| # | Item | Why it is open | Where it lands |
| --- | --- | --- | --- |
| 1 | **Whether tax is computed before or after the discount for every jurisdiction** | the observed pipeline applies Promotion before Tax on a post-discount base (`CheckoutDirectory.Reservations.cs:246-262`), but that is one code path, not a tax policy; Tax's own rules were not read | `POL-T05` |
| 2 | **Whether a seller-funded reward may fund shipping** | `ShippingRateFacts` has no seller dimension (`06-CONTRACTS.md` §C5), so today the answer would have to be inferred from `methodCode`, which is not a seller fact | `POL-T06.11` |
| 3 | **Whether the idempotency fingerprint needs a stored column** | recomputable from claim + reward rows today; a column is cheaper but is a schema addition outside this document's authority | recorded here; `05` owns schema |
| 4 | **The exact refund reversal rule** | §9.7 specifies the arithmetic, but whether a returned order refunds the shipping discount, and whether a fully-discounted unit refunds `0` or a nominal amount, is commercial | `POL-T07` |
| 5 | **Scale for currencies with 3–4 minor digits** | both Pricing and Promotion hardcode `0/2` (`AuthoredCurrency.cs:39`, `PromotionRounding.cs:15-19`); a KWD amount would be quantised at 2 by the platform and at 3 by a PSP | `POL-T04.6` |
| 6 | **Whether budget exhaustion at checkout rejects or degrades** | not determinable from §AT, which only requires durable authority | `POL-T08` |
| 7 | **Whether payment-method promotions are legal in any market** | §W says "where business policy permits" and gives no policy | `POL-T09` |
| 8 | **Coupon entropy, alphabet, rate limits** | §K requires anti-enumeration but fixes no numbers | `POL-T10` |
| 9 | **The maximum depth of multi-seller stacking** | P0-30 allows a platform campaign across sellers; whether a single cart may carry N seller-funded grants plus a platform grant plus a coupon is a performance and commercial question no document answers | raised for owner; cap in `POL-T02.11` |
| 10 | **Whether `CommittedLate` (payment after expiry) is acceptable** | §8.6 default protects the customer, but the accounting treatment of the funding gap belongs to Settlement | `POL-T08.9` |
| 11 | **Nothing here was executed** | no build, no test run, no database, no migration — every source claim is a read, and every number is arithmetic checked by hand and by script | this document's status line |

The counts and the decision split for items 1–10 are tabulated in
[`08-FINANCIAL-POLICY-TABLES.md`](08-FINANCIAL-POLICY-TABLES.md).


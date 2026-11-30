# 08 — Financial policy tables (commercial decisions the engine must encode)

Status: `DESIGN_ONLY`. These are the commercial questions engineering cannot decide alone. Every row
states the **rule**, the **default P0 position**, the **owner of the decision**, and where the rule is
enforced. A row marked `OWNER-POLICY` is a decision the owner must confirm or change before build; a
row marked `ENGINEERING-DEFAULT` is derivable from the kernel, the schema or observed source behaviour
and engineering may implement it without further approval.

Read with [`07-ENGINE-SPEC.md`](07-ENGINE-SPEC.md): the spec says *how* the engine computes, these
tables say *which commercial answer* it computes. **Neither document outranks the other.** A table
cannot override the computation spec, and the spec cannot silently choose a commercial answer: where the
two could be read as disagreeing it is a defect in one of them, and it is resolved by changing the
document that is wrong. The three known conflicts are listed in §Conflicts below and are resolved there,
not by precedence.

## Conflicts with the computation spec, and their resolution

Recorded rather than left implicit, because a silent precedence rule hides bugs.

| Conflict | Resolution | Owner action |
| --- | --- | --- |
| `POL-T01.6` says the coupon applies **last** regardless of priority; `07` §5 orders application by `(group, priority desc, ruleId, revision)` | **`07` §5 wins on mechanism, `POL-T01.6` wins on commercial intent.** The coupon is ordered last by giving it a priority and group assignment that place it last, not by a special case in the ordering algorithm. The authoring UI must apply that placement automatically when a coupon is bound | confirm the resulting value ordering |
| `POL-T01.1` (coupon + stackable automatic both apply) vs `07` §5 step 2a, which lets stackables ride along with an exclusive winner | **No conflict on re-reading**: `07` §5 handles the exclusive case, `POL-T01.1` the stackable case. Recorded here because the original review read them as contradicting | none |
| `POL-T02.x` best-of metric uses customer benefit; `07` §5.4 compares money only | **`07` §5.4 wins**: a gift's or a point's notional value is never converted to money for comparison | none |

Cell legend used in the matrices:

| Code | Meaning |
| --- | --- |
| **A** | both apply (stack) |
| **W** | one wins, the other is dropped |
| **N** | no combination permitted (both refused) |
| **B** | decided by best-of comparison |
| **P** | permitted, this is the default funder |
| **C** | permitted only under the stated condition |
| **X** | not permitted |

---

## T01 — Coupon × automatic stacking compatibility

`§N` requires explicit compatibility, not accidental overlap. A "coupon promotion" is a promotion whose
condition tree contains a `trigger` leaf (`CouponCodePresent` / `CouponBinding`); an "automatic" one has
none.

### T01.A — Pairwise matrix (coupon policy × automatic policy)

| # | Coupon promotion policy | auto: Stackable | auto: Exclusive | auto: BestOf | auto: GroupExclusive | auto: Priority | Owner |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `POL-T01.1` | **Stackable** | A | W (auto wins) | B | B | A | ENGINEERING-DEFAULT |
| `POL-T01.2` | **Exclusive** | W (coupon wins) | W (best-of between them) | B | B | W (coupon wins) | ENGINEERING-DEFAULT |
| `POL-T01.3` | **BestOf** | B | B | B | B | B | ENGINEERING-DEFAULT |
| `POL-T01.4` | **GroupExclusive** | B if same group, else A | B if same group, else W | B | B | B if same group, else A | ENGINEERING-DEFAULT |
| `POL-T01.5` | **Priority** | A | W (higher priority wins; tie → `POL-T01.7`) | B | B | A | ENGINEERING-DEFAULT |

`W` in this matrix never resolves by a Guid: it resolves by `07-ENGINE-SPEC.md` §5.4 (benefit, then
priority, then fail closed). The matrix fixes only *whether* a combination is contemplated.

### T01.B — Decisions the matrix cannot make

| # | Question | P0 default | Owner |
| --- | --- | --- | --- |
| `POL-T01.6` | When a coupon and an automatic promotion both apply, which is computed first? | The automatic promotion applies first, the coupon **last**, regardless of either promotion's priority. Reason: the customer explicitly asked for the coupon; applying it to the already-reduced base makes the coupon's value match its published wording ("20% off what you pay"). Consequence: a 20% coupon after a 50,000 fixed automatic is worth less than before it, and the UI must say so | OWNER-POLICY |
| `POL-T01.7` | Coupon vs automatic `Exclusive` where the automatic is worth more to the customer | The **automatic wins** and the coupon is rejected with `CouponSupersededByAutomatic`. Rationale: an exclusive automatic campaign is a platform-level commitment that must not be silently beaten by a code, and giving both would break the exclusive contract with the seller | OWNER-POLICY |
| `POL-T01.8` | Two coupon codes on one order | Not supported in P0. One `CouponCode` per evaluation request. A second code replaces the first, it never stacks | OWNER-POLICY |
| `POL-T01.9` | Coupon and automatic tie at equal customer benefit | The **coupon wins** (explicit customer action), and the automatic is `ConflictLost`. Differs from `POL-T01.7` deliberately: equality means no commercial loss, so the customer's intent decides | OWNER-POLICY |
| `POL-T01.10` | Coupon exhausted, an automatic promotion is available | The automatic still applies; the coupon is rejected `CouponExhausted`. The checkout must **not** fail merely because the code was exhausted when the basket is still valid | OWNER-POLICY |
| `POL-T01.11` | Coupon and automatic in the same exclusive group | Treated as one competition (`B`), not as a coupon-vs-automatic question. Group membership is an explicit authoring statement and outranks `POL-T01.6`/`POL-T01.7` | OWNER-POLICY |

---

## T02 — Exclusive conflict winner

Defines the only metric that may pick a winner, so two implementations cannot disagree.

| # | Rule | P0 default | Owner |
| --- | --- | --- | --- |
| `POL-T02.1` | What "customer benefit" means for comparison | The **cart-reducing** quantised benefit of the candidate's whole reward set, in the request currency, after caps and floors, **excluding** shipping benefit and excluding post-order instruments (wallet credit, points). A 5,000 IRR discount and a 5,000-point reward are not comparable | ENGINEERING-DEFAULT |
| `POL-T02.2` | Comparison direction | Higher benefit wins | ENGINEERING-DEFAULT |
| `POL-T02.3` | Tie-break 1 | Explicit `priority` desc (authored, integer, NOT NULL) | ENGINEERING-DEFAULT |
| `POL-T02.4` | Tie-break 2 (equal benefit, equal priority) | **Fail closed**: that exclusive group yields nothing, every contender is rejected with `ConflictPolicyFailClosed` | ENGINEERING-DEFAULT |
| `POL-T02.5` | May `promotionId` ever pick a winner? | **No.** The id orders *application*, never *selection*. Publication validation refuses two candidates in one exclusive group with equal priority and different funding splits, so the fail-closed path is unreachable for a valid configuration | OWNER-POLICY |
| `POL-T02.6` | Is a candidate whose budget cannot fund its benefit included in the comparison? | **Excluded before comparison** — a campaign with no budget left must not win a contest it cannot honour, and must not block a worse campaign that can | OWNER-POLICY |
| `POL-T02.7` | Scope of fail-closed | The **exclusive group only**. Other groups and stackable riders are unaffected. The basket fails only if a quoted benefit disappeared, via the caller's `QuotedDiscountAmount` check | ENGINEERING-DEFAULT |
| `POL-T02.8` | What is recorded | `ConflictPolicyFailClosed` + contender list + both metrics + both priorities + group code + admin alert | ENGINEERING-DEFAULT |
| `POL-T02.9` | Comparison tolerance | None. Exact decimal equality on values already quantised at currency scale | ENGINEERING-DEFAULT |
| `POL-T02.10` | Are shipping-only campaigns comparable with discount campaigns? | **No.** A shipping benefit competes only inside a shipping-exclusive group; it never wins a discount contest by being "worth" the shipping charge | OWNER-POLICY |
| `POL-T02.11` | Maximum number of simultaneously applied promotions on one cart | 5 for P0 (3 automatics + 1 coupon + 1 shipping), refused at publish beyond that; a 6th candidate is `StackDepthExceeded` | OWNER-POLICY |

---

## T03 — Guardrail precedence (max discount / price floor / negative total)

Applied in this order. A later guardrail still applies to the already-reduced amount.

| # | Precedence | Guardrail | Rule | Owner |
| --- | --- | --- | --- | --- |
| `POL-T03.1` | 1 | **Line base floor** | A benefit may never exceed the line's remaining tax-exclusive amount. Hard, non-negotiable, structurally impossible to violate (§6.1 lemma) | ENGINEERING-DEFAULT |
| `POL-T03.2` | 2 | **Per-reward cap** | `cap_amount` if present, else the remaining base | ENGINEERING-DEFAULT |
| `POL-T03.3` | 3 | **Per-promotion max benefit** | `max_benefit_amount` across all of that promotion's rewards in one evaluation | ENGINEERING-DEFAULT |
| `POL-T03.4` | 4 | **Per-unit minimum price floor** | Post-discount unit price must be `>= min_price_floor_amount`. **Clamp the discount to the floor**; do not drop the promotion. A floor breach that would reduce the benefit to zero is a publish-time error instead | OWNER-POLICY |
| `POL-T03.5` | 5 | **Order max discount** | `max_order_discount_amount` per evaluation (one checkout), across all promotions | OWNER-POLICY |
| `POL-T03.6` | 6 | **Quantisation** | Single rounding point at currency scale, half away from zero, largest remainder | ENGINEERING-DEFAULT |
| `POL-T03.7` | 7 | **Negative-total assertion** | Every total (`line`, `subtotal`, `order`, `shipping`) must be `>= 0` after everything; a failure is `AllocationResidual` (internal fault), not a clamp | ENGINEERING-DEFAULT |
| `POL-T03.8` | — | Floor vs max-discount conflict | The **more restrictive** wins and the reduction is recorded as `GuardrailApplied`; the engine never re-expands a benefit to satisfy a higher cap | OWNER-POLICY |
| `POL-T03.9` | — | Does the order max discount count shipping benefit? | **No** — `max_order_discount` is about goods. Shipping discounts are capped only by the shipping charge | OWNER-POLICY |
| `POL-T03.10` | — | Is `max_order_discount` per checkout or per seller order? | **Per checkout.** A marketplace cart with three sellers shares one cap, so a platform-funded cap cannot be multiplied by splitting a cart | OWNER-POLICY |
| `POL-T03.11` | — | Partial grant when a cap binds mid-distribution | The cap is honoured exactly; the residue is redistributed by largest remainder across the remaining lines, never left unallocated and never added to one line | ENGINEERING-DEFAULT |

---

## T04 — Rounding policy per currency, and where the remainder goes

| # | Question | P0 default | Owner |
| --- | --- | --- | --- |
| `POL-T04.1` | Currency scale table | Mirrors Pricing exactly: `IRR`, `JPY`, `KRW` → **0**; every other code → **2**. Verified at `AuthoredCurrency.cs:39` and `PromotionRounding.cs:15-19`. `TMN`, `IRT`, `TOMAN` are rejected codes (`AuthoredCurrency.cs:25-28`) | ENGINEERING-DEFAULT |
| `POL-T04.2` | Midpoint mode | `MidpointRounding.AwayFromZero` everywhere (`Money.cs:38`, `FinancialRounder` `Nearest`) | ENGINEERING-DEFAULT |
| `POL-T04.3` | Line-scoped amounts | Round each line's benefit once at currency scale; the sum is then exact by construction, no redistribution | ENGINEERING-DEFAULT |
| `POL-T04.4` | Cart-scoped amounts | Round the cart total once, then distribute integer minor units by largest remainder: remainder desc → larger base → lower `LineNumber` | ENGINEERING-DEFAULT |
| `POL-T04.5` | Funding remainder | Funder totals: partner is the complement. Per line: partner is the per-line complement | ENGINEERING-DEFAULT |
| `POL-T04.6` | **Currencies with 3 or 4 minor digits** (`KWD`, `BHD`, `JOD`, `OMR`, `TND`, `LYD`, `CLF`, `UYW`) | **None is onboarded.** The platform today would quantise them at 2 in both Pricing and Promotion while a PSP uses 3 — a guaranteed mismatch. Onboarding one requires a joint Pricing+Promotion scale-table change and a migration of stored amounts, not a Promotion-only patch | OWNER-POLICY |
| `POL-T04.7` | Loyalty points | Integer, 0 decimal places, half away from zero | ENGINEERING-DEFAULT |
| `POL-T04.8` | Refund per-unit remainder | Lowest unit index receives the extra minor unit (stable across return order) | ENGINEERING-DEFAULT |
| `POL-T04.9` | Display rounding (customer-facing label) | Not a Promotion decision and never applied to a money value. `numeric(19,4)` storage, currency-scale comparison, presentation-layer formatting only | ENGINEERING-DEFAULT |
| `POL-T04.10` | Is a zero-scale currency ever displayed with decimals (e.g. "1,000.0 IRR")? | Never | ENGINEERING-DEFAULT |

---

## T05 — Tax ordering vs discount (owner-policy, Tax module)

`§AW` forbids guessing jurisdictional rules. What follows is the P0 default and its interaction rule;
the Tax module owns the rate and the base definition.

| # | Question | P0 default | Owner |
| --- | --- | --- | --- |
| `POL-T05.1` | Is the discount applied before or after tax? | **Before tax.** Tax is computed on the post-discount tax-exclusive base, per line. This is what the pipeline already does: `CheckoutDirectory.Reservations.cs:246-262` passes `promotion.PostDiscountTaxExclusiveAmount` into `TaxCalculationRequest` | ENGINEERING-DEFAULT |
| `POL-T05.2` | Is an order-level discount allocated to lines before tax, or applied to the tax total? | **Allocated to lines before tax**, using the per-line allocation from `07-ENGINE-SPEC.md` §6. A cart discount applied to the tax total would make each line's tax rate ambiguous | ENGINEERING-DEFAULT |
| `POL-T05.3` | Does the allocation feed Tax as a per-line base, or as a discount amount Tax subtracts? | As the **per-line base** (`PostDiscountTaxExclusiveAmount`), which is the existing contract shape. Tax never recomputes the discount | ENGINEERING-DEFAULT |
| `POL-T05.4` | Shipping-discount tax treatment | If shipping is taxable in the jurisdiction, the shipping discount reduces the **taxable shipping charge**. If shipping is exempt, the discount has no tax effect | OWNER-POLICY |
| `POL-T05.5` | Tax on a gift line (price 0) | Taxable base is 0; the funder bears no tax. If the jurisdiction taxes gifts at market value, the platform absorbs the VAT and the gift is flagged `taxableAtMarketValue` for reporting | OWNER-POLICY |
| `POL-T05.6` | Tax on a `DeferredCredit` or `LoyaltyPoints` reward | No tax effect — neither changes the taxable base of the order | ENGINEERING-DEFAULT |
| `POL-T05.7` | Tax on a fully discounted line (paid 0, value > 0) | Tax base 0, same as a gift line | OWNER-POLICY |
| `POL-T05.8` | Who recomputes tax if a promotion changes at checkout | Tax runs after the final authoritative promotion result; a `PROMOTION_CHANGED` aborts before Tax is called. Promotion never calls Tax and Tax never calls Promotion | ENGINEERING-DEFAULT |

---

## T06 — Funding responsibility matrix

Rows are reward variants; columns are campaign funding types. A cell says whether that funder may fund
that benefit, and which is the default for a new campaign of that type.

| # | Reward variant | Platform | Seller | Shared (P+S) | Partner | Owner |
| --- | --- | --- | --- | --- | --- | --- |
| `POL-T06.1` | `LinePercentageOff` | **P** | **P** (own lines only) | **P** | C (needs a partner record) | ENGINEERING-DEFAULT |
| `POL-T06.2` | `LineFixedAmountOff` | **P** | **P** (own lines only) | **P** | C | ENGINEERING-DEFAULT |
| `POL-T06.3` | `LineTargetPrice` | **P** | **P** (own lines only) | **P** | X | ENGINEERING-DEFAULT |
| `POL-T06.4` | `CartFixedAmountOff` | **P** | C (single-seller cart only) | **P** | C | OWNER-POLICY |
| `POL-T06.5` | `CartPercentageOff` | **P** | C (single-seller cart only) | **P** | C | OWNER-POLICY |
| `POL-T06.6` | `QuantityTier` | **P** | **P** (own lines only) | **P** | X | ENGINEERING-DEFAULT |
| `POL-T06.7` | `SpendTier` | **P** | C (single-seller cart only) | **P** | C | OWNER-POLICY |
| `POL-T06.8` | `NthItemDiscount` | **P** | **P** (own lines only) | **P** | X | ENGINEERING-DEFAULT |
| `POL-T06.9` | `GiftLine` | **P** | **P** (own lines only) | **P** | C (manufacturer gift) | OWNER-POLICY |
| `POL-T06.10` | `BundlePrice` | **P** | **P** (own lines only) | **P** | X | ENGINEERING-DEFAULT |
| `POL-T06.11` | `ShippingDiscount` | **P** | X by default (the carrier rate is not a seller fact, and a seller-funded shipping benefit would leak across sellers) | C (seller-scoped method + single-seller cart) | X | OWNER-POLICY |
| `POL-T06.12` | `DeferredCredit` | **P** | X (wallet credit is a platform instrument; a seller cannot mint platform money) | X | C (partner-funded gift card) | OWNER-POLICY |
| `POL-T06.13` | `LoyaltyPoints` | **P** | X (points are a platform liability) | X | X | ENGINEERING-DEFAULT |
| `POL-T06.14` | `ReferralReward` | **P** | X | X | C | OWNER-POLICY |
| `POL-T06.15` | Any reward whose `targetLines` spans multiple sellers | **P** | X — structurally impossible: the allocation domain is restricted to the funding owner's lines (`07-ENGINE-SPEC.md` §7.4) | **P** per seller slice | C | ENGINEERING-DEFAULT |
| `POL-T06.16` | A seller-funded reward targeting another seller's offer | X | X — refused at publish (`SellerFundingScopeLeak`), not at evaluation | X | X | ENGINEERING-DEFAULT |
| `POL-T06.17` | Which funder absorbs a rounding residue | **Absorbs** the residue when the split is platform-only | **No** — a seller is never charged a residue it did not authorise | Platform absorbs; the seller share is computed last and cannot carry one | **Absorbs** the residue whenever a partner share exists (it is the complement) | ENGINEERING-DEFAULT |
| `POL-T06.18` | May a campaign be authored with an all-zero split? | No | No | No | No — `ck_promotion_versions_funding_shares` requires `sum = 1`; publish refuses | ENGINEERING-DEFAULT |

Owner reading: `POL-T06.11` (shipping), `POL-T06.12` (deferred credit), `POL-T06.14` (referral) and
the cross-seller cart variants are the rows where a commercial answer is required, because each one
either creates a cross-party money obligation or uses an instrument that only one party can issue.

---

## T07 — Refund and cancellation: which component is reversed, at which event

Events: **E1** cancel before payment · **E2** payment failure · **E3** cancel after payment, before
shipment · **E4** partial return · **E5** full return · **E6** return of more units than carried a
discount.

| # | Component | E1 | E2 | E3 | E4 | E5 | E6 | Owner |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `POL-T07.1` | **Redemption claim** | release `Cancelled`, counters and budget restored | release `PaymentFailed`, restored | stays `Committed` (terminal) | stays `Committed` | stays `Committed` | stays `Committed` | ENGINEERING-DEFAULT |
| `POL-T07.2` | **Budget consumption** | returned | returned | **not** returned — the promotion priced a real order | not returned | not returned | not returned | OWNER-POLICY |
| `POL-T07.3` | **Line discount (goods)** | voided with the order | voided | reversed pro-rata to the refunded amount, per funding cell | reversed **per unit** from the per-unit allocation table | reversed fully, summing to the paid amount | same as E4 | ENGINEERING-DEFAULT |
| `POL-T07.4` | **Cart-level discount allocation** | voided | voided | reversed per line, using each line's allocated share | same, per unit | same | same | ENGINEERING-DEFAULT |
| `POL-T07.5` | **Shipping discount** | voided | voided | reversed with the shipping charge | reversed **only if** the shipping charge is refunded (see `POL-T07.9`) | reversed | same as E4 | OWNER-POLICY |
| `POL-T07.6` | **Gift line** | never issued | never issued | gift recalled or its value deducted — see `POL-T07.10` | same | same | same | OWNER-POLICY |
| `POL-T07.7` | **`DeferredCredit` / `LoyaltyPoints`** | instruction never issued | never issued | already issued stays; points rescinded on full refund | credit not clawed back | points rescinded; credit not clawed back | same as E4 | OWNER-POLICY |
| `POL-T07.8` | **Fully discounted unit** | n/a | n/a | refunds **0** for that unit | refunds 0 | 0 | 0 — and the other units refund their own value | OWNER-POLICY |
| `POL-T07.9` | Partial return: is the shipping charge refunded proportionally? | n/a | n/a | yes, with the order | **Only when the return empties the shipment**; otherwise shipping stays | yes | same as E4 | OWNER-POLICY |
| `POL-T07.10` | Unreturned gift on a partial return | n/a | n/a | gift recalled if unshipped | customer keeps the gift, **no deduction** from the refund; platform absorbs its funding | same | same | OWNER-POLICY |
| `POL-T07.11` | Refunded quantity exceeds discounted quantity | n/a | n/a | n/a | n/a | n/a | **Allowed by construction**: the per-unit table partitions the paid value, so any subset sums correctly. A return of more units than were ordered is refused by Returns' own quantity validation | ENGINEERING-DEFAULT |
| `POL-T07.12` | Refund computation basis | — | — | captured amount (post-discount) | per-unit post-discount value from the order snapshot | sum of all units | per-unit table | ENGINEERING-DEFAULT |
| `POL-T07.13` | Source of the per-unit table | — | — | Order snapshot owns it (§Z); Promotion supplies it at evaluation and never recomputes it later | same | same | same | ENGINEERING-DEFAULT |
| `POL-T07.14` | **Does Returns re-run Promotion?** | no | no | no | no | no | no | ENGINEERING-DEFAULT |

`POL-T07.14` is load-bearing: at every event Returns consumes the order snapshot (§AB) and never
re-evaluates. A re-run would apply today's rules to yesterday's order, which §Z forbids outright.

### T07 findings that change the default

| # | Finding | Effect on the table | Owner |
| --- | --- | --- | --- |
| `POL-T07.15` | Today `ReturnRequest.RefundAmount = Σ UnitPriceSnapshot × Quantity` (`ReturnRequest.cs:258`), i.e. **gross**, and `OrderReturnLineSnapshot` carries no discount (`OrderReturnContracts.cs:6-22`) | `POL-T07.3`/`POL-T07.12` are **not implemented** in the current code. Until the snapshot carries the per-unit allocation, every return refunds the full price and the platform loses the discount. This is a live money leak, and it is the single highest-severity item in these tables | OWNER-POLICY |

---

## T08 — Budget exhaustion behaviour per surface

| # | Surface | Behaviour on exhausted budget | Owner |
| --- | --- | --- | --- |
| `POL-T08.1` | Storefront product card (preview) | **Degrade**: hide the benefit, keep the product card; no error, no badge | ENGINEERING-DEFAULT |
| `POL-T08.2` | Cart estimate (preview) | **Degrade**: show the promotion as unavailable ("no longer available"), recompute the total without it | ENGINEERING-DEFAULT |
| `POL-T08.3` | Coupon apply endpoint | **Reject** with a typed code (`CouponBudgetExhausted`); the code stays in the cart so the customer need not retype it | ENGINEERING-DEFAULT |
| `POL-T08.4` | Admin simulation | **Report only**: show the promotion with `budgetExhausted = true`; never reserve, never write | ENGINEERING-DEFAULT |
| `POL-T08.5` | Authoritative checkout evaluation | **Do not clamp the benefit to the remaining budget.** Report the promotion as unapplied; the caller re-evaluates and compares against `QuotedDiscountAmount` | ENGINEERING-DEFAULT |
| `POL-T08.6` | Claim reserve (the gate that matters) | **Reject** with `ClaimRejected.BudgetExhausted`; transaction writes nothing; the caller surfaces `PROMOTION_CHANGED` if the quote is now wrong | ENGINEERING-DEFAULT |
| `POL-T08.7` | Queue the claim until budget frees up | **Never in P0.** No queuing, no waitlist, no "try again in 5 minutes". A queue turns a price into a promise the platform cannot keep | OWNER-POLICY |
| `POL-T08.8` | Grant a partial benefit from the budget residue | **Never.** A promotion either funds in full or does not apply; a partial percentage would be a different campaign | OWNER-POLICY |
| `POL-T08.9` | Payment succeeds after the claim expired (`CommittedLate`) | The order keeps the discount, the customer is never re-charged, and the platform absorbs the funding gap (§8.6 of the spec) | OWNER-POLICY |
| `POL-T08.10` | Budget reserved by an abandoned checkout | Released by the TTL reaper after 30 minutes; never held indefinitely | ENGINEERING-DEFAULT |
| `POL-T08.11` | Budget top-up during a live campaign | Takes effect for the next claim; in-flight reservations are unaffected and never re-priced | ENGINEERING-DEFAULT |

---

## T09 — Payment-method promotion legality gate

`§W`: the architecture preserves payment method as an **eligibility input**, but "legal/commercial
permission for payment-method incentives" is product policy and remains
`NEEDS_LATER_P00_DETAIL`. The gate below is therefore **closed by default**.

| # | Question | P0 default | Owner |
| --- | --- | --- | --- |
| `POL-T09.1` | May a promotion condition on payment method? | **No, blocked by default** in every market | OWNER-POLICY |
| `POL-T09.2` | The exact switch that enables it | Three-part, all required: (a) deployment config `Promotion:PaymentMethodPromotion:Enabled = true` (default `false`); (b) per-promotion flag `payment_method_promotion_allowed = true` on the published version; (c) a `legal_reference` string on the version naming the approval. Missing any one → the promotion cannot be published with a `payment` leaf | OWNER-POLICY |
| `POL-T09.3` | What happens while the gate is closed and a version already carries a `payment` leaf | **Publish refuses** (`PaymentMethodPromotionNotPermitted`). Evaluation therefore never meets one; if it somehow does, the leaf evaluates `FALSE` with code `PaymentMethodPromotionBlocked` — never `UNKNOWN`, never `TRUE` | OWNER-POLICY |
| `POL-T09.4` | May a PSP own or supply promotion rules? | **Never.** `§W`: "Payment provider/PSP must not own promotion rules". The PSP supplies method facts only | ENGINEERING-DEFAULT |
| `POL-T09.5` | Does the payment method become `UNKNOWN` when the customer has not chosen yet? | Yes, at cart/preview time. It resolves at checkout when the method is selected; an unresolved method in authoritative mode is `UNKNOWN` (§3.2 of the spec), not `FALSE` | ENGINEERING-DEFAULT |
| `POL-T09.6` | May a payment-method promotion be combined with a coupon? | Only if both the coupon and the payment gate allow it; the combination is not special-cased, it follows `T01` | OWNER-POLICY |
| `POL-T09.7` | Audit obligation when a payment-method promotion runs | The legal reference, the enabling operator, the enable timestamp and the market must be recorded on the version; `§AR` audit durability applies | OWNER-POLICY |

---

## T10 — Coupon code entropy and rate-limit defaults

`§K` requires anti-enumeration but fixes no numbers. These are the P0 defaults; the aggregate shape is
already defined in `05` §9.1, so changing a number here is a configuration/validation change, not a
schema change.

| # | Question | P0 default | Owner |
| --- | --- | --- | --- |
| `POL-T10.1` | Code length and alphabet | **10 characters**, Crockford base32 minus `I`, `L`, `O`, `U` (28 symbols) ⇒ ≈ 48.2 bits ≈ 3.0 × 10¹⁴ codes. Human-transcribable, no ambiguous glyphs | OWNER-POLICY |
| `POL-T10.2` | Unique (per-customer) batch codes | **12 characters**, same alphabet, ≈ 57.8 bits | OWNER-POLICY |
| `POL-T10.3` | Normalisation and storage | Trim, uppercase, remove internal whitespace, `InvariantCulture`; stored uppercase with `CHECK (code = upper(code))` — mirrors the existing `PromotionCouponNormalizer` | ENGINEERING-DEFAULT |
| `POL-T10.4` | Rate limit per source IP | **10 failed attempts per minute**, burst 10, then `429` with `Retry-After` | OWNER-POLICY |
| `POL-T10.5` | Rate limit per customer/user | **5 failed attempts per minute**; a successful apply resets the counter | OWNER-POLICY |
| `POL-T10.6` | Rate limit per code (global) | **20 attempts per minute** across all callers — a hot code under attack is throttled without being disabled | OWNER-POLICY |
| `POL-T10.7` | Lockout | 15 minutes after 20 consecutive failures from one IP or one customer; lockout applies to the *attempt*, never to the account | OWNER-POLICY |
| `POL-T10.8` | Distinguish "not found" from "not applicable"? | **No.** One customer-facing message ("invalid or not applicable"); the typed machine code is recorded server-side only. `§AK`: do not expose rate-limit internals, entropy, or sibling-code existence | OWNER-POLICY |
| `POL-T10.9` | Logging | Never log a full code; log a salted hash prefix plus the outcome. `05` §13 forbids plaintext codes in logs and event payloads | OWNER-POLICY |
| `POL-T10.10` | Revocation on a claim conflict | A single-use code that produced a `ClaimConflict` is **not** auto-revoked; support decides. Auto-revocation turns a client retry bug into a lost coupon | OWNER-POLICY |
| `POL-T10.11` | Expiry of unused codes | `expires_at` is authoritative; a code may be created already expired (batch import) and the evaluator fails closed. No background job is required for correctness | ENGINEERING-DEFAULT |
| `POL-T10.12` | Case sensitivity | Insensitive (normalised to uppercase). Never stored or compared case-sensitively | ENGINEERING-DEFAULT |

---

## 11. Decision register — what is still open

These are the rows the owner must answer before build starts. Everything else in this document is
engineering-default and can proceed.

| # | Table | Open decision | Blocking? |
| --- | --- | --- | --- |
| 1 | T01 | Coupon ordering and coupon-vs-exclusive winner (`POL-T01.6`, `.7`, `.9`) | yes — affects every coupon campaign |
| 2 | T02 | Whether a Guid may ever break a tie (`POL-T02.5`, default no) and the stack-depth cap (`POL-T02.11`) | yes |
| 3 | T03 | Floor-clamp vs floor-reject (`POL-T03.4`), and whether `max_order_discount` is per checkout (`POL-T03.10`) | yes |
| 4 | T04 | 3-decimal currency onboarding (`POL-T04.6`) | no — no such market today, blocking only when one is onboarded |
| 5 | T05 | Shipping-discount tax treatment and gift-line tax (`POL-T05.4`, `.5`, `.7`) | yes for markets where shipping is taxed |
| 6 | T06 | Shipping, deferred-credit and referral funding (`POL-T06.11`, `.12`, `.14`) | yes for P0-17/P0-26/P0-28 |
| 7 | T07 | **Refund basis** (`POL-T07.15`) — currently gross; the per-unit snapshot does not exist | **yes, highest severity** |
| 8 | T07 | Partial-return shipping refund, unreturned gift, points clawback (`POL-T07.5`, `.6`, `.7`, `.9`, `.10`) | yes for P0-16…P0-19 |
| 9 | T08 | Whether to queue or reject at exhaustion (`POL-T08.7`, default reject) and partial-benefit (`POL-T08.8`, default never) | yes |
| 10 | T09 | Payment-method legality in any market (`POL-T09.1`, `.2`) | no — gate is closed by default |
| 11 | T10 | Coupon entropy and rate-limit numbers (`POL-T10.1`…`.9`) | yes before the first coupon campaign |

## 12. Row count

| Table | Rows | `OWNER-POLICY` | `ENGINEERING-DEFAULT` |
| --- | --- | --- | --- |
| T01 coupon × automatic stacking | 11 | 6 | 5 |
| T02 exclusive conflict winner | 11 | 4 | 7 |
| T03 guardrail precedence | 11 | 5 | 6 |
| T04 rounding per currency | 10 | 1 | 9 |
| T05 tax ordering | 8 | 3 | 5 |
| T06 funding responsibility | 18 | 7 | 11 |
| T07 refund / cancellation allocation | 15 | 8 | 7 |
| T08 budget exhaustion by surface | 11 | 3 | 8 |
| T09 payment-method legality gate | 7 | 5 | 2 |
| T10 coupon entropy and rate limits | 12 | 9 | 3 |
| **Total** | **114** | **51** | **63** |

51 owner-policy rows and 63 engineering-default rows. The owner-policy rows are concentrated where the
answer is a commercial obligation rather than an arithmetic consequence: coupon ordering and coupon
winning ties (T01), the funding legality of shipping/credit/referral instruments (T06), the whole
refund basis (T07), and the entire coupon-security surface (T10). The engineering-default rows are the
ones the kernel, the schema or the observed source already fixes — rounding, guardrail arithmetic,
claim semantics, budget-breach behaviour at each surface.

Cross-references into [`07-ENGINE-SPEC.md`](07-ENGINE-SPEC.md): `POL-T02.*` → §5; `POL-T03.*` → §2 (S6); `POL-T04.*` → §6; `POL-T06.*` → §7; `POL-T07.*` → §9.6–9.7; `POL-T08.*` → §8.5–8.6.

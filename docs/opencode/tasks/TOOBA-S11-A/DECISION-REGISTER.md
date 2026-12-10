# TOOBA-S11-A — owner decision register (design preview)

Status: DESIGN PREVIEW — no economic activation. Sources reconciled: `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` (P01–P35, nine benefits), `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/09-DECISION-CLOSURE-REGISTER.md`, `08-FINANCIAL-POLICY-TABLES.md`, `16-ARCHITECT-SCREEN-SPEC.md` W4/W5, and the S11–S17 roadmap owner-policy gates. Worker does not approve policy; this register separates what is already decided from what still needs the owner.

## A. Already decided (existing owner/architect approval — preserved, not reopened)

| Area | Decision | Source |
|---|---|---|
| Benefit families | Exactly nine: PercentageOff, FixedAmountOff, SetPrice, GiftProduct, GiftBundle, GiftChoice, ShippingDiscount, Cashback, LoyaltyPoints. Quantity/spend tiers and repetition are typed parameters, not new engines; same/different gift are GiftProduct selectors | COMPOSABLE-PROMOTION-ENGINE §4; P0 register row 1 |
| Conditions | 19 approved condition families; no new AND/OR/NOT controls in Conditions; Benefits reference stable rule IDs only | S11-A task; P0 §19 |
| Membership | Unlimited level definitions; at most one current level per customer per authorized scope; multiple simultaneous groups; historical periods retained | S08 decisions (verified S09/S10) |
| Promotion role | Promotion consumes current membership; qualification/upgrade/expiry/renewal belong to the future Loyalty Club (not implemented) | S08/S09 boundary |
| Allocation/rounding | One rounding step per allocation at currency scale; remainder by largest remainder so allocations sum exactly to the discount | P0 register row 8 (closed by design) |
| Claim lifecycle | Reserve at commit, consume on order placed, release on cancel/payment failure/expiry | P0 register row 4 (closed by design) |
| Deferred rewards | Cashback and points are deferred obligations, never a current-payable reduction | Engine §2/§6 |
| SetPrice | Conditional adjustment only; never mutates or raises the base price | Engine §2 |
| Currency | Central currency registry; no implied FX; never equate IRR and Toman from display | Engine §6; task item 4 |
| Bundle vs gift | Paid economic bundle (multi-Offer set price) is distinct from GiftBundle and from a catalog pack SKU | Engine §4 P14 vs P10; task item 4 |
| Localization | Central Language Registry only; registry direction/culture; no FA/EN-only mechanism. Preview switch removed; multilingual input limited to customer-facing content with stable language IDs; economic fields never translated | Engine §1 and §13 (PROMO-LANG-001); AQ-01 |

## B. Architect proposals shown in this preview (not approved as business policy)

| # | Area | Proposal | Why it is safe as a default suggestion |
|---|---|---|---|
| P-1 | Tier boundaries | Explicit inclusive/exclusive lower/upper bounds; contiguous; no overlap/gap; all-units vs marginal chosen per tier schedule | Required for deterministic reward math; owner still confirms exact boundary policy for production |
| P-2 | Repetition | `floor(qualifyingQty / step)` capped by an explicit max; gifted quantity is excluded from the trigger | Matches the approved illustrative example and the "no recursive gift" rule |
| P-3 | Gift availability | Unavailable/retired gift blocks reward at evaluation with a typed reason; no silent substitution | Fail-closed; substitution policy is an owner decision, so the preview shows the block, not a guess |
| P-4 | Bundle allocation | Largest-remainder allocation to component lines; sum must equal the bundle discount exactly | Closed-by-design rounding rule applied to bundles |
| P-5 | Overlapping components | The preview flags overlapping component Offers across active bundles as a conflict and requires an explicit resolution label; it does not auto-merge or double-discount | Avoids inventing precedence; owner decides stacking |
| P-6 | Choose-N | Bundle editor supports fixed all-of and choose-N shapes; choose-N quantity semantics are visibly marked unresolved | The task explicitly requires the shape to be visible without fixing the policy |
| P-7 | Mixed sellers | Multi-seller bundles are shown as blocked by default with an owner-decision marker | Seller isolation is an existing hard rule; cross-seller funding needs an agreement |
| P-8 | Deferred reward display | Cashback/points rendered in a separate "deferred" row and excluded from "payable now" | Engine rule; keeps the preview honest about money |
| P-9 | Draft save | Preview save stays local to the preview session and is visibly labeled; no persistence/publication claim | Task forbids fake persistence |

## C. Decisions still required by the owner (must not be silently defaulted)

| # | Decision | Where it appears in this preview | Recommended position (for owner consideration) |
|---|---|---|---|
| O-1 | Choose-N bundle semantics: may a customer choose any N distinct component Offers? Can quantities vary per choice? Minimum per chosen component? | Paid bundle editor, choose-N shape | Any N distinct components, quantity fixed per component, N ≤ component count; owner confirm |
| O-2 | Repetition of a complete bundle per order: unlimited, capped, or once? Does `floor(eligibleCompleteBundles)` apply? | Paid bundle editor + benefit tier repetition | Repeat only when the full component set is purchased again; cap default 1 until approved |
| O-3 | Component reuse across overlapping bundles/campaigns: exclusive, best-deal, or stacking? | Overlap warning panel | Best-deal across eligible bundles; never stack two bundle discounts on the same units |
| O-4 | Mixed-seller economic bundles and funding responsibility | Bundle editor seller scope notice | Not allowed without an explicit seller/platform agreement; blocked by default |
| O-5 | Unavailable/out-of-stock gift or bundle component: block, substitute, or delay? | Gift/bundle dependency gates | Block the reward at evaluation; substitution only if owner approves a substitution list |
| O-6 | Stacking and best-deal priority/tie-break (including coupon ordering and contract-price precedence) | Combos section of the benefit editor (read-only preview status) | Best-of by monetary benefit; stable tie-break by rule ID; contract price is the base and promotions may only reduce |
| O-7 | Coupon policy (format/entropy, one-time, quota) | Benefit target/trigger section (gated note) | 64-bit entropy, rate-limited, collapse failure reasons; owner confirms product format |
| O-8 | Funding shares, co-funding consent, budget currency and release timing | Funding summary lines | Exact 100% shares, no default transfer; release on documented cancel/refund states |
| O-9 | Tax, shipping and payment ordering; shipping-discount tax treatment | Notes in the bundle and benefit preview | Discount on tax-exclusive base; Promotion never computes tax; Fulfillment composes shipping |
| O-10 | Rounding/refund allocation ratification for bundles and partial returns | Allocation/refund explanation panel | Proportional per line from immutable paid allocations; never refund above paid |
| O-11 | Loyalty/referral owner and contracts (deferred) | LoyaltyPoints/Cashback dependency gate | External dependency; no direct credit/points until an owner contract exists |
| O-12 | Whether qualified gift quantity counts toward tier triggers (preview states the approved exclusion) | Tier repetition explanation | Excluded (as stated in the approved example); confirm as final policy |

## D. Explicitly out of scope for S11-A

No production economic engine, no checkout/publish/stock/funding/wallet/points write, no migration, no schema change, no new API, no economic defaults activated, no Customer Loyalty Club. Owner design approval remains PENDING_OWNER.

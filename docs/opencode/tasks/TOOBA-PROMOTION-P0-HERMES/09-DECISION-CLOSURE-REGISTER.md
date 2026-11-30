# 09 — Decision closure register

Every open decision this campaign encountered, its status, the P0 position taken, and who owns it.
`CLOSED BY DESIGN` means engineering has decided and specified it. `OWNER-POLICY` means engineering
must encode a rule but the rule is a commercial/product/legal choice that this campaign cannot make.

The eleven items in section A are the complete `NEEDS_LATER_P00_DETAIL` list from
`docs/architecture/22-promotion-discount.md` §BF (lines 750–762). Counts: **4 closed by design, 7
owner-policy.** This matches the independent count in `03-ARCHITECTURE-AUDIT.md` §6.

## A. The eleven inherited open decisions

| # | Open item (§BF) | Status | P0 position | Specified in | Owner |
| --- | --- | --- | --- | --- | --- |
| 1 | Exact first-release benefit-type subset | **SUPERSEDED — see `13`** | The owner already fixed this as 9 benefits (`PercentageOff`, `FixedAmountOff`, `SetPrice`, `GiftProduct`, `GiftBundle`, `GiftChoice`, `ShippingDiscount`, `Cashback`, `LoyaltyPoints`). The kernel's 14 reward variants are withdrawn and must be rebuilt on the owner's 9, including `GiftBundle`, `GiftChoice` and marginal-tier semantics the kernel lacks | `COMPOSABLE-PROMOTION-ENGINE.md` §4, `13` | — |
| 2 | Combinability / conflict-resolution strategy | **PARTIALLY CLOSED — contradicts `08`** | The *mechanism* is specified (explicit policies, exclusive groups, best-of comparison, total order by priority then id, unresolved tie fails closed). The *commercial winner rules* are not closed: `08` marks `POL-T01.6`–`.11` OWNER-POLICY, and `POL-T01.6` (coupon applied last) contradicts the ordering in `07` §5. **This row is not closed until `08` and `07` are reconciled by the owner** | `07` §5, `08` T01 | Owner + Engineering |
| 3 | Pricing/Contract vs Promotion precedence (B2B) | **OWNER-POLICY** | P0 default: contract/negotiated price is the base and a promotion may not override it; a promotion may only reduce. Changing this changes settlement | `08` funding/precedence rows | Owner + Pricing architect |
| 4 | Limited-redemption reservation (check vs reserve vs consume vs release) | **CLOSED BY DESIGN** | Reserve at commit, consume on order placed, release on cancel/payment failure/expiry. "Check only" is rejected because it loses the last-unit race | `07` §8 (Limits and the claim lifecycle), `05` §concurrency | Engineering |
| 5 | Coupon entropy / format policy | **OWNER-POLICY** | Engineering default: at least 64 bits of entropy, rate-limited claim attempts, collapse distinct failure reasons at the edge. Exact format and any human-readable scheme is a product choice | `08` coupon entropy row, `11` finding on enumeration | Owner + Security |
| 6 | Manual Admin adjustment capability | **OWNER-POLICY, default = OUT** | Not part of P0. An ad-hoc admin price override must never be modelled as a promotion; if enabled later it needs authorization, reason, audit and limits | `02B` ownership boundary | Owner |
| 7 | Tax ordering vs discount (and shipping-discount tax treatment) | **OWNER-POLICY** | P0 default: discount applies to the tax-exclusive base and never computes tax. The tax engine is a separate dedicated task per §BF's gap table; Promotion must not guess jurisdiction | `08` tax ordering row | Owner + Tax architect |
| 8 | Money allocation / rounding algorithm | **CLOSED BY DESIGN** | One rounding step per allocation at currency scale (away from zero), remainder by largest remainder to the largest lines, so allocations sum exactly to the order discount | `07` §6 (Multi-line allocation and the largest-remainder method), `06` money law | Engineering |
| 9 | Refund / partial-cancellation allocation policy | **OWNER-POLICY** | P0 default: reversal per line proportional to that line's snapshotted reward, never exceeding the original discount; needs Returns and Settlement sign-off | `07` §9 (Integration paths, end to end), `08` refund table | Owner + Returns |
| 10 | Payment-method incentive product/legal policy | **OWNER-POLICY, default = BLOCKED** | The capability exists as an eligibility input but is gated off by default; an explicit switch enables it | `08` payment-method gate row | Owner + Legal |
| 11 | Exact shipping-charge composition authority (shared with T022/Fulfillment) | **OWNER-POLICY** | P0 position: Fulfillment composes the customer shipping charge, Promotion only discounts the composed charge and never mutates a carrier raw rate | `02B` §C5, `08` funding rows | Owner + Fulfillment |

## B. Additional decisions raised by this campaign

| # | Decision | Status | Position | Owner |
| --- | --- | --- | --- | --- |
| 12 | ~~Confirmation of the constructed 35-pattern catalog~~ **SUPERSEDED — see `13-RECONCILIATION-WITH-OWNER-TARGET.md`** | **CLOSED — the catalog already exists** | The canonical catalog is `P01`–`P35` in `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` §4. The constructed catalog was an artefact of an unfetched worktree and is withdrawn as the acceptance spine. No owner confirmation is needed; the campaign's ids must be regenerated against `P01`–`P35` | — |
| 13 | Whether `Money` becomes a shared kernel type in `Tooba.BuildingBlocks` | **ARCHITECT DECISION — not taken** | P0 keeps a Promotion-owned money primitive with identical semantics. Promoting one shared `Money` would require refactoring Pricing, which is outside this change's authority | Chief architect |
| 14 | ~~Does an "Offer Discounts" tab exist~~ **CORRECTED** — should the existing empty tab be populated | **OWNER-POLICY** | The tab **does** exist as an empty placeholder: `src/frontend/lib/offer-workspace/gated-tabs.tsx` defines `DiscountsTab` (`data-testid="offer-tab-discounts"`) rendering `discountsEmpty` / `discountsUnavailable`. The earlier finding that it did not exist was wrong. The open question is what it should display and whether association/authoring is permitted from it | Owner |
| 15 | Relationship between merchandising campaigns and the engine | **CLOSED BY DESIGN** | `MerchandisingCampaign` stays a separate aggregate in the same module and may reference a promotion; it may not carry discount arithmetic. A second engine is an architecture violation and has an acceptance case | Engineering |
| 16 | Tenant/edition isolation mechanism for the new tables | **CLOSED BY DESIGN** | Comply with the existing mechanism actually used by the codebase (database/connection selection, no tenant column); `Tenant` appears only as a condition-predicate value | Engineering |
| 17 | Legacy `ICheckoutPromotionPort` fate | **CLOSED BY DESIGN** | Retained and behaviourally identical, served by an adapter over v2, proven by the existing tests staying green plus a shadow comparison before any flag flips | Engineering |

## C. Findings that are not decisions but gate approval

| # | Finding | Consequence |
| --- | --- | --- |
| F1 | ~~Three recovery documents do not exist~~ **FALSE — corrected** | They exist on `origin/opencode/iso-agents-002` (`COMPOSABLE-PROMOTION-ENGINE.md`, `DISCOUNT-ENGINE-SOURCE-AUDIT.md`, `DISCOUNT-ENGINE-PLAN.md`). The original check searched only local refs |
| F2 | ~~No 35-pattern catalog exists~~ **FALSE — corrected** | The catalog exists as `P01`–`P35` on the remote branch; the campaign's local check was a false negative caused by an unfetched worktree. The constructed catalog is withdrawn (row 12) |
| F3 | The current redemption ledger is a no-op returning `true` | Every limited-redemption pattern is unimplementable today; the claim lifecycle is a prerequisite, not an enhancement |
| F4 | The HTTP normalizer rejects a promotion with a blank coupon code | Automatic (codeless) promotions are impossible through the API today, which blocks the automatic-promotion patterns |
| F5 | Checkout passes `null` for category | Category targeting cannot fire in production; correcting the caller is part of implementation scope |
| F6 | The design preview's Templates screen opened a modal on mount, hiding the 35 templates | Found by this campaign's own Chromium verification, fixed in `preview-templates.tsx`, and re-proved (0 open dialogs on all 8 screens) |
| F7 | The goal's reference commit `e97a5a88` is not HEAD | **This was the warning that was missed.** HEAD at campaign start was `4d020cbf`, 3 commits behind; `e97a5a88` was the remote tip carrying the owner target. The design was therefore made against a stale tree |

## D. What is *not* closed

Nothing in section A is closed by assertion.

- Rows **3, 5, 6, 7, 9, 10 and 11** require an owner decision before implementation can be complete.
- Row **1** is superseded by the owner's nine-benefit set, not closed by engineering.
- Row **2** is partially closed: the mechanism is specified, the commercial winner rules are not, and
  `08` records the remaining owner-policy rows and the one real conflict with `07` §5.
- Rows **12 and 14** are resolved in section B as recorded above (the catalog already exists; the
  Discounts tab already exists as an empty placeholder). Neither needs confirmation.

An implementation that guesses an owner-policy value would produce a system that reconciles
arithmetically but settles the wrong money — which is why these are listed rather than defaulted
silently.

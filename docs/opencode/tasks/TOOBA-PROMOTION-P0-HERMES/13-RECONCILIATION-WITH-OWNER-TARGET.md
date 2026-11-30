# 13 — Reconciliation with the owner-registered target

This campaign was executed against a stale worktree. This document states what that cost, what
survives, and what must be redone. It supersedes the catalog in `02-PATTERN-CATALOG.md` as the
acceptance spine.

## What happened

`git fetch` was not run at recovery time. The local branch was 3 commits behind
`origin/opencode/iso-agents-002`, whose tip `e97a5a88` carried the owner-registered target documents.
`git log --all` does not see remote commits that were never fetched, so the recovery check produced a
false negative and the campaign then constructed its own catalog. The goal named
`e97a5a88` as its reference commit; that was the signal that the worktree was not current, and it was
not acted on.

## The two taxonomies are differently decomposed

The owner catalog (`COMPOSABLE-PROMOTION-ENGINE.md` §4, `P01`–`P35`) is decomposed by **benefit and
commercial purpose**: percentage, fixed amount, set price, volume, three tier shapes, five gift shapes,
repetition, mixed purchase, bundle price, cheapest free, second product, four customer-history
patterns, co-funding, coupon, two shipping, time, flash, geographic, channel, payment method,
exclusivity, cashback, points, referral, combined.

The constructed catalog is decomposed largely by **eligibility dimension** (category, brand, seller,
organization), which the owner model expresses as `QualifyingSelector` values rather than as distinct
patterns. That is a genuine modelling divergence, not a naming difference: the owner model treats
"category percentage" as *percentage benefit × category selector*, while the constructed catalog made
it its own pattern.

## Mapping: constructed P0-xx → owner Pxx

| Constructed | Owner counterpart | Quality of match |
| --- | --- | --- |
| P0-01 percentage off offer | P01 درصدی | **match** |
| P0-05 fixed amount off line | P02 مبلغ ثابت | **match** |
| P0-08 fixed target price | P03 قیمت ویژه | **match** |
| P0-09 quantity break | P04 حجمی | partial — owner also requires UOM-aware quantity and no pre-condition rounding |
| P0-10 spend-range tier | P06 پلکانی مبلغی | partial — owner distinguishes all-units vs marginal explicitly |
| P0-09 (as tier) | P05 پلکانی تعدادی (all-units quantity tier) | expressible — `TierSchedule` with `AllUnits`; the constructed catalog had the tier shape but called it a quantity break |
| — | P07 پلکانی تجمعی (marginal tier) | **missing** — constructed has no marginal-tier semantics at all |
| P0-12 buy X get Y free | P08 هدیه مشابه | partial — owner requires gift from a supplyable Offer, not an abstract award |
| P0-13 buy X get Y discounted | P09 هدیه متفاوت | partial |
| P0-14/P0-15 bundle | P10 پک هدیه / P14 قیمت ویژه بسته | partial — owner separates gift bundle from bundle price |
| — | P11 انتخاب هدیه (gift choice) | **missing** |
| — | P12 تکرارشونده (repetition + cap) | **missing** |
| — | P13 خرید ترکیبی (distinct qualifying groups) | **missing** |
| P0-11 nth/cheapest item | P15 ارزان‌ترین رایگان / P16 محصول دوم | partial — owner splits cheapest-free from second-product |
| P0-23 first-purchase | P17 خرید اول | **match** (both require authoritative order history) |
| — → P18 خرید چندم (nth order) | P18 | expressible via a `History` predicate on order count; the constructed catalog simply had no pattern for it, which is a catalog gap, not a kernel gap |
| P0-27 loyalty | P19 وفاداری / P33 امتیاز وفاداری | partial — owner splits tier pricing from points |
| — | P20 مشتری غیرفعال (inactive) | **missing** |
| — | P21 سابقه خرید (paid net spend) | **missing** |
| P0-29 co-funded | P22 مشارکتی | **match** (owner adds funding agreements and versioned consent) |
| P0-19..P0-24 coupon family | P23 کد تخفیف | partial — constructed splits coupons into six patterns; owner treats coupon as one trigger with limits |
| P0-16 free shipping | P24 ارسال رایگان | **match** |
| P0-18 shipping discount | P25 تخفیف ارسال | **match** |
| P0-33 scheduled/flash | P26 زمانی / P27 فروش لحظه‌ای | partial — owner splits scheduling from flash-with-quota |
| — | P28 جغرافیایی (verified destination) | **missing** |
| P0-33 (channel as flat fact) | P29 کانال فروش | expressible — `Context` predicate on sales channel with a declared scope; the constructed catalog folded it into a time-window pattern |
| P0-35 payment method | P30 روش پرداخت | **match** |
| P0-34 B2B organization | P31 اختصاصی | partial — owner is customer/group selector, not organization-contract |
| P0-26 wallet credit | P32 Cashback | partial — owner models it as a deferred obligation, never a current-payable reduction |
| P0-28 referral | P34 معرفی مشتری | **match** (owner adds attribution and fraud policy) |
| P0-24 stackable coupon / P0-29 | P35 ترکیبی | partial |
| P0-02 category, P0-03 brand, P0-04 seller-funded, P0-06 cart fixed, P0-07 capped %, P0-17 shipping scope, P0-30 platform cross-seller, P0-31 best-of | *no distinct counterpart* | These are **selector × benefit combinations** in the owner model, or belong to `Combinability`/`Funding`, not to the pattern list |

Tally (recounted twice — the first count was wrong): **9 clean matches, 12 partial, and 10 owner
patterns absent from the constructed catalog**, plus 8 constructed patterns that are not separate
patterns under the owner model. Of the 10 "absent", `P05`, `P18` and `P29` were *expressible* through
`TierSchedule`, a `History` predicate and a `Context` predicate respectively — they were gaps in the
constructed catalog, not in the kernel. The genuinely unexpressible ones were `P07` (marginal tiers),
`P10` (`GiftBundle`), `P11` (`GiftChoice`), `P12` (repetition), `P13` (mixed purchase), `P20` (inactive
customer) and `P28` (geography) — all of which the rebuilt kernel in `02B` now carries. The constructed catalog is therefore not a re-labelling of the owner's; it is a different
decomposition, and the acceptance matrix built on it does not cover the owner's `P01`–`P35`.

## Benefit-type divergence

| Constructed reward set (14) | Owner benefit set (9) |
| --- | --- |
| LinePercentageOff, LineFixedAmountOff, LineTargetPrice, CartFixedAmountOff, CartPercentageOff, QuantityTier, SpendTier, NthItemDiscount, GiftLine, BundlePrice, ShippingDiscount, DeferredCredit, LoyaltyPoints, ReferralReward | PercentageOff, FixedAmountOff, SetPrice, GiftProduct, GiftBundle, GiftChoice, ShippingDiscount, Cashback, LoyaltyPoints |

The owner set is smaller and sharper: it collapses cart-level and line-level percentage/fixed into one
benefit with a selector, splits gifts into three shapes, and drops `ReferralReward` as a benefit
(referral is eligibility plus an ordinary benefit). The constructed set's `ReferralReward` — the only
multi-recipient reward — is an artefact of the dimension-oriented decomposition and should be dropped,
not defended.

## What survives unchanged

These are orthogonal to catalog identity and remain usable as-is:

| Artifact | Why it survives |
| --- | --- |
| `07-ENGINE-SPEC.md` §1, §2, §6, §8, §9, §11 | pipeline, tri-state semantics, largest-remainder maths, claim lifecycle, integration/refund paths, determinism — all expressed in terms of allocations, not pattern ids |
| `05-DOMAIN-MODEL-AND-SCHEMA.md`, `05A-schema-reference.sql` | aggregate shape, condition-tree persistence, money precision, lock order, idempotency, additive migration |
| `06-CONTRACTS.md` | contract versioning, money boundary, claim port, and the corrected v1 → Preview-only rule |
| `11-SECURITY-REVIEW.md` | findings are about authority and race conditions, independent of pattern ids |
| `10-UX-DESIGN.md` + the preview code | screens and components survive; the 35-template list must be re-seeded from `P01`–`P35` |
| `evidence/PLAYWRIGHT-VERIFICATION.md` | real browser evidence for the preview as built |

## What must be redone

1. `02-PATTERN-CATALOG.md` → replaced by the owner catalog. Keep the file as history, marked
   superseded.
2. `02B-DESIGN-KERNEL.md` reward set → reduced to the owner's 9 benefits with selectors.
3. `TASK.md`, `REQUIREMENTS.json`, `ACCEPTANCE-MATRIX.json` → regenerated with `P01`–`P35` ids and the
   owner's phase split (Phase 1 patterns vs Phase 2 patterns). The 194 existing cases are salvageable
   as *content* but their ids are invalid.
4. `09-DECISION-CLOSURE-REGISTER.md` rows 12 and 14 → close differently: the catalog needs no owner
   confirmation (it exists), and the Discounts tab exists as an empty placeholder, so the question is
   whether to populate it, not whether to create it.
5. The UX preview's template list → re-seeded from `P01`–`P35` with Persian names.

## What this means for the campaign verdict

The campaign did produce genuine engineering content, and it found real defects in the existing
implementation (no-op redemption ledger, no-op use-case guard, per-product-card evaluation on the
storefront, category never passed at checkout). It did **not** produce a valid P0 design package for
the owner's registered target, because it designed against the wrong catalog. Presenting the matrix as
ready for design approval would be false.

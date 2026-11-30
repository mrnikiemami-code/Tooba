# 02 — P0 Promotion Pattern Catalog (35 patterns)

> **Provenance status: CONSTRUCTED, NOT RECOVERED.**
> No 35-pattern catalog exists in this repository or its git history (see `01-RECOVERY-VERIFICATION.md`).
> This catalog is authored by this campaign as the P0 design input. Every pattern below is traced to
> the architecture section and/or source seam that justifies it. The owner must confirm or amend this
> catalog at design approval; patterns are the design's unit of acceptance, so adding or removing one
> changes `ACCEPTANCE-MATRIX.json`.

## The engine thesis

One engine, seven orthogonal axes. A pattern is a **configuration**, never a code path.

| Axis | What it decides | P0 representation |
| --- | --- | --- |
| **T — Targeting** | which lines/carts the promotion is even considered for | scope set: tenant/market/channel/currency + target selectors (offer, variant, category, brand, seller, customer, organization) |
| **C — Eligibility** | whether the targeted context passes | typed boolean tree: `All`/`Any`/`Not` over typed leaf predicates |
| **R — Rewards** | what the customer gets, 1..n per promotion | typed reward set: line discount, cart discount, fixed target price, quantity benefit, gift line, shipping benefit, deferred credit, points |
| **S — Stacking** | how rewards of different promotions combine | explicit policy set + deterministic conflict resolution, versioned with the promotion |
| **F — Funding** | who pays for the benefit | funding split: platform / seller / shared ratio / partner, per reward |
| **L — Limits** | budget, quota, usage caps | budget ledger + redemption counters, each with its own scope key |
| **X — Execution** | when and how it is claimed | claim policy (auto / code), reservation policy, idempotency key, re-evaluation rule |

Two invariants hold for all 35 patterns:

1. **No pattern may be implemented as special-case code.** If a pattern cannot be expressed as a
   configuration of T/C/R/S/F/L/X, the engine model is wrong and the design must change.
2. **Evaluation is deterministic and explainable.** Same inputs + same promotion version ⇒ same
   reward set and same funding allocation, with per-reward evidence of the condition that fired.

## Catalog

Column meanings: `ID` is the stable acceptance prefix (`P0-01` ⇒ cases `P0-01-AC01…`).
`Src` traces the pattern to `docs/architecture/22-promotion-discount.md` section (§), the foundation
task `TB-P03-T009` (`T009`), or live source. `Axes` lists which axes carry the config for that
pattern; unlisted axes take their default.

| ID | Pattern (EN) | الگو (FA) | Src | Axes exercised |
| --- | --- | --- | --- | --- |
| P0-01 | Percentage off a single offer | درصد تخفیف روی یک پیشنهاد | §C, §R, source `PromotionDiscountKind.PercentageOff` | T(offer) C R(+cap) S |
| P0-02 | Percentage off a category | درصد تخفیف روی یک دسته | §C, §L, §R, `PromotionEligibilityFacts.CategoryId` | T(category) C R S |
| P0-03 | Percentage off a brand | درصد تخفیف روی یک برند | §C, §R | T(brand) C R S |
| P0-04 | Seller-funded seller-scope percentage | درصد تخفیف تأمین‌شده توسط فروشنده | §C, §Q, §R (`Seller-scoped promotion cannot apply to another seller's Offer`) | T(seller) C R S F(seller 100%) |
| P0-05 | Fixed amount off a line | تخفیف مبلغ ثابت روی خط | §C, §P, source `PromotionDiscountKind.FixedAmountOff` | T C R(fixed, currency-bound) S |
| P0-06 | Fixed amount off a cart subtotal | تخفیف مبلغ ثابت روی سبد | §C, §X, §P | T(cart) C(subtotal≥) R(cart) S |
| P0-07 | Capped percentage (max discount ceiling) | درصد تخفیف سقف‌دار | §P (`max benefit`, `max order discount`) | T C R(cap) S |
| P0-08 | Fixed target price ("price becomes X") | قیمت هدف ثابت | §C (`fixed target price`), §G (must not rewrite Pricing) | T C R(target price) S |
| P0-09 | Quantity break discount (buy N at rate) | تخفیف پله‌ای تعدادی | §C (`quantity discount`), §U (distinct from Pricing quantity price) | T C(quantity≥) R(tier) L S |
| P0-10 | Spend-range tiered discount | تخفیف پله‌ای مبلغ خرید | §C (`quantity discount` generalised), §P, `T009 Tiered` seam | T C(subtotal range) R(tier) S |
| P0-11 | Nth-item / cheapest-item discount | تخفیف آیتم نهم / ارزان‌ترین آیتم | §C, §P (`max quantity`) | T C(line-count) R(selection-based) S |
| P0-12 | Buy X get Y free (same product) | خرید X دریافت Y رایگان (همان کالا) | §C (`buy X get Y`), `T009 BuyXGetY` seam | T C(quantity≥X) R(gift line or 100% award) L S |
| P0-13 | Buy X get Y discounted (different product) | خرید X دریافت Y با تخفیف (کالای دیگر) | §C, `T009 BuyXGetY` seam | T C R(award on other variant) S |
| P0-14 | Bundle fixed price (set-of for one price) | بسته با قیمت ثابت | §C (`bundle benefit`) | T(set) C(all-of present) R(bundle price) S |
| P0-15 | Mix-and-match bundle (choose N of a set) | بسته ترکیبی (انتخاب N از مجموعه) | §C (`bundle benefit`), §P (`max quantity`) | T(set) C(count≥N) R(bundle price) S |
| P0-16 | Free shipping above cart threshold | ارسال رایگان بالای سقف سبد | §V, §L, `T009 FreeShipping` seam | T C(subtotal≥) R(shipping 100%) F S |
| P0-17 | Free shipping scoped to category/seller | ارسال رایگان محدود به دسته/فروشنده | §V, §R | T(scope) C R(shipping 100%) F S |
| P0-18 | Shipping discount (percentage or fixed) | تخفیف هزینه ارسال | §V (`shipping discount`, `Do not mutate carrier raw rate`) | T C R(shipping partial) F S |
| P0-19 | Free-shipping coupon | کوپن ارسال رایگان | §J, §V | T C(code required) R(shipping 100%) L X(coupon) |
| P0-20 | Single-use coupon code (percentage) | کوپن یک‌بارمصرف درصدی | §J, §K, §AC | T C(code) R L(total=1) X(coupon) |
| P0-21 | Multi-use coupon with total redemption cap | کوپن چندمصرف با سقف کل | §AC (`total redemption limit`), §AD | T C(code) R L(total=N) X(coupon, concurrency) |
| P0-22 | Per-customer usage-limited coupon | کوپن با سقف مصرف هر مشتری | §AC (`per customer`) | T C(code) R L(per-customer=N) X(coupon, concurrency) |
| P0-23 | First-purchase coupon (customer history) | کوپن خرید اول | §D (`First purchase / segment future`), §AC | T C(history=0 orders via contract) R L(per-customer=1) X(coupon) |
| P0-24 | Stackable coupon + automatic promotion | کوپن قابل‌جمع با پروموشن خودکار | §N (`coupon + automatic compatibility`), §S | T C(code) R S(explicit combination) L X |
| P0-25 | Gift-with-purchase above threshold | هدیه خرید بالای سقف | §C (`gift item future`), §BC gifts | T C(subtotal≥) R(gift line, inventory contract) F L |
| P0-26 | Wallet credit / gift card reward | اعتبار کیف پول / کارت هدیه | §C (`wallet credit` excluded from first lock), §BF DEFERRED | T C R(deferred credit) F L X(post-order) |
| P0-27 | Loyalty member tier price / points multiplier | قیمت عضویت باشگاه / ضریب امتیاز | §C, §D (`segment future`), §BF DEFERRED | T C(member tier) R(tier price or points) L |
| P0-28 | Referral reward (referrer + referee) | پاداش معرفی | §C, §BF DEFERRED (`referral`) | T C(referral claim) R(two recipients) F L X(code) |
| P0-29 | Seller/platform co-funded campaign | کمپین مشارکتی فروشنده و پلتفرم | §Q (`Shared`), §R | T C R S F(split ratio) L |
| P0-30 | Platform-funded cross-seller campaign | کمپین پلتفرمی چندفروشنده | §Q (`Platform`), §R | T(multi-seller) C R S F(platform 100%) L |
| P0-31 | Exclusive best-of competition among seller promos | رقابت انحصاری بهترین تخفیف | §N, §O (`best-of`, fail-closed) | T C R S(exclusive best-of) |
| P0-32 | Budget/quota-capped campaign with concurrency-safe redemption | کمپین بودجه‌دار با مصرف هم‌زمان‌ایمن | §P (`campaign budget`), §AT, §AC, §AD | T C R S F L(budget+quota) X(reservation) |
| P0-33 | Scheduled flash campaign (auto activate/expire) | کمپین زمان‌دار خودکار | §L, §AE, §AF | T C(time window) R S L X(auto) |
| P0-34 | B2B organization/contract-targeted promotion | پروموشن سازمانی/قراردادی B2B | §D (`Organization`, `Contract`), §T | T(org) C(contract exclusion) R S F L |
| P0-35 | Payment-method conditional promotion | پروموشن مشروط به روش پرداخت | §D (`Payment method where business policy permits`), §W (policy gate) | T C(payment method) R S F |

## Coverage check against the architecture's own test list (§BE)

Every item in §BE maps to at least one pattern: automatic promotion → P0-01/02/33; coupon → P0-19…P0-24;
stacking → P0-24/31; exclusive → P0-31; seller-scoped → P0-04/17; platform-funded → P0-29/30;
multi-currency → cross-cutting, asserted in every `-AC` money case; quantity threshold → P0-09/12/15;
cart threshold → P0-06/16/25; usage-limit race → P0-21/22/32; expiration at checkout → P0-33;
coupon normalization → P0-19…P0-24; tenant isolation → cross-cutting; B2B target → P0-34;
shipping discount → P0-16/17/18; order snapshot → cross-cutting; partial refund allocation →
cross-cutting; Admin simulation → UX preview; RTL/mobile promotion UX → UX preview.

## Acceptance-case obligation

Each pattern must carry, at minimum, one case in each of five families, giving a floor of
**35 × 5 = 175** cases in `ACCEPTANCE-MATRIX.json`:

| Family | Suffix | Obligation |
| --- | --- | --- |
| Positive | `-AC01` | reward applies, exact money, exact evidence |
| Negative | `-AC02` | one eligibility dimension fails ⇒ no reward, stated rejection reason |
| Boundary | `-AC03` | threshold/limit/rounding edge (≥ vs >, cap, min/max, currency precision) |
| Concurrency | `-AC04` | two simultaneous claims respect the limit exactly once |
| Financial reconciliation | `-AC05` | funding split sums to the customer benefit, Σ line allocations = order total, refund allocation matches snapshot |

Every case states an **independent oracle** — a value computed outside the engine under test
(expected money derived from the fixture, a DB count read directly, a settlement sum computed by a
separate query). An assertion that only compares the engine to itself is not an oracle.

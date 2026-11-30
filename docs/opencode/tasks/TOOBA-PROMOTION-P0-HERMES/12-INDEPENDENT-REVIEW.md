# 12 — Independent architecture review

Reviewer: `backend-architect` (engineering division), independent reviewer. I authored none of these
documents. Review performed read-only against
`D:\Users\User\source\repos\SarvNewVer-opencode-iso-002` on 2026-11-30, 11:16–11:35 +0330.

Method: every document in the package was read in full except `05A` (read structurally plus targeted
reads), `03`/`04` (read structurally plus spot checks). Source claims were checked by reading the
cited files, not by trusting the citation. Machine checks on `ACCEPTANCE-MATRIX.json` and
`REQUIREMENTS.json` were executed with `python`. No build, no test, no migration, no database, no
`openspec` invocation. `git status`, `git log` and `git show` were used freely.

Two things changed under me during the review and are part of the record:

1. `HEAD` moved from `4d020cbfb` to **`7f9cb3d0b`** (`design(promotion): supplementary P0 engine
   design package, with catalog-divergence reconciliation`, 2026-11-30 11:14:28), which is 1 commit
   ahead and **3 behind** `origin/opencode/iso-agents-002` (`git rev-list --left-right --count
   HEAD...origin/opencode/iso-agents-002` → `1	3`). That commit is the package itself, plus a 17-line
   edit to `docs/architecture/TOOBA-ARCHITECT-AGENT-ROUTING.md`.
2. `13-RECONCILIATION-WITH-OWNER-TARGET.md` appeared with that commit and is now the most important
   document in the package, because it concedes the central defect this review independently found.
3. `09-DECISION-CLOSURE-REGISTER.md` was edited during the review window: the version I first read
   still asserted F1 ("three recovery documents do not exist") and F2 as live findings; the committed
   version strikes both (`09:42-43`) and rewrites rows 12 and 14 (`09:31-33`). I reviewed the final
   committed text and note the change because it means the package was still moving while it was
   being reviewed — a state in which "the package is complete" cannot be asserted by anyone.

The authoritative owner target exists on the remote at `e97a5a883` and was **not** in the worktree
when the campaign ran: `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` (70 lines, `P01`–`P35`),
`docs/opencode/DISCOUNT-ENGINE-SOURCE-AUDIT.md`, `DISCOUNT-ENGINE-PLAN.md`, `DISCOUNT-ENGINE-DISCOVERY.md`,
and an amended `22-promotion-discount.md` (790 lines on origin vs **786** in the worktree). The design
was built against the 786-line `22`, which does not contain the appended
"Owner-requested composable target — 2026-11-30" section.

---

## 0. Verdict in one paragraph

This is a genuinely good piece of engineering writing wrapped around the wrong target. The
allocation mathematics, the claim lifecycle, the tri-state condition semantics, the concurrency
protocol and most of the security review are real, source-grounded and reusable. The acceptance
spine, however, is built on a catalog the campaign invented while three commits behind, and that
catalog is not a re-labelling of the owner's `P01`–`P35` — it is a different decomposition, with five
owner patterns having no representation at all and two reward shapes the kernel cannot express. The
package's own newest document says exactly this (`13:110-116`). **Verdict: NOT_READY** — not as an
issued P0 design package, and not as an acceptance matrix. It is usable, with substantial rework, as
supplementary engineering content ("partially salvageable" detail in §V).

---

## 1. Internal consistency

Cross-checked: `02B` ↔ `05`/`05A` ↔ `06` ↔ `07` ↔ `08` ↔ `09` ↔ `TASK.md` ↔ `REQUIREMENTS.json` ↔
`ACCEPTANCE-MATRIX.json` ↔ `13`.

### 1.1 The acceptance spine contradicts the owner target (BLK-01)

`02:3-8` states the catalog is "CONSTRUCTED, NOT RECOVERED" and needs owner confirmation.
`01:22-52` now records that this premise was false and that the owner catalog exists as `P01`–`P35`.
`13:4-5` supersedes `02` as the acceptance spine and `13:102-104` declares `TASK.md`,
`REQUIREMENTS.json` and `ACCEPTANCE-MATRIX.json` invalid until regenerated.

Consequence that no document states: `TASK.md:19-24` and `TASK.md:231-233` declare the task/JSONs
**immutable once issued**. They were issued, then committed (`7f9cb3d0b` touches all three), and are
now known-invalid. There is no versioned reissue, no withdrawal marker inside the JSON files
(`ACCEPTANCE-MATRIX.json` `"status"` field still reads as an issued matrix; every case is
`not-implemented`, which is honest, but the id space is the invalid part). The package therefore sits
in the state `TASK.md:232` calls a contract breach: an issued artifact known to be wrong and not
superseded by a new issue.

### 1.2 The kernel's benefit model is not the owner's (BLK-02)

`02B:59-77` declares **14** reward variants. The owner target declares **9** benefits
(`COMPOSABLE-PROMOTION-ENGINE.md` §2): PercentageOff, FixedAmountOff, SetPrice, GiftProduct,
GiftBundle, GiftChoice, ShippingDiscount, Cashback, LoyaltyPoints.

| Kernel variant (`02B:63-76`) | Owner benefit | Assessment |
| --- | --- | --- |
| LinePercentageOff / CartPercentageOff | PercentageOff | one benefit + selector; the kernel splits by scope |
| LineFixedAmountOff / CartFixedAmountOff | FixedAmountOff | same |
| LineTargetPrice | SetPrice | ok, except bundle SetPrice (P14) is a second type here |
| GiftLine | GiftProduct | ok |
| ShippingDiscount | ShippingDiscount | ok |
| DeferredCredit | Cashback | ok |
| LoyaltyPoints | LoyaltyPoints | ok |
| **QuantityTier, SpendTier** | — | owner models tiers as `TierSchedule` on a rule, not as benefits |
| **NthItemDiscount** | — | owner models P15/P16 as selector + benefit |
| **BundlePrice** | — | owner models P14 as SetPrice + bundle target allocation |
| **ReferralReward** | — | owner models P34 as eligibility + an ordinary benefit |
| **(none)** | **GiftBundle (P10)** | missing |
| **(none)** | **GiftChoice (P11)** | missing |
| **(none)** | **marginal tier (P07)** | missing entirely — see §2 |

So the kernel needs a structural change, not a rename: five of its fourteen "variants" are
configuration in the owner model, two owner benefits do not exist, and `TierSchedule`'s
all-units-vs-marginal distinction has no representation anywhere (`05A:580-633` has one tier table
with a single `min_quantity`/`min_subtotal` threshold and no band semantics; `07:596-613`
implements "highest tier wins" = all-units only).

### 1.3 No campaign → multi-rule composition (BLK-03)

Owner §2: "Campaign اقتصادی می‌تواند چند Rule داشته باشد" (an economic campaign may have several
rules), with `CommercialCampaign` carrying owner/domain, purpose, budget, approval and membership.
The kernel's aggregate map (`02B:19-29`) is `PromotionDefinition → PromotionVersion → rewards`, i.e.
one rule per promotion, and `05:99-123` repeats it. A "campaign" that needs three rules with separate
funding and separate limits cannot be authored. `P35` (ترکیبی) and `P22` (مشارکتی) both lean on it,
and `05:590-619`'s `campaign_budgets` is a pool with no campaign parent to attach to.

### 1.4 Funding authorization is required by the kernel and impossible in the schema (BLK-04)

`02B:112-126` mandates four rules, two of them explicitly "schema + authorization":

> "A budget pool carries an explicit owner (`platform`, or a specific seller party) and can only be
> attached by an actor holding that pool's authority | schema + authorization" (`02B:121`)

`05A:879-931` (`campaign_budgets`) has no owner column — I grepped the whole file for `owner` and it
appears **nowhere**; `05A:634-701` (`coupons`) has `seller_party_id`, so the omission is specific, not
stylistic. `05:590-619` describes the budget aggregate without an owner. `06:166-171`
(`IPromotionVersionAdminContract`: "publish version") has no actor, no `IAuthorizationGuard`, no
caller identity. There is therefore nothing to authorize *against* and nothing to authorize *with*.
This is the single largest internal contradiction in the package: the kernel closes SEC-01 on paper,
the schema cannot represent the closure, and the contract cannot execute it.

### 1.5 Decision status contradicts itself between 08 and 09 (MAJ-03)

`09:14-15` marks §BF item 2 "Combinability / conflict-resolution strategy" as **CLOSED BY DESIGN**.
`08` devotes its whole first table to combinability and marks **six** of those rows `OWNER-POLICY`
(`08:50-55`: `POL-T01.6`…`.11`). Worse, `POL-T01.6` says a coupon applies **last, regardless of
either promotion's priority** (`08:50`), while `07:769` and `07:819` fix application order as
`(priority desc, promotion id asc)`. Both cannot be true.

`08:9-11` then claims precedence over the spec ("the table wins — it is the commercial record"),
while `TASK.md:24-33` defines the precedence chain and `08` is not in it (the chain is
`22` → `02B` → delivery method → quality gates → `TASK.md`/JSONs). A document that is not in the
chain cannot declare itself the winner over a document that is.

### 1.6 09 closes as engineering what the architecture leaves as product policy (MAJ-04)

`22:768` lists under DEFERRED: "Gift item / wallet / referral as Promotion benefits
(`TEMPLATE_PRESENT / PRODUCT_DECISION_PENDING`)". `09:14` closes "Exact first-release benefit-type
subset" as **CLOSED BY DESIGN** with 14 variants that include gift, wallet credit and referral.
`09:26` then says "adding one is additive" — but the architecture says whether they exist at all is
not engineering's call.

### 1.7 A normative pseudo-code step reads a column that does not exist (MAJ-02)

`07:1237`: `if c.reserved_count + c.committed_count + 1 > c.limit:` — `promotion_usage_counters`
(`05A:850-869`) has `reserved_count`, `committed_count`, `updated_at` and nothing else. `05:583-585`
says so explicitly: "The *limit* is not stored here — it lives on the version". `07:1161-1165`
correctly places the limit on `promotion_versions.max_total_redemptions`. The reserve protocol — the
one part of the design that must be implemented exactly — is specified against a phantom column.

### 1.8 The `Priority` stacking policy has no semantics (MAJ-01)

`02B:84-88` declares `Stackable | Exclusive | BestOf | GroupExclusive | Priority`. In
`07-ENGINE-SPEC.md` the token `Priority` occurs twice: at `07:750` (the enum list) and `07:880` (a
table column). The algorithm (`07:762-822`) branches on Exclusive, GroupExclusive, BestOf and the
default; a candidate whose policy is `Priority` falls through to `survivors += members` (2d), i.e. it
behaves exactly like `Stackable` — the flavour of "priority" it was supposed to add is expressed only
through the integer `priority` column, which every promotion has anyway. `08:41` and `08:35` then use
"Priority" as a matrix column with cells `A`/`W`, which the spec cannot produce.

Related: in branch 2a (`07:780-795`) members whose policy is `BestOf` or `Priority` are neither
applied (`survivors += …Stackable` only) nor recorded in `Ranked` (only contenders are). The output
contract at `07:763-765` promises `Ranked = every candidate with a rank or an elimination reason`.
It is not delivered.

### 1.9 08 and 07 disagree on whether a stackable coupon survives an exclusive (MAJ-05)

`08:37` (`POL-T01.1`, coupon Stackable × auto Exclusive) says `W (auto wins)`. `07:794` says
`survivors += members where m.policy == Stackable` — the stackable **rides along** and applies. One
of the two is the design; neither document says which.

### 1.10 The cart-scope quantifier is undefined (MAJ-06)

`07:374`: "A leaf is `(family, fact, comparison, operand…)` compared against **one** observed
value". Line facts (`target.offer/variant/category/brand/seller`) are per-line, but the tree is
evaluated once per candidate (`07:154`, S3 input is the candidate set, not the line set). Nothing
states whether a `target.category` leaf inside a cart-scope condition means "the line being examined",
"some line", or "all lines". P0-17 (free shipping scoped to category, `02:56`) and owner P13
(خرید ترکیبی: distinct qualifying groups, `COMPOSABLE` §4) both depend on an existential over lines,
and `07` never defines one. `07:397` even says a missing category on a line is `FALSE` — which
presumes a line-scope evaluation, contradicting the cart-scope reward set.

### 1.11 Acceptance cases assert capabilities the design does not have

- **P0-34-AC02** requires "machine code `EligibilityFailed.Contract` (contract exclusion present)"
  and a condition on a contract exclusion. `05A:299-313` closes the fact set at nine families and the
  `party` family has `customer, organization, customer_segment, membership_tier` only — no contract
  fact. `06:210-219` has no `EligibilityFailed.Contract` code. The case cannot be built. (MAJ-07)
- **P0-28-AC05** asserts the referrer's 50 000 is "funded separately and recorded against the
  referral, not the order". There is no referral-credit table and `05:477-491` stores funding only at
  reward/tier level with `ck_promotion_redemption_rewards_funding_sum` forcing
  `platform+seller+partner = benefit` per redemption reward (`05A:807-848`). "Recorded against the
  referral" has no column. (MAJ-08 with 5.x)

### 1.12 Per-line funding is asserted by a case and refused by the schema

`07:1144` requires `-AC05` to assert "no seller cell on a foreign line". `05:487-491` explicitly does
**not** store per-line attribution ("the accepted per-line allocation belongs to the Order snapshot …
duplicating it would create a second truth"). So the reconciliation case must query a table that the
schema doc says must not exist, in another module this campaign does not own. Either the case or the
schema is wrong. (MAJ-08)

### 1.13 Naming and type drift across 02B/06/07

- Money: `02B:98` `Money { decimal Amount, string Currency }`; `06:60-62`
  `PromotionMoney(decimal Amount, string CurrencyCode)`; every record in `06:39-49` then uses the bare
  `Money`. Three names for one type in the document that defines the wire contract. (MIN-01)
- Gift facts: `02B:154` `IInventoryReservationFacts`; `06:138` `IGiftAvailabilityProbe`. (MIN-02)
- Admin contracts: `02B:152` `IPromotionAdminContract.*`; `06:166-171` four separate contracts.
  (MIN-02)
- Undeclared contract types: `AppliedPromotion`, `RejectedPromotion`, `GrantedGiftLine`,
  `BeneficiaryAllocation`, `PromotionEvaluationEvidence`, `EvaluationMode`, `PromotionShippingFacts`
  (`06:42-49`), `PromotionClaim`, `PromotionClaimRequest` (`06:85-87`), `ClaimRejected` (`06:98`).
  None is defined anywhere in the package. (MIN-03)
- `GiftCandidates`/`GiftCandidateLine`: `07:712-717` says the spec "creates" this additive member
  because `PromotionEvaluationLine` cannot carry a gift price; `06:22-35` does not contain it. The
  engine's gift benefit therefore depends on a request member the contract does not declare — and on
  a **caller-supplied price** (`07:633`), i.e. the value booked as a gift benefit is chosen by the
  caller. (MIN-04)
- Idempotency scope: `06:96` "unique per tenant"; `05:766-768` and `05A:768` unique on
  `(promotion_version_id, idempotency_key)`. Defended at `05:768` as equivalent under per-DB tenancy,
  but the contract text a caller reads still says something else. (MIN-14)

### 1.14 Four smaller rule defects

- **MIN-06** — `07:511-516` "Twelve variants reduce what the customer pays" counts `ReferralReward`
  as cart-reducing, while `07:699` says the referrer half is post-order and "**never**
  cart-reducing". With both halves post-order the variant is excluded from `benefitOf` and
  `07:820-821` filters it out of `Ordered` entirely, so a referral-only campaign would never report
  as applied.
- **MIN-11** — `08:75` (`POL-T02.11`): "Maximum number of simultaneously applied promotions on one
  cart: 5 for P0 … **refused at publish** beyond that; a 6th candidate is `StackDepthExceeded`."
  Publish cannot count the candidates of a cart it has never seen; the rule is a runtime refusal
  written as a publish validation.
- **MIN-13** — `08:227` (`POL-T09.2`) requires a per-version `payment_method_promotion_allowed`
  flag and a `legal_reference` string on the published version. Neither column exists in
  `05A:109-142`, so the gate the table describes is not storable.
- **MIN-16** — `TASK.md:47` documents the preview in `10-UX-DESIGN.md`; `TASK.md:213` reserves `10`
  for `10-DESIGN-REVIEW.md` and `TASK.md:210` for `07-UX-DESIGN-PREVIEW.md`. Three mappings for two
  delivered files.

### 1.15 Cross-reference defects

- `07:44-47` ("Citation note") claims `09` cites this file "by the task-order column, not by the
  section numbers printed here" and gives `09`'s `07 §3` as "this file's §4". `09` cites `07 §4`,
  `§5`, `§6`, `§8`, `§9` (rows 1, 2, 4, 8, 9), which are the real section numbers and titles. The
  note invents a discrepancy that does not exist. (MIN-05)
- `09:37` cites "`02B` §C5" for shipping composition. `02B` has no lettered sections and no §C5.
  (MIN-12)
- `TASK.md:33` cites "`03-ARCHITECT-AUDIT.md` §6"; the file is `03-ARCHITECTURE-AUDIT.md`.
- `TASK.md:210-213` lists four deliverables as **NOT present** with names that do not exist
  (`07-UX-DESIGN-PREVIEW.md`, `08 = .../composable-promotion-engine-p0/`, `10-DESIGN-REVIEW.md`),
  while `09-DECISION-CLOSURE-REGISTER.md` is delivered, `10` is `10-UX-DESIGN.md`, and the OpenSpec
  directory is `promotion-composable-engine-p0`. (MAJ-18)

### 1.16 TASK.md contradicts itself on scope (MAJ-17, scope half)

`TASK.md:47-48` puts the UX preview at `src/frontend/...` and the OpenSpec change at
`openspec/changes/...` **in scope**. `TASK.md:56-57` puts "Any change under `src/**`, `openspec/**`"
**out of scope**, in the same section, eleven lines later, with no exception clause. Both cannot be
satisfied; the campaign satisfied the first and thereby breached the second.

### 1.17 The owner's commit identity is missing from the contract (MAJ-20)

`COMPOSABLE-PROMOTION-ENGINE.md` §5 requires the output to carry an "evaluation ID/hash" and requires
commit to "accept an exact intent fingerprint and expected revision; same key same intent replay, same
key changed intent conflict". `06:42-49` (`PromotionEvaluationResult`) has no evaluation id and no
fingerprint; `06:85-90` (`ReserveAsync(PromotionClaimRequest)`) has no fingerprint and no expected
revision; `07:1261-1262` says the fingerprint is "recomputable from the stored rows, so **no schema
change is required today**" and marks a `request_fingerprint` column as a "recommended follow-up".
The engine therefore cannot distinguish "same key, same intent" from "same key, different intent"
without a join that the contract does not expose — which is exactly SEC-04(a) — and the owner's
revision-guard requirement has no representation at all.

---

## 2. Pattern expressibility

Test: can the pattern be produced as data in the tables of `05`/`05A`, using only types declared in
`02B`, with the semantics `07` gives them? Twelve patterns sampled across families.

| # | Pattern | Configuration, using only declared types | Verdict |
| --- | --- | --- | --- |
| 1 | **P0-25** gift above threshold (gift) | `GiftLine{triggerQty, giftVariant, giftQty, inventoryPolicy}` + `money.cart_subtotal >=` (`07:627-638`); `05A:413-528` gift columns + `promotion_reward_targets` | **Config yes, money no.** The granted value is `giftUnitPrice × giftQty` with the price supplied by the caller (`07:633`). The engine cannot derive the benefit from its own data, so funding, `ck_…_funding_sum` and P0-25-AC05 all inherit a caller-chosen number. |
| 2 | **P0-14** bundle fixed price | `BundlePrice{completeness: AllOf}` + `role='bundle_member'` rows with `required_quantity` (`05:1033`, `05A:529-578`) | **Yes** |
| 3 | **P0-15** mix-and-match | `BundlePrice{ChooseN(n)}, bundle_choose_n` + member rows (`07:640-651`) | **Yes** |
| 4 | **P0-29** co-funded | `FundingSplit{0.5,0.5,0}` on the reward; `numeric(9,8)` × 3 with `CHECK sum = 1` (`05A:483`) | **Yes mechanically**; the legality of who may declare it is BLK-04 |
| 5 | **P0-10** spend tier (tiered) | `SpendTier{tiers[(minSubtotal, %|fixed)]}` + `promotion_reward_tiers` (`05:1029`) | **Yes, all-units only.** No marginal form exists (§2.1). |
| 6 | **P0-21** multi-use coupon cap (concurrency) | `Coupon.max_redemptions` + `usage_counters('coupon', id)`; reserve/commit/release (`07:1159-1165`) | **Yes** (subject to MAJ-02 in the protocol pseudo-code) |
| 7 | **P0-32** budget + quota, race-safe | `campaign_budgets` + `ck_campaign_budgets_not_oversubscribed` + lock order (`05:590-619`, `05:633-733`) | **Yes** |
| 8 | **P0-28** referral (referral) | `ReferralReward` → two `referral_reward` rows with `recipient_role ∈ {referrer, referee}` (`05:463`) | **Config yes, ledger no.** `07:699` makes the referrer half post-order; `05:477-491` has one funding ledger per redemption; matrix case P0-28-AC05 asserts a second liability with no storage. |
| 9 | **P0-34** B2B organization | `party.organization` predicate + `target.seller` (`05:1053`) | **Partial.** Organization targeting works; the "contract exclusion" the catalog marks as the pattern's condition does not exist as a leaf or an error code (MAJ-07). |
| 10 | **P0-16/17/18** shipping | `ShippingDiscount{% | amount | Free, targetMethods}` (`07:653-665`) | **P0-16 yes; P0-17 no (undefined).** "Free shipping scoped to category" needs an existential over cart lines (MAJ-06). P0-18 yes. |
| 11 | **P0-13** buy X get Y *discounted* | `GiftLine` with a different `gift_variant_id` (`05:1032`) | **No.** `GiftLine` is free-only: `giftValue = giftUnitPrice × giftQty` with no rate (`07:633`). `LinePercentageOff` on variant Y discounts **every** Y line in the cart, not the awarded one. `05:1032` claims this pattern is covered; it is not. |
| 12 | **P0-31** exclusive best-of | `StackingPolicy=BestOf` + `stacking_group_code` (`05:1050`); `best_of()` (`07:845-857`) | **Yes** (08:37 conflict aside) |
| 13 | **P0-33** scheduled flash | `time.*` predicates + limits (`05:1052`) | **Yes**, but candidate load filters `status='Active'` (`05:927`), so a `Scheduled` promotion (`05:200`) is invisible until something flips its status — a scheduler the design does not specify or test. (MIN-15) |
| 14 | **P0-12** buy X get Y free (same product) | `GiftLine{triggerQty}` + `money.quantity >=` (`05:1031`) | **Yes** |
| 15 | **P0-30** platform cross-seller | `target.seller` × n under `any` + `funding_platform_share = 1` (`05:1049`) | **Yes**, with `07:1127-1131` splitting a shared cart reward into per-seller grants; nothing in `05` records which seller a funding cell belongs to (SEC-13) |

### 2.1 Patterns that cannot be expressed at all

Against the **owner** target (the one that matters):

1. **P07 پلکانی تجمعی — marginal tier.** No type carries bands. `QuantityTier`/`SpendTier` are
   all-units ("highest tier with `quantity >= minQty`", `07:597`; "highest tier with
   `cartBase >= minSubtotal`", `07:609`). A marginal schedule ("first 10 at 5 %, next 10 at 10 %")
   cannot be encoded; `promotion_reward_tiers` (`05A:580-633`) has one benefit column per row and no
   per-band amount. This is an eighth axis, not a configuration.
2. **P10 پک هدیه — gift bundle.** No type. `BundlePrice` is a price, not a set of gifts.
3. **P11 انتخاب هدیه — gift choice.** No type. The customer choosing one of N gifts at claim time
   has no representation in `GiftLine` (single `gift_variant_id`) or in the claim model.
4. **P20 مشتری غیرفعال — inactive customer.** `CustomerHistoryFacts` (`06:109-113`) exposes
   `LifetimeOrderCount`, `LifetimeSpend`, `MembershipTierId`, `HasPriorUsageOf`. There is no
   last-purchase timestamp, and `05A:302-306`'s `history` fact set (`first_purchase`,
   `lifetime_order_count`, `lifetime_spend`, `prior_uses`) confirms it.
5. **P28 جغرافیایی — verified destination.** The `logistics` family is
   `shipping_method, shipping_zone` (`05A:309-310`). There is no destination/geography fact, and the
   owner target requires a *verified* destination fact (`COMPOSABLE` §3).
6. **P12 تکرارشونده — repetition.** `GiftLine` has a static `giftQty` (`02B:71`); there is no
   "repeat this benefit per N units" multiplier. "Buy 3, get 1 free, repeat" is expressible only as a
   fixed multiple.
7. **P13 خرید ترکیبی — distinct qualifying groups.** Requires the existential of MAJ-06; as
   specified, not expressible.

Against the **package's own** catalog, three fail: **P0-13** (partial gift discount, §2 row 11),
**P0-17** (category-scoped shipping, MAJ-06), **P0-34**'s contract half (MAJ-07). `05:1056-1058`
claims "Every row above is data in the tables of §5–§9 … none requires a new code path". For P0-13
and P0-34 that claim is false.

---

## 3. Architecture rule compliance

What I actually checked, and what I found.

| Rule | Check performed | Result |
| --- | --- | --- |
| No cross-module foreign key | `grep -n 'REFERENCES' 05A-schema-reference.sql \| grep -v 'promotion\.'` | **No output** — every FK is `promotion.* → promotion.*`. Compliant. |
| No foreign DbContext | `grep -rn 'using Tooba.Order.Domain\|Tooba.Pricing.Domain\|Tooba.Catalog.Domain'` over `Modules/Promotion` | **No hits.** Also `PromotionArchitectureGuardTests.cs:66-67` already assert absence of `OfferDbContext`/`PricingDbContext`. Compliant. |
| Contracts-only cross-module surface | `grep '<ProjectReference'` on the six Promotion `.csproj` | `Promotion.Infrastructure` references `Offer.Contracts`, `Pricing.Contracts`, `Inventory.Contracts` and nothing else external. Compliant. |
| No Promotion write-model intrusion into Pricing | reviewed `06` contract set + `04` §5 prohibition list | Every cross-module member is read-only or a claim; no write port into Pricing exists in the design. Compliant **as designed**; nothing to verify in code because nothing is implemented. |
| No second discount engine (incl. merchandising) | read `StorefrontComposer.cs:1087-1116`, `:1175-1206` | The merchandising amount is an **authored Pricing price** (`QualifierKind == "MerchandisingCampaign"`, `:1186-1204`), not a computed discount — no second engine. **But** `:1095-1098` resolves the competition between a promotion price and a campaign price with `Math.Min` in Catalog, and nothing in the package models that rule (MAJ-16). |
| Marketplace / SingleStore isolation | `05:62-96`, `XC-TENANT-04` in the matrix, `04:134-176` | Design is coherent (connection selection, no `tenant_id`). Residual: `03:234`'s point that `tenantId` is `_ =`-ignored in the directories means the guarantee is Host-only, which `11:316` records honestly. Compliant with a documented residual. |
| Order snapshot immutability | `CheckoutDirectory.Reservations.cs:286-292` | Confirmed: `promotion.Applied.FirstOrDefault()` × 4 — one promotion is snapshotted, the stack is dropped. Design requires the full `Applied[]` (`07:1357-1360`) but assigns it to no owner (`02B:9-11`); SEC-15 is real. |
| CQRS / MediatR discipline | `06` contract shapes + project refs | Endpoints are described as thin (`TASK.md` AB rules) and `06:3-5` enforces assembly boundaries. **Not fully verified**: I did not audit every handler for MediatR/`Result` usage, and no code was added to audit. |

### 3.1 MAJ-16 — the one real architecture gap in the merchandising path

`StorefrontComposer.cs:1090-1098`: `promotionalAmount = Math.Min(automaticPromotionalAmount,
campaignPromotionalAmount)` where both are **post-discount prices**, then
`:1104/:1110` shows that price to the customer. `07:1380-1381` describes this as "compares a
promotion benefit against a merchandising campaign benefit and shows the smaller one" — that is the
opposite of what the code does (smaller *price* = larger benefit). The design says the rule "must not
be moved into the engine" (`07:1383`), which is defensible, but then provides no rule for the
consequence: a listing may advertise the campaign price while checkout applies the promotion and
produces a **higher** payable, and `QuotedDiscountAmount` (`07:1361-1362`) compares discounts, not the
displayed price, so the drift gate does not fire. No acceptance case covers this. It is the only
place in the package where two price mechanisms compete and the design is silent.

---

## 4. Scope compliance

### 4.1 Exactly what exists

`git status --porcelain` now returns **64** entries, and **none of them is a package path**. The
package is committed, not untracked:

- `7f9cb3d0b` (2026-11-30 11:14:28) adds **40 files, 20 506 insertions**:
  `docs/architecture/TOOBA-ARCHITECT-AGENT-ROUTING.md` (+17),
  19 files under `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/` (00–11, 13, `TASK.md`, both JSONs),
  3 evidence files, 5 OpenSpec files, 14 design-preview files.
- Pre-existing / campaign-external noise, unchanged by the campaign: 63 untracked entries
  (`docs/ai/tasks/TB-SELLER-OFFER-…`, `docs/opencode/tasks/TB-296-…`, `TB-297-…`, `graphify-out/`,
  `iso-runs/`, `prompts-local/`, `measure-one.ps1`, `.graphifyignore`) plus one tracked modification
  `.opencode/opencode.json` (1 line), which `01:17` already recorded as pre-existing.

### 4.2 Where that breaches the declared scope

- **`src/**`** — 14 files under `src/frontend/app/admin/promotions/design-preview/`, including
  `preview-model.test.ts` (446 lines, a **test**, which `TASK.md:54-55` lists as out of scope:
  "Production code, tests, fixtures, …"). `TASK.md:56` forbids any change under `src/**` outright.
- **`openspec/**`** — 5 files. `TASK.md:56` forbids it and calls creation "a later design step, not
  this issue"; `TASK.md:48` requires it. (See §1.15.)
- **`docs/architecture/**`** — `TOOBA-ARCHITECT-AGENT-ROUTING.md` was edited to point future readers
  at `COMPOSABLE-PROMOTION-ENGINE.md` and at this campaign's own `13`. The text is sensible and ends
  "This pointer adds no new governance"; nevertheless it is a governance document the campaign was
  told not to touch, it is unreviewed by the owner, and it now contains a pointer to a package whose
  matrix the same commit declares invalid. (MAJ-17)
- **No production behaviour changed.** The commit contains zero `.cs` files, zero EF migrations, zero
  `DbContext`/DI edits, zero `.csproj` edits. In the strict sense "no production implementation" holds:
  the only executable additions are a Next.js route and a model test. That is the one scope rule the
  campaign genuinely did not break, and it should be said plainly.
- The commit message asserts "the branch is **0 commits ahead** and 3 commits behind origin". By
  construction it is **1 ahead / 3 behind** (`git rev-list --left-right --count`). The message was
  written pre-commit; it is still wrong where a reader will look. (NIT-02)

---

## 5. Security review quality

`11-SECURITY-REVIEW.md` is the strongest document in the package: 18 findings, each with asset,
attack path, "already mitigated?" clause and a proposed proof, plus a mitigation register (§3) and an
authorization model (§4). I spot-checked seven against source.

| Finding | My classification | Evidence I checked |
| --- | --- | --- |
| **SEC-01** seller authors platform-funded campaigns; budget pools have no owner | **REAL AND MATERIAL** (but with one overstated sentence) | Verified: `05A` contains no `owner` column anywhere; `campaign_budgets` (`05A:879-931`) has no `seller_party_id`; `06:166-171` has no actor on publish. Overstated: `11:110` says "Nothing in the design says who may set those three numbers" — `02B:112-126` now does say it. Fixing the sentence does not weaken the finding, because the schema and the contract cannot enforce what `02B` declares (BLK-04). |
| **SEC-02** seller scope is authorable predicate data | **REAL AND MATERIAL** | Verified: `05A:299-302` `target` facts are `offer, variant, category, brand, seller` — an ordinary column value; `05:221` admits "requires Catalog facts; cross-module join forbidden" i.e. no enforcement point; `02B` has no seller-ownership concept at all and `05A:109-142` no `scope_seller_party_id`. |
| **SEC-03** v1 maps the display path to `Authoritative` | **WRONG as written** (stale quotation) | `11:131` quotes `06:181-185` as "`Mode=Authoritative`, no shipping, no coupon aggregate". The current `06:194-206` says the opposite: "v1 maps to `EvaluationMode.Preview` unconditionally". The finding describes a defect that has been removed. See §5.2 for what remains. |
| **SEC-05** coupon enumeration, no entropy/rate limit | **REAL AND MATERIAL** | Verified: `Program.cs:168` registers only `AuthenticationRateLimitThrottleSeam` (no ASP.NET rate limiter); `StorefrontOrderEndpoints.cs:101-109` and `:195` take `couponCode` from the query string on a guest-reachable route (`ReadGuestSecret`, `:248-255`); `05A:634-701` constrains length and case only. |
| **SEC-07** backfill replaces coupon *binding* with *presence* | **REAL AND MATERIAL** | Verified: `05:875` backfills `predicate(trigger, coupon_present) = (coupon_code is not null)`; today's `IsEligible` compares the normalised code (`PromotionDefinition.cs:459-464`). The finding even names its own contradiction (the §11.1 step-5 shadow run would fail) and does not resolve it. |
| **SEC-10** authority is `tenant#view`; no promotion relation | **REAL AND MATERIAL** | Verified: `AuthorizationAdapters.cs:20-23` — `definition tenant { relation member; permission view = member }`. Combined with the stub guard (verified by the orchestrator) the write path has no check. |
| **SEC-14** closed operator set not representable | **REAL AND MATERIAL** | Verified: `05A:289-291` allows `in, not_in, between`; `05A:315-317` permits `in`/`not_in` for `target` while the only operand column is a scalar `value_uuid` (`05A:251-259`). A set cannot be stored. |
| **SEC-17** percentage heuristic `>1 ? /100 : value` | **REAL AND MATERIAL** | Verified: `PromotionMutationInput.cs:57-59` is exactly `input.DiscountValue > 1m ? input.DiscountValue / 100m : input.DiscountValue`; `1` therefore means 100 %. Severity LOW is right. |

### 5.1 The finding register has nowhere to be proved (BLK-05)

`11:25-30` states that every finding's proof is an `AC06` family ("a **new** family this review
requires") and, for SEC-08, a `P0-00-AC01` block. The matrix has **no** `AC06` and no `P0-00`:
family counts are `positive 35, negative 35, boundary 35, concurrency 35,
financial-reconciliation 35, cross-cutting 19`, and `caseIdPattern` admits only that shape. Every one
of the 18 findings therefore ends in a case id that does not exist and cannot exist without a new
issue — which `TASK.md:231-233` says requires a new versioned issue. The security review is honest
about needing the family; the package never created it. A finding without a case is a finding that
will silently not be implemented.

Independent check for the *content*: I searched all 194 cases for `SEC-`, `platform share`, `entropy`,
`authoriz`, `rate limit`, `enumeration`, `approval`, `clawback`. **Zero hits.** No acceptance case
covers funding authorization, coupon entropy, publish authorization, audit durability, or the
simulator oracle.

### 5.2 Do the two applied corrections actually close SEC-01 and SEC-03?

**SEC-01 — funding authorization at publish: does not close it.** Three independent gaps:

1. `02B:121` requires the pool to have an owner *in schema*. `05A:879-931` has no owner column and
   `05:590-619` does not mention one. There is nothing to compare the author's principal against.
2. `06:166-171` gives publish no principal: `IPromotionVersionAdminContract` exposes
   "get working version, publish version, list versions". No actor id, no
   `IAuthorizationGuard`, no permission constant. A publish-time rule with no subject is a comment.
3. There is no acceptance case (BLK-05), and `09` does not carry it as an owner decision, so it will
   not be caught at the approval gate either.

The addition in `02B:112-126` is the right *policy*. It is not an enforcement mechanism, and the
package's schema and contract sections were not updated to match it. SEC-01 remains open, and it is
the one finding where "design mitigates it" would be a materially false claim.

**SEC-03 — v1 maps to Preview only: closes the attack, opens a different hole (MAJ-12).** It does stop the
listing-page budget drain, and it is behaviourally invisible today because the ledger is a no-op
(`DeferredPromotionRedemptionLedger.cs:11-12`). But:

1. The **checkout** path also calls v1 (`CheckoutDirectory.Reservations.cs:225-241`), and v1 now maps
   to Preview **unconditionally** (`06:194-198`). Until checkout is migrated to v2, the only live
   path reserves nothing: total-redemption limits and budgets are not consumed at checkout at all.
   `06:200-203` handles this by declaring that authoritative claiming "is obtained during
   implementation" — i.e. the closure depends on a change that is out of this design's scope and has
   no owner, no case and no gate here.
2. Nothing *proves* the negative. SEC-03's own proof (`P0-01-AC06`: N card renders leave
   `reserved_count = 0`) does not exist, and no case asserts "the v1 adapter never claims". A future
   adapter that maps v1 to Authoritative would be a silent regression with a green matrix.
3. `06:205-206` calls any such adapter "a defect" — correct, and unenforced.

So SEC-03 is closed as an attack and replaced by an unowned enforcement gap, without evidence.
Net: the correction is real but insufficient, and SEC-03 as written should be rewritten, not marked
fixed.

### 5.3 Findings 11 does not have

Two defects I found that the security review missed, both worth carrying into the rework:

- **Caller-supplied gift price** (`07:633`, `07:712-717`): the gift benefit — and therefore the
  funding booked against it — is a number the *caller* provides. That is a smaller SEC-01: a caller
  can inflate a gift's value to inflate funded amounts. No finding, no case.
- **`05:1070` "Tier monotonicity … a hand-written SQL `INSERT` can create a semi-valid draft"** is
  recorded as accepted risk, but combined with `SEC-08` (published rows are writable by any
  connection) the draft/published boundary is the only thing protecting a live campaign's tiers.

---

## 6. Acceptance matrix quality

### 6.1 Machine checks I ran (not the package's own command)

```
cases 194 · unique ids 194 · distinct pattern_id 40
families: positive 35, negative 35, boundary 35, concurrency 35,
          financial-reconciliation 35, cross-cutting 19
P0-01..P0-35: exactly 5 each (175) · XC-MONEY 5, XC-TENANT 4, XC-LEGACY 4,
XC-SNAPSHOT 3, XC-ARCH 3 (19)
requirements 48, ids REQ-P0-001..048, unique
cases with no reqIds: none · requirements with no case: none · empty oracle: none
```

All of the headline numbers in `TASK.md:118-121` and `TASK.md:136-140` are **true**. `13:67`'s tally
of the mapping is not (see MAJ-13).

### 6.2 The coverage claim is tautological (MAJ-09)

`TASK.md:152-153` states the pre-issue check: "every requirement is served by at least one case
(`reqIds` on the case, **derived from `patterns` on the requirement**)". I verified this literally:
for **every one of the 194 cases**, `c.reqIds` equals exactly
`{r.id : c.pattern_id ∈ r.patterns}` — 194/194, no exceptions. The check therefore cannot fail and
proves nothing: REQ-P0-001 ("scope and target selectors are typed sets") is "served" by P0-01-AC01,
which tests 15 % of 1 200 000 IRR. Coverage was not authored; it was computed. An average of **9.2
reqIds per case** is the symptom.

### 6.3 Oracle independence

`TASK.md:143-147` and `02:99-101` require an oracle computed outside the engine. Structurally the
matrix honours it: no case compares against `PromotionEvaluationResult` without saying "never", and
every oracle names a read path (SQL, golden bytes, TRX, information_schema, fixture arithmetic).
But **53 of 194** oracles embed the `then` sentence verbatim inside the oracle text, e.g.
`P0-03-AC04` and `P0-31-AC04`:

> "…a third independent session performs a direct SQL read of the stored rows and counters (**the
> pre-publish claim selects B (250,000); the post-publish claim compares A, B, C on benefit and
> selects deterministically, never by database row order**)."

That is the expected outcome restated, not an independent computation. In `P0-31-AC04`'s case the
`then` itself has no expected winner — "selects deterministically" is not an assertion. 11 oracles
carry no external marker at all (`P0-28-AC05`, `XC-MONEY-02/03`, `XC-TENANT-04`, `XC-LEGACY-01..04`,
`XC-SNAPSHOT-01/03`), though on inspection most of those are method-statements rather than
restatements and are acceptable. (MAJ-10)

### 6.4 Are cases testable as written? Ten sampled

| Case | Testable? | Why |
| --- | --- | --- |
| P0-01-AC01 | **Yes** | concrete fixture, concrete arithmetic (1 200 000 × 0.1500 = 180 000), DB read-back named |
| P0-07-AC03 | **No, self-contradictory** | `given` says the line is 1 600 000 IRR; `when` computes on 1 200 000 / 1 200 004. Two different fixtures in one case. (MIN-08) |
| P0-15-AC01 | **Yes** | 850 000 − 700 000 = 150 000, member rows named |
| P0-21-AC04 | **Yes** | exact counter state (499/500), two sessions, third-session read |
| P0-25-AC03 | **Yes**, with the caller-price caveat | 180 000 gift value supplied by fixture, probe 1 vs 0 |
| P0-28-AC05 | **No** | asserts a second funding liability "recorded against the referral" with no table (MAJ-08) |
| P0-31-AC04 | **No** | no expected winner; oracle restates the `then` (MIN-09) |
| P0-34-AC02 | **No** | requires `EligibilityFailed.Contract`, a fact and a code that do not exist (MAJ-07) |
| XC-LEGACY-01 | **Yes** | golden files captured at `4d020cb`, raw byte diff — the best case in the matrix |
| XC-TENANT-04 | **Yes** | `information_schema` + source grep, both independent of runtime |
| XC-SNAPSHOT-01 | **Yes** | before/after byte comparison + SQL-derived refund allocation |

7 of 11 are solid. The failures cluster in the cases that encode the design's own gaps, which is
what one would expect: the matrix is honest about the pipeline and dishonest (by omission) about the
parts the design has not resolved.

### 6.5 Family semantics are nominal for most patterns (MIN-10)

`02:96` defines `-AC04` as "two simultaneous claims respect the limit exactly once" and `TASK.md:124`
repeats it. For a pattern with no limit — `P0-03` (brand percentage) — `P0-03-AC04` instead tests a
concurrent publish and version pinning. That is a useful test; it is not the family the contract
defines. 30 of the 35 `-AC04` cases are of this kind. Either the family definition or the cases must
change.

### 6.6 Which security findings and owner-policy decisions have cases? (MAJ-11)

| Item | Case? |
| --- | --- |
| SEC-01 funding authorization / publish authorization | **none** |
| SEC-02 seller scope | only indirectly (`P0-04`); no scope-mismatch case |
| SEC-05 coupon entropy / rate limit | **none** |
| SEC-08 published-version tamper / audit | **none** |
| SEC-10 permission separation | **none** |
| SEC-15 multi-promotion snapshot | partially (`P0-24-AC05`) |
| 09 row 3 B2B Pricing-vs-Promotion precedence | **none** (`P0-34` tests organization targeting, not precedence) |
| 09 row 5 coupon entropy (POL-T10) | **none** |
| 09 row 7 tax ordering (POL-T05) | **none** (tax appears only as the words "tax-exclusive") |
| 09 row 9 refund allocation (POL-T07) | `XC-SNAPSHOT-01` only |
| 09 row 10 payment-method gate (POL-T09) | `P0-35` (targets the happy path; not the gate-default-off path) |
| 09 row 11 shipping composition (POL-T06.11) | `P0-16/17/18` (not the funding-authority path) |

Seven owner decisions and five security findings have no case. `TASK.md:143` says every owner
decision "gates approval" — with no case, approval would rest on prose.

---

## 7. Honesty audit

Positives first, because they are real and rare: every document states `DESIGN_ONLY`; every case is
`not-implemented`; `TASK.md:133-140` says the matrix is not proof; `05:1062-1073`, `07:1705-1719` and
`TASK.md:190-199` each carry an explicit "what I could not verify" section; `01` publishes its own
error rather than deleting it. That is the behaviour of an honest author.

The failures are of three kinds.

**7.1 Claims the source disproves or the package disproves.**

- `02:84` maps "Admin simulation → UX preview" as §BE coverage; no case covers the simulator, and
  `06:169` defines a simulation contract with no authorization statement (SEC-09).
- `05:1056-1058` "Every row above is data in the tables … none requires a new code path". False for
  P0-13 and P0-34 (§2).
- `07:1380-1381` misdescribes `Math.Min` as comparing benefits (it compares prices).
- `07:44-47` invents a citation mismatch.
- `13:67` miscounts its own table (see MAJ-13).
- (MAJ-14) The correction was applied unevenly. `01:22-52` and `09:42-43` now record that the owner
  documents exist; `02:4` still says "No 35-pattern catalog exists in this repository or its git
  history" and `TASK.md:19-24` still says "No 35-pattern document exists in this repository or its git
  history". So the two documents a reader opens first still carry the false negative, while the two
  that correct it are the ones nobody is told to read first.

**7.2 Metrics that could not be known.**

- "23/23 checks passed" is true and reproducible (`evidence/playwright-preview-verify.cjs` is
  re-runnable) but the checks are self-authored and one of them, `templates:35-ids`, proves only that
  **35 ids exist** (`evidence/PLAYWRIGHT-VERIFICATION.md:17`) — they are `P0-01…P0-35`, the
  constructed catalog. The verification is real; the thing verified is the wrong artifact. (MAJ-15)
- `10:59` says `node --experimental-strip-types --test` gives "23/23"; the evidence file uses "23/23"
  for the Chromium suite. Two different suites, same number, no command transcript for the second.
  (MIN-17)
- `01:122-135` baseline counts (100 `.cs` files, 6 projects with a per-project split) are stated as
  "measured"; I did not re-derive them and no command is recorded. Unverified, not false.

**7.3 "Design complete" read as "verified".**

**MAJ-19.** The package nowhere says the design is verified — but the shape of the delivery implies it: a 194-case
matrix with `proofGrade: EXECUTED_TEST_WITH_INDEPENDENT_DB_ORACLE` on every case, a green Chromium
run, a passing `tsc`, an "OpenSpec validated in strict mode" in the commit message (`7f9cb3d0b`) and
no log for it in `evidence/` (`TASK.md:164` requires "command and log recorded"). `proofGrade` in
particular is a **forward-looking grade** being read by any consumer as a status. The matrix must
never be shown to the owner without the sentence "no case has run; nothing here is implemented".

---

## V. Validity against the owner target

The authoritative target is `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` on
`origin/opencode/iso-agents-002` (`e97a5a883`, 2026-11-30 09:23, before this campaign started):
`CommercialCampaign` + `PromotionRule` + immutable `RuleRevision`, separate `QualifyingSelector` /
`RewardSelector`, `TierSchedule` with all-units vs marginal, a 9-benefit set, bounded best-deal
search, 35 patterns `P01`–`P35` with Phase 1/2 assignment, and a P0 phase whose only output is
"design and lock contracts, STOP_FOR_DESIGN_APPROVAL".

### V.1 How badly the catalogs diverge

Mapping `P0-xx` → `Pxx`, taken from `13:32-65` and corrected where `13` is wrong:

| Class | Count | Which |
| --- | --- | --- |
| **Clean match** | **9** | P0-01→P01, P0-05→P02, P0-08→P03, P0-23→P17, P0-29→P22, P0-16→P24, P0-18→P25, P0-35→P30, P0-28→P34 |
| **Partial / misdescribed** | **12** | P0-09→P04+P05, P0-10→P06, P0-12→P08, P0-13→P09, P0-14/P0-15→P10/P14, P0-11→P15+P16, P0-27→P19+P33, P0-19…P0-24→P23, P0-33→P26+P27, P0-26→P32, P0-34→P31, P0-24/P0-29→P35 |
| **Owner pattern with no counterpart** | **10** | P05 (as a distinct all-units tier), P07 marginal, P11 gift choice, P12 repetition, P13 mixed purchase, P18 nth order, P20 inactive, P21 paid-net-spend, P28 geography, P29 channel |
| **Constructed pattern with no distinct owner pattern** | **8** | P0-02, P0-03, P0-04, P0-06, P0-07, P0-17, P0-30, P0-31 — these are selector × benefit or combinability, not patterns |

`13:67` says "about 12 clean matches, 13 partial, and 10 owner patterns with no counterpart". Its own
table contains 9 match rows and 12 partial rows. Three of its "missing" calls are also wrong:
**P05 is not missing** (P0-09's `QuantityTier` is exactly an all-units quantity tier, `07:596-597`);
**P18 is not missing** (`lifetime_order_count` exists, `06:110`); **P29 is not missing**
(`context.sales_channel`, `05A:303-304`). `13` is right about the important ones — P07, P10, P11,
P12, P20, P21, P28 — and wrong about three, which matters because a re-map would re-declare three
gaps as covered. (MAJ-13)

The **ID collision is the concrete hazard**. `P0-07` (constructed) = capped percentage.
`P07` (owner) = پلکانی تجمعی, marginal tier. `P16`, `P17`, `P18`, `P19`, `P20`, `P21`, `P23`, `P24`,
`P25`, `P26`, `P27`, `P28`, `P31`, `P32`, `P33`, `P34` all also mean something different in the two
schemes. A grep for "P07" in a later implementation issue resolves to the wrong pattern. Any re-map
must renumber, not prefix.

### V.2 The reward-variant question

The 14-variant kernel does **not** conflict with the 9-benefit set by sheer count; it conflicts in
kind. Five variants (`QuantityTier`, `SpendTier`, `NthItemDiscount`, `BundlePrice`, `ReferralReward`)
are not benefits in the owner model — they are `TierSchedule`, `RewardSelector` and eligibility
compositions. Two owner benefits (`GiftBundle`, `GiftChoice`) do not exist. Collapsing them is not
mechanical: `ReferralReward` is the package's only multi-recipient type and its removal changes
`AppliedPromotion.BeneficiaryAllocation` (`06:131-133`), `05:463`'s `recipient_role` column, and
`07:692-704`. The owner's 9 benefits with separate qualifying/reward selectors is the better model;
the kernel should be replaced, not adapted.

### V.3 What survives, what needs re-mapping, what is invalid

| Artifact | Status | Why |
| --- | --- | --- |
| `07` §6 (largest-remainder allocation), §9.7 (per-unit refund), §11 (byte-identity) | **Survives unchanged** | Pure arithmetic and canonicalisation; no pattern ids, no benefit vocabulary. The `§6.1` lemma at `07:930` needs correcting (MIN-07) but the algorithm is right. |
| `07` §8 (claim lifecycle, reserve/commit/release, idempotency), §5 (stacking) | **Survives**, minus the `c.limit` defect (MAJ-02), the `Priority` hole (MAJ-01) and `POL-T01.6` (MAJ-03) | Mechanism-level; independent of catalog. |
| `07` §3 (tri-state semantics) | **Survives** | The Kleene tables (`07:404-432`) are the single best piece of reasoning in the package and answer an owner requirement (`NOT Unknown` must not grant). |
| `07` §4 (per-variant maths) | **Rewritten** | Bound to the 14 variants; the owner's 9 need SetPrice-on-bundle, GiftChoice allocation and marginal bands, none of which exists. |
| `05` / `05A` | **Survives with additions**: owner columns (`campaign_budgets.owner_kind/owner_party_id`), `scope_seller_party_id`, `seller_party_id` on redemptions, `payment_method_promotion_allowed`/`legal_reference`, marginal-tier representation, campaign→rules parent | Aggregate shape, condition-tree persistence, depth bound, money precision, lock order, sweeper, idempotency and additive-migration strategy are all sound and orthogonal to catalog identity. |
| `06` | **Survives**; needs the undeclared types defined (MIN-03), the gift-price member added (MIN-04), an actor on publish (BLK-04), and the v1→Preview rule kept | Versioning law, claim port, error-code discipline are correct. |
| `11` | **Survives**; needs SEC-03 rewritten, SEC-01's overstated sentence fixed, and a proof mechanism that exists | Findings are about authority, races and schema expressiveness — none depends on which catalog is used. |
| `10` + preview code | **Survives as UI shell; template list invalid** | Components, RTL/LTR, design-system reuse and the mobile layout are real and verified. The 35 templates encode the constructed catalog and must be re-seeded from `P01`–`P35` with Persian names (`13:94`, `13:108`). |
| `03`, `04` | **Survive** | Source-grounded audit of the module as it is; unaffected by the catalog error. Their defect list (D1–D15) is the most reusable output of the campaign. |
| `02` | **Superseded** (already marked so at `02:3-8`, `13:4-5`, `13:99-100`) | Keep as history. |
| `02B` | **Partially invalid** — benefit set, and missing campaign/rule composition | Everything else in the kernel (ownership, condition tree shape, money law, limits, claim protocol) survives. |
| `08` | **Survives in structure, invalid in authority** | Its 114 rows are a genuinely useful decision inventory, but it claims precedence it does not have and contradicts `07`/`09` on combinability. Re-issue as an appendix to the owner decision table. |
| `09` | **Partially invalid** | Rows 1–2 close what the architecture and `08` leave open (MAJ-03/04); rows 12/14 and F1/F2 have been corrected in place (`09:31-33`, `09:42-43`), which leaves `09:52-53` stale. Rows 3–11 are a correct and useful statement of owner-policy gaps. |
| `TASK.md`, `REQUIREMENTS.json`, `ACCEPTANCE-MATRIX.json` | **Invalid as issued** | Wrong id space (`P0-xx`), wrong catalog, no Phase 1/2 split, no cases for owner patterns P07/P10/P11/P12/P13/P20/P21/P28, tautological coverage, and `TASK.md` contradicts itself on scope. The 194 cases are **salvageable as content** (`13:103-104`) — roughly 60 % of them (the pipeline, claim, rounding, concurrency and snapshot cases) can carry over with new ids; the pattern-bound cases must be rewritten against `P01`–`P35`. |
| `13` | **Survives, with corrections** | The right document, honestly written, with three misclassifications and a wrong tally (§V.1). |
| `12` (this file) | — | Reflects the state at `7f9cb3d0b`. |

**Answer to the question asked:** the package is usable as supplementary engineering content if it is
re-mapped onto `P01`–`P35` — but that re-map is a new campaign's work, not a relabelling. The kernel's
benefit model must be rebuilt around the owner's 9 benefits plus `TierSchedule`; the acceptance spine
must be regenerated; the security findings need a real proof vehicle. The parts that survive
unchanged (allocation maths, claim lifecycle, tri-state semantics, schema mechanics, `03`/`04`,
`11`'s findings, the UI shell) are worth keeping and are the majority of the intellectual work. What
does **not** survive is exactly the part the campaign was asked to deliver: a design for the owner
target, with an acceptance matrix that covers `P01`–`P35`.

---

## 8. Verdict

**NOT_READY.**

Not because the engineering is weak — much of it is strong — but because the artifact is an issued
design package whose own id space does not address the owner's registered target, whose kernel cannot
express five of the owner's patterns, and whose acceptance matrix was built on a catalog the package
now concedes is wrong. Approving it would lock in the wrong taxonomy and would report a 194-case
matrix as coverage of `P01`–`P35`, which it is not.

`13:116` reaches the same conclusion: "Presenting the matrix as ready for design approval would be
false." I agree, and I record that the same commit both says this and ships the matrix as issued.

### 8.1 Defect register — counts

| Severity | Count | IDs |
| --- | --- | --- |
| **BLOCKER** | **5** | BLK-01 … BLK-05 |
| **MAJOR** | **21** | MAJ-01 … MAJ-21 |
| **MINOR** | **18** | MIN-01 … MIN-18 |
| **NIT** | **4** | NIT-01 … NIT-04 |

### 8.2 Required fixes

Ordered. Fixes 1–6 are the gate; 7–14 are required before the package can be called internally
coherent, whether or not the target changes.

1. **Withdraw the issued matrix and the task contract.** Add `"status": "WITHDRAWN"` (or a superseding
   version) to `TASK.md`, `REQUIREMENTS.json`, `ACCEPTANCE-MATRIX.json`, stating that their ids are
   invalid and that no case may be executed against them. They are currently committed as if issued.
2. **Rebuild `02B`'s reward set around the owner's 9 benefits** (`COMPOSABLE` §2): PercentageOff,
   FixedAmountOff, SetPrice, GiftProduct, GiftBundle, GiftChoice, ShippingDiscount, Cashback,
   LoyaltyPoints — each with `QualifyingSelector` and `RewardSelector` separate, plus `TierSchedule`
   carrying `all-units | marginal` and explicit inclusive/exclusive bounds. Delete `QuantityTier`,
   `SpendTier`, `NthItemDiscount`, `BundlePrice` and `ReferralReward` as *benefits*; re-express them
   as tier/selector/eligibility compositions.
3. **Add the campaign → rules layer** to `02B` (`CommercialCampaign` owning `PromotionRule` +
   immutable `RuleRevision`), and a `campaign_id` parent on `promotion_versions` in `05`/`05A`, so a
   campaign can carry several rules with independent funding and limits.
4. **Close SEC-01 in the schema and the contract, not in prose.** `05A:879-931`: add
   `owner_kind ∈ {platform, seller, partner}` + `owner_party_id` to `campaign_budgets`, `NOT NULL`,
   with a `CHECK` that a seller-owned pool has a seller. `06:166-171`: give publish an actor and a
   permission (`IPromotionVersionAdminContract.PublishAsync(versionId, actorId)` plus an
   `IAuthorizationGuard` check on `promotion.owner`). Add `scope_seller_party_id` and
   `seller_party_id` to `promotion_versions` and `promotion_redemptions`.
5. **Create the security acceptance vehicle.** Either add the `AC06` abuse family (and reissue the
   matrix accordingly) or map each of the 18 findings in `11` to an existing family with a named
   case. A finding with no case is not closed by this review or by anyone else.
6. **Reconcile the decision register.** In `09`: un-close rows 1 and 2, or narrow them to what
   engineering may actually decide; and correct the stale sentence at `09:52-53`, which still says
   rows 12 and 14 "require confirmation at design approval" after §B resolved them. In `08`: drop the claim of precedence over `07`
   (`08:9-11`), resolve `POL-T01.6` against `07:769`, and resolve `08:37` against `07:794`.
7. **Fix `07`'s executable defects**: `07:1237` `c.limit` → read the limit from the version
   (`max_total_redemptions` / `max_per_customer` / …); `07:762-822` — define `Priority` or delete it
   from `02B:87`, and record every group member in `Ranked`; `07:511-516` — reconcile "twelve
   variants" with the post-order referrer half; `07:930` — replace the false lemma with the correct
   one (lines whose remainder is zero never receive a spare minor unit, because
   `R ≤ |{i : rem_i > 0}|`).
8. **Define the evaluation scope of a condition leaf.** State in `07` §3.2 whether a `target` leaf in
   a cart-scope condition is evaluated per line, existentially or universally, and add the quantified
   form that P0-17 / owner P13 need.
9. **Fix the acceptance matrix defects that survive re-mapping**: `P0-07-AC03` given/when mismatch;
   `P0-31-AC04` with no expected winner; the 53 oracles that restate `then`; the `-AC04` family
   applied to patterns without a limit.
10. **Make requirement coverage real.** Remove the derived `reqIds` and author, per requirement, the
    specific case that proves it — or state in `TASK.md:152` that coverage is derived and therefore
    proves only that ids resolve.
11. **Repair the artifact table.** `TASK.md:206-215` must name the files that exist
    (`07-ENGINE-SPEC.md`, `08-FINANCIAL-POLICY-TABLES.md`, `10-UX-DESIGN.md`, `11-SECURITY-REVIEW.md`,
    `13-…`, `openspec/changes/promotion-composable-engine-p0/`), remove the four spurious
    "NOT present" rows, and resolve `TASK.md:47-48` against `TASK.md:56` — one scope statement, not
    two.
12. **Restore the governance document.** Revert the 17-line edit to
    `docs/architecture/TOOBA-ARCHITECT-AGENT-ROUTING.md`, or submit it to the owner as a separate,
    reviewed change. A campaign may not edit the routing doc to point at itself.
13. **Define the missing contract members**: `AppliedPromotion`, `RejectedPromotion`,
    `GrantedGiftLine`, `BeneficiaryAllocation`, `PromotionEvaluationEvidence`, `EvaluationMode`,
    `PromotionShippingFacts`, `PromotionClaim`, `PromotionClaimRequest`, `ClaimRejected`, and the
    `GiftCandidates` member `07:712-717` requires. One money type name, not three.
14. **Correct `13`'s tally and three misclassifications** (P05, P18, P29 are expressible; the count
    is 9/12/10), so the re-map does not inherit an understated gap list.

### 8.3 Owner decisions that gate approval

These cannot be answered by engineering, and the package correctly says so for most of them. Each
needs a recorded answer before a reissued package can be approved:

1. **Confirm the 35-pattern target and its Phase 1/Phase 2 split** as registered in
   `COMPOSABLE-PROMOTION-ENGINE.md` §4 — this replaces `09` row 12.
2. **The Offer Discounts tab** — it exists as an empty placeholder
   (`gated-tabs.tsx`, `data-testid="offer-tab-discounts"`); decide whether to populate it (owner
   decision, replacing `09` row 14).
3. **B2B Pricing/Contract vs Promotion precedence** (`09` row 3; `08` T06; owner §10).
4. **Coupon entropy, format and rate-limit numbers** (`08` T10, 9 owner rows).
5. **Tax ordering and shipping-discount tax treatment** (`08` T05; owner §10).
6. **Refund basis and partial-return allocation**, including the live gross-refund leak
   (`08` POL-T07.15, `07:1506-1513` F1/F2).
7. **Payment-method incentive legality** (`08` T09; owner §10).
8. **Shipping-charge composition authority** (`09` row 11; `08` POL-T06.11).
9. **Manual admin price adjustment** — out of P0, must be confirmed as out (`09` row 6).
10. **Loyalty/referral ownership** — the owner document says "not established in inspected module
    tree" and the design invented `ICustomerHistoryFactsReader`/`IReferralFactsReader` without an
    owning module. Needs an owner before P34/P19/P33 can be designed at all.
11. **Tier semantics**: all-units vs marginal, boundary inclusivity, and repetition count (owner §10;
    the package has no marginal form).
12. **Funding consent model**: who may co-fund, in which currency, with what versioned agreement
    (owner §2 Funding; the package has ratios but no consent record).

### 8.4 Residual risks

- **Money is not the risk; taxonomy is.** The arithmetic is the best-verified part of the package.
  The risk of approving it is that a correct engine gets built for the wrong 35 patterns and the
  owner's P07/P10/P11/P12/P13/P20/P21/P28 arrive as "change requests" after the schema is frozen.
- **The `numeric(19,4)` / `numeric(19,8)` envelope is untested** (`05:1073`) and the owner target adds
  marginal bands and gift-bundle totals, which raise per-line arithmetic. Migration is additive, so
  a later widen is a new migration on a financial table.
- **The refund leak is live today, not a design risk**: `ReturnRequest.RefundAmount = Σ
  UnitPriceSnapshot × Quantity` (`07:1508`) refunds gross. It is the highest-severity *current*
  defect the campaign found and no document assigns it an owner.
- **Per-database tenancy** means every "cross-tenant" guarantee is a Host property; `03:234` records
  that `tenantId` is ignored inside the directories.
- **`13` is not referenced by `TASK.md`** and nothing in the package's own numbering says which
  document is authoritative now. A reader who opens `TASK.md` first will believe the matrix is live.
  That is the most dangerous single artifact state in the package.

### 8.5 What I could not verify

- No build, no test, no `tsc`, no Playwright, no `openspec validate` were run by me (read-only
  constraint). The 23/23 Chromium result, the `tsc --noEmit` exit 0 and the "strict mode" claim are
  taken from `evidence/` and the commit message; only the first is reproducible from the committed
  script.
- Whether `openspec validate --strict` actually passes on `promotion-composable-engine-p0` — there is
  no log, and `TASK.md:211` describes a different directory with an extra spec file.
- The `01:122-135` baseline counts (100 `.cs` files, per-project split).
- Real database state: no migration was applied anywhere, so every schema statement is a design
  statement, as the documents say.
- I did not read `03` and `04` line by line; I verified their two load-bearing claims (the
  `FirstOrDefault()` snapshot at `CheckoutDirectory.Reservations.cs:286-292`, and the absence of
  foreign DbContext/domain references) and sampled the rest.
- I did not audit the 14 design-preview components for design-system reuse; `10:34-40` is the only
  evidence and I read the file list, not the TSX.

### 8.6 Nits

- NIT-01 — `11:28-30` proposes `P0-00-AC01`, which does not match `caseIdPattern` in the matrix.
- NIT-02 — the commit message's "0 commits ahead" contradicts `git rev-list` (1 ahead / 3 behind).
- NIT-03 — `05:7-8`: "Where this document and that file disagree, this document wins and the SQL file
  is the bug" leaves the artifact an implementer will paste as permanently subordinate; a reference
  DDL should not be born losing.
- NIT-04 — `07:780-795` sorts groups by `group_code` **and** by the synthetic `"#" + promotionId` for
  ungrouped candidates, so the iteration order of ungrouped groups is Guid order — deterministic, but
  the same mechanism the document elsewhere calls forbidden (`07:832`) for deciding outcomes. It does
  not decide outcomes here; it deserves one sentence saying so.

---

## 9. Proving command

```
$ cd /d/Users/User/source/repos/SarvNewVer-opencode-iso-002 \
  && wc -l docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/12-INDEPENDENT-REVIEW.md \
  && git status --porcelain | wc -l
872 docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/12-INDEPENDENT-REVIEW.md
65
```

The `git status` count is 64 pre-existing entries plus this untracked file. The campaign's own 40
files are committed at `7f9cb3d0b`, which is why none of them appears in `git status` — a reader
checking "did the campaign add anything?" will find nothing there and must use
`git show --stat 7f9cb3d0b` instead. That asymmetry is itself worth recording: the package is in the
history, the review of it is not.

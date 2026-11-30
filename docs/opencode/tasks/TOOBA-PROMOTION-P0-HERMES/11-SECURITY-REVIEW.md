# 11 — Security review: Tooba composable Promotion engine (P0 design)

Status: `INDEPENDENT_REVIEW` — read-only. No source, schema or other campaign document was modified.
No database was opened, no build or test was run, nothing was migrated.

Reviewed design (binding, in read order):

| # | Document | What it binds in this review |
| --- | --- | --- |
| 1 | `02B-DESIGN-KERNEL.md` | aggregates, condition tree, reward set, stacking, funding, limits, claim protocol |
| 2 | `06-CONTRACTS.md` | V2 evaluation contract, `IPromotionClaimPort`, history/inventory contracts, C7 admin/seller surface, C8 v1 compatibility |
| 3 | `02-PATTERN-CATALOG.md` | P0-01…P0-35 and the five acceptance families |
| 4 | `03-ARCHITECTURE-AUDIT.md` | what the module is today (D1–D15) |
| 5 | `05-DOMAIN-MODEL-AND-SCHEMA.md` + `05A-schema-reference.sql` | the physical model, concurrency protocol, migration strategy |
| 6 | `docs/architecture/22-promotion-discount.md` §J, K, Q, R, AC, AD, AQ, AR, AT, BC | the architecture's security obligations for coupons, funding, audit, limits, failure |
| 7 | `docs/architecture/05-spicedb-authorization.md`, `38-spicedb-authorization-foundation.md` | the authorization model that is supposed to exist |
| 8 | live source under `src/backend/Modules/Promotion`, `src/backend/Host`, `src/backend/Modules/AccessControl` | what the code actually does |

Severity scale: **CRITICAL** (direct, attacker-controlled loss of money or authority, no design mitigation),
**HIGH** (loss/abuse reachable through a plausible configuration or caller bug), **MEDIUM** (requires a
second precondition, or leaks information/attribution), **LOW** (hardening), **INFO** (observation).

Every finding names the asset, the attack path, whether the P0 design already mitigates it (with the
clause), the residual mitigation required, and the acceptance case that would prove it. Acceptance ids
are `P0-<pattern>-ACyy` from `02-PATTERN-CATALOG.md`; `AC06` is a **new** family this review requires —
the catalog currently floors five families (positive / negative / boundary / concurrency / reconciliation,
`02-PATTERN-CATALOG.md:91-97`), and there is no abuse family, so a security case currently has nowhere
to live. One cross-cutting finding (SEC-08, published-version immutability) needs a block that is not a
pattern, proposed `P0-00-AC01`, because the catalog asserts its siblings "cross-cutting" without an id
(`02-PATTERN-CATALOG.md:82-84`).

---

## 1. Assets, actors, trust boundaries

### 1.1 Assets

| Asset | Where it lives | Why an attacker wants it |
| --- | --- | --- |
| **A1 Platform money** | platform funding share of every applied reward; `campaign_budgets.budget_amount` | unbounded, silent, and only visible in settlement |
| **A2 Seller money** | seller funding share; a seller's net per line | a promotion authored by someone else can discount a seller's line and that seller pays |
| **A3 Customer benefit / price** | the discount actually granted (`promotion_redemptions.benefit_amount`) | the direct objective of every coupon and eligibility attack |
| **A4 Scarcity** | `promotion_usage_counters`, `campaign_budgets`, `coupons.max_redemptions` | exhausting it is a denial-of-inventory attack against a competitor's campaign |
| **A5 Published rule truth** | `promotion_versions` (+ nodes, rewards) | whoever can rewrite a published version changes what already-sold orders mean |
| **A6 Customer attributes** | `CustomerHistoryFacts`, `ReferralFacts`, party predicates | profiling; "is this person a VIP / a first-time buyer / has spent > X" |
| **A7 Authorization authority** | SpiceDB relationships | grants every other asset |
| **A8 Ledger integrity** | redemption rows, counters, funding amounts | the only evidence that a discount was legitimate |

### 1.2 Actors

| Actor | Trust level | Authenticated how (today) |
| --- | --- | --- |
| Anonymous customer / guest | untrusted | guest actor constant, cart + `GuestSecret` (`HostOrderStorefrontActor.cs:22,49-55`) |
| Authenticated customer | untrusted for promotion authority, trusted for own cart | session bearer; `party#member` from `PartyMembershipProjectionHandler.cs:31` |
| Seller staff | untrusted for platform money; trusted for own offers **by policy, not by the current schema** | `party#view` on the header-supplied seller party (`SellerPanelAccess.cs:94-109`) |
| Platform admin | trusted, but currently indistinguishable from any tenant member | `tenant#view` (`AdminPanelAccess.cs:32-48`) |
| Internal service (Checkout, Order, Catalog storefront) | trusted for facts, not for authority | in-process module call / contracts |
| PSP webhook | semi-trusted, out of this module | Payment module; `ReleaseReason.PaymentFailed` is the only promotion-visible edge |
| Background reaper (reservation expiry, coupon expiry, budget period) | trusted, but must be tenant-correct | Host job, no context today |

### 1.3 Trust boundaries

```text
 BR1  browser/guest  ───────────────►  Storefront + Seller/Admin HTTP
      (no authority at all)            endpoints
                                       │  boundary checks: tenant#view (admin),
                                       │  party#view (seller). NOTHING for coupon
                                       │  evaluation or preview simulation.
 BR2  seller tenant  ───────────────►  Promotion write surface
      (own offers only,              │  today: hardcoded priority/Exclusive, coupon
       never platform money)          │  mandatory. P0 design: full condition tree,
                                       │  reward set, funding split, budget reference.
 BR3  Promotion   ──────────────────►  Checkout / Order
      (evaluation + claim)             │  v2 Evaluate + Reserve/Commit/Release.
                                       │  Trusted for money if the claim is authentic.
 BR4  Promotion   ──────────────────►  Party/Order (history), Fulfillment (gifts),
                                       │  Payment (method) — read-only facts
                                       │  crossing INTO the trust domain of the engine.
 BR5  Promotion   ──────────────────►  Settlement / Wallet
      (funding attribution)            │  no execution in this module (§Q: "Promotion
                                       │  does not execute settlement").
 BR6  SpiceDB     ──────────────────►  every boundary above
                                       │  fail-closed on Unavailable
                                       │  (38-foundation §Failure).
```

Three properties of this deployment matter more than the diagram:

1. **Tenant isolation is database selection, not a column** (`05:64-96`). There is no `tenant_id` on any
   new table and no RLS (`05:1012`). Every "cross-tenant" control in this review therefore reduces to
   "the connection string was right", which is a Host property this design does not own.
2. **The only entity that can mint money is the claim.** Evaluation is a pure function; `Reserve` is the
   first write. All value-bearing attacks either (a) make evaluation say yes when it should say no, or
   (b) make reserve succeed more often than the limit allows, or (c) mis-attribute who pays.
3. **The seller surface is the only write path that exists** (`PromotionSellerEndpoints.cs:13-21`); there
   is no admin create (`PromotionAdminEndpoints.cs:19-31` is list/get/deactivate). The P0 design expands
   that one path from four scalar fields to a full rule authoring surface (`06:162-172`).

---

## 2. Threat model — findings

### SEC-01 — Seller authors platform-funded campaigns; budget pools have no owner

| | |
| --- | --- |
| **Severity** | **CRITICAL** |
| **Asset** | A1 platform money, A2 seller money |
| **Attack path** | Seller staff creates a promotion on the existing seller surface. In the P0 design that surface authors a `PromotionVersion` carrying `funding_platform_share / funding_seller_share / funding_partner_share` (`05:227-230`, `05A:435-437`) and may reference `campaign_budget_id` (`05A:124`). Nothing in the design says who may set those three numbers, or that a seller-owned promotion must be `seller_share = 1`. A seller sets `platform = 1`, attaches the platform's shared budget row, and every redemption is booked to the platform. `campaign_budgets` has **no owner column at all** (`05A:879-931`: code, period, currency, amounts, state — no `seller_party_id`, no `platform` marker), so "may this seller attach this budget?" is not expressible even as a query. |
| **Already mitigated?** | **No.** The design mitigates the *arithmetic* — ratios must be non-negative and sum to exactly 1 (`05A:500-510`, `05A:86-96`) and the claimed amounts must sum to the benefit (`05A:747-748`) — and it mitigates nothing about *entitlement*. The only relevant clause is `02B:106-110` (`FundingSplit = { PlatformShare, SellerShare, PartnerShare }`, per reward, per line) which is a shape, not a rule. `06:162-172` bundles `ICampaignBudgetAdminContract` ("read budget/quota state, **set a limit**") under the heading **"Admin / Seller application contracts"** with no split between the two audiences. |
| **Residual mitigation required** | (a) An explicit authorship invariant: a version owned by a seller must have `funding_platform_share = 0` and `funding_partner_share = 0` on every reward, unless an approved platform-owned promotion is being co-funded; enforced at publish, not at settlement. (b) `campaign_budgets` gains `owner_kind ∈ {platform, seller, partner}` + `owner_party_id`, and a version may reference only a budget whose owner is the version's owner or the platform. (c) Split C7 into admin-only and seller-only contracts; `ICampaignBudgetAdminContract.set_limit` is admin-only and requires its own SpiceDB permission (see §5). (d) `seller_party_id` on `promotion_versions`, so ownership is a column and not an inference from `promotions`. |
| **Proof** | `P0-30-AC06` (platform-funded cross-seller: a seller-authenticated caller attempting `funding_platform_share = 1` is rejected at publish with a typed code, and an end-to-end settlement assertion shows platform funding delta = 0). Cross-check `P0-29-AC06` for the co-funded case. |

### SEC-02 — Seller scope is authorable predicate data, not an enforced boundary

| | |
| --- | --- |
| **Severity** | **CRITICAL** |
| **Asset** | A2 seller money, A6 (targeting), A5 rule truth |
| **Attack path** | The kernel puts seller in the **condition tree** as a leaf — `Target { OfferId, VariantId, CategoryId, BrandId, SellerPartyId }` with fact source "Cart/Checkout line facts" (`02B:44`). The schema stores it as `predicate_family='target' AND predicate_fact IN ('offer','variant','category','brand','seller')` (`05A:294-295`). So "this promotion belongs to seller S" is a row a publisher can simply omit. A seller publishes `group(all)[ predicate(target, category) = X ]` with no seller leaf; the reward targets category X (`promotion_reward_targets.selector_kind` includes `category`, `05A:546`). Every line of every seller in category X now receives the discount, and the discount is booked against whichever funding share the version declares (SEC-01). The seller can also do the inverse: keep the seller leaf but author it for a **competitor's** party id, which is a legal value in a `value_uuid` column. |
| **Already mitigated?** | **No — and the design's own mitigation is placed where it cannot work.** `05:221` lists "seller-scope cannot reference another seller's offer (§R)" under *Enforced in the domain*, with the reason column reading **"requires Catalog facts; cross-module join forbidden by §31"**. That is an admission that the enforcement point does not exist inside the module that must enforce it. The backfill proves the assumption plainly: `seller_party_id` is translated into `predicate(target, seller)` (`05:867`), i.e. the legacy hard filter becomes a leaf. §R itself is unambiguous: "Seller-scoped promotion cannot apply to another seller's Offer" / "Seller-funded benefits must not leak onto other sellers' lines" (`22:339-343`), and §R is also listed in the AUDIT's own BLOCKER list as requiring a `FundingSplit` type (`03:167`). |
| **Residual mitigation required** | Promote scope out of the tree. `promotion_versions.scope_seller_party_id uuid NULL` (NULL = platform/multi-seller, non-NULL = seller-owned), applied by the evaluator as a **hard intersection** before any tree evaluation: a line whose `SellerPartyId` differs from a non-NULL `scope_seller_party_id` is discarded and never reaches a reward. `SellerPartyId` is already on every evaluation line (`06:39`), so no cross-module join is needed. Publish-time validation must then reject: a seller-owned version whose tree contains a `seller` leaf with a different value, and a seller-owned version whose reward targets are not a subset of the scope. Keep the `seller` predicate as an *optional further restriction* only. |
| **Proof** | `P0-04-AC06`: a version owned by seller A, with `target(category)` matching seller B's offer, produces zero benefit on seller B's line and a `ScopeMismatch` rejection; plus `P0-04-AC03` (boundary) for the "seller leaf names a third party" publish rejection. |

### SEC-03 — v1 compatibility maps the *display* path to `Authoritative`, so page views reserve budget

| | |
| --- | --- |
| **Severity** | **HIGH** |
| **Asset** | A4 scarcity (budget, quota), checkout availability |
| **Attack path** | `06:181-185` states the v1 compatibility adapter "maps the v1 request into a one-line V2 request (`Mode=Authoritative`, no shipping, no coupon aggregate)". But the v1 port has two production callers, and one of them is a **display estimate**: `StorefrontComposer.BuildProductCardAsync` calls `EvaluateForCheckoutAsync` once per product card, with `Quantity: 1`, `CustomerPartyId: null`, `CouponCode: null` (`StorefrontComposer.cs:1071-1086`; the audit records the same call at `03:70-79` and calls it "display only … Nothing is persisted"). Under the design's own rule — "`EvaluationMode.Authoritative` requires a claim and is what Checkout uses" (`06:57-58`) — every product-card render on every listing page would attempt a `ReserveAsync`. Consequence: an anonymous crawler or a bored competitor exhausts a per-version total redemption limit or a campaign budget in listing-page traffic, and every real checkout then gets `ClaimRejected.BudgetExhausted` (`05:717-718`). It also breaks §X ("Cart may show **estimated** promotion benefits. Cart is not Promotion authority", `22:394-400`). |
| **Already mitigated?** | **No — it is introduced by the compatibility clause itself.** The design gets the *mode* right in the V2 contract (`06:57-58`) and then contradicts it in C8. Nothing in `06` or `02B` says the v1 adapter must not be used by a display caller, and no `Preview` route is offered for v1. |
| **Residual mitigation required** | (a) The v1 adapter must map to `Mode.Preview` and be capability-limited to display semantics (`05` already has the correct rule for V2; state it for v1). (b) `StorefrontComposer` must be migrated to the V2 port in `Preview` mode as part of the same change, not "later". (c) `ReserveAsync` must reject any request whose caller is not the checkout use case — a claim needs an authenticated, non-display provenance token (checkout session id), so a card render cannot mint one. |
| **Proof** | `P0-01-AC06`: N storefront card renders of a promotion with `max_total_redemptions = 1` leave `promotion_usage_counters.reserved_count = 0` and `campaign_budgets.reserved_amount = 0`, asserted by direct DB read (independent oracle). |

### SEC-04 — Idempotency key is unique but not *bound*, and `attempt` has no defined increment

| | |
| --- | --- |
| **Severity** | **HIGH** |
| **Asset** | A3 benefit, A4 scarcity, A5 attribution |
| **Attack path** | Two distinct failures, both required by the brief: **(a) key reuse with a different payload.** `05:769` says a duplicate insert returns "the existing claim: same `redemption_id`, same state, **same amounts**". No payload digest is stored, so the engine cannot tell "same request retried" from "same key, different cart / customer / coupon / benefit". A caller bug (or a checkout retry after the customer edits the cart) returns a claim whose `benefit_amount` and `promotion_version_id` describe a *different* commercial intent, and `05:772` only catches the transfer at `CommitAsync` — after the amount has already been handed to Checkout as the discount. **(b) retry storm.** The key recipe is `(cartId|checkoutSessionId, attempt)` with `attempt` "generated by the caller" (`02B:124-125`) and "a genuine new attempt must use a new key (new `attempt`)" (`05:770`). Nothing defines what increments `attempt` or how many live attempts one checkout may hold, so a client-driven retry loop under the *same* cart can mint `attempt=1,2,3…`, each an independent `reserved` row consuming one unit of every limit (`05:629`) for `limit_reservation_minutes` (default 30, `05A:129`). |
| **Already mitigated?** | **Partially.** The uniqueness constraint is real and is the right first net (`05A:775`, `ix_promotion_redemptions_idempotency`), and "not an error, not a new row" is the correct idempotent contract (`06:96-99`). What is missing is *binding*: the key proves "this key was used", not "this key was used for this request". |
| **Residual mitigation required** | (a) Store `request_digest` (hash over version id, cart/checkout scope, customer, coupon, line set, claimed benefit) on `promotion_redemptions`; on key collision, compare digests — equal ⇒ idempotent replay, different ⇒ `ClaimConflict` (fail closed, no benefit). (b) `attempt` must be derived from a server-owned counter per checkout session, never from the client, and bounded (e.g. ≤ 3 live reservations per checkout session, enforced by a partial unique index `(checkout_session_id) WHERE state='reserved'` after superseding the prior one via `ReleaseReason.Superseded`, which exists at `06:92` but is bound to no trigger). |
| **Proof** | `P0-21-AC06`: same key, three different carts → second and third return `ClaimConflict` and total `reserved_count = 1`; and `P0-21-AC04` (concurrency, already required) extended to assert the rejected-attempt path writes nothing. |

### SEC-05 — Coupon enumeration: entropy and rate limiting are deferred to nobody, on an anonymous oracle

| | |
| --- | --- |
| **Severity** | **HIGH** |
| **Asset** | A3, A4 |
| **Attack path** | The coupon row enforces only `length(code) > 0 AND code = upper(code)` and a 64-char ceiling (`05A:639,660-661`). There is **no minimum entropy, no alphabet policy, no guess-rate limit, no per-source attempt budget, and no lockout** — and the design says so: "Exact entropy / format policy: `NEEDS_LATER_P00_DETAIL`" (`22:249-253`), recorded as OWNER-POLICY (`03:210`), with `05:524` assigning "rate limiting / enumeration defence (§K), which belongs to the edge, not the domain". The edge does not have it: the only rate limiter in the backend is for authentication (`AuthenticationRateLimitThrottleSeam.cs:10-30`, registered at `Program.cs:168`); there is no ASP.NET rate limiting at all. The oracle is anonymous: `POST /v1/storefront/checkout/preview` accepts `couponCode` as a query parameter and is reachable as a **guest** (`StorefrontOrderEndpoints.cs:34,95-111`; guest actor at `HostOrderStorefrontActor.cs:22,55`). A unique-code batch (`code_kind='unique'`, `05A:663`) is therefore brute-forceable at page speed: create a cart, submit guesses, read `Applied` / `Rejected`. Worse, the design *promises* the differentiating answer: "Every rejection carries a machine code plus the axis that failed, so the UI can render a precise reason" (`06:200-201`), which is exactly the `EligibilityFailed.<Axis>` oracle that §AL says may be deliberately collapsed (`22:526-531`) and §AK forbids exposing ("Do not expose internal abuse-prevention details (rate-limit internals, entropy, sibling-code existence)", `22:518-522`). A code that exists but is exhausted, versus a code that does not exist, becomes distinguishable. |
| **Already mitigated?** | **No.** The design mitigates only storage hygiene: uniqueness is per database and case-normalisation is one mechanism not two (`05:504-509`, §K "case normalization"), codes never reach logs by policy (`05:1009`). Entropy, rate limiting and response collapsing are explicitly deferred. |
| **Residual mitigation required** | (a) A code policy constant: minimum length and alphabet such that the guess space ≥ 2^40 for `unique`/`customer_bound` kinds, enforced at coupon creation (`ConditionTreeTooDeep`-style publish code, e.g. `CouponEntropyInsufficient`), exempting only `shared` codes that are published on the storefront anyway. (b) Rate limiting at the edge keyed by `(source, cartId)` with a per-source attempt budget and a linear backoff, applied to the coupon-bearing evaluation route in **all** modes. (c) An externalization map: internal reason codes stay in `Evidence` (server-side, admin), external responses collapse to three values — `applied`, `invalid`, `not_available` — per §AL. |
| **Proof** | `P0-20-AC06`: 10 000 sequential wrong-code previews from one source return a typed rate-limit outcome after N attempts, response bodies are byte-identical between "expired" and "unknown" codes, and a batch of generated codes passes the entropy assertion. |

### SEC-06 — UNKNOWN fact semantics are undefined, and `Not` turns a missing fact into a discount

| | |
| --- | --- |
| **Severity** | **HIGH** |
| **Asset** | A3 |
| **Attack path** | The condition tree is `All | Any | Not` over typed leaves (`02B:31-55`) and the design never defines what a leaf returns when its fact is **absent**. Absent is the normal case, not the edge: `CustomerPartyId` is `Guid?` and is `null` for guest checkout and for every storefront estimate (`06:27`, `StorefrontComposer.cs:1084`); `Shipping` and `PaymentMethodCode` are optional (`06:32-33`); the history reader returns `CustomerHistoryFacts?` and may legitimately have no row (`06:104-106`). The only unknown-handling clause in the whole package is about the *reader being down*: "If the reader is unavailable during an **authoritative** evaluation, the result fails closed with `PromotionUnavailable` — it does not assume 'customer is new'" (`06:117-119`). A reader that is *up* and returns `null` is unaddressed. Under a two-valued reading, `group(not)[ predicate(history, first_purchase) ]` evaluates `unknown → false → not → true`, and a guest who was never going to be eligible receives the first-purchase discount. The same shape works for `not(payment_method = COD)`, `not(prior_uses)`, and any `Not` over a party/logistics/payment leaf when the fact is missing. In Marketplace, `Tenant` is null by construction (`05:69`), so `context.tenant` is *always* unknown there. |
| **Already mitigated?** | **No.** `PredicateUnknown` exists but means something else — an unmappable *row* at load (`05:337-338`, `06:197`), not an unmappable *fact*. `02B:94` says an unresolved *tie* fails closed to `ConflictPolicyFailClosed`; that is stacking, not evaluation. There is no three-valued rule, no "unknown propagates" rule, and no statement that `Not` may not invert unknown. |
| **Residual mitigation required** | Define evaluation as Kleene three-valued over `{true, false, unknown}`: a leaf with a missing fact is `unknown`; `All` is false if any child is false, unknown if any is unknown; `Any` is true if any child is true, unknown if any is unknown; **`Not` of unknown is unknown**; the root must be exactly `true` to apply, and `unknown` at the root fails closed with a typed code (`EligibilityUnknown`). Guest/anonymous evaluation must resolve party and history leaves to an explicit `unknown`, never to `false`, and the `Evidence` must record which leaf was unknown so a support case can explain it. |
| **Proof** | `P0-23-AC06`: guest checkout (null customer) against `not(first_purchase)` yields no benefit and `EligibilityUnknown`; `P0-23-AC02` (negative family) extended to the null-fact case. Also `P0-23-AC03` for `not(not(x))` ≡ `x` under unknown. |

### SEC-07 — Legacy backfill replaces coupon *binding* with coupon *presence*: any code triggers a legacy promotion

| | |
| --- | --- |
| **Severity** | **HIGH** |
| **Asset** | A3 |
| **Attack path** | §11.4 translates a legacy promotion into version 1 and renders the coupon condition as `predicate(trigger, coupon_present) = (coupon_code is not null)` (`05:875`). The `Trigger` family has two facts, `CouponCodePresent` and **`CouponBinding`** (`02B:52`), and `promotion_condition_nodes.predicate_fact IN ('coupon_present','coupon_binding')` (`05A:311-312`). The backfill uses the first and discards the code equality that `IsEligible` actually performs today (`PromotionDefinition.cs:459-464`, cited at `03:148`). Result: for any promotion still on `rule_schema_version = 1` whose version-1 came from the backfill, **any non-empty coupon string satisfies eligibility**. A customer who types `AAAA` into the cart receives a discount the campaign intended to restrict to one code. The window is real: the migration backfills every live promotion (`05:814`) and only flips rows opportunistically afterwards (`05:816`), and "the migration cannot disable a live promotion" (`05:845`). |
| **Already mitigated?** | **No — the clause itself is the defect.** Its own safety net is the shadow comparison in step 5 ("legacy evaluator vs versioned evaluator, assert identical eligibility and identical benefit per line", `05:815`), which would fail on precisely this row — so either the backfill specification or the claim that the shadow run proves equivalence is wrong, and the design does not say which. |
| **Residual mitigation required** | Backfill the coupon condition as `predicate(trigger, coupon_binding)` with `value_text = <normalised code>` **and** create the corresponding `coupons` row (state `active`, `code_kind='shared'`, `max_redemptions = NULL`) inside the same batch, so revocation is representable from day one. Add a migration verification query: every backfilled version whose promotion has a non-null `coupon_code` must have a `coupon_binding` leaf and a matching coupon row. |
| **Proof** | `P0-19-AC06`: a backfilled version + a wrong code ⇒ no benefit; wrong code + `coupon_binding` leaf count assertion; the §11.1 step-5 shadow run must report zero eligible-mismatch rows over the fixture set. |

### SEC-08 — A published rule can be rewritten, and `payload_hash` is not tamper-evident

| | |
| --- | --- |
| **Severity** | **HIGH** |
| **Asset** | A5 published rule truth, A8 ledger integrity |
| **Attack path** | `Published` rows are protected only by convention: "the database cannot freeze columns without a trigger, so the control is: version rows are INSERT-only except for `state`, `published_at`, `retired_at`, `is_current` … `payload_hash` makes a silent edit **detectable by a nightly application-side recompute**. This residual risk is recorded as accepted" (`05:289-293`, and again as accepted risk #6 at `05:1071`). Two problems. First, the hash lives **in the same mutable row** as the content it hashes, so a writer who edits the tree can recompute the hash in the same statement; the nightly recompute then finds agreement. A digest stored beside its own payload detects corruption, not tampering. Second, there is **no audit record at all**: the design explicitly declines an audit table ("A `coupon_batches` aggregate … or a `promotion_audit` table — not in the kernel; audit is §AR's … belongs to the audit store", `05:1011`), while §AR requires "Durable business audit for: rule change, benefit change, activation, pause, coupon creation/revocation, **funding change, limit change**" and says "Technical logs are insufficient" (`22:570-574`). `created_by_actor_id` exists on versions (`05A:142`) but is nullable, and there is no `published_by`, no `funding_changed_by`, no change event. Consequence for repudiation: a seller support dispute about a 40 % campaign becomes "prove the rule was 40 % on that date", and the design's answer is a hash nobody signed and a row that was legitimately mutable by any code path with a connection. |
| **Already mitigated?** | **Partially, and the design says so.** Immutability of `state` transitions is enforced (`05:258-264`), `redemptions → versions` is `ON DELETE RESTRICT` so a cited version cannot vanish (`05:291`), and `payload_hash` is indexed for duplicate-publish detection (`05A:224-225`). What is missing is an *anchor* and an *actor trail*. |
| **Residual mitigation required** | (a) Chain the hash: `payload_hash = H(previous_version_payload_hash ‖ canonical_payload)`, so rewriting any published version breaks every later hash in the promotion and is detectable without trusting the row. (b) Emit a durable business-audit record (append-only, outbox-driven, §AZ/§AR) on `VersionPublished`, `FundingChanged`, `LimitChanged`, `CouponRevoked`, carrying actor, version id, previous/next hash — outside the `promotion` schema, since §13 already assigns it to the audit store. (c) Make `created_by_actor_id` `NOT NULL` for published versions and add `published_by_actor_id`. |
| **Proof** | Cross-cutting — requires a new non-pattern acceptance block (proposed `P0-00-AC01`): edit a published version's reward row directly, recompute the row hash, and the chain check plus the audit-absence check both fail the build. |

### SEC-09 — The simulator is a customer-attribute oracle

| | |
| --- | --- |
| **Severity** | **HIGH** |
| **Asset** | A6 customer attributes |
| **Attack path** | `06:169` adds `IPromotionSimulationContract` — "run `EvaluationMode.Preview` against a **supplied cart fixture**" — inside a section titled **"C7 — Admin / Seller application contracts"**, with no statement of who may call it, what fixture fields are accepted, or whether a seller may supply an arbitrary `CustomerPartyId`. The V2 request carries `CustomerPartyId`, `OrganizationPartyId` and a coupon (`06:22-34`), and Preview "never claims, never reserves, never decrements budget" (`06:57`) — i.e. unlimited, free, unlogged probing. A seller who can reach the simulator can binary-search any customer: `history.lifetime_spend >= 10 000 000` returns apply/no-apply; `party.membership_tier = gold` likewise; `prior_uses = <a competitor promotion id>` reveals whether that customer used a competing campaign. Each query is one HTTP call and there is no enumeration budget on the endpoint (see SEC-05). This is profiling of identified individuals by a party that has no business relationship with them, and it is a data-exfiltration surface *because* prefixed facts are cheap to test. |
| **Residual mitigation required** | (a) Simulation is admin-only (SpiceDB permission, §5), never seller. (b) Seller-side preview, if it exists at all, must be restricted to the caller's own offers and must **strip or anonymise** `CustomerPartyId` / `OrganizationPartyId` / `history.*` / `party.customer_segment` — a seller preview must resolve those facts to a single synthetic actor, not to a supplied id. (c) Every simulation call is audited with (actor, fixture hash), never the raw customer id (§18-observability). (d) When a tree contains customer-identifying leaves, the evidence returned to a non-admin must say "condition requires customer history" without naming the axis value. |
| **Proof** | `P0-27-AC06`: a seller-authenticated simulation with `CustomerPartyId = <other customer>` is denied at the authorization boundary; an admin simulation with the same fixture is allowed and produces an audit record with no customer id in the payload. |

### SEC-10 — Promotion authority is `tenant#view`, one coarse read permission, with no promotion relation

| | |
| --- | --- |
| **Severity** | **HIGH** |
| **Asset** | A7, and transitively A1–A5 |
| **Attack path** | The whole admin promotion surface is gated by `AdminPanelAccess.RequireAuthorizedAsync`, which checks **`tenant#view`** (`AdminPanelAccess.cs:32-48`). In the live schema, `tenant.view` is computed as `member` and nothing else: `definition tenant { relation member: user; permission view = member }` (`AuthorizationAdapters.cs:20-23`, schema version 3 at `:13`). So "may publish a platform-funded cross-seller campaign", "may set a campaign budget limit" and "may read the promotion list" are **the same bit**. There is no promotion object type, no per-promotion relation, no seller-scoped promotion authority, and no separation between the person who authors a rule and the person who can fund it — while `22:558-562` (§AP) requires exactly that separation for "large discount, platform-funded campaign, seller subsidy above threshold" and `22:564-568` (§AQ) lists ten distinct permissions. The write guard that would have been the second line is a stub: `OpenPromotionUseCaseGuard.EnsureCanMutateAsync` returns `Task.CompletedTask` (`OpenPromotionUseCaseGuard.cs:11`), registered for every mutation (`PromotionModule.cs:40`, used at `PromotionDirectory.cs:128,230,256,271,317`). The seller side is the mirror image: `party#view` (`SellerPanelAccess.cs:94-109`), i.e. "may see the seller's party", is the same permission that authorises creating a campaign — so a seller's read-only staff (or any party member) can commit the seller's money. Full analysis in §5. |
| **Already mitigated?** | **No.** `05:1006` parks "Approval/authorization state (`who may approve`, role names)" in SpiceDB and `05:1012` declines RLS, which is correct — but the design adds eight new economic capabilities (publish, funding split, budget attach, coupon revoke, limit change) and specifies no permission for any of them. `03:235` records D12 as "authorization is panel-level only" and rates it CONSTRAINS rather than BLOCKER, which understates it once funding exists. |
| **Residual mitigation required** | The relation set in §5.4: a `promotion` object type with `seller_owner` / `platform_owner` / `viewer` / `editor` / `publisher` / `funding_admin`, a `campaign_budget` type with `manager` / `viewer`, and `OpenPromotionUseCaseGuard` replaced by a real `IAuthorizationGuard` check on the specific promotion id. `party#view` must stop being the seller write permission. |
| **Proof** | `P0-31-AC06` (exclusive best-of) is the natural carrier: a user holding only `promotion#viewer` receives Deny on publish and on `funding_admin`, and Deny (not Unavailable) is distinguishable in the audit sink. |

### SEC-11 — Reservation starvation: budget can be held, not stolen

| | |
| --- | --- |
| **Severity** | **MEDIUM** |
| **Asset** | A4 |
| **Attack path** | Reservations consume the pool for `limit_reservation_minutes` (default 30, `05A:129`) and only a TTL sweeper returns them (`05:741-760`). There is no cap on how many reservations one actor may hold, and `attempt` is caller-controlled (SEC-04). An attacker (or an ordinary user with an abandoned-cart habit) creates K carts, reserves the last units of a campaign budget, and never commits. Because the per-customer limit counts reservations (`05:629` increments `reserved_count` for scope kinds `customer`, `version`, `coupon`), a single customer is bounded by `max_per_customer` — but `max_per_customer` is **nullable** (`05A:126`) and a platform-funded automatic promotion normally has none, so the bound is absent exactly where the budget is largest. The sweeper race itself is **mitigated**: `FOR UPDATE SKIP LOCKED` on a partial index, one row per transaction, lock order budget → counter → redemption, and a conditional `UPDATE … WHERE state='reserved'` (`05:741-760`, `05:633-658`, `05:770-772`) — two reapers, or reaper vs `Commit`, produce exactly one transition. |
| **Already mitigated?** | **Partially.** The reaper race is properly closed (above), and `ck_campaign_budgets_not_oversubscribed` is a genuine second net (`05A:914-915`). The gap is admission control, not concurrency: nothing bounds how much one actor can hold at once. |
| **Residual mitigation required** | (a) A per-actor in-flight cap: at most N reserved rows per `(version, customer|checkout session)`, enforced by a partial unique index rather than a check-then-insert. (b) A budget-level "reserved share" alert: `reserved_amount / budget_amount > x` without matching commits is a named anomaly (§BB "future budget/usage anomalies"). (c) A shorter TTL for automatic (code-less) promotions, where abandoning a reservation costs the attacker nothing. (d) `ReleaseReason.Superseded` must be bound to "new attempt on the same checkout session" so re-attempting releases rather than accumulates. |
| **Proof** | `P0-32-AC06`: 100 checkout sessions from one actor reserve at most N units; a concurrent commit + reaper run on the same row yields exactly one state transition and `reserved_amount` returns to 0 (independent oracle: sum over redemptions). |

### SEC-12 — Coupon code uniqueness is per database: marketplace squatting and a coupon-existence oracle

| | |
| --- | --- |
| **Severity** | **MEDIUM** |
| **Asset** | A4, A6 (code existence) |
| **Attack path** | `ix_coupons_code` is unique and unconditional (`05A:683-684`), and the design states the reasoning: "`coupons.code` is unique per database; in `SingleStore` one database is one tenant … In `Marketplace` one deployment database serves the marketplace" (`05:79-82`). In Marketplace, the marketplace **is** one database, so the seller-tier namespace is global: seller A registers `NOWRUZ` for a `seller_bound` coupon and seller B can never use it — a cheap, permanent denial against a competitor's planned campaign, repeatable across the calendar. The same index is an existence oracle: the duplicate-key error on create tells a seller that a code exists, and therefore that *some* campaign uses it, without ever entering the evaluation path (so SEC-05's rate limit does not apply). |
| **Already mitigated?** | **No.** The design asserts uniqueness is "database-local, and that is correct" (`05:79`) but reasons only about *tenant* isolation, not about *seller* isolation inside a marketplace. `05A:679-681` states the code must never reach logs; it says nothing about the create-time collision channel. |
| **Residual mitigation required** | (a) Scope the uniqueness: `UNIQUE (code, coalesce(seller_party_id, zero-uuid))` so a seller's code collides only with its own, while platform `shared` codes stay globally unique; or prefix seller codes with a per-seller namespace at normalisation. (b) Return the same opaque `CouponCodeUnavailable` for "taken" and "invalid request shape" so creation is not an existence oracle. |
| **Proof** | `P0-21-AC06` variant: seller B creates `NOWRUZ` after seller A ⇒ accepted; both resolve to their own promotion; a platform `shared` `NOWRUZ` still collides. |

### SEC-13 — Redemption funding records the amount but not the payer

| | |
| --- | --- |
| **Severity** | **MEDIUM** |
| **Asset** | A2 seller money, A8 ledger integrity |
| **Attack path** | `promotion_redemptions` carries `funding_platform_amount / funding_seller_amount / funding_partner_amount` and a `CHECK` that they sum to `benefit_amount` (`05A:717-719,747-748`) — but the row has **no `seller_party_id`** (only `customer_party_id`, `organization_party_id`, `cart_id`, `checkout_session_id`, `order_id`, `05A:710-714`), and `promotion_redemption_rewards` is keyed by `redemption_id, reward_id` only (`05A:841`). So the ledger can assert *that* a seller funded 4 000 000 of a benefit, and cannot say *which* seller. A multi-seller cart (P0-30 targets "× n under `any`", `05:1049`) produces one redemption with a seller-funded amount and no way to split it across the sellers whose lines it discounted. §Q's requirement is attribution, not aggregation: "Promotion preserves funding **evidence** … for later settlement/accounting" (`22:320-333`). `05:487-491` then pushes per-line attribution entirely out to the Order snapshot, which is a different system with a different owner. |
| **Already mitigated?** | **Partially.** The sum invariant is enforced and is the right net; `05:487-491` is explicit that the design chose configuration-time ratios + claim-time amounts and dropped per-line detail on purpose. What is lost is payer identity, which no downstream system can reconstruct from `promotions.seller_party_id` once P0-30 is in play. |
| **Residual mitigation required** | Add `seller_party_id` (nullable for platform-only) to `promotion_redemptions` and to `promotion_redemption_rewards`, and add to the publish validation: a version with a non-null `scope_seller_party_id` may not produce a redemption spanning more than one seller. (This is the same column SEC-02 needs, so it is one change, not two.) |
| **Proof** | `P0-29-AC05` (financial reconciliation, already required) extended to assert per-seller funding sums against an independently computed settlement split; `P0-30-AC06` for the multi-seller rejection. |

### SEC-14 — The closed operator set is not representable in the node table

| | |
| --- | --- |
| **Severity** | **MEDIUM** |
| **Asset** | A5, A8 (config integrity that later becomes evidence) |
| **Attack path** | `comparison_operator` allows `eq, neq, lt, lte, gt, gte, in, not_in, between, exists` (`05A:289-291`) and the per-family arms *explicitly permit* `in`/`not_in` for `target`, `context` and `party` (`05A:315-317`, `05A:318-323`) and `between` for `money` (`05A:333-339`). The node row has exactly one value column per type — one `value_uuid`, one `value_text`, one `value_amount`, one `value_int_secondary` (integers only) (`05A:251-259`). Therefore `target in (offer1, offer2)` and `cart_subtotal between 1 000 000 and 2 000 000` **cannot be stored** in the schema that is supposed to be the integrity guarantee. Two outcomes, both bad: the implementation packs delimited strings into `value_text` (reintroducing exactly the parse surface §AX and `02B:39-40` exist to eliminate — and a delimiter collision becomes a silent eligibility widening), or the operator is silently dropped at load and `PredicateUnknown` never fires because the row is structurally valid. |
| **Already mitigated?** | **No.** The design's own claim is the opposite: "A leaf whose family has no fact is impossible" and "the correct value column [is] required" (`05:322-334`). The `CHECK` enforces *presence*, not *arity*. |
| **Residual mitigation required** | Either (a) remove `in` / `not_in` / `between` from the closed operator set and express set membership as N sibling leaves under `any` (which the node table already supports and bounds at 256), or (b) add `value_list_uuid uuid[]`, `value_list_text text[]`, `value_amount_secondary numeric(19,4)` and a matching `CHECK` arm, and forbid delimiter-encoded values at load. Option (a) needs no DDL and is the P0-correct choice. |
| **Proof** | `P0-02-AC03` (boundary) extended: a category predicate naming three categories is stored as three leaves, round-trips exactly, and a row using `in` with a single value is rejected at load with `PredicateUnknown`. |

### SEC-15 — The order snapshot records one promotion while the design stacks many

| | |
| --- | --- |
| **Severity** | **MEDIUM** |
| **Asset** | A5, A8, refund truth |
| **Attack path** | The design stacks 1..n promotions and requires "An `Order` snapshots `(PromotionId, PromotionVersionNumber, rewards, funding, evidence)`" (`02B:27-29`), and §Z requires exactly that list (`22:410-423`). The consuming code today does not: `OrderLine.FromCheckout` receives `promotion.Applied.FirstOrDefault()?.PromotionId / Name / CouponCode / DiscountKind` (`CheckoutDirectory.Reservations.cs:286-292`), and the audit already flags it as D8 — "Extra applied promotions in a stackable chain are silently dropped from the snapshot" (`03:99-100`, `03:231`). The design does not assign this fix to anyone: Promotion "does not own … order snapshot (Order)" (`02B:9-11`), and no deliverable in `06` adds the multi-promotion snapshot shape. After the design ships, a two-promotion stack stores one promotion and the full stacked amount: a dispute or a partial refund cannot tell which promotion funded which line, and a seller can argue their promotion was never the one applied. |
| **Already mitigated?** | **No.** It is *named* as a requirement in `02B:27-29` and *not owned* by this campaign. The version-identity half is addressed (`PromotionVersionNumber` in the snapshot contract); the multiplicity half is not. |
| **Residual mitigation required** | A concrete Order-side deliverable in the same change (or an explicit blocking dependency): `order_line_promotions` (line id, promotion id, version, applied rank, benefit, funding split), replacing the single-column snapshot, with the existing single-promotion column retained for v1 compatibility. Until it exists, the P0 engine must limit a cart to one applied promotion per line — a deliberate restriction, not an accident. |
| **Proof** | `P0-24-AC05` (stackable coupon + automatic, reconciliation family): the order snapshot contains two rows with benefits summing to the engine's `TotalCustomerBenefit`, read back by an independent query. |

### SEC-16 — Coupon codes in evidence, events and logs: policy without mechanism

| | |
| --- | --- |
| **Severity** | **MEDIUM** |
| **Asset** | A3, A6 |
| **Attack path** | §K: "Do not log full sensitive/private coupon codes unnecessarily. Prefer hashed/redacted operational logs" (`22:247`). The design records this correctly as a *not-stored* item — "Coupon-code plaintext in logs, and full codes in any event payload — §K: 'do not log full sensitive/private coupon codes' … none — logging policy" (`05:1009`) — i.e. a policy with no mechanism. Meanwhile three channels carry the code: `PromotionEvaluationResult.Evidence` (`06:49`), `AppliedPromotion.CouponCode` which the order snapshot copies (`CheckoutDirectory.Reservations.cs:290`), and the request object itself (`06:28`). Any OpenTelemetry span or structured log that serialises the request or the result emits the code by default — and the request is already the thing that gets attached to exception logs when evaluation throws. For a `unique`/`customer_bound` code that is the redemption credential (§J: "Coupon/code is a **trigger/claim**", `22:213-227`), a log is a leaked bearer secret. |
| **Already mitigated?** | **Partially.** The redemption row stores `coupon_id`, not the code (`05A:707`), and the code never enters the claim. There is no redaction attribute, no allow-list of serialisable fields, and no test. |
| **Residual mitigation required** | A `[Redact]`-style contract attribute (or a custom `JsonConverter`) on every code-bearing member of the V2 request/result/evidence records, plus a log-scrubbing test that asserts a code submitted in a failing evaluation does not appear in the captured log sink. Events carry `coupon_id` only (§AZ, `22:646-652`). |
| **Proof** | `P0-20-AC06` variant: submit a known code, force a failure, assert the code string appears zero times in the captured telemetry; assert the event payload carries `coupon_id`. |

### SEC-17 — HTTP percentage heuristic: a mistyped value silently becomes 100 % off

| | |
| --- | --- |
| **Severity** | **LOW** |
| **Asset** | A1/A2 (unintended economic shape) |
| **Attack path** | `PromotionMutationNormalizer` decides the unit by magnitude: `input.DiscountValue > 1 ? value / 100 : value` (`PromotionMutationInput.cs:57-59`). So `1` means 100 %, `0.4` means 40 %, `40` means 40 %, and `1.5` means 1.5 %. A seller intending "1 rial off" in the wrong kind, or a UI that sends `1` meaning "1 %", gets a full-price discount — validated as legal by the domain (`percentage in (0,1]`, `PromotionDefinition.cs:197-236`) and by the new `CHECK percentage_rate <= 1` (`05A:454`). Every layer says yes. |
| **Already mitigated?** | **No.** The new schema constrains the *stored* rate, not the wire interpretation; the normalizer is unchanged by the design and the design does not touch the HTTP body (`06:162-172` adds new contracts, not a new mutation shape). |
| **Residual mitigation required** | Explicit unit in the write contract (`rate` vs `percent`, never inferred), and a publish-time warning gate for `percentage_rate = 1` with a typed acknowledgement (§AM "Guardrails against dangerous configs"). |
| **Proof** | `P0-07-AC03` (capped-percentage boundary) extended to the wire interpretation; `P0-20-AC03` for the single-use coupon case. |

### SEC-18 — Admin promotion list is unpaged, unscoped by authorization, and readable in bulk

| | |
| --- | --- |
| **Severity** | **LOW** |
| **Asset** | A5, A6 |
| **Attack path** | `ListForAdminAsync` materialises every row ordered by `UpdatedAt` with an optional seller filter, no paging, no projection limit (`PromotionDirectory.cs:279-296`), and `ListForSellerAsync` does the same per seller (`:136-148`). Authorization is a single panel check, not a `LookupResources` filter (§O: "Admin/Seller/B2B lists must not N+1 `Check` per row", `05-spicedb:317-332`), so any holder of `tenant#view` reads the whole campaign book — including competitor targeting, when the same database serves a marketplace. Once trees exist, the list response carries condition trees and reward sets, i.e. other sellers' commercial strategy. |
| **Already mitigated?** | **No.** `06:164` says "Existing `Get/List` queries keep their shapes", which preserves the defect by design. |
| **Residual mitigation required** | Authorization-aware query composition (`LookupResources` → id pre-filter) and a hard page cap; a seller list returns only promotions whose `seller_owner` relationship the caller holds. |
| **Proof** | `P0-04-AC06` variant: seller A's list returns zero rows of seller B; page size is bounded for any caller. |

---

## 3. Findings the current design already mitigates (recorded so the register is complete)

These were examined as attack paths and are genuinely answered by a design clause. They are not
findings; they are the mitigations I verified, with the clause.

| Attack | Clause that answers it |
| --- | --- |
| SQL/expression injection through a rule ("price = 1 OR 1=1") | No expression string, script or executable JSON exists anywhere: `02B:39-40` ("data-only. **No expression strings, no script, no arbitrary code**"), `05:1001` ("permanently forbidden"), and every value is a typed column with a `CHECK` (`05A:294-339`). There is no dynamic SQL in the design at all. |
| Depth/node bomb (stack overflow, quadratic evaluation) | Depth is **structural**, not validated: `depth CHECK 1..8`, composite FK `(parent_node_id, parent_depth) → (node_id, depth)`, `CHECK parent_depth = depth - 1` ⇒ every edge increases depth by exactly one and a cycle is arithmetically impossible (`05A:265-273`, `05:375-392`); node count bounded at 256 by the declared column plus a publish-time count in the same transaction (`05:394-403`). |
| Percentage / fixed amount exceeding the base, negative line total | Configuration: `percentage_rate > 0 AND <= 1`, `amount > 0`, `cap_amount > 0` (`05A:454-458`). Claim: `benefit_amount >= 0` (`05A:738-739`) and funding amounts non-negative (`05A:742-745`). Evaluation: legacy clamp preserved (`PromotionDefinition.cs:475-477`), and `RewardExceedsBase` is a named code (`06:195`). |
| Funding arithmetic drift (discount ≠ who paid) | Ratios must sum to exactly 1 at three levels (`05A:86-96, 188-198, 500-510`) and claimed amounts must equal the benefit (`05A:747-748`) and the sum of reward rows (`05A:124-129` verification query). |
| Double-spend of a limit under concurrency (two tabs) | Reserve-at-commit, `FOR UPDATE` on the budget row then the counter in a fixed global order, one statement per row, `READ COMMITTED`, loser gets a typed `ClaimRejected` result rather than a partial claim (`05:633-733`, `02B:120-125`). The narrated two-transaction trace is the right acceptance evidence. |
| Duplicate claim from a duplicated idempotency key | `INSERT … ON CONFLICT DO NOTHING` + re-read returning the same claim; `23505` mapped to `ClaimConflict`; `Commit` with a different `order_id` is a conflict, `Commit` on `committed` with the same order is a no-op (`05:765-773`, `06:96-99`). |
| Reaper racing `Commit`/`Release` | `FOR UPDATE SKIP LOCKED` on a partial index, one batch item per transaction, same lock order, conditional `UPDATE … WHERE state='reserved'` ⇒ zero rows means it already moved (`05:741-760`). |
| Cross-tenant promotion leak | Isolation by database selection (`05:64-96`); `context.tenant` predicate fails closed; §BC "Cross-tenant promotion leak — Yes, deny … Admin alert" (`22:690`). Correct for its mechanism — with the residual that SQL `CHECK` can never enforce a row from another database (nothing to check), and that `_ = tenantId` is ignored in every directory method (`03:234`), so the guarantee rests on connection resolution alone. |
| PSP webhook forging a discount | §W/§AA: "Payment must not independently apply coupon or promotion" (`22:386,425-429`); the PSP has no promotion capability, and the only promotion-visible edge is `ReleaseReason.PaymentFailed`, which releases rather than grants. |
| Clock manipulation for expiry | `EffectiveAt` is supplied by the application clock, never the client (`22:470-476`); validity is start-inclusive/end-exclusive in the domain (`PromotionDefinition.cs:394-398`). |
| Evaluation cache serving stale eligibility at checkout | `02B` keeps the candidate snapshot read-only and the claim cites a resolved version id (`05:680-683`); §BA is explicit that "Authoritative checkout evaluation must **not** trust stale cached eligibility when limits/redemptions are scarce" (`22:654-664`). Residual cross-node staleness of the *candidate set* (D13) is a correctness/cache-invalidation issue outside this review's money path. |
| Silently changing what a sold order means | `PromotionVersion` rows are append-only by state machine (`Published → Retired` only, `05:255-264`) and orders cite a version number (`02B:27-29`). The *tamper* half is SEC-08. |

---

## 4. Authorization model: what exists, and what this design requires

### 4.1 What actually exists today (verified in source, not in prose)

The live schema is `FoundationAuthorizationSchemaProvider`, `SchemaVersion => 3`
(`src/backend/Modules/AccessControl/Tooba.AccessControl.Infrastructure/Authorization/AuthorizationAdapters.cs:13`),
whose text is five object types and five relations (`:17-43`):

```text
definition user {}
definition tenant     { relation member: user                  permission view = member }
definition party      { relation member: user                  permission view = member  }
definition role       { relation member: user }
definition capability { relation granted: user | role#member   permission allow = granted }
definition category   { relation handler: user | role#member   permission handle_orders = handler }
```

- **There is no `promotion`, `coupon`, `seller`, `offer`, `organization`, `campaign_budget`, or `service`
  object type.** Zero relations in the real schema concern promotions. `docs/architecture/05-spicedb-authorization.md`
  lists `Promotion` only as an *example* resource in a P00 candidate model (`05-spicedb:76-95`, "Exact schema:
  `NEEDS_LATER_P00_DETAIL`" at `:166-170`), and `38-spicedb-authorization-foundation.md:64` states the
  foundation is "user + tenant `member`/`view`, plus `party` `member`/`view`… Catalog/Order permissions are
  not included". `03:251-253` (audit, "what I could NOT verify") records that the promotion SpiceDB schema
  was never inspected — this section closes that gap.
- **Admin promotion authority today = `tenant#view`.** `AdminPanelAccess.RequireAuthorizedAsync` builds
  `AuthorizationCheck { Resource = tenant:{tenantId}, Permission = View }` and requires `Allow`
  (`AdminPanelAccess.cs:32-53`), with `Unavailable` → `AdminAuthorizationUnavailable` and Deny →
  `AdminAuthorizationDenied` (`:55-60`). Since `tenant.view = member`, the permission that lets a user
  *browse a storefront tenant* is the permission that lets them publish a promotion and (per
  `06:171`) set a campaign budget limit.
- **Seller promotion authority today = `party#view` on the header-supplied seller party.**
  `SellerPanelAccess.AuthorizeActorForSellerAsync` checks `party:{sellerPartyId}#view`
  (`SellerPanelAccess.cs:94-109`). The party id comes from the `X-Tooba-Seller-Party-Id` header
  (`:14,65-74`) and is *not* trusted by itself — it is verified against the actor, which is the correct
  pattern (`:63-64` "this value alone does not authorize"). But the relation chosen is a **read**
  permission, so there is no distinction between "may look at the seller" and "may spend the seller's
  money", and no `seller_operator` / `promotion_manager` relation exists.
- **The module-level write guard is a stub.** `OpenPromotionUseCaseGuard.EnsureCanMutateAsync` returns
  `Task.CompletedTask` and its own comment says "the SpiceDB matrix is not locked here"
  (`OpenPromotionUseCaseGuard.cs:5-12`). It is the DI default (`PromotionModule.cs:40`) and is invoked on
  every mutation (`PromotionDirectory.cs:128, 230, 256, 271, 317`), so the seam exists and returns allow.
- **Failure semantics are correct and should be preserved.** `Unavailable` is never rewritten to Deny and
  never to Allow (`38-foundation:48-56`); the Host maps it to a distinct error code (`AdminPanelAccess.cs:55-58`).
- **What the design already assumes correctly:** it parks authorization state in SpiceDB, not in a column
  ("Approval/authorization state (`who may approve`, role names) … SpiceDB", `05:1006`), and it declines
  RLS (`05:1012`). Neither creates a second authority. `22:562` is explicit: "SpiceDB governs who can
  create/approve/activate. Do **not** hardcode role names."

### 4.2 The gap, stated as a permission matrix

Capability × who may hold it, as the architecture demands (`22:564-568`) vs. what the schema can express today:

| Capability (design surface) | Required holder | Expressible today? |
| --- | --- | --- |
| view promotion (own) | seller staff, admin | only as `tenant#view` (admin) / `party#view` (seller) — no per-promotion scoping |
| create / edit draft (own) | seller staff with promotion rights, admin | **no** — `party#view` conflates read and write |
| publish version (immutable snapshot) | admin, or seller within policy | **no** relation |
| activate / pause | admin | **no** relation; same bit as view |
| manage coupon / revoke | admin; seller for own codes | **no** relation |
| **set funding split** | admin only (platform money), seller only `seller=1` | **no** relation — this is SEC-01 |
| **set / raise campaign budget limit** | admin only | **no** relation — `06:171` offers it under "Admin / Seller" |
| view usage / funding | admin; seller for own | **no** relation |
| approve high-impact campaign (seller subsidy > threshold, platform-funded) | a second person | **no** relation, **no** approval step at all (`22:558-562`; `05:259` publish requires only validation) |
| simulate preview against a customer fixture | admin only | **no** relation — this is SEC-09 |

### 4.3 Why adding these is not optional for P0

Three of the P0 CRITICAL/HIGH findings (SEC-01, SEC-09, SEC-10) are not code defects; they are a missing
authorization model. The design's own §AP requirement — separation between authoring and funding — cannot
be expressed at all in schema v3, because a single `tenant#member` bit carries every capability. The
design also introduces `promotions.funding_*_share` (a value that decides who pays) and
`campaign_budgets.budget_amount` (a value that decides how much) with no gate, and `05A:879-931` gives a
budget row no owner to gate against.

### 4.4 Proposed relations (this is a proposal, not a claim about existing state)

Two new object types, **eight new relations**, no new subject types (`user`, `party`, `tenant`, `role`
suffice; a `seller` type is not required — a seller *is* a `party`, and inventing a second seller identity
would fork the source of truth that `PartyMembershipProjectionHandler.cs:31` already writes).

```text
definition promotion {
  relation seller_owner:   party                 // set at create; immutable after publish
  relation platform_owner: tenant                // set for platform-funded/multi-seller campaigns
  relation viewer:         user | role#member
  relation editor:         user | role#member    // draft edit only
  relation publisher:      user | role#member    // publish + activate + pause
  relation funding_admin:  user | role#member    // set funding split; attach campaign budget

  permission may_view      = viewer + editor + publisher + funding_admin + seller_owner->member + platform_owner->member
  permission may_edit      = editor + publisher + funding_admin
  permission may_publish   = publisher + funding_admin
  permission may_fund      = funding_admin            // NOT seller_owner
}

definition campaign_budget {
  relation manager: user | role#member
  relation viewer:  user | role#member
  permission may_set_limit = manager
  permission may_read      = manager + viewer
}
```

Rules that come with it:

1. `seller_owner` implies **no** funding authority (`may_fund` excludes `seller_owner->member`) — this is the
   single clause that closes SEC-01 structurally rather than by validation.
2. A `coupon` needs no new type if revocation authority inherits: `promotion#funding_admin` + `promotion#publisher`.
   If coupon management is delegated to a narrower group later, that is a ninth relation
   (`coupon#parent: promotion` + `coupon#manager`), explicitly **not** part of this count.
3. The seller write path must stop using `party#view`: `party` gains no new relation (its `member` already
   means "staff"), and the promotion check becomes `promotion#may_edit` on the specific promotion id, so
   the check is per-resource rather than per-tenant.
4. `OpenPromotionUseCaseGuard` is replaced by an `IAuthorizationGuard` check on `(promotion_id, permission)`,
   and the no-op implementation is deleted — not merely bypassed — because the existing tests construct it
   directly (`PromotionFoundationTests.cs:127`, `PromotionPanelTests.cs:74`,
   `CheckoutOrderFoundationTests.cs:292`), so leaving it in place guarantees a resurrection path.
5. `IPromotionSimulationContract` requires `promotion#may_fund` (i.e. admin) — this closes SEC-09.
6. Bootstrap: `platform_owner` for existing rows is a one-time provisioning step (P00 §W pattern,
   `05-spicedb:448-462`), and — noted as a real operational finding — the repository contains **no
   production writer** for `tenant#member`: the only writers are `AdminDevActorBootstrap.cs:126-129` and
   `MarketplaceAdminDevBootstrap.cs:28-31,90-93`, both Development-only. Either production seeds tenant
   membership out of band (undocumented here) or the admin promotion surface is unreachable in production
   and today's "working" admin path is dev-only. This needs an answer before P0 depends on it.

---

## 5. Considered and dismissed

| Candidate | Why it is not a finding |
| --- | --- |
| **XSS through promotion name / coupon code rendered in admin or storefront** | The design adds no new rendering sink and no `dangerouslySetInnerHTML`-equivalent; names and codes are data. Marketing copy is explicitly another module's asset (`05:1005`, §AG). A rendering bug would be a frontend defect, not a property of this engine. |
| **SQL injection through condition values / comparison operators** | Every value is a typed column; operators are a closed `CHECK` set (`05A:289-291`); there is no dynamic SQL, no `jsonb` path query, and no expression language. The design's decision to reject `jsonb` in favour of one typed node table (`05:301-312`) *removes* this class. |
| **Deserialisation gadget in a stored rule** | There is no polymorphic deserialisation: `node_kind`, `group_operator`, `predicate_family`, `predicate_fact`, `reward_kind` are all closed discriminators with `CHECK`s (`05A:294-339`, `05A:431-437`), and an unmappable row is rejected at load with `PredicateUnknown` (`05:337-338`). |
| **SSRF / external fetch during evaluation** | Evaluation is a pure in-memory function over supplied facts (`03:52` I5, `PromotionArchitectureGuardTests` forbids repository/DbContext access); the only outbound calls are contract reads to Party/Order/Fulfillment, addressed by tenant id, not by caller-supplied URL. |
| **Budget overspend through the "check only" pattern** | Explicitly rejected by the kernel and replaced by reserve-at-commit (`02B:120-125`), with a second database net (`05A:914-915`) and a narrated two-writer trace (`05:685-733`). Correct as designed. |
| **Two reapers releasing the same reservation / reaper vs commit race** | Mitigated — `FOR UPDATE SKIP LOCKED`, per-row transactions, one global lock order, conditional state transition (`05:741-760`). Recorded under SEC-11 as *mitigated*, with only the admission-control half retained as a finding. |
| **Negative line total from `LineTargetPrice` above the base price** | Mitigated twice: evaluation clamp (legacy invariant I7 retained) and `benefit_amount >= 0` at the claim (`05A:738-739`). The residual — "reject vs clamp when a reward exceeds the base" — is folded into SEC-11's neighbourhood as a guardrail question and does not merit a separate finding; `RewardExceedsBase` (`06:195`) already names it. |
| **`percentage_rate` / tier monotonicity violating `Σ allocations == discount`** | Mitigated: single rounding policy, half-away-from-zero at minor-unit scale, largest-remainder to the largest line (`02B:96-101`), plus the reconciliation `CHECK`s. |
| **Clock/timezone manipulation to extend a campaign** | §AE forbids client clocks; `EffectiveAt` is application-supplied (`22:470-476`), and validity is start-inclusive/end-exclusive in the domain. A server-clock attack is not a Promotion finding. |
| **Cache poisoning of the candidate snapshot (D13)** | Real, but it is pre-existing (`ScopedPromotionCandidateSource` is process-local, `03:236`) and the design neither worsens nor fixes it; authoritative checkout does not trust cached eligibility (§BA). A cache-invalidation defect, not a security finding for this design. |
| **`CheckoutPromotionAdapter` mapping an unknown `DiscountKind` to `PercentageOff` (D14)** | Already logged as a live defect (`03:237`), rated COSMETIC, and unreachable through the API (only two enum members exist). Listed here so the register shows it was seen; it is not a design finding. |
| **Seller staff impersonating another seller via the `X-Tooba-Seller-Party-Id` header** | Correctly designed: the header is context, not authority, and is verified against the actor through the authorization guard (`SellerPanelAccess.cs:63-64,79-122`). The *relation chosen* is the problem (SEC-10), not the header. |
| **`_ = tenantId` in every directory method (D11)** | Not exploitable inside the design's isolation mechanism (the tenant *is* the database, `05:64-96`), and adding a `tenant_id` column would create a competing mechanism the task forbids (`05:1010`). Noted only because it means no defence in depth exists if connection resolution is ever wrong. |
| **PII stored inside a condition tree (`value_text` for a segment label)** | The design stores ids and closed-set labels only, never customer attributes (`05:996`, "Customer history facts … a local copy would drift"). The exfiltration risk is the *evaluation channel*, not the storage — which is exactly SEC-09/SEC-06, so a separate storage finding would be padding. |
| **DoS by opening many carts to hit the reaper** | Postgres `SKIP LOCKED` batches of 100 on a tiny partial index (`05:746-757`) make this an operational scaling question, not an attacker-win: the attacker pays the same cart-creation cost as any customer, and no promotion money moves. |
| **Forging a payment-failure webhook to release a reservation** | The attacker can achieve the same by abandoning the checkout; release grants no benefit and only frees capacity. Recorded under SEC-11's mitigation, not as a distinct finding. |
| **Approval bypass (no approval step exists at all)** | Genuinely absent, but it is covered by SEC-10 (`publisher` vs `funding_admin` separation); counting it twice would inflate the register. §AP is cited there. |

---

## 6. Summary

### 6.1 Counts by severity

| Severity | Count | Ids |
| --- | --- | --- |
| **CRITICAL** | **2** | SEC-01, SEC-02 |
| **HIGH** | **8** | SEC-03, SEC-04, SEC-05, SEC-06, SEC-07, SEC-08, SEC-09, SEC-10 |
| **MEDIUM** | **6** | SEC-11, SEC-12, SEC-13, SEC-14, SEC-15, SEC-16 |
| **LOW** | **2** | SEC-17, SEC-18 |
| **INFO** | 0 | — |
| **Total** | **18** | |

### 6.2 Mitigation posture

| Posture | Findings |
| --- | --- |
| **Fully mitigated by the current design** (verified clause, no residual) | none of the 18 — the 12 items in §3 are mitigated attack paths, not findings |
| **Partially mitigated** (a net exists; a gap remains) | SEC-04 (uniqueness, not binding), SEC-08 (immutability by convention, hash not anchored), SEC-11 (reaper race closed; admission control absent), SEC-13 (sum invariant, no payer), SEC-16 (no code in the row, no redaction mechanism) |
| **Not mitigated at all** | SEC-01, SEC-02, SEC-03, SEC-05, SEC-06, SEC-07, SEC-09, SEC-10, SEC-12, SEC-14, SEC-15, SEC-17, SEC-18 |

### 6.3 What must close before P0 can be called secure-by-design

1. **Funding entitlement and payer identity** (SEC-01, SEC-13) — one new `seller_party_id` on versions and
   redemptions, one publish invariant, one budget owner column, one SpiceDB permission.
2. **Scope as a boundary, not a predicate** (SEC-02) — a non-authorable `scope_seller_party_id` applied as
   an evaluator-level intersection.
3. **The authorization model in §4.4** (SEC-10, SEC-09) — 8 relations, 2 object types, and the deletion of
   `OpenPromotionUseCaseGuard`.
4. **Evaluation truth rules** (SEC-06, SEC-07, SEC-14) — three-valued semantics, the backfill's
   `coupon_binding` leaf, and an operator set the node table can actually store.
5. **Claim integrity** (SEC-03, SEC-04, SEC-11) — request-digest binding, a server-owned `attempt` counter,
   and a display path that cannot mint a reservation.
6. **The abuse family in the acceptance matrix** (`AC06`, plus one cross-cutting block) — without it, none of
   the above has a place to be proved.

### 6.4 Proving command

```text
cd /d/Users/User/source/repos/SarvNewVer-opencode-iso-002 && wc -l docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/11-SECURITY-REVIEW.md
```

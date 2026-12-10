# TOOBA-S11-A — Economic benefits and bundle design preview
Status: ISSUED — DESIGN ONLY; STOP_FOR_OWNER_DESIGN_APPROVAL
Parent roadmap: docs/opencode/tasks/TOOBA-PROMOTION-S11-S17-COMPLETION-PLAN.md
Baseline: 86254993c173c1f8429b162669cc5c109f3c03b4 (must be ancestor of current branch tip; fast-forward only).

## Mission
Recover the existing Promotion design and deliver one coherent browser-reviewable design of the Benefits tab and paid economic bundle, using the existing preview and shared components. Do not implement the economic runtime in this task. Do not rebuild already accepted Conditions or Customers/Audience work. This is S11-A, not completion of S11 or S17.

## Fixed environment
- Existing branch opencode/iso-agents-002 and existing worktree only. No new branch/worktree, no reset, no force push, no rename.
- Reuse Host :5088 and Next :3000, existing authorized development databases; no new ports, hosts, database, Docker rebuild, migration, or destructive operations.
- Read repository AGENTS.md and applicable architecture/FE/AQ rules. Use installed ECC if available without installing new tooling or spawning new worktrees. Parallelize independent read-only audits and test design; one integration owner edits the shared preview. No overlapping file writes.
- Preserve S01–S10 source/evidence and residual status: S10 technical scope complete; canonical receipt, owner visual UAT and Marketplace seller browser pending. No fabricated PASS.
- Existing approved Conditions design: 19 families, independent rules, no new AND/OR/NOT controls in Conditions. Benefits reference existing stable rule IDs, never create/duplicate rules there. Keep existing customer targeting tree and memberships unchanged. A customer can belong to retail and wholesale groups simultaneously; group membership is not market and not a second membership level.

## Work
1. Audit the exact existing preview reward/tier/funding screens, owner tab decisions, canonical P01–P35, and source gates. Produce a small reuse/gap table; never invent a second engine or replace the existing screen wholesale.
2. Deliver a clear Benefits tab design using the existing route /fa/admin/promotions/design-preview. Show existing rule selection, add/remove benefit, concise summary, and combinations of benefits for one rule. Incomplete configurations must show actionable validation; draft save may remain available as designed, but do not fake publication or real persistence.
3. Preserve the nine approved benefit families: PercentageOff, FixedAmountOff, SetPrice, GiftProduct, GiftBundle, GiftChoice, ShippingDiscount, Cashback, LoyaltyPoints. Quantity/spend tiers and one-time/repeated execution are typed parameters, not additional independent engines. Demonstrate range 30–40 => 20% + one gift and every 30 qualifying purchased units => one gift, explicitly excluding gift quantity from triggers. Distinguish deferred credit/points from current payable. Mark external owner dependencies genuinely gated.
4. Paid economic bundle: design a set-price configuration using the shared catalog bundle reference per CATALOG-COMPOSITE-001; distinct financial behavior from GiftBundle and normal catalog bundle sale. Reuse existing bundle-price preview where appropriate; identify its proposed canonical SetPrice representation separately from GiftBundle, do not silently reclassify approved benefit semantics. Show fixed required components and quantities/UOM, optional choose-N configuration, bundle price/currency, complete/incomplete state, repeated bundles, availability and overlapping component handling. Illustrative case A=100k B=50k C=80k -> normal total 230k, proposed bundle 180k, discount 50k; use proper registered currency and label, never equate IRR and Toman. Show allocation/refund explanation as design, not real financial execution. For unresolved business policies (choose-N quantity semantics, repetition, component reuse, mixed sellers, unavailable gift/stock, stacking, rounding, refund), document choices and recommendation and visibly label unresolved. Do not set economic defaults without approval.
5. Reuse shared selectors: <=20 bounded options use AppMultiSelect where appropriate, larger sets AppGridSelectionDialog, server-side page <=20, explicit mutations <=200 where applicable; no huge ID arrays or browser expansion, no mock product IDs presented as real. Use existing reference APIs if already supported; any simulation fixture is clearly marked preview. No new production API in this task.
6. Use central Language Registry and shared resources/direction, not new FA/EN-only language switches or hardcoded Persian/English strings. Preserve RTL/LTR, accessibility, existing layout and currency formatting. No new dependency or architecture exception. Keep source files within repository guard limits; do not change guards or baselines.
7. Produce proposed owner decision register for economic bundle, tiers, reward target/trigger, stacking, coupon, funding, budget/limits, tax/payment/shipping and refunds. Explicitly separate existing owner decisions, architect proposals, and decisions still required. No actual checkout, publish, stock, funding, wallet/points or financial write.

## Pre-issued acceptance matrix (do not redefine after execution)
S11A-01 baseline and correct existing branch/worktree; source recovery/reuse table.
S11A-02 existing Conditions/Customers UI and behavior preserved; no production source/schema changes.
S11A-03 benefit editor selects stable existing rule and supports multiple benefits with clear incomplete state.
S11A-04 all nine benefit families accounted for, including correctly distinguished deferred benefits and dependency gates.
S11A-05 paid economic, free gift and normal sale use the same catalog bundle definition; distinct financial behavior, read-only component quantity/UOM and price/currency visible.
S11A-06 complete/incomplete, fixed/choose-N proposal, repeat and overlapping/availability policy visible; unresolved decisions not silently fixed.
S11A-07 example 230k -> 180k -> 50k and 30–40 qty => 20% + 1 gift demonstrated as illustrative preview; no false production claim.
S11A-08 scalable selector reuse and existing page boundaries; fixtures clearly identified.
S11A-09 RTL fa and LTR en plus existing registered-language resolution; desktop and narrow viewport; no new hardcoded locale mechanism.
S11A-10 focused typecheck/tests and one frontend build if preview source changed; actual browser screenshot evidence of benefits and bundle on existing Next :3000; record raw results and actual test counts.
S11A-11 decision register, source/evidence SHA, known baseline violations and actual diff/no new violations, remote verified.
S11A-12 no production economic activation, no migration, no real checkout or financial writes; stop for owner design review.
Each case PASS/FAIL/NOT_RUN with evidence. Owner design approval remains PENDING_OWNER; do not claim it. Do not run unrelated huge suites or replay accepted 15K/500K evidence as new tests. Run focused validation and build once; if blocked report exact blocker, no unbounded correction/rebuild loops. Do not alter timeouts or guards.

## Delivery
Commit and push all task source/design/evidence on the same branch before context exhaustion; verify remote SHA. Use docs/opencode/tasks/TOOBA-S11-A/ for evidence and decision register. Provide final report:
STATUS: STOP_FOR_OWNER_DESIGN_APPROVAL or BLOCKED
BASELINE SHA / FINAL COMMIT SHA / REMOTE SHA / PUSH STATUS
Changed files and production-scope confirmation
S11A-01..12 matrix with evidence references
Actual typecheck/test/build and browser results
Preview URL: http://localhost:3000/fa/admin/promotions/design-preview
Screenshots / owner decisions required / residual blockers
Do not start S11-B, S12 or any economic engine implementation.

## Owner-approved amendment — PROMO-LANG-001 (2026-12-10)

Mandatory in S11-A; canonical decision: docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md §13 (commit f77c796ffcd41a859567e2b7887df61d21590437). Supersedes any interpretation that the existing FA/EN preview switch may remain. Refresh from the existing remote branch before finishing; preserve already produced evidence and do not restart unrelated work.

- Remove the standalone Persian/EN buttons in the preview header. Consume the application's current locale/context, actual central Language Registry, shared translations, direction, calendar and formatting. Existing hardcoded PreviewLocale/fixture language switch must not remain the authoritative interface language mechanism.
- Shared multilingual input is used only for customer-facing content (campaign display name, description and promotional copy in Basic, economic bundle display title in bundle configuration where applicable). No translation fields for internal rule names, coupon codes, eligibility, amounts, funding, limits or engine math. Reference titles come from the owning module. One campaign/bundle identity with translated text, never per-language economic rules.
- Language, market and currency remain independent; identical economic input yields identical eligibility and allocation under locale changes.
- Supplemental owner acceptance, in addition to the original unmodified S11A-01..12 matrix:
  - S11A-L01: header independent switch absent; current locale and registry used, no fixed two-language authority.
  - S11A-L02: shared multilingual content input and stable language IDs; no economic fields translated.
  - S11A-L03: actual RTL/LTR and a registered non-fa/en language when available; same sample economic result across languages. Explicit NOT_RUN/BLOCKED for unavailable language or resources; never fabricate acceptance.
- This is a design-preview amendment, not authorization for new economic runtime, schema changes, local environment changes or additional unrelated rebuilds. Include evidence for the three cases in the final report and stop for owner design approval.

## Owner-approved amendment — PROMO-BENEFIT-TARGET-001 (2026-12-10)

Canonical decision: docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md §14, commit 6d34ce43ea00d9eb57f3966531ab440b14b2da54. Apply to the S11-A design preview; preserve original evidence and acceptance criteria. If S11-A implementation has already stopped, report the delta against this decision for architect review instead of restarting unrelated work.

- Each independent rule is a selectable tab; show only its own condition summary and benefits, keyed by stable rule ID. Benefit editor does not create/manage rules. No new Goods tab and no new AND/OR/NOT UI for Conditions. Each benefit owns its target.
- Percentage and fixed-amount benefits have three target options: qualifying items from this rule; whole cart (platform/SingleStore) or all seller-owned items in cart (seller campaign); independently selected eligible items. Use owner-scoped shared selectors. Qualifying items option enabled only if the same rule has a valid product-selecting condition (Product/Variant/Brand/Category/Offer or selected-product quantity). Non-product conditions do not establish qualifying lines. Incomplete or ambiguous target is invalid, never silently expanded to all cart.
- Show context-sensitive cart labels and enforce design scope. The illustrative 3m seller A + 2m seller B basket yields 500k platform / 300k A / 200k B at 10%, absent other caps. Do not change existing condition fact scope, economic runtime, schema or owner policies.
- Supplemental design acceptance:
  - S11A-T01: independent rule tabs, stable per-rule benefits and read-only condition summary; no new Goods tab.
  - S11A-T02: matched-items option enabled for valid product selection, disabled for basket amount/weight/item count/first purchase alone; invalidated saved target shown as incomplete with no automatic expansion.
  - S11A-T03: correct platform, seller and SingleStore cart labels/scope; separate selected-item target and illustrative cross-item example; no cross-seller benefit.
- Record PASS/FAIL/NOT_RUN with actual design evidence, not production runtime claims. Other reward unit/repetition, gift, bundle and stacking details remain subject to their own owner decisions. No additional unrelated build/retest loop.

## Owner-approved amendment — PROMO-BENEFIT-PRICE-001 (2026-12-10)

Canonical decision: docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md §15, commit 05a5a5f7b306770bf8eb85a92e09741b44682d02. Apply to the same S11-A design scope; no production runtime change, no new task or unrelated rebuild loop.

- Percentage: select target per §14 and enter percentage; no unit/line calculation-basis selector. Amount cap belongs in Limits.
- Fixed amount: exactly two choices, per eligible unit and one fixed amount across all target items per benefit application. Do not offer per-cart-line basis. Use campaign currency and registered formatting. Keep repeat semantics separate; do not infer quantity/UOM or rounding policy not yet decided.
- S11A-P01: percentage editor shows target and percentage, no redundant basis field; amount cap remains in Limits.
- S11A-P02: fixed amount editor has exactly the two approved choices. Illustrative one-time application to 10 shampoo + 5 soap at 20,000 (one currency; adequate item prices; no caps) yields 300,000 per unit versus 20,000 across target items. Splitting/merging cart lines without changing relevant facts does not alter the result. No per-line option, no silent target expansion.
- Record design acceptance evidence or honest NOT_RUN; retain earlier matrix. Production math, allocation, rounding, returns and combination remain gated.

## Owner-approved amendment — PROMO-BENEFIT-SETPRICE-001 (2026-12-10)

Canonical decision: docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md §16, commit 38d2f76e8fe0baa619d87611aac8caad5499e545. Same S11-A design scope; preserve previous acceptance criteria and evidence; no new economic implementation or unrelated rebuild.

- SetPrice has two modes: special price per eligible unit (explicit OfferId selection only, superseding the earlier three-target proposal; see safety amendment below), and special total price for a paid economic bundle. Paid bundle uses the same catalog bundle definition as GiftBundle and normal catalog sale; financial behavior remains distinct. Both fixed required components/quantities and selectable choose-N bundles are owner-approved.
- Use existing shared Offer selection, owner scope, quantities/UOM, campaign currency and multilingual display title where applicable. No price increase when special price exceeds current authoritative price. Incomplete bundle does not receive bundle price; once/repeating application explicit, extra items outside a complete bundle do not receive that bundle adjustment; no unit double use within this benefit. Keep caps in Limits.
- S11A-SP01: both SetPrice modes and valid target/unit preview, including no price increase (100k normal, 80k special => 20k saving).
- S11A-SP02: fixed bundle component quantities and chosen total price (1 shampoo x100k + 2 soap x50k + 1 toothpaste x80k = 280k normal, 180k bundle => 100k saving); selectable bundle example choose 3 of 4; complete/incomplete, once/repeated and surplus-item states visible, no cross-owner expansion.
- S11A-SP03: explicitly distinguish approved modes from open choose-N distinct-type/unit semantics, overlap selection, UOM, stock, stacking, rounding, allocation and returns policies. Label illustrative assumptions; no fabricated execution evidence or guessed economic decisions. Retain S11A-01..12 and prior amendments, report design evidence or NOT_RUN.

## Owner-approved correction — PROMO-BENEFIT-SETPRICE-SAFETY-001 (2026-12-10)

Canonical decision: docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md §16.4, commit 3218fb59d0bf51722c15c77fe7021b1c9ab98c97. This supersedes the earlier SetPrice target proposal; percentage/fixed-amount targets are unchanged. Preserve historical acceptance evidence; any previous broad-target design is superseded, not a valid current PASS.

- Unit SetPrice: explicit authorized OfferIds only, one independently configured special price per Offer. Show authoritative current price, special price, reduction percentage and validation state. Do not expose matched-condition items, whole cart, Product/Variant/Brand/Category dynamic target, or implicit expansion. Brand/category filters may help search but never define the persisted target.
- Both paid bundle modes: explicit shared bundle offer/version, read-only component OfferIds and quantities/UOM from owner, and one total bundle price; no dynamic membership or auto inclusion of new matching offers. Maintain seller scope, shared bounded selectors, existing pricing authority and immutable publish boundary. Existing unsupported draft targets must be visibly incomplete, never auto-expanded.
- Show excessive-discount publication guard as a required financial-policy gate. Numerical threshold and authorization policy remain pending owner/finance decision; do not invent a threshold or claim enforcement. Runtime validation at publish/checkout must use authoritative price, ownership and policy, not browser input. No production implementation in S11-A.
- Supplemental design acceptance:
  - S11A-SPS01: unit editor only explicit Offer selection, independent per-Offer prices, current prices and calculated reduction shown; brand condition Samsung + price 8000 cannot implicitly target any Samsung Offer.
  - S11A-SPS02: both bundle types use explicitly selected OfferIds, retain total bundle price; no new matching Offer auto-included, no cross-owner selection; invalid existing broad target visibly rejected/incomplete.
  - S11A-SPS03: document financial guard, publish/checkout revalidation and negative runtime test plan; unresolved financial-policy thresholds explicitly pending, not fabricated PASS.
- Report actual design evidence or NOT_RUN. Do not run unrelated rebuild loops, do not change production schema or enable runtime; stop for owner design approval.

## Owner-approved correction — PROMO-BENEFIT-GIFT-001 (2026-12-10)

Canonical decision: docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md §17, commit 86cf0c61c854f78183574eae667aba66f517e2e1. Remove automatic same-purchased-item gift mode from the design; this supersedes older P08/same-mode proposals. Retain GiftProduct as one explicitly chosen authorized OfferId, independent of qualifying conditions. No inferred gift from matched items, cart, product/variant/brand/category, cheapest/most expensive purchase or dynamic membership. A search filter is not a persisted target. Do not auto-convert older same-mode drafts; show incomplete until an authorized Offer is explicitly selected. GiftBundle/GiftChoice are unchanged by this decision; quantity/repetition, stock, funding, refund policies retain their existing decisions/gates.

- S11A-G01: GiftProduct editor has no automatic same-item option, uses explicit Offer selector and existing scope/scale controls; works with either product or non-product conditions.
- S11A-G02: Samsung condition with 9 cables and 1 TV never infers the TV or any gift from the purchase; unsupported old same-mode draft is visibly invalid; no silent conversion or target expansion. Preserve historical P08 ID with superseded-mode disposition, not fabricated PASS.
- Report actual design evidence or NOT_RUN. No new runtime, schema, publication or local infrastructure changes. Preserve earlier acceptance matrix and evidence.


## Owner-approved clarification — PROMO-ITEM-PICKER-001

Canonical decision: docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md §17.1, commit 62c2be101907c6080e60625f2bd1ff31d37444ef. Use business-facing product selection labels for GiftProduct, GiftBundle components, paid economic bundle components and unit SetPrice; choose product, variant and supplier where needed, resolving to explicit authorized OfferId. Hide redundant variant/supplier controls only when the eligible choice is unique. Marketplace seller scope is fixed to that seller; platform must resolve authorized supplier explicitly when ambiguous; SingleStore uses its store scope. No dynamic reward target, implicit first/cheapest supplier, or new composite-SKU implementation. Supplemental S11A-IP01: demonstrate labels, exact offer identity and scope/ambiguity behavior in the design preview; report evidence or NOT_RUN. Existing shared selector limits and all prior decisions remain.

## Owner-approved superseding amendment — CATALOG-COMPOSITE-001 (2026-12-10)

Canonical architecture §18, commit f9d1a5a7158c3d1a6fe22cbddecba4d7df7032b4; roadmap amendment 95a9c83cff20e499fedbe9205184e5b234f20b77. This supersedes all prior S11-A instructions to author bundle composition inside a campaign (including SP02/SPS02/IP01 to that extent). Retain historical evidence and acceptance IDs; superseded design is not a current PASS.

- Design only: existing catalog product form concept with independent nature physical/digital/service and structure simple/bundle; downloadable product is digital, not service. Reuse existing shared product/variant selectors; fixed bundle components, quantities/UOM, same seller, no nesting. No independent bundle menu/module or inventory ledger. Show concept in existing design scope, not a production catalog editor or new route.
- Benefits: one shared bundle selector resolving explicit authorized bundle Offer/version, composition read-only; SetPrice economic total, GiftBundle gift count and existing repetition settings. Normal sale uses that same reference and owner price. Never duplicate/edit component composition in the campaign. Use explicitly labelled fixture while owner contract absent; disable real publication/execution. Keep prior safety and multilingual requirements.
- S11A-CB01: preview independent nature/structure; physical/digital/service simple and bundle concepts; existing simple items unaffected; first delivery fixed homogeneous physical same-seller only; choose-N, digital/service fulfillment and mixed fulfillment visibly gated. No fake implementation.
- S11A-CB02: same fixed bundle identity in normal sale, special price and gift; read-only components; illustrative availability 30 from 100 shampoo, 60 soap with 2 required, 80 toothpaste; no new component authoring inside campaign. Show price and gift behavior independently.
- S11A-CB03: document owner dependency graph and immutable bundle version/order snapshot, atomic all-component reservation, component/bundle concurrency, failure rollback, no nesting/mixed-seller. These are later runtime acceptance requirements, NOT_RUN here. Do not expand S11-A beyond design or perform new infrastructure/build loops. Stop for owner approval.


## Owner-approved amendment — PROMO-BENEFIT-GIFTCHOICE-001 (2026-12-10)

Canonical architecture §19, commit 12f52ec100e7b543cc427b559671520325ae2a5e. Simplicity and reuse: GiftChoice uses existing business-facing product picker, explicit authorized Offer identity and shared catalog bundle version; no new selector engine, independent gift module or duplicated bundle composition.

- Administrator selects explicit simple products or existing bundles, a fixed quantity per option, and the number of distinct options the customer may select. No dynamic brand/category target, inferred purchase gift, implicit supplier or repeated selection of the same option. Distinctness uses product/variant (or bundle/variant) identity, not OfferId alone; two sellers' offers for the same variant cannot circumvent the limit. Two units of one item may be authored as the fixed quantity of one option.
- Customer chooses available options, may change selection before order finalization; unavailable options disabled, no automatic substitution or selection. Server-side future enforcement must revalidate scope, entitlement, distinctness, count, pinned versions and atomic stock/availability; overlapping components must account for cumulative consumption. Existing funding/limits, no recursive gift trigger, and §18 owner gates remain.
- S11A-GC01: administrator design demonstrates 1 of 10 products, 1 of 3 existing bundles and 2 of 5 mixed options; use same picker and read-only bundle composition.
- S11A-GC02: customer preview rejects repeated option and same variant via another Offer, supports fixed quantity two in one option, disables unavailable options and permits changing selection without automatic replacement.
- S11A-GC03: explicitly document pending repeat-round semantics, insufficient available distinct options, waiver, checkout races, refund and funding; no guessed runtime defaults. Design only; actual owner/checkout enforcement NOT_RUN until implementation. Preserve previous acceptance evidence, no production changes or new build loop.


## Owner-approved amendment — PROMO-BENEFIT-SHIPPING-001 (2026-12-10)

Canonical architecture §20, commit 27f15dc92fbf5a51f778524c925ea6f15504119d. ShippingDiscount has three simple authoring choices: free shipping (same 100% rate), percentage, or fixed amount. Target is eligible shipping cost only, never product or catalog bundle. All eligible methods or explicitly selected valid Shipping method references, independent of COND-15 eligibility. Reuse shared selector, limits and funding; no new discount engine.

- Platform may cover authorized eligible shipping groups; seller only its own attributable shipping cost, SingleStore its store scope. No implicit attribution of consolidated shipping. Authoritative selected shipping quote/rate and ownership from Shipping/Checkout; re-evaluate on method/group/quote change; missing facts unknown/pending, never fabricate zero cost or confirmed free shipping. No negative shipping or reduction beyond eligible charge.
- S11A-SH01: preview three types, eligible methods all/selected, free=100%, 80k at 50% => 40k remaining, fixed 30k => 50k remaining, floor zero, no product-target selector.
- S11A-SH02: show A/B/C shipping costs 80k/120k/100k, platform free shipping => 0 when all eligible, seller A free shipping => 220k total remaining; method change re-evaluation and unresolved/missing quote state. Illustrative common currency only.
- S11A-SH03: clearly gate unresolved multi-group fixed amount basis, tax, consolidated allocation, stacking, rounding and returns for owner contract design. Actual execution and financial proof NOT_RUN in S11-A. Preserve prior evidence and acceptance IDs, no production runtime or new build loop.


## Owner-approved amendment — PROMO-BENEFIT-CASHBACK-001 (2026-12-10)

Canonical architecture §21, commit 59e969bb0c1974136ee232fc5cfe9ed14d7c8974. Cashback is deferred non-withdrawable purchase credit in the shared platform customer Wallet, not bank payout, current order discount or separate seller wallet. Two authoring types: percentage and fixed amount, using the three §14 targets and authorized seller/platform scope. Percentage base is eligible net goods after direct discounts, excluding shipping, tax and gift value. Existing funding and Limits tabs apply.

- S11A-CA01: two types and three targets; 5m goods minus 1m direct discount => 4m base, 10% => 400k future credit; payable unchanged by cashback. No implicit FX or seller-scope expansion.
- S11A-CA02: illustrative pending entitlement after successful payment, unlock after fulfillment and return-window expiry, purchase use only later with authorized sellers; no bank withdrawal, separate seller wallet or automatic credit in preview. Funding attribution remains distinct from consumption seller.
- S11A-CA03: explicitly gate real P32 execution on Wallet/Order/Returns/Settlement contracts and idempotent lifecycle proof; pending policies include fixed-amount application/repetition, prior credit spend basis, partial fulfillment/returns, late reversal, expiry, redemption scope/currency and settlement. No guessed financial defaults or reuse of refund-only port. Design evidence only; actual ledger/checkout execution NOT_RUN. Preserve previous acceptance and no unrelated rebuild loop.


## Owner-approved platform scope — PROMO-BENEFIT-LOYALTY-001 (2026-12-10)

Canonical architecture §22, commit 962b7495816150e6bc760b00aabe91a713e499d7. Owner explicitly approved shared platform-level points, not independent seller programs. Points ledger is separate from money Wallet and owned by the future loyalty club; Promotion only issues calculated award obligations and CustomerAudience stays independent.

- S11A-LP01: show one platform-level points program, no seller-specific points ledger or money conversion in Promotion. Preserve valid tenant and campaign scope.
- S11A-LP02: preview proposed fixed points and points per complete spend increment (100k => 10, 3.5m => 350), net eligible goods excluding tax/shipping/gifts, no reduction of current payable, and proposed deferred release after return window. Label these policy details as proposed for owner review, not independently approved by the platform-scope decision.
- S11A-LP03: P33 stays P2 gated until actual loyalty owner contracts and Order/Returns lifecycle proof; no actual award, ledger, membership upgrade or club implementation in this task. Keep other benefit paths independent. Report design evidence or NOT_RUN; preserve prior evidence and no unrelated rebuild loop.


## Owner-approved amendment — PROMO-COMPOSITION-SIMPLE-001 (2026-12-10)

Canonical architecture §23, commit 2f289d26f368bda05cb83235162c6bb753c44ac0. Keep nineteen conditions and nine benefit families, independent rules, two receipt modes, one campaign combinability option. Supersedes earlier complex stacking/priority UI proposals; no new tab, tier engine, volume engine, formula editor or manual benefit ordering.

- S11A-CS01: one-time/repeat selector only for economically meaningful benefits per §23 matrix. Percentage, unit SetPrice, ShippingDiscount and percentage Cashback have no repeat toggle; spend-based points have intrinsic calculation, not a second multiplier. Fixed amount, paid bundle, gifts, fixed Cashback and fixed points support repeat in design. Distinguish per-unit fixed benefit from repeat trigger; no double-counting. Example 30/60/90 => 1/1/1 once or 1/2/3 repeated gifts, no gifts counted toward qualification.
- S11A-CS02: demonstrate independent non-overlapping rules 10–29 => 10%, 30–49 => 20% + one gift, 50+ => 30% + two gifts. No independent tier UI or cross-rule relationship. Preserve marginal-tier pattern gaps explicitly rather than claiming all P01–P35 covered by non-overlapping ranges.
- S11A-CS03: multiple valid compatible benefits per rule and a single Basic checkbox "امکان ترکیب با سایر کمپین‌ها" default off. Off means best permitted campaign under approved comparison policy; on requires mutual permission and economic compatibility. Do not invent comparison of noncash rewards, pricing-conflict rules, competition scope or tie-break. Preview may show labelled examples; real best-deal execution gated.
- S11A-CS04: show fixed calculation sequence and correct placement of controls per §23; no manual ordering. Price/eligibility/selection/price adjustments/gifts/shipping/deferred Cashback/points; comparison uses pure evaluated candidates before final selection, no write. Preserve financial, owner, scale and legacy gates, previous acceptance IDs and evidence. Actual runtime NOT_RUN in design-only task.

# TOOBA — Funding tab: simple commercial coverage plan
Date: 2026-12-10
Status: PROPOSED_FOR_OWNER_APPROVAL. Planning only; no implementation authorization, no new task/build, no change to accepted evidence.
Baseline: 7a0845b747245669886849dd00706a7798691b9e on opencode/iso-agents-002.

## 1. Source recovery and gaps
- Existing preview: src/frontend/app/admin/promotions/design-preview/preview-funding.tsx already has seller/platform/partner/shared modes, basis-point split, per-reward funding and budget/consumption fields. Reuse it, not a new editor. It is a preview, not proof of real agreements or financial execution. Its old tier editor and stacking controls require alignment with approved §23; no new tier engine.
- Canonical docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md §§2,6,7,14–23: funding share belongs to each benefit; scope and currency, approved explicit item/bundle identities, shared platform wallet, shipping seller attribution, deferred loyalty and cashback, one combinability checkbox. Owner-approved decisions remain intact.
- Historical 08-FINANCIAL-POLICY-TABLES.md T06 and 09-DECISION-CLOSURE-REGISTER.md need reconciliation: T06.11 seller shipping default blocked and T06.12 seller cashback blocked are stale relative to latest §§20–21 allowing seller-scoped shipping and seller-funded shared-wallet credit subject to owner contracts. Issuer and funder are different; do not enable unsupported paths. T06.13 loyalty issuer remains platform; seller/partner financing of points is not yet approved. T06 partner restrictions and T06.17 rounding allocation require explicit reconciliation, not blanket permission. Historical files remain evidence, not the current policy source.
- Actual paths observed: Promotion DeferredPromotionRedemptionLedger.cs, SettlementOrderAccrualContracts.cs/SettlementOrderAccrualAdapter.cs, WalletRefundCreditPort.cs. These are not proof of promotion funding agreements, durable budgets or award contracts; do not reuse refund-only credit. Detailed source contract audit at S11 freeze; no local runtime claimed.

## 2. Authoring UX — proposed
- Funding answers only “who bears the cost?” Existing tab; default for all benefits + optional per-benefit override (read-only inherited summary until override selected; group by independent rule; stable rule/benefit IDs). No duplicated editable condition, reward value, limit or budget controls. Reset override to inherited explicitly. Store resolved shares and agreements in immutable published revision; default edit affects inherited drafts only, not prior orders.
- Four existing choices: platform 100%; campaign seller 100%; commercial partner 100%; shared. For SingleStore use business wording store/partner/shared where applicable, no fake distinct platform and seller accounts. Proposed defaults: platform campaign platform pays; seller campaign its own seller pays; only if authorized. No automatic assignment of liability to another party. Partner must resolve to actual authorized party/agreement, not arbitrary text or placeholder. First delivery one partner per benefit; multiple partners later if justified, not additional engine.
- Shared uses three shares (platform, seller, partner), each nonnegative, exact total 100%, authorized identities for positive shares. Zero share no obligation. Percentages are of actual benefit cost, NOT percentages of product price. Invalid, all-zero, absent or unapproved agreements block publication. Show exact sum, no silent normalization/clamping, use shared components/Language Registry, RTL/LTR and registered currency. Large lists use accepted bounded selectors, 20/page and 200 explicit mutations where relevant.
- Campaign-level partner/seller context may simplify selection, but marketplace platform campaigns with many sellers must use authorized seller slices and agreement scope; “seller share” is each relevant seller's own allocation, never a shared liability charged to arbitrary sellers. Display per seller in simulator; missing consent fails closed for affected candidate; no liability transfer without approval.
- Funding tab displays read-only budget/consumption summary if helpful; Limits owns campaign cap configuration (single source, no duplicate editor). Agreement limits from owner contract are separate constraints. Proposed initial no unbounded sponsor liability by accident; exact mandatory budget policy belongs to Limits review.

## 3. Financial model — proposed cost basis
| Family | Fundable amount | Notes |
|---|---|---|
| Percentage / fixed / unit SetPrice / bundle SetPrice | actual authorized goods reduction | after caps/floors, per currency and seller allocation |
| GiftProduct / GiftBundle / GiftChoice | authoritative agreed compensation for actual gift quantity | not automatic retail price or arbitrary cost from admin; shared bundle version, component allocation, stock |
| ShippingDiscount | actual reduction of authoritative eligible shipping charge | seller only attributable own share |
| Cashback | actual deferred credit face amount | platform wallet issues; funding party may be seller/platform or authorized partner only under real agreement; payable unchanged |
| LoyaltyPoints | separate integer award, monetary funding not presumed | club program/settlement contract required; no invented exchange rate, no seller point ledger |
All nine families use one resolved funding model. For gifts and loyalty where monetary obligation basis is unknown, gate activation. No free-item funding inferred from zero sale price. Never treat all nominal benefits as interchangeable in best-deal.

Example: eligible goods 1,000,000, discount 20%=200,000, split platform 25%, seller 75% => 50,000 and 150,000 (equivalent to 5 and 15 percentage points of base only in this example). If cap reduces discount to 120,000, shares 30,000 and 90,000. Separate gift with agreed compensation 60,000 and partner funding 100% adds 60,000 partner obligation, only when agreement exists. Example currency consistent; no implicit IRR/Toman conversion.
Exact minor-unit sums and deterministic residual policy, no zero-share charge or unapproved overcharge. Specific residual recipient needs finance approval/reconciliation with T04.5/T06.17; preserve historical immutable allocation. Tax, settlement commission and funder accounting are owner contracts, not guessed by Promotion.

## 4. Authorization and lifecycle
- Draft: author may configure only permitted parties; show pending authorization; no financial write. Publish: validate scope, agreements/version/effective dates, caps, currency, eligible benefit and finance policy; freeze resolved shares. Editing requires new version; no silent migration or automatic transfer of funding when agreement expires.
- Preview/cart: pure read estimates from authoritative facts; display pending/unavailable; no reserve, debit, wallet credit or settled claim.
- Commit: re-evaluate price/eligibility/authorization/capacity; use existing checkout/claim ownership and durable idempotent reservation of funding/quota under concurrency, before commitment; no imaginary cross-module atomic DB transaction. Separate owner boundaries with durable recovery/compensation and existing outbox. Insufficient funds exclude unaffordable candidate, requote/explicit acceptance; no automatic replacement payer.
- Order/payment: immutable per-order, per-line/benefit/seller/funder allocations and agreement revision. Consume/release using approved lifecycle and actual owner contract. Pending cashback and points are not current payable reductions. Failure/expiry/cancellation and duplicate requests do not double consume; release exactly once; partial returns reconcile against original allocation with Returns/Settlement, never current campaign terms. Exact consume timing and refund/restoration rules pending owner finance decision.
- Promotion owns configuration, eligibility, calculation and claim intent; Pricing/Offer, Shipping, Inventory, Wallet, Loyalty, Order, Returns and Settlement retain authority. No duplicate accounting ledger, cross-module direct SQL, fake success, or new infrastructure.

## 5. Delivery and dependencies
| Step | Work | Exit |
|---|---|---|
| Funding owner review (now) | approve four modes, default/override, party scope, basis, single-partner limit, budget placement | explicit decision; unresolved policies registered |
| S11-A | reuse preview; default+override, valid/invalid shares, sample allocation, permission pending, RTL/LTR | screenshot + focused acceptance, no financial write; same design task |
| S11 contract freeze | audit existing authority/agreements/settlement contracts, resolve T06 contradictions, typed immutable funding config, real draft persistence | approved contracts and create/save/reopen proof |
| S13 | pure benefit cost and exact allocation math, gift/shipping/credit gates | deterministic minor-unit sums and no unauthorized scopes |
| S14 | durable authorized funding capacity/claim lifecycle, publish/version validation, concurrency | idempotency, last-budget race, release and fail-closed proofs |
| S15 | real checkout quote/commit and simulator reuse | both editions, scoped seller and platform flow, changed quote |
| S16 | actual settlement, refunds, deferred wallet/points owner paths where available | reconciliation, no double funding, original allocations |
| S17 | integrated acceptance and release gate | approved evidence, residual external dependencies explicit |
Parallelize S13 pure computation and S14 persistence/owner contract work after S11 contract freeze; one integration owner; same branch, existing local hosts/ports, no new DB/branch, no unrelated repeated build.

## 6. Proposed acceptance (not run)
F01 four modes/default, simple SingleStore labels.
F02 inheritance across rules and independent benefit override/reset; stable identity, no duplicate composition.
F03 split exact 100%, reject 99/101/all-zero/negative/unauthorized; no hidden normalization.
F04 200k actual discount 25/75 => 50k/150k; cap to 120k => 30k/90k; exact residual, currency aware.
F05 marketplace seller A cannot fund B; platform multi-seller authorized seller slices; missing agreement, stale revision rejected.
F06 partner identity and agreement; no automatic payer substitution; gift cost pending if unknown.
F07 shipping owner allocation; shared wallet issuer distinct from funder; points nonmoney and gated.
F08 budget read-only in Funding, one editable cap in Limits; no duplicate financial setting.
F09 immutable draft/publish/history, no retroactive change; pending external owner gates visible.
F10 concurrency last-budget, retry same intent, changed-intent conflict, failed payment/expiry, compensation, partial return and settlement exactness; runtime NOT_RUN in S11-A.
F11 RTL/LTR, central Language Registry, bounded selection, both editions, all previous acceptance IDs preserved.

## 7. Owner decisions to close
1. Default+override and four modes, one partner per benefit initially.
2. Shared funding percent of actual cost, platform campaign/platform default and seller campaign/own seller default; SingleStore mapping.
3. Budget configuration in Limits, read-only summary in Funding; mandatory budget/partial award policies in Limits review.
4. Gift agreed compensation authority, partner agreement/authorization source and allowed benefits; points financing remains separate.
5. Rounding residue and exact payment/consume/release/refund/commission/tax rules with finance owners; no default guessed.
This is a proposal, not an approved canonical amendment. Review before altering S11-A execution scope.

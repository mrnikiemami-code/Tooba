# ADR — Promotion gift Offer capability and conditional valuation authority
Decision ID: PROMO-GIFT-OFFER-VALUATION-001
Date: 2026-12-14
Status: OWNER_APPROVED_ARCHITECTURE — implementation and runtime acceptance pending
Baseline: 70a2b5129bccc955cdd85ec0fde98117022bbc06
Branch: opencode/iso-agents-002

## 1. Decision and precedence

The owner approved a single Offer model with separate sale and gift capabilities, seller isolation, and distinct valuation and funding responsibilities. The owner's final correction is authoritative: Marketplace determines the gift's economic valuation **only when it is a funding participant in that gift**. Otherwise valuation is the responsibility of the authorized supplier (تأمین‌کننده). Marketplace operation, administration, authorization or campaign ownership alone does not confer valuation authority. This supersedes any earlier proposal granting Marketplace unconditional valuation authority or requiring a normal sale price for all gifts. This ADR is design authority, not proof of implementation.

## 2. Offer usage and lifecycle

- One canonical Catalog Product/Variant and seller-owned Offer identity; no separate gift product entity, fake zero-price sale Offer or parallel inventory.
- Offer owns two independent capabilities: direct sale and promotional gift. Names in code are to be finalized against the existing Offer model. Three valid active commercial modes: sale-only, sale+gift, gift-only. Draft/incomplete offers may be non-operational; neither capability enabled must not be admitted to sale or gift execution. These capabilities do not replace Draft/Active/Suspended/Archived lifecycle, seller/market/channel eligibility, or fulfillment readiness.
- Direct purchase, price-based conditions, paid discount targets, Buy Box, public sale listings, direct cart-add and SetPrice must admit only sale-capable eligible Offers; gift-only Offers must never leak into direct sale even through direct URLs/API requests. Gift selectors admit explicit gift-capable Offers, independent of presence of a normal sale price. A gift-capable Offer can be a paid Offer as well; a normal Offer is not implicitly a gift.
- Bundle Catalog owns immutable versioned composition, quantities, choice count and usage capabilities; Promotion consumes approved bundle identity/version, never redefines its contents. Sale-only/gift-only/both apply to bundles subject to component authorization and readiness; fixed-first and other existing §18 gates remain.
- Seller campaign paid targets and gift supply selectors only admit the authenticated seller's own eligible Offers under trusted commerce context; no client seller ID as authority. Marketplace may administer platform campaigns over authorized Offers but cross-seller gift supply needs explicit supplier authorization and funding/supply agreement. Funding participation is not inventory ownership or a blanket grant to other sellers' offers. SingleStore uses same contracts with its authorized store supplier.
- Catalog identity, Offer capability, Pricing, Inventory/fulfillment remain separate; no cross-module SQL or parallel stock. Gift-only may lack Base sale price; no fake price 0 to satisfy activation/eligibility. Inventory/fulfillment gates still apply. Existing sale behavior must remain compatible; backfill sale capability without implicitly enabling gift capability. Actual migration policy and tests are implementation work.

## 3. Three distinct monetary concepts

1. Normal sale price: Pricing-owned price for direct sale when applicable.
2. Approved gift valuation: monetary economic basis of the specific gift for campaign funding/budget/settlement; not the customer's payable, not automatically cost or retail price.
3. Customer consideration for the gifted unit: zero for a genuinely awarded gift; not a mutation of Base price. Tax, shipping and return rules remain separate owner contracts.

Gift valuation is determined at campaign authoring/assignment with currency, quantity basis, Offer identity (or bundle revision and quantity basis), scope, approved amount, authority identity, agreement/version, validity and audit record. Funding tab is the sole place to choose funding participants and allocate the approved economic value; no duplicative supplier/valuation controls in Benefits. Benefits chooses gift and quantity; Funding resolves the valuation authority from actual participation for that gift and makes the valuation editable only for that authority (others read-only or pending). A supplier may submit a proposed amount; a Marketplace participant determines the authoritative approved amount, not the non-authorized proposal. The value and funding split are independent.

### Authority matrix (owner decision)

| Funding participation for this gift | Who determines approved gift valuation |
|---|---|
| Marketplace is not a funding participant; seller supplies and funds gift | Authorized supplying seller |
| Marketplace is not a funding participant; another authorized supplier supplies gift (with a valid agreement) | Authorized supplier |
| Marketplace participates in the gift funding (sole or co-funded, including seller/partner participation) | Authorized Marketplace valuation authority |
| Marketplace is only administrator/operator or funds a different benefit of the same campaign | Authorized supplier for this gift |
| SingleStore, no Marketplace participant | Authorized store supplier |

Determine participation per actual gift-benefit funding allocation (including inherited default resolved for that benefit), not campaign owner, edition label, an unapproved participant entry, or another benefit. Proposed implementation invariant: a Marketplace participant means an effective approved positive funding share for that gift, not a zero-share placeholder. A supplier is the authorized provider of the gift, not automatically every funding contributor. If multiple providers or conflicting agreements make the valuation authority ambiguous, block publication pending explicit authority resolution; do not let arbitrary participants set the amount or invent a weighted valuation. Marketplace may enforce platform policy/validate inputs even when not a funding participant, but may not unilaterally set the supplier's value in that case.

Example (same campaign currency): gift approved value 100,000. Seller supplies and funds 100% → seller determines value. Marketplace contributes 40% and seller 60% → Marketplace determines value, allocation 40,000/60,000. If Marketplace funds shipping only and seller funds gift, supplier still determines gift value. Any change of participant, share crossing the participation boundary, supplier, gift identity/revision, currency, or valuation validity revalidates authority; stale/unapproved values must not be silently reused. Preserve already issued historical snapshots.

## 4. Funding and execution invariants

- Funding selects Platform/Seller/Partner participants and agreements under existing policy; exact 100% shares and deterministic currency rounding, budgets/caps, agreement expiry checks. Supplier identity is bound to the chosen Offer/bundle supply contract; Funding identifies participants and their authorized roles, not arbitrary provider reassignment. Who bears the cost is not necessarily who owns/fulfills the stock.
- Valuation is an approved economic input for funding and settlement evidence, not a customer-visible discount amount, not an automatic best-deal cash equivalent, and not a direct ledger write by Promotion. Do not infer valuation from retail price, a sample price, supplier SKU, purchase currency or language. Use trusted campaign currency and central Money contract; FX only via an explicitly approved contract. Missing valuation/agreement/authority blocks publication/execution; incomplete draft allowed with explicit status. Zero customer payable is not evidence that gift has zero economic value; genuine zero valuation, if needed, requires explicit policy, not a fallback.
- Funding resolves applicable authority and records approved amount, actor/party, currency, revision and approval provenance; supplier read/write and platform valuation capabilities authorized server-side; no client-supplied grant. Promotion owns benefit funding intent and immutable approved valuation reference/snapshot; exact storage/approval API placement to be resolved with Pricing/Settlement owners before implementation. No new parallel price book or ledger. Settlement consumes approved snapshots and funding allocations, not mutable current data. No change to historical order/settlement evidence.
- At execution revalidate eligibility, capabilities, ownership, supplier/valuation revisions, availability, agreements and funding. Only engine-authorized gift rows may be awarded; no public direct add, no unauthorized quantity increment, no recursive qualification or discount on gifted units. Reserve and release through Inventory; real Order row/snapshot and fulfillment; budget/reservation and cancellation idempotency. If source facts unavailable fail closed, not a fictitious gift. Existing unresolved tax, returns, digital/service fulfillment, settlement and substitution policies remain gates; no automatic cash conversion or tax conclusions.

## 5. Authoring UX and scope

Keep seven campaign tabs; no new funding or gift module UI. Benefits selects explicit eligible Offer/Bundle, quantities and existing benefit-specific semantics. Funding shows each gift's approved valuation (or pending), source/authority, currency and participant shares, permission-aware edit/approval, using central messages, language registry and existing grid. Seller sees only own authorized candidates; server filters by usage, status and scope before page/count/select-all. Gifts not filtered out merely because Base sale price is absent. Price-based selectors keep existing valid-price safeguards. Selection page 20, delta <=200, large sets stored server-side, no unbounded browser arrays. Existing SetPrice common-price and approved percentage/fixed designs remain unchanged. Tier components and GiftProduct/GiftBundle/GiftChoice must all consume this same contract.

## 6. Required acceptance before production enablement

- Sale-only, both, gift-only capability matrix across listing, direct buy/API, discount target and gift selection; no Base price required solely for gift.
- Authenticated seller A cannot list/select/mutate seller B's gifts or paid targets, even by exact ID or select-all; platform cross-seller requires supply agreement. SingleStore retains same boundary.
- Seller-funded gift: supplier can determine value; Marketplace-only administrator cannot override it. Partner-funded gift without Marketplace share: authorized supplier determines value. Marketplace co-funded and sole-funded gift: authorized Marketplace determines value; supplier cannot override approval.
- Marketplace funds unrelated benefit or has zero share on gift: supplier retains authority. Participation change invalidates stale approval; missing or ambiguous authority fails closed. Approved amount x quantity and share reconciliation exact; incompatible currency rejected; old accepted Order evidence unchanged.
- Gift without sale price reserves inventory and is recorded/fulfilled as authorized zero-payable gift, not sellable at zero; unavailable stock cannot become successful award. Gift-only not eligible for paid discount/SetPrice. Bundles honor version/quantities/capability; no double reserve or gift recursion.
- Central UI/authorization/message/i18n regression, both editions, server-side scope/count, audit evidence, no unrelated redesign.
- S11-A may consume the decision for subsequent design (explicit fixture/pending where contracts unavailable). Implementation of Offer capability, valuation approval and runtime/financial integration requires a scoped task and owner-contract verification; do not claim existing implementation or production readiness from this ADR. No changes to previous acceptance evidence.

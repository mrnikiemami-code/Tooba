## ADDED Requirements

### Requirement: Immutable promotion versioning
A promotion SHALL separate its mutable draft from an immutable published version, and evaluation SHALL use a single published version identity.

#### Scenario: draft edited after publish
- **WHEN** an authorised author edits a draft of a promotion that already has a published version
- **THEN** the published version SHALL remain unchanged and SHALL still be the version used for evaluation.

#### Scenario: order placed under a version
- **WHEN** an order is placed using a promotion
- **THEN** the order SHALL record the promotion identity and the exact published version number, and later promotion edits SHALL NOT change that order.

#### Scenario: invalid version published
- **WHEN** an author publishes a version whose configuration fails validation
- **THEN** publication SHALL be rejected with a typed error and no version SHALL become effective.

### Requirement: Typed bounded condition tree
Eligibility SHALL be expressed as a typed boolean tree composed of `All`, `Any` and `Not` groups over a closed set of typed predicates, with no expression language and no arbitrary code.

#### Scenario: not of a group
- **WHEN** a tree contains `Not` wrapping a group of predicates
- **THEN** the promotion SHALL be eligible exactly when the wrapped group evaluates to false.

#### Scenario: tree exceeds the bound
- **WHEN** a version's tree exceeds the permitted depth or node count
- **THEN** publication SHALL be rejected as invalid configuration rather than evaluated at runtime.

#### Scenario: empty group
- **WHEN** a version contains an empty condition group
- **THEN** publication SHALL be rejected, and no promotion SHALL evaluate an empty group as true or false at runtime.

### Requirement: Unavailable facts are unknown, not false
A predicate whose supporting fact source cannot be read SHALL evaluate to typed `UNKNOWN`, and evaluation SHALL treat `UNKNOWN` differently per mode.

#### Scenario: preview with missing facts
- **WHEN** a preview evaluation cannot read a required fact
- **THEN** the result SHALL report the affected promotion as undetermined with an explicit reason and SHALL NOT silently apply or silently suppress it.

#### Scenario: authoritative with missing facts
- **WHEN** an authoritative evaluation cannot read a required fact
- **THEN** evaluation SHALL fail closed for that promotion and SHALL NOT grant a discount on unknown eligibility.

### Requirement: Multiple typed rewards per promotion
A published version SHALL carry one or more typed rewards, each with its own target selector, cap and funding split, and reward types SHALL be added additively.

#### Scenario: two rewards on one promotion
- **WHEN** a version declares a line percentage reward and a shipping reward together
- **THEN** evaluation SHALL apply both, each within its own cap, and SHALL report each separately in the evidence.

#### Scenario: reward target selects no line
- **WHEN** a reward's target selector matches no line in the evaluated cart
- **THEN** that reward SHALL contribute zero with an explicit reason and SHALL NOT invalidate the other rewards of the same promotion.

### Requirement: Deterministic stacking and fail-closed conflicts
Combinability SHALL be explicit and versioned, resolution SHALL be deterministic, and an unresolvable conflict SHALL fail closed.

#### Scenario: exclusive group with two candidates
- **WHEN** two exclusive promotions in the same group are eligible
- **THEN** exactly one SHALL apply, selected by an approved explicit commercial comparison policy, and the result SHALL NOT depend on database row order. Stable application ordering is distinct from commercial winner selection; unresolved ties or policy SHALL fail closed.

#### Scenario: exact tie
- **WHEN** two exclusive candidates are exactly equal under the declared comparison
- **THEN** evaluation SHALL fail closed to no-apply with a recorded conflict policy result rather than choosing arbitrarily.

#### Scenario: seller-funded benefit and foreign line
- **WHEN** a seller-funded promotion is eligible for a cart containing lines from multiple sellers
- **THEN** the benefit SHALL reduce only lines of the funding seller, and the remaining lines SHALL be unaffected.

### Requirement: Funding attribution sums to the benefit
Every applied reward SHALL carry a funding split per line, and the total funding allocation SHALL equal the total customer benefit exactly.

#### Scenario: co-funded campaign
- **WHEN** a campaign splits funding between platform and seller in a declared ratio
- **THEN** the recorded platform and seller allocations SHALL sum exactly to the customer benefit after rounding, with no unit lost or created.

#### Scenario: shared campaign across sellers
- **WHEN** a shared-funding campaign applies to lines owned by different sellers
- **THEN** each line's allocation SHALL be attributed to that line's funding parties and SHALL remain separately auditable.

### Requirement: Concurrency-safe redemption limits
Redemption limits SHALL be enforced by a reserve, commit and release lifecycle over uniquely identified records, so that concurrent claims cannot exceed a limit.

#### Scenario: two claims for the last unit
- **WHEN** two concurrent claims compete for the final remaining unit of a limited promotion
- **THEN** exactly one SHALL succeed and the other SHALL be rejected with a typed limit reason, and the recorded usage SHALL be exactly one.

#### Scenario: idempotent replay
- **WHEN** the same idempotency key is submitted again with the same payload
- **THEN** the existing claim SHALL be returned with its current state and no additional unit SHALL be consumed.

#### Scenario: key reuse with a different payload
- **WHEN** an idempotency key is submitted with a payload that differs from the one it was first recorded with
- **THEN** the request SHALL be rejected as a conflict and no additional unit SHALL be consumed.

#### Scenario: reservation never committed
- **WHEN** a reservation is neither committed nor released within its permitted window
- **THEN** it SHALL expire and its capacity SHALL become claimable again, and the expiry SHALL be observable.

### Requirement: Budget and quota enforcement
A campaign MAY declare a budget and quotas, and evaluation SHALL NOT grant benefit beyond them at an authoritative surface.

#### Scenario: budget exhausted between preview and checkout
- **WHEN** a cart preview showed a campaign benefit and the budget is exhausted before checkout commits
- **THEN** the authoritative evaluation SHALL reject or reduce the benefit with an explicit reason and SHALL NOT overdraw the budget.

#### Scenario: per-customer quota reached
- **WHEN** a customer has reached the permitted number of uses of a promotion
- **THEN** further claims SHALL be rejected for that customer while remaining available to other customers.

### Requirement: Exact money and single rounding
Monetary values SHALL be exact decimals with an explicit currency, SHALL NOT use floating point, and SHALL be rounded once per allocation at the currency's scale.

#### Scenario: allocation remainder
- **WHEN** a cart discount does not divide evenly across targeted lines at the currency scale
- **THEN** the sum of line allocations SHALL equal the order discount exactly and the remainder SHALL be assigned by the declared rule.

#### Scenario: zero-scale currency
- **WHEN** the promotion currency has zero minor-unit scale
- **THEN** applied amounts SHALL be integral at that scale and SHALL NOT carry fractional minor units.

#### Scenario: currency mismatch
- **WHEN** a fixed-amount promotion is eligible for a cart whose currency differs from the promotion currency
- **THEN** it SHALL NOT apply across the mismatch and SHALL report a currency reason.

### Requirement: Guarded discounts
Evaluation SHALL never produce a negative line total and SHALL respect declared caps and price floors.

#### Scenario: fixed amount exceeding the base
- **WHEN** a fixed-amount reward exceeds the targeted line's tax-exclusive amount
- **THEN** the applied benefit SHALL be bounded so the line total does not become negative, and the bounding SHALL be reported.

### Requirement: Preview and authoritative evaluation modes
The engine SHALL expose pure read-only preview and checkout evaluation queries. Capacity reservation SHALL occur only through a separate authorized claim command. Checkout SHALL revalidate exact intent and revision before reservation or commitment.

#### Scenario: cart preview
- **WHEN** a cart requests an estimated benefit
- **THEN** evaluation SHALL NOT claim, reserve or decrement any budget, and the response SHALL identify itself as an estimate.

#### Scenario: admin simulation
- **WHEN** an administrator simulates a promotion against a fixture cart
- **THEN** the simulation SHALL use the same evaluation path as checkout and SHALL NOT persist any effect.

### Requirement: Versioned module contracts and legacy compatibility
Module boundaries SHALL be crossed only through versioned contracts, and the existing flat checkout contract SHALL keep identical behaviour during migration.

#### Scenario: legacy contract response
- **WHEN** the existing flat checkout evaluation contract is called
- **THEN** its response SHALL remain behaviourally identical to the current implementation for the supported subset.

#### Scenario: foreign module access
- **WHEN** promotion code needs a fact owned by another module
- **THEN** it SHALL obtain it through a contract or projection and SHALL NOT read another module's tables or database context.

#### Scenario: duplicate engine introduced
- **WHEN** a second discount calculation is introduced outside the promotion engine
- **THEN** the architecture guard SHALL fail, including for the merchandising campaign path.

### Requirement: Order snapshot and reversal
Discount and funding SHALL be snapshotted at order placement and reversed consistently on cancellation and refund.

#### Scenario: partial return
- **WHEN** part of a discounted order is returned
- **THEN** the refunded amount and the reversed funding SHALL be allocated per line consistent with the snapshot, and the reversal total SHALL NOT exceed the original discount.

#### Scenario: order re-evaluation
- **WHEN** an order is read after a promotion has changed
- **THEN** the order's recorded discount and funding SHALL be returned unchanged and the current promotion configuration SHALL NOT be applied retroactively.

### Requirement: Scoped authorization
Promotion authoring and simulation SHALL be authorised by role and scope, and a seller actor SHALL NOT author or modify platform-funded or cross-seller campaigns.

#### Scenario: seller authors platform-funded campaign
- **WHEN** a seller-scoped actor attempts to create or modify a platform-funded or cross-seller campaign
- **THEN** the request SHALL be rejected and no configuration SHALL change.

### Requirement: Bilingual RTL administration surface
The promotion administration surface SHALL support Persian and English, RTL and LTR, through the database-backed language registry, and SHALL reuse the existing design system.

#### Scenario: Persian RTL rendering
- **WHEN** the surface renders in Persian
- **THEN** the document direction SHALL be right-to-left with logical property layout and no horizontal overflow at a narrow viewport.

#### Scenario: parallel design system
- **WHEN** the surface needs a component
- **THEN** it SHALL reuse the existing design system rather than introducing a parallel one.

### Requirement: Existing edition and module ownership
Promotion SHALL use trusted resolved CommerceContext and existing Checkout/V2 Contracts ownership; no guard weakening, foreign database or fabricated tenant. Existing legacy identities, lifecycle state and V1 behavior SHALL be preserved.

#### Scenario: Marketplace and SingleStore
- **WHEN** the engine receives a resolved Marketplace context with null Tenant or a SingleStore context with active string-backed TenantId
- **THEN** it SHALL use the existing database/commerce namespace and SHALL NOT require an invented Guid tenant or add tenant columns to business tables.

#### Scenario: Read-only evaluation
- **WHEN** storefront, checkout or simulation calls evaluation
- **THEN** no reservation, claim, budget or quota write SHALL occur; the existing V1 contract remains behaviorally compatible.

### Requirement: Composable campaigns and authoring
A campaign SHALL support multiple independent rules, nine canonical benefits, independent qualifying and reward scopes and multi-benefit range tiers. The preview SHALL expose the agreed seven tabs and existing searchable multi-select; identifiers SHALL remain internal. No comma-separated ID input or parallel production engine.

#### Scenario: Combined quantity range
- **WHEN** an approved illustrative rule for 30–40 eligible units grants 20 percent and one gift pack and a fixture buys 35 units at 100000 IRR
- **THEN** its preview SHALL show 700000 IRR goods discount, 2800000 IRR before tax/shipping and one separate gift pack; no production write or assumed tax/stock.

#### Scenario: Unknown under negation
- **WHEN** a required fact is unknown inside a NOT group
- **THEN** eligibility SHALL remain unknown and SHALL NOT grant a benefit.

### Requirement: Enterprise scale design
P0 SHALL specify the indexed, bounded and batch-based design and verification plan for 1000 distinct sellers and 500000 distinct products under concurrent campaigns, including a broad campaign, separate variant/Offer counts and SCALE-AC01–10. P0 SHALL NOT claim measured capacity.

#### Scenario: Forty-card batch
- **WHEN** a future storefront renders forty products with applicable campaigns
- **THEN** evaluation SHALL use a bounded batch contract and bulk facts without per-card calls or N+1, with independent parity/query-count evidence at implementation acceptance.

#### Scenario: Broad campaign and noisy seller
- **WHEN** a broad campaign is published or a seller submits expensive work
- **THEN** publication SHALL be resumable and bounded with atomic effective-version visibility, and work SHALL be subject to seller isolation and backpressure without stale authoritative checkout or silently truncated eligibility.

# Composable promotion engine (P0 design)

## Why

`docs/architecture/22-promotion-discount.md` describes a conditional-incentive domain of considerable
breadth, but the implemented module realises a narrow slice of it: two discount kinds
(`PercentageOff`, `FixedAmountOff`), one reward per promotion, a flat thirteen-field eligibility
record with no boolean composition, a two-value stacking policy, no funding attribution, and a
redemption ledger that is a literal no-op returning `true`. Category targeting, though present in the
eligibility record, is never populated by the checkout caller, so automatic category campaigns cannot
fire. The architecture document also carries eleven open `NEEDS_LATER_P00_DETAIL` decisions that were
never closed.

The consequence is that every new promotion shape becomes new code rather than new configuration.
This change specifies a single composable engine — typed condition trees, multiple typed rewards,
explicit stacking and funding, real limits and claim lifecycle — that expresses the P0 pattern
catalog as configuration. It is a **design change only**: it establishes the required behaviour and
the acceptance obligations that a later, separately-authorised implementation must satisfy.

## What Changes

- Introduce an immutable, versioned promotion rule (`PromotionVersion`) separate from the mutable
  `PromotionDefinition` draft, so an order can snapshot exactly what was applied.
- Replace the flat eligibility record with a typed boolean condition tree (`All`/`Any`/`Not` over a
  closed set of typed predicates), with a structural depth and node-count bound.
- Replace the single-kind reward with an explicit set of one-or-more typed rewards, each carrying its
  own target selector, cap and funding split.
- Extend stacking from two policies to an explicit, deterministic resolution model with exclusive
  groups, best-of comparison, a total ordering that never depends on row order, and a fail-closed
  conflict path.
- Add funding attribution (platform / seller / partner) with the invariant that funding allocations
  sum exactly to the customer benefit, and the structural rule that a seller-funded benefit cannot
  reduce another seller's line.
- Replace the no-op redemption ledger with a reserve → commit → release claim lifecycle backed by
  idempotency keys and unique constraints, so concurrency is decided in the database rather than
  assumed.
- Add a coupon aggregate, a budget/quota aggregate, and pure preview and checkout evaluation queries, with separate claim commands; admin simulation uses the same future server evaluation path as checkout.
- Define money rules: no floating point, per-currency scale, one rounding step per allocation, and a
  largest-remainder distribution that makes the sum of line allocations exactly equal the order
  discount.
- Keep the existing `ICheckoutPromotionPort` (v1) behaviourally identical through an adapter, gated by
  a shadow comparison, so the migration is additive for both editions.
- Not included: production implementation, schema application, any P1 pattern outside the catalog,
  and any change to Pricing, Payment, Fulfillment or Order behaviour.

## Impact

Design artifacts under `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/`; a future backend change
confined to the `Promotion` module (Domain, Application, Infrastructure, Contracts, Endpoints) with
additive schema in the `promotion` schema; and a future admin frontend surface in
`src/frontend/app/admin/promotions` reusing the existing design system. No change is proposed here to
Pricing, Checkout, Order, Payment, Fulfillment, Inventory, Party or the merchandising campaign
aggregate. No migration is applied and no database is touched by this change. Outstanding
commercial-policy rows remain owner decisions and are recorded in
`08-FINANCIAL-POLICY-TABLES.md`.

Canonical P01–P35 and binding edition, contract, scale and UX corrections are specified in design.md and the current normative spec. No production implementation or owner-policy approval is claimed.

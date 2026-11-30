# Design

This change is specified in full elsewhere; this file records the decisions and points at the
authoritative documents rather than restating them.

## Authoritative documents

| Topic | Document |
| --- | --- |
| Pattern catalog (35 patterns, 5 acceptance families each) | `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/02-PATTERN-CATALOG.md` |
| Binding engine kernel (aggregates, types, money, limits, contracts) | `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/02B-DESIGN-KERNEL.md` |
| Source-grounded audit of the current module | `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/03-ARCHITECTURE-AUDIT.md` |
| Module ownership and dependency map | `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/04-MODULE-OWNERSHIP-DEPENDENCY-MAP.md` |
| Domain model, schema, concurrency, migration | `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/05-DOMAIN-MODEL-AND-SCHEMA.md` |
| Versioned inter-module contracts | `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/06-CONTRACTS.md` |
| Evaluation pipeline, allocation maths, claim lifecycle, refunds | `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/07-ENGINE-SPEC.md` |
| Commercial policy decision tables | `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/08-FINANCIAL-POLICY-TABLES.md` |
| Security review | `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/11-SECURITY-REVIEW.md` |
| UX design preview | `src/frontend/app/admin/promotions/design-preview/` |

## Key decisions

1. **Version on publish, evaluate the version.** Draft edits mutate the definition; publishing freezes
   an immutable version. Orders snapshot the version identity, never a re-evaluation.
2. **Configuration over code paths.** Every P0 pattern is a configuration of seven axes. A pattern
   that cannot be expressed that way is a signal that the model is wrong, not a reason to add a branch.
3. **Typed predicates only.** No expression language, no script, no arbitrary code in a condition
   tree. A closed set of typed predicate families, bounded in depth and node count, validated at
   publish.
4. **Unknown is not false.** A predicate whose fact source is unavailable yields typed `UNKNOWN`;
   preview mode degrades explicitly and authoritative mode fails closed rather than granting a
   discount on missing facts.
5. **Determinism.** Identical inputs and identical version produce an identical reward set, an
   identical funding allocation and byte-identical evidence. Ordering is by explicit priority then
   identity, never by database row order.
6. **Concurrency is a database decision.** Reserve, commit and release are transactional statements
   over uniquely-constrained rows with a fixed lock order. A check-then-write is not accepted as a
   limit.
7. **Money is exact.** No floating point anywhere. One rounding step per allocation at the currency's
   scale, with a largest-remainder distribution so the parts sum to the whole.
8. **Additive migration.** Legacy rows route to the legacy evaluator by a schema-version discriminator,
   and equivalence is proven by a shadow comparison before the flag flips. No destructive step.
9. **One engine.** Merchandising campaigns reference promotions; they do not carry discount arithmetic.
   A second engine is an architecture violation, and there is an acceptance case for it.

## Risks

- The pattern catalog is **constructed**, not recovered from prior documentation; it is the unit of
  acceptance, so owner amendment changes the acceptance matrix.
- Seven of the eleven `NEEDS_LATER_P00_DETAIL` items are commercial-policy decisions that engineering
  cannot close alone; the design states a P0 default and marks ownership.
- No implementation has been verified: nothing in this change has been built, migrated or executed
  against a database. The acceptance matrix is an obligation, not evidence.

## Rejected alternatives

| Alternative | Rejected because |
| --- | --- |
| Keep adding reward kinds to the current single-reward aggregate | Does not reach multiple rewards per promotion, which most P0 patterns need |
| A JSON rule document evaluated by an expression parser | Untyped, unvalidatable, unsafe, and defeats admin filtering |
| Separate engine per pattern family | Duplicates the engine twelve times and guarantees divergence |
| Per-family predicate tables | More tables, same discriminator need, no integrity gain given in-memory evaluation |
| Check-then-write redemption | Loses the race on the last unit; the acceptance matrix has a concurrency case that fails it |
| Reuse Pricing's `Money` | It is a Pricing-domain type wrapping a Pricing-domain currency; crossing that boundary breaks module isolation |

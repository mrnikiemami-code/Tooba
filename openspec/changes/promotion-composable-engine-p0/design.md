# Design

This change is specified in full elsewhere; this file records the decisions and points at the
authoritative documents rather than restating them.

## Authoritative documents

| Topic | Document |
| --- | --- |
| Canonical P01–P35 catalog (owner requirement) | `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` §4 |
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
   identical funding allocation and byte-identical evidence. Application order is (group, priority descending, rule ID, revision), separate from approved commercial winner selection; unresolved policy or tie fails closed. Never use row order.
6. **Concurrency is a database decision.** Evaluate and simulate are pure queries; reserve, commit and release are separate commands and transactional statements
   over uniquely-constrained rows with a fixed lock order. A check-then-write is not accepted as a
   limit.
7. **Money is exact.** No floating point anywhere. One rounding step per allocation at the currency's
   scale, with a largest-remainder distribution so the parts sum to the whole.
8. **Additive migration.** Legacy rows route to the legacy evaluator by a schema-version discriminator,
   and equivalence is proven by a shadow comparison before the flag flips. Preserve existing IDs, lifecycle state, effective windows and V1 behavior; no automatic draft conversion or destructive step.
9. **One engine.** Merchandising campaigns reference promotions; they do not carry discount arithmetic.
   A second engine is an architecture violation, and there is an acceptance case for it.

## Risks

- P01–P35 are the existing canonical catalog, not a constructed catalog. Historical matrices and evidence remain unchanged.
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

## Binding architect reconciliation — ECC closure
This section and the current normative spec supersede conflicting historical R2 contract/schema/engine examples, without rewriting immutable evidence. Read `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/domain-r3b/ARCHITECT-DESIGN-DECISIONS.md` and `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` §§4,11. FINAL-DOMAIN-DESIGN.md is subordinate to these binding corrections.
- Trusted resolved CommerceContext: Marketplace has null Tenant; SingleStore has an active string-backed TenantId. Use existing deployment/connection namespace for isolation, cache, jobs and idempotency. No invented Guid tenant, client tenant header or tenant column in Promotion business tables. Preserve existing databases and architecture.
- Public V2 evaluation and claim contracts under existing Tooba.Promotion.Contracts.Checkout.V2, not Contracts.Evaluation.V2; no guard change. Preserve V1 behavior and read-only evaluation. Internal admin requests in Application. MediatR 12.5, one Command/Query per use case, Result/SemanticError, validators, ISender/ApiResponseFactory; explicit permission, transaction and idempotency boundaries. PromotionOperation.ExecuteAsync maps errors, not transactions. Contracts-only foreign access, Host composition only; cross-module compensation, no invented distributed transaction.
- Campaign → multiple independent rules → immutable revisions; nine canonical benefit families, typed selectors, explicit quantity/spend range inclusivity, AllUnits/Marginal, multiple rewards per tier. NOT unary; Unknown stays Unknown under NOT; only True eligible. Independent qualifying/reward scope and exclusions. Central currency precision, IRR integral, no implicit FX; unsupported precision gated. Production simulator is a pure server query; route-local mock never constitutes production authority.
- Scale: 1000 distinct sellers, 500000 distinct products, separate variant/Offer counts, concurrent campaigns and single broad campaign. One 40-card batch boundary, indexed candidate selection, bulk facts, bounded candidate/stacking search, no per-card call/N+1/full scan. Bounded resumable publication, atomic effective version switch, cache isolation, stale quote rejection, noisy seller backpressure, independent claim/ledger reconciliation. Preserve SCALE-AC01–10, workload and provisional SLO plan; no measured capacity claim.
- Seven owner tabs: اطلاعات پایه | کالاها و مشتریان | شرایط دریافت | مزایای تخفیف | تأمین مالی | محدودیت‌ها | آزمایش تخفیف. Shared searchable multi-select with names/codes and internal IDs; no comma-separated identifier entry. Existing language authority; FA/EN fixtures are preview only. Owner policy and P2 dependencies remain gated. No P1 authorization or acceptance by this reconciliation.

## Owner decision — Conditions tab (2026-12-03)
Read `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` §12 (PROMO-CONDITIONS-001) as the binding P0 UI-design decision. The 19-family inventory and COND-01 Offer direct/dynamic selection are approved for design; remaining condition semantics are open. Conditions alone authors rules; benefits/funding reference existing rule identities. Typed dynamic selector predicates bind to the same Offer, authoritative price and commerce context; no whole-catalog ID expansion. Target customer attributes and loyalty, market type and coupon activation retain their distinct owners. This refines the earlier broad fact list and seven-tab design without weakening original engine invariants, immutable acceptance matrices, commercial-policy gates or P1 authorization. No runtime or design-wide ACCEPT claim.

## Owner decision — Conditions 02–07 (2026-12-03)
Canonical §12.4 of COMPOSABLE-PROMOTION-ENGINE.md adds a shared typed selection family for Variant, Brand, Category, Seller, Market and Currency, with equality/inequality and inclusion/exclusion operators, direct/dynamic Variant selection and optional Category descendant coverage. Item conditions must match the same line/Offer; unknown facts must not grant eligibility. Existing module ownership, authorization, context, scale, immutable evidence and phase gates remain. COND-08–19 remain open. Design only.

## Owner decision — Condition 08 and picker scalability (2026-12-03)
Canonical COMPOSABLE-PROMOTION-ENGINE.md §12.5–12.6 records first purchase at platform/store or one seller only, no seller multi-selection, independent rules for separate sellers, and shared large-data server-side search/pagination (initial <=20, 300ms debounce, selected reference hydration, no full loading). Scope is trusted; first purchase must be checked atomically at checkout without inventing facts or reusing campaign redemption as purchase history. Exact successful-order lifecycle mapping remains open. COND-09–19 remain open. No production implementation, schema/guard change, or acceptance claim.

## Owner decision — Conditions 09–10 (2026-12-03)
COMPOSABLE-PROMOTION-ENGINE.md §12.7 binds historical count/spend design to the shared platform/store or single-seller scope, selectable time window and numeric operators. COND-10 uses one explicitly selected comparison currency and authoritative purchase-time historical conversion for all relevant purchases, net of returns; failed/cancelled purchases excluded, missing rates Unknown. This is a narrow explicit historical-spend conversion, not permission for implicit FX in price/benefit/funding allocation. Scalable owner-contract read model required, not a full order scan or a separate Promotion FX authority. Remaining lifecycle/amount/time/rate details and implementation verification are open. COND-11–19 remain open. No code or immutable acceptance change.

## Owner decision — Conditions 11–14 (2026-12-03)
COMPOSABLE-PROMOTION-ENGINE.md §12.8 records one shared numeric cart-metric family (merchandise amount, line count, total quantity, weight), with all-cart or single-seller scope and seven comparison operators. Amount before campaign adjustments, excluding shipping/tax; line count distinct from quantity, weight normalized with trusted units. No qualifying-item filtering in these metrics; COND-19 stays distinct. Preserve ownership, authorization, currency integrity and bounded evaluation. COND-15–19 remain open. Design only; no runtime or immutable acceptance changes.

## Owner decision — Conditions 15, 17, 18 (2026-12-03)
COMPOSABLE-PROMOTION-ENGINE.md §12.9–12.10 defines actual selected shipping-method sets with all-cart or exactly one seller scope; exact singleton equality, complement inequality, intersection inclusion and disjoint exclusion, with unresolved selection Unknown. Preserve shared AND/OR/NOT and bounded selectors. Weekday selection and daily clock range (including overnight) use authoritative shop time, with no dates repeated from campaign validity. Time boundaries and overnight weekday/DST semantics require execution-contract design. COND-16 remains open and payment economic execution gated; COND-19 remains open. No source/schema/runtime or immutable acceptance changes.

## Owner decision — Conditions 16 and 19, recurring benefits (2026-12-03)
COMPOSABLE-PROMOTION-ENGINE.md §12.11–12.12 defines payment method at store/platform scope only, four operators and trusted selected method; P30 economic execution remains gated. COND-19 uses explicit Product-or-Variant selection (one or more stable references, bounded picker), seven numeric operators and matching purchased-quantity sum excluding gifts. Separate conditions express independent quantities. Benefits reference existing rules, select reward items independently and choose one-time or repeating application; e.g. every 30 qualifying purchased units grants one gift, subject to rule eligibility and caps. Trigger binding for compound conditions and other benefit policies remain design work. All 19 condition types approved in owner design; no source/schema/runtime or immutable acceptance changes, no P0/P1 acceptance.

# S14-08 — atomic reserve source foundation / owner hold

Status: **PARTIAL_SOURCE · V09 NOT_RUN · OWNER_AUTHORITY_BLOCKED · ECONOMIC_EXECUTION_BLOCKED**
Branch: architect/s11-f04-f09-parallel. Base for this source slice: `4403e07c40b7ab3efd014a360e900190ce9b055c`.
Owner directive 2026-12-29: multi-campaign composition is deferred until a new explicit owner order. Keep the existing diagnostic algorithm, contracts and historical data. No public checkbox, no grant for multi-campaign policy, no Best-with-priority in active scope. Best and First only (single selected campaign, arbitrarily many evaluated candidates, exact nonwinner fences).
- `f03eb863e44b1ce6166a49badf5bd8fe1b098c73`: source release gate at publication seal, local reader, accepted plan and pure reserve; explicit regression guard for UI and economic release. No algorithm deletion.
- `4403e07c40b7ab3efd014a360e900190ce9b055c`: forward singleton membership unique index, existing data left intact; if pre-existing duplicates exist migration must fail without deleting them. EF mapping/snapshot/strict migration inventories updated; SQL not applied.

## Original lock-reader slice (REQ-11 / V09)
- Internal `PromotionClaimStore.ReserveFence.cs` implements the local reserve **lock and domain preparation**, not a public endpoint, registered service or successful reservation. The caller must already hold the exact operation receipt lock in its existing PostgreSQL READ COMMITTED transaction. Check server-owned commerce/store context, allowed singleton policy, revalidated receipt and exact generation.
- Generation `FOR SHARE` (no exclusive global reservation lock); ordered commercial/state shared locks with exact current publication/epoch, immutable proof and capacity definition, scope and policy/revocation checks; claim/checkout/intent collision lock before buckets; deterministic complete canonical key order `FOR UPDATE` for all positive/nonwinning/unlimited capacity rows; final `clock_timestamp()` after locks, not transaction start. Bulk array parameters, no per-row DB or external call under locks, no JSON reward payload.
- Project exact locked balances (`BigInteger`), check definition version, semantic key/scale/limit/mode/version/available/window end, compare full local fence then use existing pure `CampaignClaimLifecycle.Reserve`. Only winner movements are prepared. No changes persist. Missing capacity row is not proof of zero; fail closed. No platform participation consent guessed. Lock acquisition must be embedded in the future atomic writer and the locks retained until commit/rollback.
- Added local window-end field to the internal accepted fence; already hashed in the acceptance material, no public wire or DB schema change for this field. Existing exact match now also rejects altered window end; source negative test added.

## Original dependency boundary (historical checkpoint; later updates below supersede completed source items)
1. Formal V08 on integrated architect/Claude SHA and real approved policy + owner checkout/claim authorization, publication/adoption and capacity definition/no-history proof. No forged authority, seed or economic activation. Current user direction allows this independent source slice, not overriding the preceding acceptance gate.
2. The real receipt owner must implement authenticated idempotency/recovery (lookup before re-evaluation, typed operation namespace, transaction receipt acquisition/replay, same intent conflict, unknown outcome, bounded retry). The lock reader is not that owner. Acquire receipt before calling LockReserveAsync; every contention/failure must rollback or follow the specified receipt-only rejection savepoint. Never register this class as a claim authorizer or return Prepared as a durable receipt.
3. Implement owner-confirmed canonical missing bucket seed (all candidate keys with stable definition version/window/limit proof; no inferred zero), actual immutable award/share/funding/reversal allocation projection, conditional set-based counter update, claim/member/allocation/demand/movement/receipt/outbox writes in one transaction. Use exact count checks and rollback, no network under lock. The present slice makes **zero DB writes**. S14-09 terminal/expiry/recovery work is outside this slice. V09 two-connection tests and mandatory architecture guards/EF parity/Graphify still NOT_RUN, no runtime/build/performance claim, no DB migration executed.
4. Preserve this owner release lock at UI, policy and DB until a new explicit owner instruction; even an owner policy catalog or old combinable flag cannot bypass it. Future reactivation requires deliberate scoped source and forward migration, not silent rollback.

No financial execution, public endpoint, reservation or new stage authorization. S14-08 **not accepted**.

## Receipt protocol source repair

Found a direct M1 conflict with REQ-11: `trg_economic_immutable` prohibited even finalizing the operation receipt acquired before the generation lock. Forward migration `20261229125000_PromotionAtomicReceiptFinalization` permits exactly one pending→final transition with identical namespace/principal/operation/kind/intent/schema. The deferred constraint trigger rereads the current row at commit and rejects any pending receipt; final receipts still reject update/delete and the prior no-truncate trigger stays. Migration takes the receipt-table DDL lock, refuses existing pending evidence and does not backfill/delete. Guarded downgrade refuses receipt evidence. New pending-shape CHECK is synchronized in mapping and snapshot, exact migration guard inventory updated, metadata test authored. Actual PostgreSQL concurrency/commit proof and EF parity remain NOT_RUN. No owner or actual reserve is authorized by this repair.

## Receipt identity / acquisition source

New internal `PromotionReserveReceiptStore` binds the existing real-owner authorization port result to the current exact Commerce/Store namespace, request operation/checkout/claim/cart/order intent, authenticated actor, proof window, stable principal hash and canonical intent hash. Guest receipt binding is deliberately unavailable until the genuine guest authority exists. Lookup is read-only before time-sensitive re-evaluation; same operation+different intent conflicts, same exact finalized receipt is returned for typed owner recovery, no re-evaluation. Transactional acquisition uses one parameterized INSERT ... ON CONFLICT DO NOTHING; concurrent conflict rereads only the exact scoped receipt, and pending cannot commit after the new migration. LockReserveAsync now requires the acquired same-transaction lease, exact accepted plan/cart/subject/policy and authorization validity at DB time. Pending creation is not a successful reserve; no public handler/DI registration, no final receipt writer, no claim/capacity movement yet. Actual authorization producer, final typed receipt payload verification, write unit and retry/recovery remain blocked/incomplete; no credential or guest secret is persisted. Compile/DB/guards NOT_RUN.

## Handoff SHA inventory

| Commit | Source checkpoint |
|---|---|
| `f03eb863e44b1ce6166a49badf5bd8fe1b098c73` | Owner singleton release gate / UI regression guard |
| `4403e07c40b7ab3efd014a360e900190ce9b055c` | DB singleton membership unique index |
| `48c92d8e98403a8104c3e79aaf6490fa7647aa0d` | Deterministic reserve lock and exact capacity/window fence |
| `456c016d70935edb1654295b1157db66918c7f66` | Transaction-local receipt finalization, no durable pending |
| `21725ce8ce77a6d6da685e0e2a2d9741a031e8dc` | Owner-scoped reserve receipt acquisition / replay and lease-bound reserve fence |

Remote source verification: shared campaign checkbox absent, adjacent gift replacement control retained; all 21 claim mapping CHECK strings matched snapshot and single membership unique index matched. This is static only, not design-time EF parity or execution. No build, guard, Graphify, PostgreSQL migration, owner fixture or performance test run. Real authorized owner integration and V08 remain prerequisite; full atomic persistence (including initialization, allocations, counters, movement, typed final receipt and outbox) and V09 are still open. No claim command/service activation and no start of S14-09.

## Frozen selected evidence for durable allocation (continuation)

Accepted plan now retains only the selected candidate's already verified reversal routes, exact resources of actual allocated slices, and actual gift fulfillment owners/component identities (without mutable available stock). These are facts already committed by the accepted/selected digest; no new approval, re-price, or change to the hash encoding. Captured after the one real selected calculation, not per alternative. No data writes or public activation. This is prerequisite for correct immutable award/share projection and eventual Returns/Settlement. Source only; tests/build/Graphify NOT_RUN.

## Immutable selected award/share projection

`PromotionClaimAllocationProjection` uses only a freshly revalidated singleton accepted receipt and frozen verified claim material. No new pricing/funding or rounding. One durable parent per benefit/dimension (per gift row for gifts) contains exact positive/consumed merchandise line and component detail, quantity slices and resource proof, shipping group quote and actual discount, gift frozen/effective commitment, native quantity/component/fulfillment, deferred credit net and expiry, exact cost portions and authored allocation/aggregate residual. Actual positive funding shares have parent ordinal, original allocation/provider/seller and exact verified reversal route; residual is recorded once per aggregate, not duplicated across seller shares. Parent monetary amount and share sum reconcile to actual accepted cost (zero-cost gift retains quantity and commitment); unvalued loyalty remains blocked. Snapshot JSON version and byte SHA-256 stored, serialization charged to shared budget and performed before locks. Existing pure lifecycle test extended for actual selected shipping award/share, parent, residual, hashes and missing proof. NOT_RUN. No public surface or financial activation.

## Atomic reserve writer (internal source; no activation)

`PromotionReserveWriter` now owns one explicit READ COMMITTED transaction: authenticate via existing owner proof/typed receipt binding; exact receipt read BEFORE invoking the fresh revalidation delegate; no duplicate reprice on replay; prepare verified immutable allocations outside transaction; insert exact pending receipt; acquire generation shared and ordered state/claim/bucket locks; one set-based positive winner counter UPDATE with expected version and limit predicate and exact affected count; one EF SaveChanges for claim, single campaign member, award/share, frozen demand, immutable movement, typed reserved outbox. Then finalize the exact pending receipt with valid proof/accepted expiry at DB time; commit only once. Savepoint after receipt protects deterministic stale or unique checkout/intent/claim race; rollback all effects, finalize only stable rejection. Unknown commit outcome is not false success or automatic new command. Known aborted serialization/deadlock/lock-not-available returns Retryable for fresh context, same operation, renewed proof and bounded retry in the owner use case. Replay decode validates exact immutable operation/claim/checkout/result/version and accepted original response, not live status. No external calls after locks; no per-benefit queries; no reprice on replay; no write or outbox for pre-auth/technical failure. Existing receipt DB guard forbids durable pending. Event type is registered in existing Promotion outbox routing only, subscribers still re-read; no new public contract/handler/service registration. Coupon remains blocked; old composition algorithms preserved and singleton gate intact.

**Remaining:** real owner authorization and fresh revalidation producer, typed read-only Get/recovery and fresh-context bounded retries at owner use case; DEV V08/V09 including concurrent capacity, rollback/injected failure, unknown commit, and architecture/EF/Graphify verification NOT_RUN. Full reserve integration cannot activate until these gates close. S14-09 remains untouched.


## Canonical bucket initialization (internal source)

An optional typed initialization proof binds the exact never-used bucket to the policy/scope, publication revision, canonical definition hash/version, owner proof reference/version, and accepted window. It is included in the plan digest without changing existing no-init encoding. Only this proof can authorize version 1 and zero counters. In the receipt transaction, verify the active locked definition, insert all explicitly proved buckets in one ordered `INSERT ... ON CONFLICT DO NOTHING`, then lock and compare all expected rows, including initial version/zero counters for proof-bound buckets. Never overwrite existing counters, infer absence as zero, or reset on a successor revision. Initialization is inside the effects savepoint and rolls back on deterministic rejection and technical failure. Real authoritative absence/definition proof producer still required; PostgreSQL and Npgsql parameter/transaction behavior NOT_RUN. No new public surface; S14-09 not started.


## Current handoff — 2026-12-29

| Commit | State |
|---|---|
| `2306655fc79f9593a3389da0b16eae8070ab6cc4` | Freeze selected verified owner evidence |
| `9f5e78be6b55442b1b7507c1c9be0d88219e0ce1` | Immutable actual award/share projection |
| `0971db9071d5b33137c97170c771f8fd5f07d734` | Internal atomic reserve writer and typed final receipt/outbox |
| `7e8139ae9eb43139bb0138eec2b7154b5c120f06` | Explicit owner-proof canonical initialization; savepoint covers seed |

The internal source writer and projection are implemented, not accepted. First authorized runner task is to build only touched projects, apply the forward migrations under the existing DEV workflow and execute mandatory V08/V09 cases after connecting authentic owner/approval facts; fix actual failures in place. A production implementation of `IPromotionClaimAuthorizer`, the authenticated fresh plan/initialization producer and the owner-level fresh-context bounded retry are still absent. Public Get/recovery and terminal commands remain S14-09, do not start them or turn on an economic service while S14-08 is open. No counterfeit approval, no guest fallback, no synthetic no-history proof. No Graphify/DB/build/test execution in this GitHub-only session. Preserve Best/First singleton guard, UI removal and membership index; do not reintroduce composition unless the owner explicitly authorizes it.

## Authenticated reserve execution / bounded retry (source continuation)

`PromotionReserveExecutor` calls the existing `IPromotionClaimAuthorizer` port for each attempt and for one possible primary receipt recovery, freezes the transport selection once with the existing shape validator and shared technical budget, binds the actual current authenticated actor, and requires the same service principal, commerce/store context and exact immutable intent throughout. The writer and receipt store now independently recheck current authenticated actor. A distinct `PromotionDbContext` is constructed per attempt from the existing module options/interceptors; the resolved current database route must match before any query. Only known local transaction abort (deadlock/serialization/lock-not-available) is retried, at most three attempts total with bounded jitter outside locks, original operation ID, renewed proof and existing early receipt read before fresh revalidation. No extra normal-path database read. On unknown commit, one read-only exact receipt lookup on a new context with `NOT pg_is_in_recovery()` in the query; missing/invalid receipt, denied/changed authority, unavailable primary or cancellation retains UnknownOutcome, no new reserve/reprice. Known committed success is not overwritten by disposal/cancellation. No interface registration, guest/coupon fallback, approval fabrication or composition activation. `IPromotionClaimAuthorizer` implementation and real owner revalidation producer remain dependencies; this executor cannot be wired into an economic public handler until those exist. Build, PostgreSQL concurrency/commit-disconnect/real owner, guards and Graphify NOT_RUN (GitHub-only, graph ignored). S14-09 untouched.

## Authoritative local capacity facts (source continuation)

`CampaignEconomicPublicationReader.ReadWithCapacityAsync` reads the requested canonical key pairs in its same primary-only REPEATABLE READ snapshot as current generation/policy/revocation, active publication, admission and verified immutable definition. Primary predicate is folded into the generation SQL; no new query for primary detection and no capacity work on the existing publication-only path. `CampaignLocalCapacityReader` validates candidate/definition/currency/scale/semantic key and the already owner-approved calendar window, reads exact indexed PK pairs in bounded batches of 500, projects real counters/version/mode/limit and available with the existing domain policy. Stable local balance proof references bind exact scope, policy, publication/epoch, definition and key/version/window. Missing canonical PK in the primary snapshot, protected by M1 immutable demands/movements and bucket no-delete/no-truncate, is now an actual local initialization proof (not a guessed zero balance). A pristine version-1 row under the ledger lifecycle can reproduce the initialization stamp, but its persisted mode/cap is authoritative. No cap, available units, unlimited mode or customer/calendar/funder approval is fabricated for an absent row. The complete trusted candidate/checkout owner producer must supply exact semantic request set and approved initial cap/funding facts, and retain all local stamps in the accepted-plan hash. No claim writes, public API, foreign DB join, new dependency, or registration. No live PostgreSQL/build/guard/Graphify execution was available.

## Receipt exactness hardening (source continuation)

Finalization and pending acquisition use one materialized PostgreSQL `clock_timestamp()` for the stored timestamp and all authorization/expiry predicates, avoiding divergent timestamps at the boundary. Bind requires UTC/microsecond-exact owner proof times. The original canonical event ID algorithm is computed at binding and must match both finalized and replayed receipt; the reader also checks exact namespace/principal/operation identity and successful receipt commit timestamp strictly before expiry, with exact durable result/claim versions. All checks are local; no extra database roundtrip. SaveChanges must return the exact staged entity count, not merely a lower bound. No new wire contract, schema, activation or test execution.

## Current handoff (supersedes previous source remainder lists)

| Commit | Completed source slice |
|---|---|
| `05cd4f37327753323cfe4dfd19a97575216c29b2` | Authenticated bounded retry, fresh context and primary exact-receipt recovery |
| `df26badd746d69e028c8127eb6fae8a2464fe41e` | Primary snapshot canonical local balance/no-history fact reader |
| `6f0ceeb8b15df9220549fe803bfaf5fc32138135` | Exact event/receipt identity, DB clock and exact write count |

The follow-up source pass also fixes the existing exception prose and broad unreported recovery catch rather than changing the Promotion architecture guard. Retry and local no-history producer are no longer outstanding source implementations. Remaining hard dependency: `IPromotionClaimAuthorizer` still lacks genuine Checkout/Order capability binding claim ID, order intent, authenticated service principal and buyer. Current `ICheckoutPaymentAccessReader` gives checkout payability and ownership, and the existing checkout ownership seam proves actor/cart/checkout only; neither proves that authority. No fabricated implementation or registration. The accepted-plan producer still needs to connect these local capacity facts to real owner-approved caps, calendar, funding, payment, inventory, reversal and TTL facts, and complete the exact all-candidate partition. Missing local row proves no persisted bucket, not an approved cap or unlimited budget. V08/V09 and targeted backend Build/guards/Graphify on the authorized runner remain NOT_RUN; no economic activation/ARCHITECT_ACCEPT. Preserve singleton Best/First and do not restore composition or start S14-09 until the gate is closed.

## Owner integration continuation plan (architect, 2026-12-29)

Source trace at `db2ea7264978173b70821b78ebb1e4d5f01be526`: Order owns Checkout in `CheckoutProcessManager.SubmitAsync`; it loads the authorized active cart, generates the checkout ID, and enters an ambient TransactionScope before inventory and Order persistence. Its existing process tracker has cart/process/checkout identities, but not a Promotion claim/accepted-intent grant. `CustomerCheckoutOwnershipBridge` proves only persisted checkout/cart/actor; `CheckoutPaymentAccessBridge` proves ownership/payability, not an authenticated service capability. Neither can be promoted to economic authority. The legacy submit must not be wired to the independent Promotion transaction inside that ambient scope. A genuine owner-only intent use case must establish the stable operation/claim/checkout/order-intent and buyer, validate the accepted selection/plan against the correct scope and owner approvals, then invoke the independent reserve before the Order write transaction, with durable handling of the cross-module outcome. Do not invent new lifecycle/compensation behavior or start S14-09; keep the legacy route unchanged.

Independent in-scope corrections before owner wiring: require the owner-proof binding for exact customer and canonical reserve intent (covers scope/market, authorized principal, buyer, cart version, policy, accepted fingerprint and selections); reject unbound/mismatched proof before receipt lookup or write. Reject ambient transactions at executor and independent writer entry, recheck before opening the explicit transaction, and ensure recovery/read paths cannot enlist in an ambient checkout transaction. Add focused negative controls for missing binding, wrong buyer, altered intent, and ambient transaction. No new public API, DB migration, composition activation, or fabricated approval. Genuine owner intent and approved financial facts still require separate authoritative producers; V08/V09, AQ, Build and Graphify remain required and NOT_RUN here.

## Exact owner intent and transaction boundary (source correction)

- `PromotionClaimAuthorization.ReserveBinding` is now mandatory at receipt binding, carries the independently established customer binding (explicit null remains distinct from missing grant), and must match the canonical intent digest for the owner service principal, scope/market, subject, checkout/claim/order intent, cart/version, schema, accepted plan, policy and all normalized selections. Existing typed operation ID and proof time checks remain. No new digest algorithm or change to existing receipt encoding; no owner grant is inferred or registered.
- Executor, writer, receipt binding/replay/recovery and publication/capacity reader reject ambient transactions; writer rechecks after the external revalidation delegate before acquiring its explicit transaction. This preserves the required independent local commit and avoids automatic enlistment into legacy Checkout's TransactionScope. No ambient suppression, opening another transaction under it, or legacy flow change.
- `PromotionReserveAuthorizationTests` authors positive exact test-only binding and negative buyer/market/intent/selection/service/operation/expiry, ambient receipt lookup, writer and executor controls. No SQL is intended in these unit controls. Test-only proof is never a production grant. Build and targeted tests, guard/Graphify and real PG verification NOT_RUN. AQ-02/04/06/07/08 source reviewed for this isolated internal change; full gates NOT_RUN; AQ-01/03/05 no localization/UI change here. Not ARCHITECT_ACCEPT.

**Status remains PARTIAL_SOURCE / OWNER_INTEGRATION_BLOCKED.** The real Order capability and complete fresh financial plan producer (including approvals absent in the audited checkpoint) are still not present. No Checkout/Order production authorization, public command or economic activation; S14-09 untouched. Owner legacy checkout continues unchanged. Continue only with authentic owner intent architecture; never use the diagnostic/evaluation path as a grant.


## Owner capability contract audit — continuation 2026-12-29

### Source facts re-verified at `7bab816c51f4ae904445ea60754c161d430c4011`

- `CheckoutProcessManager.SubmitAsync` in Order loads the active cart and creates a new checkout ID inside the Order owner. It then enters an ambient `TransactionScope` before inventory reservation and Order persistence.
- `ICheckoutProcessTracker` currently records submission idempotency key, cart/process/checkout identity and process status. It does not issue a Promotion claim ID, accepted-plan identity, buyer-bound capability, or durable authorization lease.
- `ICheckoutPaymentAccessReader` / `CheckoutPaymentAccessBridge` prove Order checkout ownership/payability. `ICustomerCheckoutOwnershipReader` / `CustomerCheckoutOwnershipBridge` prove the persisted checkout/cart/actor relationship. Neither port proves an economic Promotion command.
- `IPromotionClaimAuthorizer` is intentionally only a port. `PromotionReserveExecutor` renews and validates its proof per attempt, and `PromotionReserveWriter` rejects ambient transactions. Registering a permissive adapter or invoking it from inside the current Order transaction would violate the existing security/transaction boundary.

### Required owner-side capability (not implemented or registered)

The missing capability must be minted by an authenticated Order-owned use case, not by a Promotion endpoint or a caller-supplied checkout ID. Its immutable grant must bind, at minimum:

1. commerce/tenant/store/market namespace and authenticated buyer/actor;
2. exact persisted cart ID and version, checkout ID, stable Order intent ID, Promotion claim ID and idempotency/operation ID;
3. accepted-plan fingerprint/schema/policy identity and the complete normalized selected-benefit intent;
4. authoritative Order lifecycle state and the owner-approved payment/financial facts that the fresh-plan producer consumes;
5. issuing Order service principal, authority reference, bounded validity interval and revocation/current-state check.

The owner must create/recover the stable intent and capability idempotently, and expose a narrow server-to-server contract to Promotion. Promotion must independently validate the capability and compare it to the canonical reserve request before any receipt lookup. A capability cannot be reconstructed from checkout ownership, payment access, actor identity, or evaluation output.

### Required transaction ordering

Do not call the independent Promotion writer from the current `TransactionScope`. The safe integration point is a distinct Order-owned pre-commit orchestration phase:

1. resolve and authorize the exact cart/buyer; freeze a stable submission/intent key;
2. obtain or recover the accepted Promotion intent and owner capability, with all approved financial/stock/calendar/funding/reversal/expiry evidence;
3. execute Promotion's independent reserve transaction with that exact capability and operation identity;
4. only after a known Promotion outcome, enter the existing Order inventory/order/cart transaction and persist a durable cross-module outcome reference;
5. if the Order transaction fails after Promotion committed, use an explicitly designed durable reconciliation/release protocol. Do not improvise compensation, suppress ambient transactions, or treat an unknown Promotion outcome as failure/retry with a new operation ID.

This ordering is a design boundary, not permission to alter the legacy submit path until the owner lifecycle and durable recovery semantics are implemented and reviewed.

### Next source work and acceptance gate

The next implementation slice is an Order-owned intent/capability contract plus durable idempotent issuance/recovery, followed by a Promotion adapter that validates that contract. Before coding it, the owning Order/payment/financial authorities must identify the authoritative source and semantics for accepted plan, funding ceiling, payment state, stock reservation, reversal route and TTL/barrier. Those facts are not present in the audited interfaces and must not be synthesized.

Acceptance remains blocked until:
- production Order capability issuer + Promotion verifier are registered with exact principal/namespace checks;
- the accepted-plan producer binds all owner-approved financial and local capacity facts to the same immutable intent;
- failure/recovery across the two independent commits is durable and idempotent;
- negative tests prove missing, expired, wrong-buyer, wrong-checkout/cart/version/claim/intent/plan/principal/scope grants fail before receipt access;
- V08/V09 PostgreSQL concurrency, rollback, injected failure, commit-unknown recovery and architecture/EF/Build/Graphify gates pass on the authorized runner.

No source, migration, DI registration, public route, economic activation or S14-09 work is claimed by this audit. Build/tests/DB/Graphify remain NOT_RUN in this GitHub-only session. S14-08 remains `PARTIAL_SOURCE / OWNER_INTEGRATION_BLOCKED`; singleton Best/First policy and composition deferral remain unchanged.


## Order authoritative-fact inventory — continuation 2026-12-29

A second focused source trace was made against the same branch HEAD before deciding whether an owner capability can safely be issued.

| Existing Order source | Fact it actually establishes | Why it is not yet a Promotion reserve grant |
|---|---|---|
| `SubmitStorefrontCheckoutCommand` + `StorefrontCheckoutService.SubmitAsync` | Cart locator, guest proof, expected cart version, idempotency key, shipping input and coupon code; server-side actor is resolved by Order | No Promotion claim ID, accepted Promotion plan/fingerprint, or independent owner approval of campaign funding/limits |
| `CheckoutProcessManager.SubmitAsync` + `CheckoutProcessTracker` | Order-owned process ID, submission key, cart ID, later checkout ID and submit milestones | Process row is a submit tracker, not a Promotion intent/authorization record; it has no buyer-bound grant or selected-benefit digest |
| `CheckoutDirectory.AcceptCapturedShippingAsync` | Validated captured shipping evidence for the current Order submit | This is shipping evidence only; it does not authorize Promotion award, funding, gift, stock or claim capacity |
| `CheckoutDirectory.PersistCheckoutAsync` / `CheckoutGroup` | Durable buyer/actor, cart, checkout, seller-order lines, committed prices and reservation IDs | These facts exist only after the current legacy reservation/Order transaction; they cannot retroactively authorize a pre-commit Promotion reserve |
| `CustomerCheckoutOwnershipBridge` | Exact persisted checkout/cart/placed-by actor relation | Read-only ownership proof; no economic intent or service capability |
| `CheckoutPaymentAccessBridge` | Order ownership and a payment-access amount projection | Access/payability is not approval to create a Promotion claim |
| `OrderPaymentFreshPayabilityService` | Current cycle state and live Inventory-held status for persisted Order reservations | A post-submit read-only payment predicate; not the accepted Promotion plan or reserve owner approval |
| `OrderPaymentHoldPreparationService` | Order access, persisted reservation set, active cycle and method-specific payment hold deadline | A later payment preparation operation; it does not establish campaign funding or permit Promotion reservation |

### Consequence for implementation

There is no honest source from which to construct the missing grant today. In particular, generating an `OrderIntentId` from the submission key, treating `CheckoutProcess.ProcessId` as an approved claim, deriving buyer authority from the storefront guest sentinel, or reusing a payment-access amount as campaign funding would all manufacture authority.

Therefore this continuation deliberately does **not** add a grant DTO, migration, DI registration, or fake `IPromotionClaimAuthorizer`. Such a contract would be constructible without the missing owner decision and would weaken, not close, the boundary. The current legacy submit remains unchanged.

### Exact owner decision needed to resume code integration

The Order/Promotion owners must decide where the Promotion accepted plan becomes binding relative to Order inventory and checkout persistence, and name the authoritative producers for:
- buyer identity (including whether guest checkout can ever receive a Promotion grant);
- stable Promotion claim and order-intent identity/idempotency;
- the exact selected campaign/benefit fingerprint and accepted policy version;
- campaign/funder approved caps and local capacity initialization;
- stock/inventory proof, payment-state semantics, reversal routes and absolute expiry/TTL;
- durable handling when the independent Promotion commit succeeds but the later Order transaction fails.

Once these are identified, implementation can add an owner-issued capability and independent verifier against real source facts. Until then, S14-08 stays `PARTIAL_SOURCE / OWNER_INTEGRATION_BLOCKED`; no build, tests, DB, V08/V09, Graphify or economic activation is claimed.


## Negative authorization matrix expanded — 2026-12-29

Added source-level negative cases in `PromotionReserveAuthorizationTests.Exact_owner_intent_is_required_before_any_receipt_lookup` for:
- proof/request disagreement on operation, checkout, claim, cart, and Order intent IDs;
- wrong actor, store, and unexpected Order/Order-event bindings;
- future `ValidFrom` and expired `ValidUntil`;
- existing checks for absent/wrong buyer binding, intent digest, principal, policy/fingerprint, cart version, schema, selected payment/shipping intent and market scope remain in place.

The tests exercise the receipt binding gate directly; they do not claim to exercise a production Order capability issuer (none exists yet), and no receipt lookup or database mutation is performed by these new negative cases. GitHub branch head after this test-only commit: `6f1c0a5620b2097600cc97081486e21cfdd72776`.

Execution status: these tests have been **added but NOT RUN** in this GitHub-only session. CI check-runs queried for the commit returned an empty list. Do not interpret source presence as passing tests. S14-08 remains `PARTIAL_SOURCE / OWNER_INTEGRATION_BLOCKED`.


## Additional owner-proof rejection cases — 2026-12-29

Extended `PromotionReserveAuthorizationTests` again to reject:
- blank service-principal reference and blank authority reference;
- proof carrying a different CommerceContext object/namespace;
- non-canonical sub-10-tick validity boundaries and a validity window already elapsed.

These are source-level negative cases at the receipt binding gate only. They do not provide the missing Order issuer or a production verifier. No local build/test runner is available in this session; the test additions are NOT RUN. The only repository workflow discovered is a manually dispatched Tailscale connectivity check, not a .NET test workflow; no CI run or check result is being claimed.


## Guest checkout and actor-boundary decision — 2026-12-29

The Order storefront currently has a guest actor sentinel, while the V2 reserve writer/receipt binding requires an authenticated non-empty `ActorUserId`, rejects `GuestBinding`, and requires a non-null customer binding in the independently attested reserve proof. No verified guest-to-customer authorization producer was found in the inspected Order checkout path.

Decision for this S14-08 slice: **guest checkout cannot receive an economic Promotion reserve grant**. Do not map the guest sentinel to a customer, treat a guest secret as buyer authority, or weaken the V2 binding. Guest eligibility requires a separately designed and reviewed owner capability policy; until then reject it before receipt lookup.

Added negative source cases for:
- a reserve subject with a different actor;
- a subject carrying a guest binding;
- a reserve owner binding with a null customer ID.

These tests are added, not executed. This closes no production integration gate; no Order issuer/verifier or cross-module durable recovery has been implemented. S14-08 remains `PARTIAL_SOURCE / OWNER_INTEGRATION_BLOCKED`.


## Cross-module capability and transaction integration audit — 2026-12-29

Audited the actual composition and dependency direction at `42ec7f8b7c3285d05579b8aaedd635315ca54408`.

### What exists
- `Order.Infrastructure` references `Promotion.Contracts`, but not Promotion.Application/Infrastructure. Order therefore cannot directly call an internal Promotion writer without violating module boundaries.
- `Promotion.Infrastructure` references `Order.Contracts`; the intended direction for an owner read/capability verifier is Promotion consuming a narrow Order-owned contract.
- `OrderModule` registers the existing checkout process tracker, checkout ownership bridge, payment access bridge and payment-state readers. None issues a Promotion reserve grant.
- `CheckoutProcessTracker` persists only submission idempotency, process/cart/checkout IDs and process status. It has no selected-benefit, accepted-plan, owner-grant or durable cross-module outcome fields.
- `CheckoutProcessManager.SubmitAsync` owns the legacy submit and starts its ambient `TransactionScope` before inventory reserve and order persistence. The Promotion V2 executor explicitly refuses any ambient transaction and opens its own PostgreSQL context.
- `CheckoutGroup` snapshots committed line pricing/discount/promotion display facts, shipping, and seller orders, but is persisted after inventory reservation and does not contain the complete accepted V2 claim intent (claim/operation/order-intent IDs, payment/gift choices, plan fingerprint/policy version, economic owner authority).
- The shared BuildingBlocks security surface inspected exposes the current authenticated user, not a signed, audience-bound service capability/verification primitive. No existing internal service-token signer/verifier or Order-issued Promotion capability was found.

### Implementation decision
Do not insert Promotion reserve inside the current ambient submit transaction. Do not make an unsigned DTO or trust a caller-provided actor/checkout ID as a capability. Do not create a second Order transaction that can race the current submit and then guess whether the independent Promotion commit happened.

The next production slice needs two reviewed owner contracts before source wiring:
1. An Order-owned, durable accepted-intent record and issuer, created from the same authoritative checkout acceptance that owns buyer/cart version, selected benefits, plan fingerprint/policy, and funding/capacity facts. It must be recoverable by a stable operation ID and bound to the authenticated buyer and exact commerce/store namespace.
2. An authenticated server-to-server capability mechanism with explicit audience (Promotion), issuer principal, nonce/operation ID, exact request digest, issued/expiry times, revocation/current-state semantics and cryptographic or equivalent trusted transport verification. The verifier must compare every V2 request field to the stored Order intent, not merely trust a serialized claim.

Then a durable Order orchestration/reconciliation protocol must persist the Promotion operation outcome reference and recover the two independent commits without generating a new operation ID. The exact point of this pre-commit orchestration must be designed alongside the inventory reservation lifecycle so a Promotion claim cannot outlive a failed Order submit without a durable release/reconciliation path.

### Why no production source was changed in this slice
The repository has no current owner source for the accepted V2 plan/intent and no existing trusted service-capability primitive. A production issuer, verifier, DI registration, or migration built without those authorities would be security theater and could create economic reservations from unsigned or incomplete data. No safe implementation can be completed from the present source facts alone.

No build, tests, database migration, CI, or Graphify execution is claimed. S14-08 remains `PARTIAL_SOURCE / OWNER_INTEGRATION_BLOCKED`. Existing Best/First policy and composition deferral remain unchanged; S14-09 remains untouched.


## V2 checkout call-graph audit — 2026-12-29

Followed the actual Order checkout directory call graph across every current `CheckoutDirectory*.cs` partial:
- The main `CheckoutDirectory` constructor depends on the legacy `ICheckoutPromotionPort` and `CheckoutDirectory.cs` has no V2 evaluation/claim dependency.
- None of the six checkout directory partials contains a reference to `IPromotionEvaluationV2`, `IPromotionClaimsV2`, or a Promotion claim contract.
- `PromotionModule` registers `IPromotionEvaluationV2` to `PromotionEvaluationV2Adapter`, but no Order checkout consumer was found in the inspected checkout directory call graph.
- The actual submit flow still calculates legacy seller-order quotes before opening its Order `TransactionScope`; no V2 selected-benefit assessment/accepted-plan handoff is made at the point where Order owns the final cart and seller-order facts.

This confirms the blocker is earlier than the missing claim authorizer: there is currently no Order-owned V2 checkout integration point that produces and retains the accepted selected-plan evidence consumed by the internal reserve writer. Wiring only an `IPromotionClaimAuthorizer` would therefore still leave the writer without a legitimate `CampaignAcceptedPlanReceipt` revalidation producer.

### Required implementation order (no bypass)
1. Define an Order-owned checkout application port and a Promotion-owned internal V2 orchestration contract with explicit request/response data. Keep Order dependent only on Promotion.Contracts; do not add a reference to Promotion.Application/Infrastructure.
2. At a reviewed point in Order's pre-submit flow, obtain the current cart version, buyer/actor, exact gift/payment/shipping selections and approved campaign policy; call the read-only V2 assessment/revalidation path and persist the accepted intent in Order's own transaction before issuing any Promotion economic capability.
3. Design the durable two-module operation state and compensation/reconciliation before calling the independent Promotion transaction. Order must recover the exact same operation/claim/intent and know whether a Promotion commit occurred if its own inventory/order/cart transaction fails.
4. Only then implement the authenticated owner issuer/verifier, register `IPromotionClaimsV2` behind that owner boundary, and add integration tests proving stale cart, wrong buyer/store, guest, capacity race, Order rollback after Promotion commit, unknown Promotion commit, and same-operation replay.
5. Preserve the existing legacy checkout path until the V2 path is explicitly enabled by the reviewed cutover policy; no implicit fallback from an attempted economic V2 reserve to legacy pricing.

This is a source-call-graph audit and integration design checkpoint only. No source service, route, migration, DI registration, economic execution, build, test, database or Graphify run is claimed. S14-08 remains blocked and S14-09 remains untouched.


## Owner-approved Order ↔ Promotion policy — 2026-12-29

The user explicitly approved the following production policy. This is now the governing decision for S14-08 integration:

1. **Authenticated buyer only.** An economic Promotion reserve is permitted only for a real authenticated buyer whose identity is independently resolved by Order. Guest checkout is rejected before any Promotion receipt lookup, claim read that could disclose private state, or economic operation. Never translate the guest sentinel/guest secret into a buyer identity.
2. **Durable owner intent before reserve.** Order must persist an immutable accepted checkout intent containing the exact buyer, Commerce/Store scope, cart and cart version, stable Order intent/checkout/claim/operation identities, accepted selected-plan fingerprint and policy version, gift/payment/shipping choices, and approved funding/capacity facts. Promotion authorization is issued only by reading and verifying that persisted owner record; caller-supplied IDs or unsigned DTOs are not capabilities.
3. **Two independent transactions, explicit reconciliation.** Promotion's atomic claim/receipt transaction remains independent of Order's inventory/order/cart transaction. Order persists the exact Promotion operation identity and its reconciliation state. If Promotion commits but Order later fails, Order must query/recover that exact receipt and issue an authorized release/compensation operation using the same operation lineage; it must never mint a replacement claim/operation or assume a timeout means failure.
4. **Receipt is the only success proof.** A reserve is successful only when the exact durable finalized Promotion receipt is available and validated. Unknown commit remains unknown until primary receipt recovery resolves it. No fallback to legacy pricing after a V2 economic attempt has started.
5. **No early activation.** Preserve the existing legacy path until the reviewed V2 cutover is complete. No public route, DI activation, or economic execution may be enabled while owner intent, compensation/reconciliation, authorization, and real PostgreSQL proofs are incomplete.

### Implementation sequence

A. Add Order-owned durable promotion intent/outcome model and append-only/transition constraints; migration is forward-only and must preserve all existing Order data.  
B. Add an Order Contracts read/command seam that exposes only verified intent and records Promotion operation outcomes under Order ownership.  
C. Integrate the pre-submit assessment/selection path to persist the accepted immutable intent before any independent Promotion reserve.  
D. Implement the Promotion authorizer by verifying the Order-owned durable intent; do not trust request identifiers alone.  
E. Implement the Order orchestration/reconciliation worker/use case for reserve receipt recovery and exact-operation release when the Order transaction fails.  
F. Wire the internal V2 reserve writer only behind the completed owner path; keep public commands and legacy path gated until cutover approval.  
G. Execute focused and two-connection PostgreSQL tests: authenticated/guest, wrong actor/store/cart/version/fingerprint, concurrent same-operation replay, capacity race, Promotion commit followed by Order rollback, unknown commit/primary recovery, compensation idempotency, and no legacy fallback after V2 attempt.

No implementation, build, tests, migration, DB execution, CI or Graphify run is implied by this decision record. S14-08 remains PARTIAL_SOURCE / OWNER_INTEGRATION_BLOCKED until every gate is implemented and proven; S14-09 remains untouched.


## First implementation gate — Order submit input mismatch

After the policy approval, traced the current real storefront submit contract and process manager again:
- SubmitStorefrontCheckoutCommand currently carries CartId, GuestSecret, ExpectedCartVersion, IdempotencyKey, Shipping, and CouponCode only.
- SubmitCheckoutCommand carries cart access/version, actor and buyer party, idempotency, shipping, coupon, and captured shipping groups; it has no V2 Promotion OperationId/ClaimId/OrderIntentId, accepted-plan fingerprint/policy version, selected gift rows, or explicit payment selection.
- The current checkout process begins its Order TransactionScope before inventory reservation, order persistence, and cart conversion. Promotion's internal reserve writer correctly refuses ambient transactions and creates its own independent READ COMMITTED transaction.
- The V2 assessment contract already accepts payment, gift and shipping revision choices, but its response is diagnostic only and contains no accepted economic plan/receipt. A separate owner-owned acceptance step is therefore required; treating an assessment result as a reserve authorization would violate the contract.

Implementation consequence: do not call Promotion reserve from the current submit command by synthesizing IDs or by deriving a plan fingerprint from the diagnostic assessment. The next source change must introduce a versioned Order-owned accepted-intent input/record and its lifecycle before any writer invocation. Its write must occur outside the ambient Order submit transaction in a deliberate durable protocol, while retaining the exact same stable operation IDs for recovery. The pre-submit acceptance must also include the selected benefit/payment/shipping data that is currently absent from the submit DTO. No V2 route/DI registration is enabled by this audit.


## Implementation increment 1 — Order-owned accepted intent record (2026-12-29)

Source changes pushed on the architect branch:
- Added `AcceptedPromotionIntent` to the Order domain. It binds immutable Intent/Operation/Claim/Checkout/Cart identity, exact cart version, authenticated CustomerId, StoreId, commerce scope, accepted plan fingerprint, policy version, exact accepted selection JSON, and durable receipt/reconciliation status.
- Added domain transitions: Accepted → ReservePending → Reserved; failure path ReservePending/Reserved → CompensationPending → Released. Invalid transitions and empty/malformed identity/receipt are rejected.
- Added OrderDbContext mapping and unique indexes for operation, claim and checkout; added a forward-only additive PostgreSQL migration and a DB trigger that prevents changing accepted identity, policy or selection payload after insertion. Released is terminal.
- Added focused aggregate lifecycle tests.

Commits in order:
- `157bf83745bc959bae24545ffa58a5c58af4061c` — domain aggregate.
- `633079687494a618d8b5814048153429737da15b` — EF mapping.
- `ee84b8a2bfab41f2dcc9c4e2e6ddc5a41289b2a4` — migration.
- `25bed00955eb17cf8604f20a00860267dd9b7af8` — focused tests.

Important boundary: this is the first persistence primitive, not yet an end-to-end Order↔Promotion integration. No application store/transaction orchestration, Order-owned authorization adapter, reserve call, reconciliation worker, runtime DI activation, migration application, compilation, test execution, or PostgreSQL concurrency proof has been completed in this increment. The V2 reserve path remains unregistered and unavailable; guest checkout remains excluded from any economic reservation. S14-08 remains open.


Hardening follow-up:
- Added a separate forward migration `20261229103000_ProtectAcceptedPromotionIntentDeletes` attaching the same database guard to DELETE, so accepted-intent evidence cannot be removed through direct SQL/EF deletion either.
- This is additive and must be applied only after review on the intended DEV database. Neither migration has been applied in this work session.


## Implementation increment 2 — Order-owned persistence port (2026-12-29)

- Added `IAcceptedPromotionIntentStore` in Order Application with exact-operation and checkout recovery reads, durable initial insert, and tracked state persistence.
- Added the EF implementation against the OrderDbContext and registered it in OrderModule DI.
- Added an EF InMemory persistence/recovery test proving a newly accepted intent can be read back by the same OperationId and CheckoutId.

Commits:
- `de6a5e25ea7eeef4be117af336c1b332cd3e29d9` — application store port.
- `fe5f33cfcd90eaf40b4dd2867e7f224295a4f258` — EF store.
- `e713458f1d7b95c585470dc5fb5c4eabfb7c0f8c` — DI registration.
- `a2846ba1d9968a112f6d2936665ec3846fc80144` — persistence/recovery test.
- `7940c896f49d0786c7e699d3eb1c8ad88bccef05` — DELETE guard + checkpoint hardening record.

Still outstanding: no caller yet creates the accepted intent from a fully server-verified V2 assessment; no public/internal Order contract exposes a verified owner binding to Promotion; no Promotion authorizer consumes this store; no reserve/commit/release orchestration or recovery worker is wired. No build/test command or PostgreSQL migration was executed in this session. Treat the tests as authored, not passed. S14-08 remains open.


## Architecture guard hardening — AQ evidence checkpoint (2026-12-29)

A source review found a financial-evidence defect in the first persistence slice: a single receipt field would have overwritten the original reserve receipt when compensation completed. This has been corrected before any integration or migration activation:
- Separate immutable `promotion_reserve_receipt_json` and `promotion_release_receipt_json` fields now preserve both sides of the economic operation.
- Domain validates both accepted-selection and receipt payloads as bounded JSON objects.
- PostgreSQL guard now enforces immutable accepted identity/selection/policy, legal state transitions, immutable reserve/release receipts, required receipt evidence for Reserved/Released, monotonic `updated_at`, and terminal Released state.
- DELETE rejection uses its own trigger function and reversible migration.
- Order EF model snapshot now includes the new aggregate, columns, indexes and constraints.
- Existing Order Application/Infrastructure organization guards now cover the new port/store paths, DI registration, Contracts-only dependency and migration/snapshot evidence.

### Commit trail for this hardening increment
- `1fdc29a7bdf5c4e9cc1b589b0317d241493c5ad8` — separate reserve/release receipt properties.
- `f5c3500c27b9b90614e0556f26ce6dfbb1f81c3e` — EF receipt mapping.
- `4be46fee14dbaa78ff03435d4ebbe33bbd17fe9f` — additive migration columns and state/receipt guard.
- `fcdc27846a7616207218df5d38585f9cb1ec11bd` — preserve both receipts in domain lifecycle tests.
- `c68672fcab391e4b20693645b83ccc8edfa817da` — persistence test aligned to new receipt fields.
- `b305070097479e0e8bd66f3de157862bb461f7a1` — database transition and receipt immutability enforcement.
- `739f0ba593672c56f6cd3775f901cf528bbdd02c`, `d6cd1f249d8b3736ab8cb068e8e2f9070ed82825`, `e2d9bd72f3a0b549cf78cfa07edb65ce32ebc72c` — dedicated DELETE guard, PostgreSQL dollar quoting and reversible Down.
- `0127d205ca5f2bb64e42a5eb99a7b3f59ceb7063`, `c9617f2b3807e4ce3c6cd0869ad7b7f037aa1a17`, `14534b4b2914319641e7692c0222ddb3697bd22a` — JSON-object validation and negative tests.
- `00e7a124eaa7adc1c0711e25e7c2dbc1b4eb9e0d`, `74863e02c57fb6bfec37ef2157052258035b34af`, `b2b64b30f54fff8f5421bab553ed913efda21f4b`, `325eb293afe02773543574951965c6866b4a7f38`, `654972185292c2b66d14050c63fc7fee1484111f` — path/namespace, DI, ownership, migration and model-snapshot architecture guards.
- `ea7ea541554f7028a20c4f2ef180724e7ff120d2` — synchronize OrderDbContextModelSnapshot.

### Mandatory AQ-01..AQ-08 from `docs/opencode/ARCHITECT-QUALITY-GATE.md`

| Gate | State | Evidence / reason |
|---|---|---|
| AQ-01 Central multilingual architecture | NOT_APPLICABLE | No HTTP route, language registry/provider, culture, direction, calendar, resource catalog, or user-facing localized string changed. Domain failures are stable machine codes only. |
| AQ-02 Clean backend layering | PASS (source review) | Aggregate/invariants in Order.Domain; persistence port in Order.Application; EF implementation/migrations in Order.Infrastructure. No business behavior was added to Host or Endpoints. |
| AQ-03 Clean frontend layering | NOT_APPLICABLE | Backend-only change; no frontend path touched and frontend freeze preserved. |
| AQ-04 CQRS | NOT_APPLICABLE | This increment adds a persistence primitive/port only; no application command/query use case or endpoint was introduced. The future reserve orchestration must follow the real MediatR path if it becomes an application use case. |
| AQ-05 Component reuse | NOT_APPLICABLE | No UI component, grid, form, toast, or shared presentation code changed. |
| AQ-06 Physical folder/namespace ownership | PASS (remote source-tree review) | Existing Order capability folders reused; path/namespace checked; `Tooba.slnx` grouping and manifest/root allowlists unchanged. Detailed evidence is under `structure/`. Formal Structure state remains BLOCKED pending focused guard execution. |
| AQ-07 Responsibility and source-size discipline | NOT_RUN | LOC deltas were reviewed (Domain +20, DbContext +5, snapshot +47, infrastructure guard +54, application guard +1); no new oversized production file or baseline widening. However, the applicable backend architecture/test guards were not executed. |
| AQ-08 Module separation and clean Host | PASS (full S14-08 source/diff audit); automated guards NOT_RUN | Compared the complete S14-08 source slice from `4403e07c40b7ab3efd014a360e900190ce9b055c`. The only Host paths changed are two Host architecture-test inventories, each adding the two new Promotion migration filenames; no Host production source/project, route, handler, policy, or persistence changed. `OrderModule.cs` has one expected registration for the Order-owned `IAcceptedPromotionIntentStore`; no Host composition change. Order Infrastructure references Promotion.Contracts only. Promotion Infrastructure references Order.Contracts (not Order Application/Domain/Infrastructure) and the other foreign module edges are Contracts-only. Changed Promotion reserve classes use their own Promotion layers plus stable Contracts; no direct Order implementation-layer import was found. Existing foreign-layer and module/Host migration inventory guards are present, but were not executed. This is an independent source/diff audit, not an automated test pass. |

This table uses the current owner-mandated AQ definitions, not the older AQ numbering in the auxiliary skill note. No AQ is represented as runtime-tested.

### Structure and execution state

- `Structure-Handoff-State = REQUIRED`; `Structure-State = BLOCKED`. The eleven required Structure evidence files are recorded under `structure/`; focused structure guards remain unexecuted.
- AQ-07 is `NOT_RUN`; therefore this is **not architect-certified** and must not be accepted as a complete gate packet.
- No local access, build, test, PostgreSQL migration, database proof, CI success or Graphify run is claimed.
- No Order↔Promotion runtime authorization, V2 reserve, compensation worker, or route activation has been added. Guest economic reservation remains fail-closed. S14-08 remains open; S14-09 remains untouched.


## Authenticated actor binding and Structure evidence — 2026-12-29

A further contract review found that a customer/buyer identifier and the authenticated user principal must be distinct. The owner record now stores both `CustomerId` and non-empty `ActorUserId`, plus the exact `IntentSchemaVersion` required by the Promotion V2 reserve request. These fields are immutable in the PostgreSQL guard and represented in EF mapping, migration and model snapshot. Negative domain coverage rejects an empty actor.

Additional commits:
- `708a6181cb5ccd79d60e2954c004667215ffaa81` — persist authenticated actor and intent schema version.
- `2c311ef7cd78f88c48b84a2579b42bcbf8c04449` — update domain lifecycle tests.
- `01ff3e946f74467ebcd7e76cc6d576c3b2c73856` — update persistence test.
- `740a2807e140a4855097409d61a5a448c240fd60` — EF mapping.
- `2d4a6ddce1725235c4df6933da5208b23a3780e4` — migration columns and identity constraints.
- `bf4356b9d2a9b74fe9c33abd9a857428f6c493a5` — model snapshot.
- `0535dffae57a5b4449e2062d61fb7e6cd8c5c9dd` and `0fc9e0af59449cc3945eef39b896da9cd3fd7b47` — EF and snapshot check constraints.
- `18d47b3d5962399caab86c8148b99dda8ab13f1f` — actor negative test.
- `e554702eefed40b732e9f76e7616fac2eeceee4d` through `9d895c7e91d58c7d9dcfb7419f775846c3c6cb26` — eleven Structure evidence artifacts.
- `25d8da9b73644a0f9a529b902a3ef4bb5ec577a7` — AQ checkpoint corrected to the active owner-mandated AQ definitions.

Structure evidence files:
`structure/physical-tree-before.md`, `physical-tree-after.md`, `folder-granularity.md`, `capability-map.md`, `solution-explorer.md`, `path-namespace.md`, `root-allowlist.md`, `stale-duplicate-copy.md`, `cohesion-balance.md`, `manifest-structure.md`, `validation.md`.

The formal Structure result is BLOCKED pending execution of the focused Order structure/architecture guards. The current AQ packet has AQ-07 as NOT_RUN; AQ-08 source/diff review is PASS while automated guard execution remains NOT_RUN; no architect acceptance is claimed.


## Final invariant hardening in this checkpoint

- Added monotonic timestamp validation to every accepted-intent lifecycle transition, matching the PostgreSQL trigger's `updated_at` regression guard.
- Extended focused negative coverage for regressing timestamps, empty authenticated actor, malformed JSON, and preserved independent reserve/release receipts.
- Extended the Order architecture guard to assert persisted actor and intent schema version columns.
- Commits: `973896f3a5b8f0ffc0e010602dbcb8bdafbf384d` (domain monotonic transition guard), `a48861cef418c5848459d1b85ad5d5baa4fcb4ed` (negative test), `046d4d659fef110d673c29409821a04316601e61` (architecture guard).

## AQ-08 independent source/diff audit — 2026-12-29

**Result: PASS for the candidate diff and current source boundaries. Automated guard execution remains NOT_RUN.**

Candidate reviewed: `0f33d4f84b0279d4b7b9ab77fda75b3da572d33e` (subsequently updated only by the evidence and guard commits listed below).

Evidence:
1. This section originally reviewed the narrow correction diff from `0ad7c1c5351b9f5389f4a74b22cdaf5523ab9ec4`; it is not the full S14-08 delta. The complete S14-08 slice is separately audited below against its actual slice base `4403e07c40b7ab3efd014a360e900190ce9b055c`.
2. `Tooba.Order.Infrastructure.csproj` is byte-for-byte unchanged from base. Its foreign Promotion edge is `Tooba.Promotion.Contracts.csproj`; no Promotion Application, Infrastructure or Domain reference is present. Other foreign module references in this project are likewise Contracts-only.
3. Existing `OrderInfrastructureForeignLayerBoundaryGuardTests` is present and checks the complete Order Infrastructure project graph and all production C# source files for foreign Application/Infrastructure/Domain references. It is not a new feature-local replacement for the repository-wide module boundary guard.
4. Existing `OrderInfrastructureOrganizationGuardTests` checks the new intent store's Order-owned namespace/path and explicitly rejects Promotion Application/Infrastructure references in that store. The scoped guard also asserts the Promotion Contracts project reference and rejects the three foreign implementation-layer project references.
5. The changed Domain aggregate imports only System.Text.Json and Tooba.BuildingBlocks; the Order-owned Application port and Infrastructure store remain within Order layers. The SQL migration owns only the `order` schema/table and contains no foreign-schema join/FK or direct cross-module SQL.
6. `Tooba.Order.Application.csproj` and `Tooba.Order.Endpoints.csproj` retain their existing references; no foreign implementation-layer dependency was introduced. No Host business route, handler, policy or persistence was added.

During this independent review, a persistence constraint omission was found: the SQL migration did not yet reject an empty `actor_user_id`, although the EF model and snapshot did. Corrected the migration and added an architecture assertion:
- `d1b9c7966ac310739b9bf1da147960bf0435a2fb` — SQL check constraint now rejects an empty actor id.
- `0f33d4f84b0279d4b7b9ab77fda75b3da572d33e` — guard requires the actor-id check to remain in the migration.
- `271bb5fafcdd5a02d0b8a4c80dcabe1c8fa18ab9`, `bf236a3cccaebec547c4c95aa5dd51323bbd379b` — corrected physical-tree evidence after checking every claimed path against the actual base tree. The Domain, port, store and migrations already existed at base; they were modified, not newly created.

**Limits:** The source/diff audit was completed through GitHub. No local checkout, `dotnet test`, build, PostgreSQL migration execution, or GitHub Actions run was available/performed. Therefore the automated foreign-layer/architecture guard is not claimed as executed. AQ-08 source review is PASS; execution evidence remains pending. This does not certify S14-08 or waive AQ-07.

## AQ-08 full S14-08 slice audit correction — 2026-12-29

**Slice base:** `4403e07c40b7ab3efd014a360e900190ce9b055c`.
**Reviewed branch head before this evidence correction:** `34a4ba5b13aaa0de9a11a48e9b95956741b31322`.

The earlier AQ-08 audit against `0ad7c1c5351b9f5389f4a74b22cdaf5523ab9ec4` covered only a narrower follow-up delta. It must not be read as the complete S14-08 audit. The full slice compare shows:
- Two changed Host paths are architecture test files only: `PromotionModuleAmsc001W3CertGuardTests.cs` and `PromotionModuleAmsc001W3R3CertGuardTests.cs`. Each change adds the two S14 migration filenames (`20261229124000_PromotionSingleCampaignClaim.cs` and `20261229125000_PromotionAtomicReceiptFinalization.cs`) to the existing migration inventory. No Host production source or Host project file changed.
- `OrderModule.cs` adds exactly one composition registration: `IAcceptedPromotionIntentStore` → `AcceptedPromotionIntentStore`. Both interface and implementation are owned by Order; this is module-local DI, not Host business logic.
- No `.csproj` file changed in the full slice. Order Infrastructure uses `Tooba.Promotion.Contracts`; Promotion Infrastructure uses `Tooba.Order.Contracts`. No foreign Application/Domain/Infrastructure project reference was found in the four Order layer project files or the changed Promotion Infrastructure project.
- Changed Promotion reserve implementation files import Promotion-owned Domain/Application/Contracts and shared platform contracts. Direct references to Order implementation namespaces were not found; `OrderIntentId` is an opaque identifier carried in the V2 contract/proof, not an implementation dependency.
- The existing Host guard edits are migration inventory maintenance. The existing Order architecture guards assert the Order-owned store/port/DI registration and reject Promotion implementation-layer references.

**Corrected AQ-08 result:** PASS by independent source/diff review for this full slice; automated guard execution remains NOT_RUN. The prior narrower audit wording has been corrected above. This does not claim test execution or runtime proof.

**AQ-07 / Structure remain open:** no local checkout or local execution is permitted; no GitHub Actions workflows are configured in this repository branch and no Actions run exists for this candidate. The applicable .NET build, Order/Promotion architecture guards, test projects, and PostgreSQL migration/transaction proofs cannot be truthfully marked PASS from source inspection. Continue source review and keep S14-08 open until an authorized runner supplies the execution evidence.

## AQ-08 completion checkpoint — 2026-12-29

Final branch-head audit: `e639f7a94d0675ccc0b50aa315fc28a98a1e0a52`.
- The exact candidate/base comparison returned zero Host-path changes, zero `.csproj` changes and zero Endpoint-path changes.
- Parsed all four Order layer project files (Domain, Application, Infrastructure, Endpoints): zero foreign Application/Infrastructure/Domain project references were found. The Promotion edge in Order Infrastructure is Contracts-only.
- Verified the migration's `actor_user_id` non-empty check and the matching durable architecture assertion after the omission found in review was fixed.
- Architect branch head verified at `e639f7a94d0675ccc0b50aa315fc28a98a1e0a52`; Cloud branch head remained `9d58fe880f3bc555514961b61f7b99db95386d81`.
- No GitHub Actions run was present for the reviewed push. No local build, .NET tests, or PostgreSQL execution is claimed.

Therefore AQ-08 is **PASS by independent source/diff audit**. The automated architecture test remains **NOT_RUN** and is an outstanding execution item; it is not being represented as a passing test. AQ-07 and formal Structure execution remain open, so S14-08 is not architect-certified or closed.

## Durable Promotion foreign-layer guard — 2026-12-29

Added a focused assertion to the existing `PromotionArchitectureGuardTests` so the source boundary found during AQ-08 review is machine-checked on the next authorized runner:
- `Infrastructure_has_no_foreign_implementation_layer_project_or_source_reference` scans Promotion Infrastructure project references and all its production C# sources.
- It permits the Promotion module's own Application/Domain/Infrastructure layers and rejects foreign module Application/Domain/Infrastructure references. Contracts references such as `Tooba.Order.Contracts` remain allowed.
- The test does not alter production behavior, public registration, or Host composition.
- Commits: `2a12fa4e9f6e869d3c7e321be8e1d2e34ee850e2` (initial guard), `42ec7a3a68b4c01957c89622666d31cd1a8edc5b` and `aa78ca967e4ce162d98c0db3e712ea8b91731316` (regex/source-filter corrections), `7f44167eaa3200018b08cbcf706aeec394891a27` (final corrected guard body).

**Execution status:** guard source is committed but not executed. No local checkout or command was run. The next authorized runner must execute `dotnet test src/backend/Modules/Promotion/Tooba.Promotion.Tests/Tooba.Promotion.Tests.csproj --filter FullyQualifiedName~PromotionArchitectureGuardTests` and the Order architecture guard tests, then report raw output and exit codes. Any compile/test failure must be fixed before AQ-08 automated execution can be marked PASS.

## Continued S14-08 review — Order test compile defect and runner inventory (2026-12-29)

Branch-head review continued from the full source slice. A concrete test-source defect was found in `AcceptedPromotionIntentTests.Invalid_owner_identity_or_plan_is_rejected`: the `Create(...)` call passed a `Guid` where `intentSchemaVersion` is an `int` and shifted the remaining arguments, which would prevent the Order test project from compiling. Corrected the call to pass five identity GUIDs, `cartVersion = 0`, `intentSchemaVersion = 1`, then customer/actor/store and the remaining arguments in the declared factory order.

- Repair commit: `e7ca5d733ac8f4fd79726eb833375452316e3e7c`.
- Classification: confirmed test-source defect; not a product behavior change. Root cause: the negative test was added without matching the full `AcceptedPromotionIntent.Create` signature. Prevention: retain the focused factory-validation test and run the Order test project compile/targeted tests on the authorized runner before any acceptance.
- The corrected source was fetched again from the architect branch. This is source verification only; no C# compiler or test runner was executed here.

### Runner / CI availability correction

The branch contains exactly one GitHub Actions workflow, `.github/workflows/tailscale-test.yml`, and it only connects a Windows runner to Tailscale and prints status/IP. It does not build or test .NET. It is `workflow_dispatch` only; no workflow-dispatch action is available in the connected GitHub capability. No push-triggered run was returned for repair commit `e7ca5d733ac8f4fd79726eb833375452316e3e7c`. Thus the earlier phrase 'no workflows configured' is corrected: a Tailscale-only manual workflow exists, but there is no repository CI workflow that can execute these required .NET/DB gates.

Current refs observed during this review: architect branch `e7ca5d733ac8f4fd79726eb833375452316e3e7c`; Cloud branch `9d58fe880f3bc555514961b61f7b99db95386d81`. Cloud remains untouched.

**Still blocked, not waived:** Order/Promotion .NET build and architecture/test execution; EF/PostgreSQL migration parity and V08/V09 real concurrency/rollback/unknown-commit proof; AQ-07 and Structure execution; genuine Order-issued buyer-bound Promotion capability and authoritative accepted-plan/funding/stock/calendar/TTL facts. No owner grant or policy is fabricated, no public reserve path is registered, no migration is applied, and S14-09 remains untouched.

## Continuation — Order primary verified reserve-intent read (current source)

Base `a30c24c2b92b30a32236b0a738790a90af8b2d1a`. Added Order-owned Contracts-only `IOrderPromotionReserveIntentReader` in the existing Storefront capability; read-only primary lookup by exact operation/intent/claim/checkout/cart and authenticated actor, no ambient scope or wrong database route. Existing immutable accepted-selection JSON now has a strict versioned material codec (exact scope/store, policy fingerprint, accepted proof/window, payment/shipping/gift selections; no raw coupon, no guest, no untyped legacy JSON). The scope key is recomputed, not supplied by caller, and the owner primary reader denies non-pending states for new reserve. Advanced/expired states return **replay only**. Read-only DI registration is not economic activation. No new schema, no change to legacy submit. Source tests and path/registration guards added, NOT_RUN. Next: Promotion verifier must compare exact stored normalized intent and independently check its own trusted store scope; propagate replay-only to the reserve writer so missing receipt cannot become a new hold. The actual authoritatively prepared accepted plan and Order pre-submit write/use case are not yet connected. No fake approval or activation.

## Continuation — authentic Order-backed Promotion reserve authorizer

Base `74d7f77325a74b8fcee610d1bb702b158306fece`. Implemented and registered `OrderPromotionClaimAuthorizer` against the new **Order Contracts-only** primary reader, not the legacy checkout-ownership/payment access reader. Authenticated actor, exact durable intent/operation/claim/cart/checkout, scope, customer, plan/version and selected payment/shipping/gifts are checked. The canonical Promotion intent hash is calculated from the verified stored material first and compared with the caller hash (no duplicate canonical algorithm). The immutable accepted policy fingerprint/window is propagated into receipt binding and revalidated in writer and locked fence. Fresh authority is a bounded technical lease (up to 30 seconds, never beyond accepted expiry); an expired/advanced intent is replay-only, looks up the primary, and cannot acquire pending receipts, initialize capacity or reserve. Terminal authorizer operations still deny pending S14-09. Guest/coupon/composition restrictions retained. Focused exact/foreign/changed/guest/replay-only source tests added, NOT_RUN. No economic service or public handler activated; next Order-owned acceptance and pre-submit reserve coordination, including genuine fresh plan source and exact result persistence. No actual policy/funding/stock/TTL approvals fabricated.

## Continuation — durable Order rejection and terminal intent identity

Base `a5e14c794af7d86293151e8d6622daeca0e85597`. Expanded strict acceptance material with canonical PlanId, generation, currency and scale, so the later fresh plan is required to reconstruct the same header rather than guessing. Added Order domain Rejected terminal state for the exact durable Promotion rejection receipt; unknown ReservePending remains unresolved and cannot transition to compensation without confirmed reservation. Forward-only additive migration `20261229104000_OrderPromotionReserveOutcome` extends the status check and existing immutable SQL guard, blocks truncate and refuses upgrade/downgrade with ambiguous relevant evidence rather than deleting it. Existing migration history is unchanged. EF mapping/snapshot and source tests updated; no DB/build/test execution. Next coherent slice: use these invariants in primary compare-and-set Order persistence and pre-submit coordinator. No terminal Promotion release or S14-09 started.

## Continuation — durable Order pre-submit reserve coordination

Base `8952f578543d2085bf411d8aff4e9e2a27e02099`. Existing Order store has independent primary exact-actor/operation reads, atomic insert-or-read and status/time compare-and-set using parameterized SQL and no ambient transaction. New Order Application coordinator verifies the accepted plan through a narrow gateway before writing any accepted record, persists ReservePending before the independent Promotion call, validates exact operation/claim/checkout/version/expiry/event or durable rejection, persists original receipt under the same operation, and never reports success without the independent Order read. Unknown result and persistence failure retain the same pending lineage; no legacy fallback or replacement ID. Only proven Reserved can record a durable CompensationPending obligation; terminal release remains S14-09. The coordinator depends on a real Promotion plan and reserve gateway, not a client DTO; source wiring of that gateway is next. No external I/O under Order row locks, no ambient suppression. No build/DB/tests executed.

## Continuation — internal Order/Promotion economic handoff and lazy exact revalidation

Base `705f8fef69115cc4e877b1fb3c7df94876f0abd2`. Added a narrow reserve-only Promotion Contracts interface, actual Order gateway and Promotion adapter. Registered the internal coordinator, adapter and reserve executor, not public endpoints or terminal claim commands. Both first acceptance and a fresh hold run the actual `CampaignAcceptedPlanPolicy.Revalidate` from complete verified facts; exact scenario, subject, plan and policy identities, checkout acceptance proof, payment, shipping revision and explicit gift selection are compared. The writer receives the current approved policy and plan together lazily; existing authentic receipt recovery runs before fresh facts collection and evaluation, including retries. Durable Order binding now also fences the accepted proof reference. A missing or ambiguous complete owner-facts producer is fail-closed; no provider fakes commercial approval. The genuine complete `ICampaignAcceptedPlanFactsReader` implementation and caller/checkout activation remain blocked on authoritative owner proof and S14-11 composition. Existing legacy checkout remains unchanged. Tests/build/DB NOT_RUN. S14-09 not started.

## Continuation — coordinator failure/replay tests and exact primary reserve receipt fence

Base `7d4e91b763ca8c0f67be71c8fdfd90615417b8dd`. Tests exercise the actual Order coordinator with explicit test-only doubles: Accepted → durable ReservePending before the Promotion call; exact success receipt/replay without new verification; unknown/mismatched receipt leaves pending; failure of the independent Order receipt write recovers same operation; durable rejection terminal; compensation only after a proven hold; ambient and denied acceptance perform no economic work. The Promotion receipt read now explicitly requires primary for normal as well as unknown recovery, pending insert has a primary predicate, and receipt expiration must equal the accepted plan's fixed expiry. No tests/build/DB executed; test doubles are not production facts or runtime evidence.

## Continuation — independent Order store/market fence

Base `cf9208fac1e17d9b7c6ddd020227b99559c94960`. The Order primary reader and persistence protocol now verify the actual StoreContext contract, merchant StoreId and allowed market independently of Promotion and the current buyer. This closes same-actor/cross-store receipt replay, not just new reserve. StoreId is a SQL predicate before materialization; typed scope and unchanged current context/store are independently checked after the read, and inserts/CAS require the owning route and scope. The dependency is Contracts-only. Focused scope and path guards added. Runtime execution NOT_RUN.

## Remaining release/evidence gates — exact handoff, not a new design pass

Current source base for this checklist: `014fbf8ecaedbd839cd34b6e2e4c91bfcb1d029a`. The reserve protocol implemented on this branch is **not** a validated final V09 PASS, full production activation or permission to apply migrations. No S14-09 terminal handler was implemented. No local workspace or real DEV was accessed; remote GitHub branch parity was checked after every source slice.

| Item | State | Concrete next action / owner |
|---|---|---|
| Order accepted intent, exact actor/store scope, persistent pending, CAS known result; actual Promotion authorizer | SOURCE_IMPLEMENTED | Build and exercise with real Order PostgreSQL and independent Promotion contexts. No duplicate implementation. |
| Atomic Promotion reserve, receipt, movement, outbox, capacity and retry | SOURCE_IMPLEMENTED | Focused source and actual PostgreSQL V09. No rework of composition. |
| Accepted plan fresh verification and owner handoff | SOURCE_IMPLEMENTED_PROTOCOL / OWNER_FACTS_BLOCKED | Implement **one** genuine `ICampaignAcceptedPlanFactsReader` in Promotion, using existing batch Cart/Pricing/Shipping/Payment/Offer/Party/local publication readers and approved authoritative owner ports. Its checkout proof Reference must match the independently verified acceptance reference. Build a complete candidate set, verified same-scenario header and full evidence. Do not infer missing stock, initialize arbitrary caps or use diagnostic V2 as economic evidence. |
| Approval records and real facts | BLOCKED_DEPENDENCY | REQ-06 actual approved version/window, singleton Best/First (First order authority), TTL, zero-payment determination, tax-exclusive shipping charge/group proof, seller consent, effective inventory/gift stock, funding allocations and reversal route, capacity/calendar owner approvals, publication/generation/epochs. Bind exact subject/checkout/cart/policy and validity on every fresh invocation. Missing means fail closed, not a default. |
| Order checkout caller / acceptance generation | S14-11/S15 INTEGRATION | Issue stable server CheckoutId/OrderIntentId/ClaimId/OperationId once. Return only a real owner-prepared canonical PlanId/fingerprint. After explicit accepted record, call `OrderPromotionReserveCoordinator.AcceptAsync` and `ReserveAcceptedAsync` **before** inventory/order/cart transaction. Only durable Reserved may proceed; UnknownOutcome keeps same operation and resolves through same primary receipt. Durable rejection requires new explicit acceptance, not silent legacy fallback. A known Order failure after actual hold records CompensationPending; actual release/terminal handling remains S14-09. |
| Migration, EF parity, builds and tests | NOT_RUN | Official existing runner and Prepare/MigrationRunner on both isolated Marketplace and SingleStore DEV databases. No production/shared database, destructive reset, truncated evidence, or bypass of guards. |
| V09 provider concurrency and fault evidence | NOT_RUN / full provider suite still required | Implement/execute the V09 scenarios below through actual writer/receiver after legitimate fixture provisioning. Test-only owner doubles are permitted for bounded isolation but not claimed as owner approval. Capture real rows, lock timings, transaction counts, result classes and cleanup/isolated database evidence. |

### Focused validation checklist

1. Follow repository AGENTS, assurance and authorized runner workflow. Use exact current SHA, verify clean checkout/remote parity, Graphify orientation and affected-project scope. Confirm Order migration `20261229104000_OrderPromotionReserveOutcome` and Promotion M1 + singleton claim migration model/snapshot parity using the official migration lane; no direct destructive SQL.
2. Build Promotion/Order projects and tests only; run focused Order filters `AcceptedPromotionIntentTests|AcceptedPromotionIntentMaterialTests|AcceptedPromotionIntentStoreTests|OrderPromotionReserveCoordinatorTests|OrderPromotionIntentScopeAuthorityTests|OrderInfrastructureOrganizationGuardTests` and Promotion filters `PromotionReserveAuthorizationTests|PromotionClaimV2ContractTests|CampaignRewardShippingCreditPolicyTests|CampaignPlanFingerprintTests|PromotionArchitectureGuardTests`. Tests added here are source, **NOT_RUN**. Also run architecture/structure and AQ gates required by AGENTS; no blanket claim from source inspection.
3. Real V09: (a) two independent connections/barrier compete for last unit of capacity, exactly one reserve; (b) same op replay by many callers, exactly one claim/member/receipt/outbox and journal delta; (c) same op changed intent conflicts, different op same checkout does not second-hold; (d) concurrent A/B vs B/A bucket order, capped retry only on known abort; (e) inject a failure at every write/after savepoint, confirm no stray economic rows, finalized rejection only if durable; (f) disconnect after COMMIT sent, exact authenticated primary receipt recovery and no new financial action; (g) Order pending write, receipt write, cancellation and wrong-store/actor/tenant recovery with same operation; (h) expired/advanced exact replay with zero owner-facts reads, missing receipt does not authorize a new hold. Record exact counts and errors, p50/p95/p99/lock waiting/query counts under authorized load. V09 cannot equal PASS without live PostgreSQL evidence for both editions.
4. Perf constraints: only singleton Best/First, budget shared across fresh attempts, at most three known-abort attempts, receipt before fresh facts, all outcome-relevant nonwinner versions fenced, indexed exact reads, bounded batched capacities, one conditional multirow movement update and one provider-batched SaveChanges, no external owner call/price evaluation under Promotion or Order row lock, never distributed transaction. Actual latency, plan timings and query metrics are NOT_MEASURED. Revisit only if measured failures show a bottleneck; do not reintroduce combination.
5. V09 sign-off record: exact tested SHA, approved scenario/edition and database namespace (no credentials/PII), command/filter/exit, PASS/FAIL/SKIP count, runtime, original provider evidence for matrix, model/migration/guard status; archive in repo under the task using existing convention and commit/push. Do not mark S14-08 closed while any required item is missing. No S14-09 work started here.

At this base GitHub Actions push run list and combined status checks were empty. The existing Tailscale-only manual workflow is not a build/test runner. No .NET, DB, CI, graph or guard execution claimed. This handoff is sufficient to reproduce the source and continue from the precise dependencies; it is not a claim of test success.

## V09 continuation — migration syntax repair before actual PostgreSQL fixture

Base `01171073d6fddee92e36b6648ea82f81dd47533b`. Independent source inspection of all 20261229 Promotion/Order migration SQL found five malformed single-dollar delimiters in three unapplied S14 Promotion migration sources: economic publication routing Up DO, economic policy revocation close function opener/closer, and atomic receipt finalization Up/Down DO. Each is a definite SQL grammar blocker before any economic execution. Corrected only dollar-quote tokens to double-dollar (using literal replacements); no DDL semantics, migration IDs, data, checks, historical accepted migrations or downgrade guards changed. The faulty forms cannot have successfully executed as written; no supplied evidence of application exists. An offline EF generated-SQL regression covers both directions along the whole S14 economic migration chain, including balanced token pairs and the receipt deferred trigger. It is **NOT_RUN**; real PostgreSQL migration/trigger checks remain required. Root cause verified only at source level (malformed tokens); origin unknown. Add the source regression and execute real V09 container suite as the recurrence-prevention gate; do not mark PASS from source inspection. Next: test real receipt acquire/finalize/replay and atomic reserve writer under disposable PostgreSQL using existing test-only Testcontainers pattern, not existing DEV data.

## V09 continuation — real PostgreSQL receipt protocol test source

Base `89151d82c49b8dcf5496197a2e16c88dde3f333c`. Added test-only disposable PostgreSQL 16 fixture for independent Marketplace and SingleStore databases, following existing Host Testcontainers dependency versions and actual ToobaNpgsql module migration setup. Only explicit `TOOBA_S14_V09_CONTAINER=CONFIRMED` enables it; no external/DEV/production connection string is accepted, no EnsureCreated, no destructive reset or cleanup. Docker/start/migration failure once opted in is a failure, not a silent skip. `PromotionReserveReceiptPostgresTests` invokes real receipt store with two independent primary connections, asserts actual blocking using pg_blocking_pids, one durable finalized rejection and exact replay, pending commit deferred-trigger failure, explicit rollback and retry under same operation, finalized immutability, conflicting changed intent, expired replay and absent-receipt denial with no preparer invocation, and absence of claim/movement/outbox on rejection. Test-only authority fixture, no approved economic grant. Lost application response after durable commit is tested; actual ambiguous connection failure during commit and positive atomic writer/capacity remain separate. Source only, **NOT_RUN**; do not claim V09 passed.


## V09 continuation — real writer generation-drift rejection

Base `ac20dd7e618858651cc23a879735d1a6ee5328ef`. Added a test-only dynamically scoped/date-bound singleton shipping fixture using the real `CampaignAcceptedPlanPolicy.Evaluate` and `Revalidate` (no manufactured Revalidated flag), with authenticated test actor and customer facts. The pure fixture has a non-Docker regression in both editions. In the disposable PostgreSQL suite, read the actual generation, prepare the exact accepted plan, advance the local generation by one with a test-only SQL probe, then invoke the actual `PromotionReserveWriter`. Assert durable stale rejection, exact fresh-context replay without preparation, one receipt and zero claim/member/allocation/demand/capacity/movement/outbox effects. This isolates the real local generation fence; it is not an authoring/publication mutation test or positive reserve proof. Dynamic test fixtures retain existing test defaults. All added tests are **NOT_RUN**. Remaining V09: eligible published winner + real final-unit race and duplicate-checkout race, successful allocation/receipt/outbox atomicity, failure injection and real connection-ambiguous commit, Order primary CAS/provider tests, measurements and signed owner facts. Do not start S14-09 or mark V09 PASS based on this source.


## V09 continuation — real positive last-unit competition and atomic winner assertions

Base `64fae2217172673025863a3c02ca5011b1406672`. Added test-only isolated fixture provisioning an actual encoded/decoded reward snapshot and a draft→confirmed→published→active S11 revision, eligibility fixture rows, definition, publication, admission proof/state and all three capacity buckets under intact PostgreSQL constraints. The eligibility/admission references are bounded synthetic **test** owner fixtures; this does not demonstrate the production authoring/publication service or real owner approval. The fixture uses canonical scope/definition/plan hashes, real domain Evaluate/Revalidate and MaxCampaignOrders=1, not a fabricated accepted receipt. Read the real incremented generation before creating both independently accepted checkouts with the same exact capacity versions. Two actual writers on distinct primary connections are blocked using a third connection's real capacity row locks; observe each PostgreSQL wait with pg_blocking_pids before allowing competition. Assert exactly one successful hold and one durable stale rejection, one reserved order, exact monetary movements, bucket version increments, one claim/member/award/share/demands/journal/outbox/receipt, zero losing effects and successful exact replay without recomputation. Tests in both editions, **NOT_RUN**. Do not treat source assertions as measurements or V09 PASS. Remaining: execute focused migration/domain/PG tests, inject write/commit failures, different operation same checkout and successful duplicate race, real Order PostgreSQL CAS and owner facts, timing/profile evidence. No new release approvals.


## V09 continuation — fault rollback, unknown commit recovery and competing duplicate

Base `6ade9a46bf6794d381522243e18b559d936d1327`. Extended the isolated last-unit race with a third actual Writer connection repeating the first exact operation while its real pending receipt is locked; observe it blocked on the first connection, then assert the exact same durable outcome, not a second claim. Added test-context-only EF interceptors: throw after actual provider `SaveChangesAsync` economic batch but before receipt finalization, assert the transaction vanished including capacity version/balances, claim/member/allocations/demands/movement/receipt/outbox, then retry the **same** operation. Throw after provider Commit returns (simulated lost acknowledgement, not a physical TCP failure during COMMIT), assert UnknownOutcome and recover the exact primary receipt after acceptance expiry using authenticated replay-only proof and zero revalidation. Different operation AND claim for the same checkout/order intent returns durable conflict with no second economic effects. Both editions; no production fault injection switch, no trigger bypass. **NOT_RUN**. Remaining: live build/CI migration/PG V09 and measurements, actual interrupted-transport evidence where authorized, Order PostgreSQL checks, and real approved owner facts; no S14-09 activation.


## V09 continuation — Order independent primary/CAS and known-result recovery

Base `7a04865a8bc669d8f02a7ef9715979f3f2f2dcd4`. Added isolated Order PostgreSQL 16 fixture (same opt-in, new independent databases for both editions, actual Order migration chain; no Promotion/DEV/shared database). Actual `AcceptedPromotionIntentStore` race: same exact INSERT twice, one succeeds; Accepted→ReservePending and ReservePending→Reserved concurrent compare-and-set, one transition wins each; exact actor/store/market/tenant/deployment/database/claim filters, before-pending denial, before-expiry permission and expired/advanced replay-only primary reader; immutable identity direct negative DB probe. Actual `OrderPromotionReserveCoordinator` + Store + owner Reader verified on separate connections with test-only Promotion gateway: durable pending before reserve, intercept and fail the known-result Order receipt write, retry same operation, recover exact receipt, repeat without another gateway call or acceptance verification, record compensation obligation only after proven hold. No cross-module ambient transaction or production failpoint; gateway is an explicit test double, not combined end-to-end real Promotion proof. Both editions, **NOT_RUN**. Migration/build/guard/PG tests, transport-level fault and runtime latency/lock/query/scale measurements remain required; owner approval and genuine accepted-plan facts production reader remain blocked. See V09 validation checklist above.


## Runner handoff — exact focused filters and evidence boundaries

Source base `82d5cbf03bf3c194dc04373a10c62b2e3dd59133`. Do not run against DEV/production with the container test code; it rejects external connection strings. On the authorized owner runner only, follow AGENTS and the fenced `tooba-orch lane` for builds/tests and graph refresh. Set `TOOBA_S14_V09_CONTAINER=CONFIRMED` in the approved runner environment (not a shell env-prefix bypass). Required test argv, from repo root:

```sh
dotnet test src/backend/Modules/Promotion/Tooba.Promotion.Tests/Tooba.Promotion.Tests.csproj --filter "FullyQualifiedName~PromotionAuthoringMigrationMetadataTests|FullyQualifiedName~CampaignRewardShippingCreditPolicyTests|FullyQualifiedName~PromotionReserveAuthorizationTests|FullyQualifiedName~PromotionClaimV2ContractTests|FullyQualifiedName~PromotionReserveReceiptPostgresTests|FullyQualifiedName~PromotionEconomicLedgerMetadataTests"
dotnet test src/backend/Modules/Order/Tooba.Order.Tests/Tooba.Order.Tests.csproj --filter "FullyQualifiedName~AcceptedPromotionIntent|FullyQualifiedName~OrderPromotionReserveCoordinatorTests|FullyQualifiedName~OrderPromotionIntentScopeAuthorityTests|FullyQualifiedName~OrderPromotionReservePostgresTests"
```

Do not treat skipped container tests as PASS. These commands are exact proposed focused argv, **NOT_RUN**, not substitutes for applicable AQ/architecture guards and the official V08/DEV migration and validation lane. Persist raw exit/test counts, migration state, SHA, both edition namespaces, run duration, row counts and pg_blocking_pids assertion evidence. Measure actual query count/rows, p50/p95/p99 and lock-wait at 1 and 40 complete candidates for singleton Best/First, warm/cold and contention, with the existing approved runner and owner data; no invented benchmark or combination. Execute the newly added absence-race different-operation checkout test; true transport-level ambiguous COMMIT and cross-module real owner integration when approved. Do not claim acceptance, deploy or begin terminal/reaper S14-09 based on fixture code. The architecture decisions remain singleton, exact durable receipt, independent owner transactions and fail-closed real owner facts.


## V09 continuation — different operations, absent checkout unique-index race

Base `fed91fbf2cdd8cd8d9647a7313e2cd104cac278f`. Two separately provisioned campaigns and exact test-only accepted plans share the same authenticated buyer, cart, checkout and order-intent, with distinct claim/operation IDs and disjoint capacity buckets. Both actual Writers independently pass the absent claim lookup, then demonstrably wait on PostgreSQL capacity locks on a third connection before release. Assert one winner and one durable conflict, single checkout/order-intent claim, winner's three movements/outbox/receipt, loser rollback of all already-updated balances/versions and absence of member/award/share/demand/movement/outbox, with only its durable conflict receipt. This probes the actual unique-index/savepoint fallback, not permission for contradictory production acceptances. Both editions, **NOT_RUN**. Actual transport failure during COMMIT, real approvals/producer, live V08/V09/AQ/build and performance evidence still require authorized execution. No S14-09 start.


## SOURCE CLOSEOUT — progression to S14-09 by explicit owner instruction

Final reserve source base `d4658cac43411662e8592049ea5f76565da1ec6e`. The owner explicitly clarified that the next axis starts once the architect branch implementation is complete, without requiring local execution. The shipped independent singleton reserve infrastructure, exact owner-intent protocol, persistence constraints, claim/capacity atomic writer, local receipts, replay, concurrency, rollback, recovery and corresponding V09 scenario test source are complete for this source slice. The missing real accepted-plan facts producer and checkout caller remain S14-11/S15 integration and genuine owner decisions, not invented reserve sources. Real V08/V09/DEV/AQ/build/runtime measurements and physical transport-failure evidence remain NOT_RUN/NOT_MEASURED; no architect final ACCEPT or economic activation is issued. Supersedes the historical prohibition on starting **source-only** S14-09 while preserving every acceptance gate. S14-09 is now the active source task. See the separate checkpoint.

# S14-08 — atomic reserve source foundation / owner hold

Status: **PARTIAL_SOURCE · V09 NOT_RUN · OWNER_AUTHORITY_BLOCKED · ECONOMIC_EXECUTION_BLOCKED**
Branch: architect/s11-f04-f09-parallel. Base for this source slice: `4403e07c40b7ab3efd014a360e900190ce9b055c`.
Owner directive 2026-12-29: multi-campaign composition is deferred until a new explicit owner order. Keep the existing diagnostic algorithm, contracts and historical data. No public checkbox, no grant for multi-campaign policy, no Best-with-priority in active scope. Best and First only (single selected campaign, arbitrarily many evaluated candidates, exact nonwinner fences).
- `f03eb863e44b1ce6166a49badf5bd8fe1b098c73`: source release gate at publication seal, local reader, accepted plan and pure reserve; explicit regression guard for UI and economic release. No algorithm deletion.
- `4403e07c40b7ab3efd014a360e900190ce9b055c`: forward singleton membership unique index, existing data left intact; if pre-existing duplicates exist migration must fail without deleting them. EF mapping/snapshot/strict migration inventories updated; SQL not applied.

## This slice (REQ-11 / V09)
- Internal `PromotionClaimStore.ReserveFence.cs` implements the local reserve **lock and domain preparation**, not a public endpoint, registered service or successful reservation. The caller must already hold the exact operation receipt lock in its existing PostgreSQL READ COMMITTED transaction. Check server-owned commerce/store context, allowed singleton policy, revalidated receipt and exact generation.
- Generation `FOR SHARE` (no exclusive global reservation lock); ordered commercial/state shared locks with exact current publication/epoch, immutable proof and capacity definition, scope and policy/revocation checks; claim/checkout/intent collision lock before buckets; deterministic complete canonical key order `FOR UPDATE` for all positive/nonwinning/unlimited capacity rows; final `clock_timestamp()` after locks, not transaction start. Bulk array parameters, no per-row DB or external call under locks, no JSON reward payload.
- Project exact locked balances (`BigInteger`), check definition version, semantic key/scale/limit/mode/version/available/window end, compare full local fence then use existing pure `CampaignClaimLifecycle.Reserve`. Only winner movements are prepared. No changes persist. Missing capacity row is not proof of zero; fail closed. No platform participation consent guessed. Lock acquisition must be embedded in the future atomic writer and the locks retained until commit/rollback.
- Added local window-end field to the internal accepted fence; already hashed in the acceptance material, no public wire or DB schema change for this field. Existing exact match now also rejects altered window end; source negative test added.

## Mandatory remaining work and dependency boundary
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

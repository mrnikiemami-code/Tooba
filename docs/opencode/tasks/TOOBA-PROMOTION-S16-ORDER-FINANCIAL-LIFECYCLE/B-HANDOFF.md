# S16 — Agent 2 / lane B checkpoint

Date: 2026-12-31 (Asia/Tehran). Branch: `architect/s11-f04-f09-parallel`.
Recovered base: `19dcd61b526143160f6eeb6eb92a447fff117bc7`.
Owner dispatch received for lane B (source work only). This ledger is not an H0 freeze, independent architecture acceptance, economic admission, or migration/provider approval.

## Source progress

| Step / REQ | Actual remote commit / paths | Source disposition | Test/provider disposition | Dependency / next exact step |
|---|---|---|---|---|
| S16-00 / REQ-01 (B recovery) | Base above; S15 ARCHITECT-REVIEW.md end section; compare 2635b331 → 19dcd61b | RECOVERED; prerequisite still open | Existing S15 review records Promotion.Infrastructure compile FAIL, not a new run; no local/DB access | Architect owns S14 internal-domain authority boundary repair; S16 dependent integration blocked. |
| S16-01 / REQ-02 — H1 candidate (B) | `af148e22e30dee5113fb5c6185c550cf1c93d58e`: Promotion.Contracts/Checkout/V2/IPromotionClaimAllocationsV2.cs; Promotion.Tests/Behavior/PromotionClaimAllocationsContractTests.cs | CONTRACT_PROPOSED / awaiting architect freeze | One wire-shape roundtrip fixture authored; NOT_RUN (no authorized runner) | A and architect review request, snapshot schema, historical-only consumed access, canonical manifest/digest and producer authority; agree H0/H2 before functional wiring. |
| S16-09 / REQ-11 | Existing primary claim receipt/recovery and allocation projection inspected | INCOMPLETE / BLOCKED_DEPENDENCY | NOT_RUN | H0 freeze, S14 infrastructure boundary, immutable row-set manifest and actual owner authorization. Reuse reserve/recovery primary scope; no new evaluator. |
| S16-10–15 / REQ-12–17 | No implementation changes in these packages | PLANNED | NOT_RUN | D02 Tax basis; H2 Order; D03/06 Returns, H4 Payment, D04 reversal, D05 Settlement; independent approved code slices may proceed after H0. |

## Exact H1 source trace and proposed freeze decisions

- Existing `IPromotionClaimsV2.GetAsync` returns state and operation receipt only. `PromotionClaimRecoveryReader.ReadAsync` independently resolves Order-owned intent, current scope, buyer and exact operation, reads from PostgreSQL primary, and distinguishes original reserve receipt from current status. Reuse that authority, not caller identity/new query API. No worker claim-read widening.
- `PromotionClaimAllocationProjection.Project` already stores award and positive share rows from the accepted winner, canonical cost portions, line/group/gift/component/quantity provenance, original rounding aggregate and frozen reversal references. Candidate H1 copies typed facts without exposing raw JSON, domain internal proof types or new pricing.
- **Completeness gap requiring freeze:** `PromotionReserveWriter.Stage` lines 267–301 stores claim/campaign identity and allocation rows; `PromotionClaimAllocationRow` carries per-row SnapshotHash; `PromotionReserveReceiptStore.Decode` lines 159–190 verifies schema-1 receipt identity/state, not row-set cardinality or a durable aggregate allocation digest. A remaining subset can have valid individual hashes. A canonical H1 read must prove the entire set and not merely hash surviving rows. Proposed narrow additive owner manifest (canonical version, count, ordered digest over immutable row identities and content hashes, bound to claim/accepted fingerprint/reserve receipt and recorded in the same original reserve transaction) OR an independently verifiable equivalent proof from original accepted material. Freeze exact canonical encoding and schema migration with architect; no retroactive self-attestation for existing claims. Existing claims without sufficient original proof must deny H1 materialization while existing receipt recovery stays unchanged.
- H1 is an additive internal Contracts candidate only; no DI registration, producer, public endpoint, permission, allocation mutation, settlement, new campaign combination or rollout. Positive deferred credit remains blocked. Original reserve receipt may be v1 while current historical claim is v2 Consumed; this is not a permission to materialize or reverse again.
- H1 projection must preserve validated immutable supplier/consent/funding/route evidence. If original persisted evidence cannot recover required provenance, deny and document the exact missing original field; never fill from current catalog/commission/policy. H1 does not own tax, final payable, stock holds or Order snapshot.
- Actual S15 final review at the recovered head records 74 CS0122 errors in Promotion.Infrastructure from S14 internal Domain proof/state types (namespace correction applied separately); the architecture repair is explicitly outstanding. Do not expose Domain proof construction, add friend assembly or bypass it. No implementation that depends on that seam is marked done.

## Architecture and next handoff

AQ-02/04/06/08 source intent: additive Contracts-only internal read port beside existing V2 Contracts, no foreign project references, no Host, no command or persistence mutation. AQ-07 bounded projection required of implementation; no guard changes. Frontend AQ-01/03/05 not touched by this candidate; full applicable AQ and tests remain NOT_RUN. No local, clone, shell, DEV, migration, provider or Graphify execution performed.

Next: architect + A review/freeze exact H0–H4 and decide H1 row-set manifest/legacy denial, correct S14 compiler boundary through its authorized owner, then lane B S16-09 real owner reader + exact rejection/integrity/primary tests; S16-10 policy-bearing Tax contract only after D02 or explicit typed blocker. Continue B11–15 on frozen seams as dependencies land. Do not start S17, overwrite A paths or change composition policy.

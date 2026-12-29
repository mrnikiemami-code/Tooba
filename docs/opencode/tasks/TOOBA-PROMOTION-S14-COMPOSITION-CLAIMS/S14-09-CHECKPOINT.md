# S14-09 — Terminal claim lifecycle, operation recovery and reconciliation

Source execution base `d4658cac43411662e8592049ea5f76565da1ec6e`. Owner instruction: close 08 at source level and start the next source axis; do not wait for local runtime. This is not release acceptance. S14-08 runtime V08/V09/AQ remains NOT_RUN; maintain economic activation blocked until genuine approvals/owner facts and complete evidence.

## Grounded design / REQ-11, REQ-12, V10

Existing source: `CampaignClaimLifecycle.Transition` is the pure exact state/quantity policy; `promotion_claims`, `promotion_claim_campaigns`, frozen demands, capacity, journal, receipt and outbox already exist. Reuse existing schema, exact numeric(38,0) accounting, singleton claim guard and deferred receipt trigger. `IPromotionClaimsV2` provides Commit, Release and Get contracts. The reserve-specific Order authorizer intentionally denies terminal operations. No synthetic production authority, no terminal registration until owning Order evidence and expiry barrier are real.

| Package | Required source output |
|---|---|
| 09-A | Terminal authorization/receipt binding: commit/release/expire canonical intent, exact scope+principal+buyer+claim+order event, expected version, independently approved barrier for expiry/late commit. Primary exact replay first. Distinguish technical failure from deterministic conflict, same-operation replay before current state/expiry. |
| 09-B | Same local READ COMMITTED transaction, receipt → shared generation → campaign/state sorted → claim → exact frozen demand buckets sorted. Compare persisted scope and immutable claim membership after locks. Current DB clock after locks. No price, candidate or new capacity evaluation under locks. No revocation inferred; commit requires explicit lifecycle authority. Use pure Transition; apply one conditional bulk balance update and journal/header/member/outbox/receipt in one transaction. Late commit with applicable barrier: Expired v2 + durable rejection, not consume. No refund/revive, no release after consumed. |
| 09-C | Independent authenticated read/recovery, owner final-order/cancellation seam, bounded retry only on known DB abort, primary receipt resolution on unknown commit. Reaper: scan ≤100 overdue, exact deterministic expiration operation, separate owner proof, lock ordering, no mutation without approved expiry barrier. |
| 09-D | Read-only consistent-snapshot reconciliation of frozen demands, balance and journal, scope isolation, discrepancy alert/stop admission contract; no automatic repair. Outbox event identity/version idempotency. V10 source tests for all edge races and recovery, including two sweepers and expiry equality. |

No distributed transaction; terminal cost O(frozen demands), one ordered locked batch plus set update, independent of candidate count and historical allocations. No composition, guest or coupon enablement. No arbitrary TTL, Order finality or refund policy. Real test/benchmark execution, transport-disconnect evidence and owner approvals remain tracked separately. Each coherent package pushed with exact branch parity and continuation note. 

# S14-05 | Source closeout and execution handoff

- Branch: `architect/s11-f04-f09-parallel`
- Parent audited: `7e64a94b14e38a142e498a4af86502135f6d3d8e`
- Status: **SOURCE_COMPLETE_FOR_MODELLED_RULES / V06 NOT_RUN / ECONOMIC_EXECUTION_BLOCKED**
- This is a source checkpoint, not independent architecture acceptance, runtime evidence, or authorization to activate economic execution. No local access or migration; source changes only on the architect branch.

## Acceptance matrix

| Concern | Source disposition |
|---|---|
| SetPrice, cash, tier | Same selected authoritative monetary/quantity ledger; exact original group allocation retained; actual residual only; no independent S13 award summation. |
| Gift, choice, repeating and tier gifts | Actual gift units, row, supply, frozen shares, native quantity, grant and fulfillment identity; no choice guessed. Gift value is outside direct+credit order cap. Replay must preserve exact protected gift commitments, including positive zero-cost grants; changed quantity or identity blocks even at equal cost. |
| Shipping | Full owner quote/paid membership/baseline verification before search; candidate projection retains entire intersecting groups, so a partial group cannot be mistaken for a complete one. Actual award ledger reconciles each quote and remaining charge. |
| Credit, loyalty and order cap | Credit on actual merchandise net, shipping/gifts/tax excluded; cap applied to direct+credit; one fresh direct replay only with explicitly approved policy and protected fixed commitments preserved. 60+20+30 against 100: final 60+20+20 and attributable funds/capacity 100. Fixed credit not silently truncated. Positive unvalued points blocked. |
| Funding, capacity, selection | Existing exact per-dimension/seller/provider splits, actual movements, owner-bound limits and selected receipt kept; no new provider, event, production rule, checkout route, data write or cache. |
| 1000→800→720 | Arithmetic adapter verifies 720 on a net basis. Current approved composition model disallows shared native units: SetPrice consumes the unit, so no overlapping second percentage winner is admitted. Exact unconsumed residual remains available; a new stacking rule would require an explicit versioned owner contract and independent review, not a switch or hidden ordering assumption. |
| Fingerprints | Existing canonical commitment format unchanged. Protected replay comparison separately hashes protected economic material with existing writer, not a replacement for receipt/accepted identity. |

## Performance and correctness

- Build the paid-line/group index, exact candidate original allocations and direct paid-offer lookup once per invocation, outside DFS. No owner I/O or persistent cache. Candidate original scope must be the frozen scope instance. Per alternative/pass use a fresh sparse balance overlay, apply only matched rows, verify exact live balances before mutation, accumulate the remaining total exactly, freeze immutable full diagnostic read view without cloning every unrelated line.
- Build the selected shipping line→group index once from the full validated selection, including explicit nonshippable lines. Project once per candidate using full intersecting groups; sparse remaining overrides. No per-benefit full-cart or unrelated-shipment scan. Final diagnostics still see all paid lines and groups.
- Gift demand/paid proof lower bound uses the authoritative direct paid-offer index. Owner must still prove total demand including bundle components/other currencies. Check exact seller/variant/native quantity policy where supply proof is used.
- Preparation is proportional to the paid partition and sum of candidate matched memberships (including group/key sorting); per alternative work depends on selected matched memberships and intersecting groups plus actual output/reconciliation/commitment; dense overlap is still bounded by existing work/byte/cancellation limits. This is an algorithmic improvement, not a measured latency claim. No partial winner on resource limit or cancellation. Full downstream enumeration remains proportional to full diagnostics if requested.
- Preserve S13 public diagnostic/full externally supplied map checks and schema 0/1 compatibility. Old source code and policy versions retained outside selected invocation; no new owner policy or implicit approvals.
- Regression additions: exact SetPrice arithmetic vs native overlap rejection; sparse original allocation/rounding parity and fresh ledger; exact 60/20/30 aggregate cap and 34/66 funding, budget/order movement, one-minor short capacity and fixed-credit rejection; protected gift under direct replay and altered same-cost obligation rejection; compare charged work/bytes for one vs three alternatives when adding 100 unrelated paid lines and 100 unrelated shipping groups. Existing selected partial-group and stale quote tests remain relevant. All tests are authored, **NOT_RUN**.

## Next executor: acceptance and continuation

1. Start from remote architect HEAD containing this checkpoint. Run focused .NET tests (in the authorized environment):

```sh
dotnet test src/backend/Modules/Promotion/Tooba.Promotion.Tests/Tooba.Promotion.Tests.csproj --filter 'FullyQualifiedName~CampaignRewardGoodsPolicyTests|FullyQualifiedName~CampaignRewardGiftPolicyTests|FullyQualifiedName~CampaignRewardShippingCreditPolicyTests|FullyQualifiedName~CampaignRewardTierPolicyTests|FullyQualifiedName~CampaignRewardSetPriceUnitMathTests|FullyQualifiedName~CampaignRewardCostPolicyTests|FullyQualifiedName~CampaignCompositionPolicyTests|FullyQualifiedName~CampaignPlanFingerprintTests'
```

2. Run full Promotion tests, applicable backend architecture guards and DEV integration per parent plan. Record exact tested SHA, logs, pass/fail/skip, and regression fixes. Execute V06 and V07 with actual owner data, tier interactions, split/merge and order-cap edges; measure 40-card sparse selection and dense overlap against work/byte caps, latency and memory. Compare old/new on equivalent input; record p50/p95/p99, allocations and peak memory on same runner. No V06 PASS until evidence; no invented latency threshold or benchmark.
3. Continue **S14-06** canonical owner bucket keys, cap identity migration, owner-approved UTC/calendar/window and DST/week/month validation per `plan.md`, without repeating already implemented pure claim lifecycle. S14-07 must bind actual owner proof/lease/publication/generation, tax/payment/order/shipping/inventory/funding/refund and TTL/barrier; then S14-08 transactional persistence, locks, receipts/outbox/reaper, real PG V09+.
4. Current fail-closed blockers remain explicit: unapproved same-native-unit stacking, marginal/choose-N, fractional residual split, ambiguous fixed multi-shipment, unproved partner/points valuation/coupon ownership, final tax/owner proof/lease and TTL contracts. No new policy decision is delegated to a runner. Real owner contracts/authorization and runtime evidence are prerequisites to production, not inferred from this source status.

Verification: remote source audit only; build, tests, architecture guards, DEV, V06/V07/V09 and benchmark **NOT_RUN**. S14 overall OPEN; economic execution BLOCKED.

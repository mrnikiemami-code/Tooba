# S16 — Agent 1 / lane A checkpoint

Date: 2026-12-31 (Asia/Tehran). Branch: `architect/s11-f04-f09-parallel`. Owner instructed source work via GitHub only; no local checkout, shell, DEV, DB, migrations or provider calls.

## Progress and recovery

| Step / REQ | Remote source SHA / paths | Source disposition | Tests / dependencies |
|---|---|---|---|
| S16-00 / REQ-01 | `5aa35586508faf6760df96ae04526b16f7db601a`, compare from `19dcd61b526143160f6eeb6eb92a447fff117bc7`; S15 ARCHITECT-REVIEW appended S14_DEPENDENCY_REPAIR_COMPLETE | Source prerequisite repair recovered; S14 build blocker reported resolved | Prior architect report records actual Promotion build and 116/116 focused checks; no independent rerun by A. Integrated S15 runtime, DB/HTTP, final AQ and owner authority remain open. |
| S16-01 / REQ-02; H2 portion of S16-03 / REQ-04 | `3e2a85e1c12ea9e945c77e78c6456f1372e771bd` — `src/backend/Modules/Order/Tooba.Order.Contracts/FinancialLifecycle/OrderHistoricalFinancialContracts.cs`, `src/backend/Modules/Order/Tooba.Order.Tests/Checkout/OrderHistoricalFinancialContractsTests.cs` | CONTRACT_PROPOSED, additive; source pushed, no H0 freeze or implementation claim | H2 roundtrip/default-denial fixture authored; NOT_RUN (no authorized runner). B and architect review/freeze alongside H1 candidate `af148e22e30dee5113fb5c6185c550cf1c93d58e`. |
| S16-02 / REQ-03 | Existing S15 StorefrontPromotionAcceptanceHandoff inspected | INCOMPLETE | H0 capture/owner authority, exact durable accepted payable before reserve. Existing continuation has no production implementation; do not register a stub. |
| S16-03 / REQ-04 | H2 contract only, above | INCOMPLETE | Add Order-owned immutable schema, complete manifest, reader and persisted ID mapping after freeze. No legacy fallback; H2 producer not registered. |
| S16-04–08 / REQ-05–10 | No implementation yet | PLANNED | H1 complete primary projection, H0–H4 freeze, D01/D02/D07 applicable owner policy, exact lifecycle, inventory/payment finality and recovery. |

## H2 candidate for counterpart and architect freeze

- Entry point `IOrderHistoricalFinancialReader.ReadAsync(ReadOrderHistoricalFinancialRequest, CancellationToken)` is an internal, read-only Order-owned primary read. It accepts only checkout and exact bounded seller-order identity set. WholeCheckout requires separately verified full authoritative membership. SellerOrders returns only requested independently authorized sellers; no partial success. No caller-supplied money, credentials or authority. Default Unavailable differs from proven Legacy and VerifiedV2.
- Schema 1 historical snapshot binds Order S15 acceptance, currency/scale, exact claim/H1 aggregate fingerprint (null only for verified NoEligible), immutable seller totals and identity, paid/gift/bundle/component native UOM/quantity, original/net/discount, approved tax and shipping facts, original economic award slices (H1 award/portion ordinal), exact original positive funding shares (H1 share ordinal) and original reversal route. Preserve original allocation-level rounding without multiplying it by seller. Seller-scoped reads omit aggregate funding rounding; full checkout owner reads may include it. Tax rule version and policy reference need actual B Tax result, not fabricated values.
- Separate Payment evidence binds actual owner checkout/method, captured currency/scale, accepted snapshot digest, receipt, original payment/attempt identity and exact paid slices. Pending/unknown has no verified-payment record; verified zero payable requires actual owner proof, no synthetic payment ID. Gift cost is not customer consideration. H2 supplies accepted history and original paid allocation, NOT the refund ceiling, authorization, reversal or settlement calculation. Pending/refunded amounts belong to Payment H4.
- Golden fixture roundtrips the immutable accepted money before/after independently recorded payment, original gift information and no buyer paid gift allocation, explicit default denial. It does not prove persistence, authorization, DI or provider execution.
- B can now review these typed inputs for Returns/Tax/Settlement implementation, but neither side may invent missing history. H1 complete primary manifest (original writer transaction, not retroactive self-attestation) is accepted as the required integrity direction; producer remains B-owned and needs architect freeze. H2 similarly requires complete persisted snapshot hashes and seller membership before read.

## Next

1. Freeze exact H0–H4 (H2 additive candidate now pushed); agree with B and architect on actual producer/consumer identity, scope, canonical digests, refund attribution/rounding and policy gates.
2. Implement durable capture/continuation H0/REQ-03 from actual S15 payable owner material before reserve, keeping stable IDs. Start independent snapshot persistence/read path when contracts frozen; no current quote after recovery and no fabricated provider/owner proof.
3. Subsequent S16-04–08 as roadmap, with true atomic inventory, durable payment initiation, terminal receipts and cancellation recovery. Existing legacy paths and S14 restrictions remain. No multi-campaign/deferred benefits, rollout or S17.

AQ: source intent only AQ-02/04/06/08 (additive Contracts, no foreign project/dependency/Host, no new write); no runtime/guard/build/Graphify locally. AQ-07 bounded query required of real producer. No frontend or shared-resource change in this commit. This checkpoint is not acceptance.

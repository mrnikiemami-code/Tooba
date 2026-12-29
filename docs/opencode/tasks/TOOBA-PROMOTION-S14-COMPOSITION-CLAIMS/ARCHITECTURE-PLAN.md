# S14 | Implementation delta and verification ownership

Baseline 18426745f86f3140eb79b68f4a4cdec4ac3b3e71 on architect/s11-f04-f09-parallel. The only delta from Expected-Base is the S14 plan itself. Follow plan.md REQ-01..14 and V01..13. This record describes the initial implementation boundary.

## S14-00 inventory

- S12 plan still records SOURCE_READY_FOR_TARGETED_VALIDATION / OPEN. S13 live AO table records R01–R14 DONE_SOURCE / NOT_RUN including R14 recovery. No push CI run was returned for this baseline. Existing migration chain to validate on both authorized DEV targets is 20261227090000_CampaignEligibilitySnapshots → 20261227103000_EligibilityCandidateRouting → 20261227110000_CampaignRewardSnapshots. StoreId, timezone, historical FX, DB parity, cache isolation, owner fixtures and guards still need runner evidence.
- Checkout/V2 is absent at baseline. Leave CheckoutPromotionContracts.cs and PromotionDecisionEngine unchanged. The old mutation guard and deferred redemption callback cannot authorize a V2 operation.
- First vertical slice is a server-only, read-only cart assessment. C/Checkout/V2 IPromotionEvaluationV2 → I/Adapters scoped ISender → A/Promotions/Queries EvaluateCheckoutQuery → ICampaignRewardBatchReader.ReadAsync → shared Cart owner authorization and S12/S13 final fences → typed Result. No HTTP, UI, claim, hold, coupon, Order write or activation. Existing PromotionOperation maps declared faults. Server principal and Cart own access. Never expose Terms, Facts, raw diagnostic reasons, secrets, prices or candidate IDs across the initial port. No client supplied buyer, scope or amount.
- Validate cart identity/version and access input before owner I/O. After authorization, reject mismatched cart, reprice version drift, propagate cancellation, distinguish resource exhaustion from absence of eligible decisions. Unknown or incomplete results cannot imply absence. Until approved policies and complete calculation exist, any positive result remains blocked. A subsequent full evaluation must repeat authorization, never reuse this assessment as proof.
- Next slices add batch cards, selection binding and claim authorization before any write route. Add claim port with its first real handler and verified owner capability. Do not register placeholder success or expose an unbacked claim API. Follow plan order for policy, composition, ledger and migrations.
- Executor verifies handler and adapter, invalid/stale inputs, identity switching, cancellation, resource exhaustion, mixed results and V1 regression. Authorized DEV runner owns PostgreSQL and two-edition evidence. Architect verifies diff, AQ and runtime evidence before acceptance. Source-only progress is recorded in plan.md. No local runner accessed.

## S14-11 pre-code delta — 2026-12-30

Actual starting HEAD `a7abaf8438b178a511857d85a45cd34d2a635320`. See [S14-11-CHECKPOINT.md](S14-11-CHECKPOINT.md) for source path, verified defects, owner boundaries, phased execution and V12 verification. No product code in this planning commit. No feature switch or public transport. Source implementation may proceed per owner instruction while V08–V11 and V12 run separately in authorized environment.


## S14-11 delivery A — remote source checkpoint
See [S14-11-CHECKPOINT.md](S14-11-CHECKPOINT.md#delivery-a--in-process-claim-port-and-exact-protected-intent-2026-12-30). Exact Order v2 reference propagation, complete internal MediatR claim route, scoped DI and regression source delivered. Genuine accepted facts, terminal/expiry authority, protected owner services and shadow remain OPEN. V12/guards/build NOT_RUN; no live activation. Continue from the remote HEAD introducing this entry.


## S14-11 delivery B — acceptance/authority fence
Base `16bb7dc57f5edb8507068533047b9dc389b5df6f`. Corrected owner cardinality and immutable acceptance through direct Order and Claims V2 paths, matching primary receipt rejection vocabulary. See [S14-11 checkpoint B](S14-11-CHECKPOINT.md#delivery-b--exact-order-acceptance-and-reserve-authority-fences-2026-12-30). No new economics/feature switch. Actual owner producers, terminal lifecycle, protected authority, shadow and V12 remain OPEN.


## S14-11 delivery C — protected reference diagnostic route
Base `5234234e05d505165b9d1912f47bcf742a0b22d4`. Connected existing CQRS full checkout assessment to exact primary binding and one targeted shared S13 pass; recheck ref and gate at completion; no automatic fallback/mutation. See [checkpoint C](S14-11-CHECKPOINT.md#delivery-c--protected-reference-resolves-the-targeted-read-only-assessment-2026-12-30). Real owners/gates, accepted facts, terminal barrier, shadow and V12 remain OPEN. No runtime evidence claimed.

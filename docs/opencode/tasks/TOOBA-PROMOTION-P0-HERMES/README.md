# TOOBA-PROMOTION-P0-HERMES — campaign index

**STATUS: STOP_FOR_DESIGN_APPROVAL (R2).** All 14 mandatory independent-review findings are resolved; the
design, the preview and the acceptance artifacts are reconciled with the canonical `P01`–`P35` catalog.
Nothing is implemented. No migration has been applied.

Read in this order: `14-FINDINGS-RESOLUTION.md` → `02B-DESIGN-KERNEL.md` → `07-ENGINE-SPEC.md` →
`13-RECONCILIATION-WITH-OWNER-TARGET.md` → `12-INDEPENDENT-REVIEW.md` (the review that produced the 14
fixes, preserved unedited) → `09-DECISION-CLOSURE-REGISTER.md` (what the owner must still decide).

The owner-registered target is `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` (patterns `P01`–`P35`).

## What changed in R2

The campaign originally ran against a worktree that was 3 commits behind origin, so it designed against a
self-constructed catalog. That is corrected, not hidden:

| Was | Now |
| --- | --- |
| Constructed 35-pattern catalog | Canonical `P01`–`P35` in the kernel, the preview and the matrix |
| 14 reward variants | The owner's 9 benefits + `TierSchedule` (`AllUnits`/`Marginal`) |
| Single promotion aggregate | `CommercialCampaign` → `PromotionRule` → `RuleRevision` |
| Budget pools with no owner | `owner_kind` + `owner_party_id` with a shape `CHECK`, and publish authority in the contract |
| Matrix ids `P0-01-AC01` | Matrix ids `P01-AC01 … P35-AC05`, withdrawn scheme marked non-executable |
| 18 security findings with no vehicle | `SEC-01-AC01 … SEC-18-AC01`, one case each |
| Unverified `openspec` claim | `openspec validate --strict` re-run and passing |
| Local branch 1 ahead / 3 behind | Rebased onto `origin/opencode/iso-agents-002`, linear, no force |

## What is usable now

| Artifact | Status |
| --- | --- |
| `07-ENGINE-SPEC.md` | pipeline, tri-state condition semantics, largest-remainder allocation, claim lifecycle, refund/cancellation paths, determinism — catalog-independent. Known defect: `c.limit` is not a column on `promotion_usage_counters`; `Priority` policy has no algorithm |
| `05-DOMAIN-MODEL-AND-SCHEMA.md` + `05A-schema-reference.sql` | schema shape, condition-tree persistence, money precision, lock order, idempotency, additive migration |
| `06-CONTRACTS.md` | contract versioning, money boundary, claim port, corrected v1 → Preview-only rule |
| `11-SECURITY-REVIEW.md` | findings about authority and races, independent of pattern ids |
| `10-UX-DESIGN.md` + preview code | 8 screens, design-system reuse, RTL/LTR, responsive; template list must be re-seeded from `P01`–`P35` |
| `evidence/PLAYWRIGHT-VERIFICATION.md` | real Chromium run, 23/23 checks, re-runnable script |
| `openspec/changes/promotion-composable-engine-p0/` | valid under `openspec validate --strict` |

## Defects found in the existing product

These are real and are independent of the catalog problem:

1. `DeferredPromotionRedemptionLedger.CanRedeemAsync` returns `Task.FromResult(true)` — limits are not enforced at all.
2. `OpenPromotionUseCaseGuard.EnsureCanMutateAsync` returns `Task.CompletedTask` — promotion authoring has no authorization.
3. `StorefrontComposer.cs:1071` evaluates the same v1 port once per product card, so display traffic and checkout traffic share one untyped contract.
4. Checkout passes `null` for category, so category targeting cannot fire at checkout (it does on the storefront).

## What the owner must decide at approval

1. The seven owner-policy rows in `09-DECISION-CLOSURE-REGISTER.md` (B2B Pricing precedence, coupon
   entropy and rate limits, manual admin adjustment, tax ordering, refund allocation, payment-method
   incentive legality, shipping-charge authority).
2. Whether the Offer Discounts tab (an existing empty placeholder in
   `src/frontend/lib/offer-workspace/gated-tabs.tsx`) is populated by this engine and what authoring it
   permits.
3. Whether P0 implementation starts on all 35 patterns or on the Phase 1 set only.

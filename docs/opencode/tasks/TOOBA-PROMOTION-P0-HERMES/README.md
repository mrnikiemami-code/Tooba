# TOOBA-PROMOTION-P0-HERMES — campaign index

**STATUS: NOT_READY. This package is not an approved design and its acceptance matrix is withdrawn.**

Read in this order: `13-RECONCILIATION-WITH-OWNER-TARGET.md` → `12-INDEPENDENT-REVIEW.md` →
`01-RECOVERY-VERIFICATION.md` (correction at the top). The owner-registered target is
`docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` (patterns `P01`–`P35`), with
`docs/opencode/DISCOUNT-ENGINE-SOURCE-AUDIT.md` and `docs/opencode/DISCOUNT-ENGINE-PLAN.md`.

## Why it is not ready

The campaign ran against a worktree that was **3 commits behind** `origin/opencode/iso-agents-002`.
The branch refs were never fetched, so `git log --all` could not see the owner documents and the
recovery check produced a false negative. The campaign then constructed its own 35-pattern catalog,
which does not match the registered taxonomy. The goal named `e97a5a88` as its reference commit and
that was the signal to fetch; it was treated as a footnote.

| Blocker | Detail |
| --- | --- |
| B1 Wrong acceptance spine | The constructed catalog is not `P01`–`P35`; 9 rows map cleanly, 12 partially, and 10 owner patterns have no counterpart |
| B2 Wrong benefit set | The kernel's 14 reward variants conflict with the owner's 9 benefits; `GiftBundle`, `GiftChoice` and marginal-tier semantics are absent |
| B3 No campaign→rule layer | The owner model has `CommercialCampaign` over multiple `PromotionRule` + immutable `RuleRevision`; this package models a single promotion only |
| B4 Funding authority unclosed | A budget pool has no owner column and publish has no actor, so "may this seller attach this pool?" is still not expressible |
| B5 Matrix is not an issued matrix | `TASK.md`, `REQUIREMENTS.json`, `ACCEPTANCE-MATRIX.json` use `P0-xx` ids that do not correspond to `P01`–`P35` |

Independent review verdict: `NOT_READY`, 5 BLOCKER / 21 MAJOR / 18 MINOR / 4 NIT, with 14 required
fixes listed in `12-INDEPENDENT-REVIEW.md`.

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

## What the owner must decide

1. Whether to rebuild this package on `P01`–`P35` (recommended for the catalog-independent parts) or discard it and continue from `DISCOUNT-ENGINE-PLAN.md`.
2. A merge/rebase authorisation, or a decision to redo the work on a fetched tree — the branch is 1 ahead and 3 behind, so the commit cannot be pushed without one.
3. Rows 3, 5, 6, 7, 9, 10 and 11 in `09-DECISION-CLOSURE-REGISTER.md` (B2B precedence, coupon entropy, manual adjustment, tax ordering, refund allocation, payment-method legality, shipping-charge authority).

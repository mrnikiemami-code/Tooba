# 01 — Recovery verification

Recorded at campaign start on `opencode/iso-agents-002`. Every fact below was read from the
workspace, not from memory.

## Git state

| Item | Observed value |
| --- | --- |
| `git remote -v` | `origin https://github.com/mrnikiemami-code/Tooba.git` (fetch+push) |
| Current branch | `opencode/iso-agents-002` |
| HEAD | `4d020cbfbaf85b1035c843ea609b7ddf51456008` |
| Goal reference commit | `e97a5a8835abf3c3edd0a98dc31459ada61f0862` |
| Worktrees created by this campaign | 0 |
| Branches created by this campaign | 0 |

Working tree at start: one tracked modification (`.opencode/opencode.json`) and a large set of
untracked evidence directories/logs from earlier tasks (`docs/opencode/tasks/TB-296-*`,
`docs/ai/tasks/TB-SELLER-OFFER-*`). These are pre-existing and are **not** part of this campaign,
are not modified by it, and are not staged by it.

## CORRECTION (supersedes the three "discrepancy" sections below)

**This document originally recorded that three recovery documents, the 35-pattern catalog and the
Offer Discounts tab did not exist. That was wrong.** The local worktree was three commits **behind**
`origin/opencode/iso-agents-002`, and the branch refs had never been fetched, so
`git log --all` could not see them. `git log --all` only searches refs that exist locally; it is not a
search of the remote.

After `git fetch origin opencode/iso-agents-002`:

| Fact | Verified value |
| --- | --- |
| Remote tip | `e97a5a8835abf3c3edd0a98dc31459ada61f0862` |
| Relation to local HEAD | **0 commits local-only, 3 commits remote-only** — strictly behind |
| Remote tip commit | `docs(promotion): register composable 35-template target, source audit, gated execution plan and recovery`, authored 2026-11-30 09:23:50 +0330 |
| Docs that DO exist on origin | `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md`, `docs/opencode/DISCOUNT-ENGINE-SOURCE-AUDIT.md`, `docs/opencode/DISCOUNT-ENGINE-PLAN.md`, `docs/opencode/DISCOUNT-ENGINE-DISCOVERY.md` |
| The 35 patterns | Exist as the canonical catalog **P01..P35** with Persian names and Phase 1/Phase 2 assignments, in `COMPOSABLE-PROMOTION-ENGINE.md` §4 |
| The Offer Discounts tab | **Exists** as an empty placeholder: `src/frontend/lib/offer-workspace/gated-tabs.tsx` defines `DiscountsTab` with `data-testid="offer-tab-discounts"` and `discountsEmpty`/`discountsUnavailable` messages |

Consequences, stated plainly:

1. The catalog in `02-PATTERN-CATALOG.md` is **not** the owner's catalog. It was constructed against a
   stale worktree and it contradicts the registered `P01..P35` taxonomy. It is retained only as design
   input history, not as the acceptance spine. See `13-RECONCILIATION-WITH-OWNER-TARGET.md`.
2. `TASK.md`, `REQUIREMENTS.json` and `ACCEPTANCE-MATRIX.json` use ids derived from the constructed
   catalog (`P0-01-AC01`…) and therefore do **not** correspond to the owner's `P01..P35`. They are not
   valid as an issued acceptance matrix.
3. The work in this campaign that remains valid is the engineering content that is orthogonal to
   catalog identity: the evaluation pipeline, allocation and rounding mathematics, claim lifecycle and
   concurrency guarantees, schema and migration design, contract versioning, the security findings,
   and the verified UX preview. Each is marked in the reconciliation document.

The three sections below are preserved unedited so the error and its correction are both auditable.

---

## Original (erroneous) finding — preserved for audit

The goal instructs recovery from five documents. Verified presence:

| Document named in the goal | Status |
| --- | --- |
| `AGENTS.md` | **present** (41 lines, branch-scoped loader) |
| `docs/architecture/TOOBA-ARCHITECT-AGENT-ROUTING.md` | **present** (31 lines) |
| `docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` | **ABSENT** — not in the worktree, and not in any commit on any branch (`git log --all --diff-filter=A --name-only` returns no such path) |
| `docs/opencode/DISCOUNT-ENGINE-SOURCE-AUDIT.md` | **ABSENT** — same check, no history |
| `docs/opencode/DISCOUNT-ENGINE-PLAN.md` | **ABSENT** — same check, no history |

No previous execution plan for a discount engine exists in this repository. There is therefore
nothing to "continue"; this campaign authors the design from source and from the surviving
architecture document.

### Actual recovery sources used instead

| Source | Role |
| --- | --- |
| `docs/architecture/22-promotion-discount.md` (786 lines, sections A–BF) | The binding Promotion architecture. Contains the 20 `RECOMMENDED_FOR_ADR` decisions, the 11 open `NEEDS_LATER_P00_DETAIL` items, the `BD` data-ownership matrix, and the `BE` architecture-level test list. This is the P0 contract to honour. |
| `docs/architecture/50-promotion-discount-foundation.md` (main tree) | Foundation statements, aggregate sketch, stacking/evaluation seams. |
| `docs/ai/tasks/TB-P03-T009.task.md` | The implemented promotion foundation task: the bounded `PercentageOff`/`FixedAmountOff` subset plus the named future seams `BuyXGetY`, `FreeShipping`, `Tiered`, `Gift`. |
| `src/backend/Modules/Promotion/**` (100 `.cs` files) | Actual current implementation. |
| `src/frontend/features/admin-promotions/**`, `src/frontend/app/admin/promotions/page.tsx` | Actual current admin surface. |

## Discrepancy: there is no "35 documented promotion patterns" artifact

The goal requires mapping "all 35 documented promotion IDs". No such catalog exists in the
repository or in git history: no document lists 35 promotion patterns, and `PromotionDiscountKind`
in source has exactly two members (`PercentageOff`, `FixedAmountOff`).

Rather than fabricate recovered evidence, [`02-PATTERN-CATALOG.md`](02-PATTERN-CATALOG.md)
**constructs** the catalog explicitly, with each of the 35 patterns traced to the architecture
section and source seam that justifies it. It is labelled as a constructed design input, not as a
recovered document. **Owner confirmation of this catalog is required at design approval** — see the
open item list in `09-DECISION-CLOSURE-REGISTER.md`.

## Discrepancy: there is no "Offer Discounts tab"

The goal asks the design preview to integrate with an "Existing Offer Discounts tab". No such tab
exists in the frontend. `src/frontend/app/admin/offers/[offerId]/page.tsx` is 90 lines with no tab
strip and no discount or promotion reference; `features/admin-promotions` contains a single
read-mostly data grid (`promotions-screen.tsx`, 213 lines) whose only mutation is deactivate. The
design preview therefore defines the integration point as a **proposed** tab on the existing admin
offer detail surface, and states that no such tab is currently implemented.

## Governing constraints recovered from `AGENTS.md` and the routing document

- Exact issued requirements cannot be dropped; worker PASS ≠ architect ACCEPT ≠ owner acceptance.
- Persistence claims need the owning write command plus an independent re-read.
- Existing DEV Host 5088 / Next 3000 / `tooba_alpha` only; production forbidden.
- `STOP_FOR_ARCHITECT` is terminal, not an intermediate checkpoint.
- Owner-approved design workflow: source-grounded OpenSpec analysis → Frontend Design skill
  proposal using the existing Design System (Persian, RTL/LTR, responsive) →
  `STOP_FOR_DESIGN_APPROVAL` → implementation only after explicit approval → Impeccable audit →
  real Playwright evidence.
- One product architecture; domain ownership, Contracts, CQRS, security, DB-backed locale
  authority, RTL/LTR and the design system are mandatory.

## Baseline of the module as found (measured)

| Metric | Value |
| --- | --- |
| Promotion `.cs` files (excluding `bin`/`obj`) | 100 |
| Projects | 6 — `Domain` (19), `Application` (41), `Infrastructure` (22), `Endpoints` (7), `Contracts` (6), `Tests` (5) |
| Discount kinds implemented | 2 — `PercentageOff`, `FixedAmountOff` |
| Stacking policies implemented | 2 — `Stackable`, `Exclusive` |
| Eligibility representation | one flat 13-field record `PromotionEligibilityFacts` |
| Condition tree / boolean composition | none |
| Multiple rewards per promotion | none (one kind + one rate/amount) |
| Tiers / ranges | none |
| Budget / quota / redemption ledger | `DeferredPromotionRedemptionLedger` (a deferred no-op seam) |
| Funding attribution | none on the aggregate |
| Gifts / bundles / shipping / loyalty / referral | none (named as future seams only) |
| Coupon | `PromotionCouponNormalizer` only; no coupon aggregate, no redemption state |
| Merchandising campaigns | separate concern: `MerchandisingCampaign` + system type `AMAZING`, its own aggregate, admin endpoints and directory |
| Admin UI | one data grid, deactivate only |

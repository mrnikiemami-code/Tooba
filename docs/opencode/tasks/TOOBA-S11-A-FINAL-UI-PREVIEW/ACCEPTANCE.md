# TOOBA-S11-A-FINAL-UI-PREVIEW — Technical Acceptance

- Date: 2026-12-10
- Branch: `opencode/iso-agents-002`
- Design baseline: `961133e3f` (existing design implementation) + final design package `6ed20281f`
- Environment: existing worktree `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`, Next.js `:3000` (`next start`, production build), Host `:5088`, no new ports/hosts/branches/worktrees.
- Status: **STOP_FOR_OWNER_VISUAL_UAT** — technical preview acceptance passed; owner visual approval remains pending.

## Preview URL

`http://localhost:3000/fa/admin/promotions/design-preview`

Variants: `/en/...`, `/ru/...`, and `?previewOwner=single-store` / `?previewOwner=marketplace-seller` on the same route.

## Verification summary

| Gate | Result | Evidence |
|---|---|---|
| Frontend typecheck (`npm run typecheck`) | PASS (exit 0) | `evidence/frontend-typecheck.log` |
| Focused preview model tests | PASS — 94 tests, 0 failed | `evidence/focused-tests.log` |
| Architecture guards (`npm run test:architecture`) | 8/11 pass; 3 fail = pre-existing debt only (FE-FOLDER-001 23 files, FE-FOLDER-002, FE-SIZE 13 files); none under `promotions/design-preview`; no new violations | `evidence/architecture-guards.log` |
| Consolidated frontend build (`npm run build`) | PASS — “✓ Compiled successfully in 10.9s” | `evidence/frontend-build.log` |
| Browser acceptance (Playwright, real app) | PASS — 42/42 checks, 26+ screenshots | `evidence/browser-evidence.json`, `evidence/screens/` |
| Selection dialog single-scroll (owner-required design fix) | PASS — 4/4 checks at desktop and 390 px; one scroll region, dialog and page never scroll | `evidence/single-scroll-evidence.json`, `evidence/single-scroll-run.log`, `evidence/screens/single-scroll-{desktop,narrow}.png` |
| No API/DB mutations | PASS — all 5 captured `/v1/*` requests GET; 0 mutating | `evidence/browser-evidence.json` (`network`) |
| Backend/database scope | NONE under `src/backend`, `*.sql`, migrations | `evidence/scope-check.log` |
| Preview availability | 200 for fa/en/ru and both owner contexts; Host health 200 | `evidence/server-health.log` |

## Acceptance matrix (A01–A48)

B-IDs refer to checks in `evidence/browser-evidence.json`; `S-nn` to `evidence/screens/*.png`.

| ID | Criterion | Result | Evidence |
|---|---|---|---|
| A01 | Existing campaign design opens successfully | PASS | B A01; S01 |
| A02 | Basic composition checkbox follows approved design (single, default off, no priority/manual order) | PASS | B A02; S02 |
| A03 | Previously accepted Conditions remain unchanged (no AND/OR/NOT builder) | PASS | B A03; S03; existing condition tests (focused suite) |
| A04 | Previously accepted Customers remain unchanged | PASS | B A04; S04 |
| A05 | Percentage discount has exactly three targets | PASS | B A05; S06 |
| A06 | Fixed amount has exactly two calculation bases | PASS | B A06; S07 |
| A07 | Individual SetPrice uses explicit Offer selection (increase guard, reduction) | PASS | B A07; S08 |
| A08 | Special-price bundle uses shared bundle definition (read-only components) | PASS | B A08; S09 |
| A09 | Automatic same-item gift removed | PASS | B A09; S10; legacy drafts flagged invalid in model tests |
| A10 | Explicit product gift works in preview | PASS | B A10; S10 |
| A11 | Gift bundle uses shared bundle | PASS | B A11; S12 |
| A12 | Gift choice design and unavailable states work (disable, no substitution) | PASS | B A12; S11 |
| A13 | Shipping has exactly three modes | PASS | B A13; S12 |
| A14 | Cashback separate from current payable | PASS | B A14; S12 |
| A15 | Loyalty points show platform-wide ownership and pending dependency | PASS | B A15; S12 |
| A16 | Repeat controls follow approved matrix | PASS | B A16; S12 |
| A17 | Funding default and benefit override work | PASS | B A17 + A17a; S13, S13b |
| A18 | Funding allocation rows can be added and removed | PASS | B A18; S13b |
| A19 | Allocation total validates exactly 100% (no normalization) | PASS | B A19; S14 |
| A20 | Funding agreement pending/error states visible | PASS | B A20; S15 |
| A21 | Funding budget summary is read-only | PASS | B A21; S13 |
| A22 | Campaign budget design works (empty ≠ unlimited; limited/unlimited) | PASS | B A22; S16 |
| A23 | Usage limits design works (total/customer/amount/reward qty) | PASS | B A23; S16 |
| A24 | Seller/funder limits separated from contractual limits (source shown) | PASS | B A24; S16 |
| A25 | Limit-exceeded scenarios visible (5 cases; budget rejection in simulator) | PASS | B A25 + A25b; S16, S20 |
| A26 | Simulator sample customer and basket controls work | PASS | B A26; S17 |
| A27 | All 20 simulator scenarios available | PASS | B A27; S17 |
| A28 | True/False/Unknown visually distinct | PASS | B A28; S18 |
| A29 | Simulator financial summary internally consistent | PASS | B A29; scenario consistency assertions in `preview-model-final-preview.test.ts` (focused log); S17 |
| A30 | Payable-before-tax correctly labeled (tax not calculated) | PASS | B A30; S17 |
| A31 | Stale fixture results cannot misrepresent changed inputs | PASS | B A31; S19 |
| A32 | SingleStore design verified (funding options/labels; no seller control) | PASS | B A32; S23 |
| A33 | Marketplace platform design verified (four funding modes; platform payout) | PASS | B A17a + A26/A27 in default marketplace-admin context; S13, S17 |
| A34 | Marketplace seller design verified (seller mode; seller scope) | PASS | B A34; S24 |
| A35 | Persian RTL verified | PASS | B A35; S01 |
| A36 | English LTR verified | PASS | B A36; S21 |
| A37 | Russian localization verified (third registered language) | PASS | B A37; S22 |
| A38 | Responsive design verified (390 px, no horizontal overflow) | PASS | B A38; S25 |
| A39 | Shared component compliance verified (design-system primitives; AppDataGrid; no replacement selectors) | PASS | `evidence/shared-components.log`; FE-BOUNDARY-001 PASS in guards |
| A40 | Pending policies clearly distinguished (composition, gift choice/checkout, funding gift cost/multi-partner, cashback, loyalty P2, limits behavior, abnormal price, tax) | PASS | Pending labels in central resources; visible in S02, S10, S11, S13, S15, S16, S18, S20 |
| A41 | No real API/database mutations | PASS | `evidence/browser-evidence.json` — 5 GET, 0 mutating |
| A42 | No backend or database changes | PASS | `evidence/scope-check.log` — NONE |
| A43 | Typecheck and focused tests PASS | PASS | `evidence/frontend-typecheck.log`; `evidence/focused-tests.log` |
| A44 | No new architecture violations | PASS | `evidence/architecture-guards.log` — unchanged pre-existing debt only |
| A45 | Consolidated frontend build PASS | PASS | `evidence/frontend-build.log` |
| A46 | Existing preview URL opens the new implementation | PASS | B A46; `evidence/server-health.log` |
| A47 | Commit and remote branch verified | PASS | `evidence/git-verification.log` (added by the follow-up evidence commit); `git ls-remote` equality recorded in delivery |
| A48 | Dynamic language extensibility (temporary registry language, no Promotion component change) | PASS | B A48; S26; route interception only in the acceptance script — no persisted configuration |

## Changed files

Preview feature (design-only, preview models and UI):

- `src/frontend/app/admin/promotions/design-preview/design-preview-screen.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-basic.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-reward-editor.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-benefit-targets.tsx` (new)
- `src/frontend/app/admin/promotions/design-preview/preview-benefit-fields.tsx` (new)
- `src/frontend/app/admin/promotions/design-preview/preview-funding.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-limits.tsx` (new)
- `src/frontend/app/admin/promotions/design-preview/preview-simulator.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-model-campaign.ts`
- `src/frontend/app/admin/promotions/design-preview/preview-model-rewards.ts`
- `src/frontend/app/admin/promotions/design-preview/preview-model-final-preview.ts` (new)
- `src/frontend/app/admin/promotions/design-preview/preview-model-final-preview.test.ts` (new)
- `src/frontend/app/admin/promotions/design-preview/preview-model-scenarios.ts` (new)

Central localization resources (registry-driven, fa/en/ru + fallback):

- `src/frontend/lib/i18n/promotion-preview-messages.ts` (new)
- `src/frontend/lib/i18n/promotion-simulator-messages.ts` (new)

Shared design-system single-scroll fix (owner directive: exactly one scroll per dialog):

- `src/frontend/design-system/primitives/overlays.tsx` — optional `contained` Dialog mode (non-scrolling dialog, flex body, background scroll lock)
- `src/frontend/design-system/app-grid-selection/AppGridSelectionDialog.tsx` — uses contained mode; one flexed grid body
- `src/frontend/design-system/app-data-grid/AppDataGrid.tsx` — optional `autoHeight` grid mode
- `src/frontend/design-system/app-data-grid/theme.css` — grid auto-height inside contained dialogs
- `docs/opencode/tasks/TOOBA-S11-A-FINAL-UI-PREVIEW/evidence/verify-single-scroll.cjs` — browser check for the single-scroll rule

Prior-task evidence fix mandated by this task (§13):

- `docs/opencode/tasks/TOOBA-S11-A/evidence/capture-s11a.cjs` — S11A-03 now passes the evaluated Boolean (`/هیچ مزیتی/.test(incompleteText)`), not the Regex object; test intent unchanged.

Task docs and evidence: `docs/opencode/tasks/TOOBA-S11-A-FINAL-UI-PREVIEW/` (`TASK.md`, `ACCEPTANCE.md`, `evidence/`).

## Pending business policies (not approved by this task)

Funding — D-01 modes/defaults; D-02 shares on post-cap cost; D-03 single partner first; D-04 budget only in Limits; D-05 gift cost/agreement, no assumed points value; D-06 residual and consume/release/refund/commission/tax.
Limits — D-07 reject vs partial; D-08 mandatory budget, consumption period, release timing; D-09 contractual seller limits read from agreement.
Simulator — D-10 tax shown as not calculated; D-11 unavailable gift behavior (disable, no substitution; checkout later); D-12 sample customer gift-choice grid and post-finalization pending states.
Other UI-marked pendings: best-deal policy, combination behavior details, abnormal-discount numeric threshold, gift bundle checkout policies, multi-partner authorization/settlement, loyalty P2 club.

## Known blockers

None for technical preview acceptance. Pre-existing architecture debt remains as documented (unrelated files listed in `evidence/architecture-guards.log`).

- BACKEND CHANGES: NONE
- DATABASE CHANGES: NONE
- REAL INTEGRATIONS: NONE
- S11-B: NOT STARTED

Owner visual approval remains pending.

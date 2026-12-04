> **STATUS: SUPERSEDED BY OWNER VISUAL REVIEW (2026-12-04).** The preview was shown to the owner and its UX was rejected for redesign. Do not execute this task again or treat its old visual acceptance list as current. In particular, selected Offer rows must not be rendered inline, and raw nested AND/OR/NOT/group controls must not be treated as the required user-facing experience. Preserve approved condition semantics inside one Rule, but Rules themselves are independent. The next work is an architect-owned **design-only** revision; no API/CQRS integration or migration until owner visual approval. See [Recovery Checkpoint §9](../TOOBA-PROMOTION-ELIGIBILITY-RECOVERY/RECOVERY-CHECKPOINT-2026-12-04.md#9-owner-visual-review--offer-selector-and-condition-ux-reset-2026-12-04).

---

# TOOBA-PROMOTION-OFFER-SELECTOR-PREVIEW

Task-ID: TOOBA-PROMOTION-OFFER-SELECTOR-PREVIEW
Repository: mrnikiemami-code/Tooba
Branch: opencode/iso-agents-002
Expected-Remote-Base-SHA: f7ba9193dafdb6ed6e6e42e463926b0d8f3aa4ee
Workspace: existing Tooba OpenCode worktree at `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`
Priority: user wants to visually inspect the Offer condition selector now.
Scope: pull, verify, build/serve the existing design preview. Do not redesign the feature or expand scope.

## Goal

Make the current Offer condition selector design preview visible to the owner as quickly and safely as possible. The implementation already exists on the target remote branch. OpenCode is being asked to verify and build it, not to recreate it.

Preview route:

`/admin/promotions/design-preview?previewOwner=marketplace-admin`

Use the existing Tooba Next preview on port `:3000` if available. Do not allocate a new port.

## Required repository recovery

1. Confirm the workspace is the Tooba repository and the current branch is exactly `opencode/iso-agents-002`.
2. Run and record `git status --short --branch`, `git rev-parse HEAD`, and `git remote -v`.
3. Preserve all user changes. If the worktree is dirty, inspect and report the exact files before any pull; do not stash, discard, reset, clean, or overwrite them.
4. Fetch origin and use only `git pull --ff-only`. The remote branch must contain commit `f7ba9193dafdb6ed6e6e42e463926b0d8f3aa4ee` or a descendant. Do not merge, rebase, cherry-pick, force-push, create a branch, or create a worktree.
5. If fast-forward is blocked or branch identity differs, STOP and report the exact state. Do not try a destructive recovery.

## Implementation already present

The Offer selector is a design-preview-only UI in these files:

- `src/frontend/app/admin/promotions/design-preview/preview-owner-offer-selector.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-owner-offer-fixtures.ts`
- `src/frontend/app/admin/promotions/design-preview/preview-owner-condition-editor.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-owner-dynamic-selector.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-owner-reference-picker.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-owner-conditions.ts`
- `src/frontend/app/admin/promotions/design-preview/preview-owner-conditions.test.ts`

Design includes:
- Direct Offer selection through the existing reusable `AppGridSelectionDialog` / `AppDataGrid`, with local fixture rows, search, paging, retained multi-selection, selected-list review and clear action.
- Direct matching operators: any / all / none.
- Dynamic Offer filters using the existing bounded condition tree and AND / OR / unary NOT.
- Same-Offer predicate semantics; do not combine product/seller/market/price facts from different Offers.
- Compact, responsive Offer row layout; no giant selected-ID tags or comma-separated ID strings.
- FA/RTL and EN/LTR preview modes.
- Sample fixtures only; no persistence and no new Offer, Catalog, Pricing, Promotion or other backend endpoint.

Important: the main promotion preview screen already reads the existing Offer currency reference list on mount. Do not describe the entire preview route as offline. The new Offer selector's own fixture grid and dynamic field option lists are local and must not add network/API calls.

## Verification sequence — one pass, no build loop

From `src/frontend`:

1. Confirm Node/npm versions and whether dependencies already exist. Use the existing `package-lock.json`; run `npm ci` only if dependencies are absent or lockfile state requires it. Do not upgrade packages.
2. Run the focused model test:
   `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-owner-conditions.test.ts`
3. Run:
   `npm run typecheck`
4. If focused test and typecheck pass, run one production build:
   `npm run build`
5. Do not repeat the build in a loop. If a source defect is found, make only the smallest Offer-selector-scoped correction, run the focused test and typecheck once more, then one final build.
6. Do not weaken or delete tests/architecture guards to obtain a pass. Preserve all unrelated working-tree changes.
7. Inspect the resulting diff. Do not modify domain contracts, API handlers, migrations, database, Host, edition switch, or unrelated tabs.

## Existing runtime and visual check

- Check whether the existing Next process on `:3000` belongs to this Tooba worktree and whether it is dev or production mode.
- If the existing dev server is serving this worktree, use it and let HMR update the page; do not restart it unnecessarily.
- If a production preview is already running, rebuild and restart only that same Next process on the same `:3000` after verifying its command line and project root. Do not touch Host `:5088`.
- If the process cannot be identified safely, do not kill it or start another port; report what is needed.
- Open the preview route above and verify:
  1. Add the `پیشنهاد فروش / Offer` condition.
  2. Direct mode: search, select records across pages, verify the selection count and selected-list tab, test any/all/none, clear and confirm.
  3. Dynamic mode: add product/seller/market/price predicates, nest a group, test AND/OR/NOT and ensure NOT is unary.
  4. Switch FA/RTL and EN/LTR.
  5. Inspect desktop 1440px, tablet 1024px and mobile 390px; no horizontal overflow, clipped controls or huge ID chips.
  6. Confirm the new selector makes no API call for its fixture rows/options and that no data is persisted.
- Use the repository's existing Playwright/browser workflow if available. Do not add a new browser dependency just for this task. If browser automation is unavailable, report that as NOT_RUN and provide the exact route for owner review.

## Strict non-goals

- No migration, SQL, database reset/seed, Host restart, edition switch or API implementation.
- No new port, branch, worktree, package, provider/model, agent configuration or OpenCode rule changes.
- No rework of the other six campaign tabs or any unrelated domain.
- No broad refactor, architecture-folder move or localization-system redesign in this preview task.
- No automatic commit/push unless a minimal source fix is genuinely required; if a fix is required, commit only the scoped correction on this same branch and report its SHA.

## Final report

Return a concise evidence-based report with:

- repository path, branch, initial/final HEAD, pull result and worktree cleanliness;
- exact test/typecheck/build commands and PASS/FAIL/NOT_RUN results;
- runtime process identity and URL/port used;
- visual checks by viewport and locale;
- files changed by OpenCode, if any, and commit SHA if a fix was necessary;
- explicit confirmation: no migration, DB, Host, port or unrelated domain was changed;
- any blocker and exact next action.

The goal is a reviewable preview, not a production release. Stop after the one verification/build pass and hand the route back to the owner.

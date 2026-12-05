# TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-REVISION

Task-ID: TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-REVISION  
Repository: mrnikiemami-code/Tooba  
Branch: opencode/iso-agents-002  
Expected-Remote-Base-SHA: c22464ed3656280448805ac9a67620d60191404a  
Workspace: existing Tooba OpenCode worktree at `D:\\Users\\User\\source\\repos\\SarvNewVer-opencode-iso-002`  
Status: ARCHITECTURE_AND_UX_REVISION — owner requested correction after visual review.  
Priority: fix the reusable multi-select presentation, unify customer-target navigation, and repair the direct-customer picker runtime failure.

## Owner evidence and decision

The owner supplied four screenshots on 2026-12-05. They show:

1. Membership options are laid out horizontally because the shared Checkbox primitive renders as inline-flex and AppMultiSelect does not give each option a block row.
2. The direct-customer selection dialog fails at runtime with: `Cannot read properties of undefined (reading 'id')`.
3. The current page has two navigation layers: All customers / Dynamic selection, then Included customers / Excluded customers. The owner explicitly wants Excluded customers beside Dynamic selection.

This task supersedes the previous preview-only task's visual contract. It does not authorize backend integration.

## Goal

Deliver a corrected customer-targeting design preview using the existing Design System components and existing branch/worktree. Do not create a parallel multi-select, condition builder, grid, or customer-specific visual system.

## Required design

### 1. One shared, reusable AppMultiSelect

Evolve the existing public component:

- `src/frontend/design-system/app-multi-select/AppMultiSelect.tsx`
- Existing public export in `src/frontend/design-system/index.ts` must remain the single import surface.

The component must be genuinely generic and usable by any feature without Promotion-specific imports or assumptions.

Required behavior and presentation:

- Search input is inside the dropdown at the top.
- Every option is a separate full-width vertical row; never allow inline/side-by-side option wrapping.
- Each row has a clear checkbox, readable label, adequate spacing and at least a 40–44px interaction target.
- Option list has a bounded height and vertical scrolling; it must not expand the page or render an unbounded list.
- Search filters by the supplied label/searchText, is case-insensitive, and does not clear selected values hidden by the current query.
- Selecting/unselecting updates the selected count immediately.
- Selected-value summary is also vertical, with at most four visible labels and one remaining-count line. Never render thousands of tags or a comma-separated selected-value string.
- RTL/LTR alignment follows the surrounding direction. The component must not hardcode Persian or English UI text; labels and count formatters remain caller-supplied props.
- Preserve controlled value/onChange behavior, disabled behavior, accessibility names, and current public API compatibility where possible.
- Support closing by Escape and outside interaction without closing when the user interacts with the search field or option rows.
- Add focused component-level tests using the repository's existing test setup; do not add a package or dependency.

Use this same component for both Membership level and Customer group. Do not use it for direct customer selection: large/direct customer selection stays on the existing paginated AppGridSelectionDialog.

### 2. Put Excluded customers beside Dynamic selection

Remove the current two-level navigation. There must be one peer navigation row with exactly these three choices:

1. All customers
2. Dynamic selection
3. Excluded customers (with a count)

Expected behavior:

- All customers shows the concise all-customer explanation and makes clear that exclusions still apply.
- Dynamic selection shows the existing shared AppConditionBuilder with exactly Direct customer selection, Membership level, and Customer group.
- Excluded customers opens its exclusion editor from the same navigation row; it must no longer be a separate second tab row below the inclusion modes.
- Selecting Excluded customers must not change the stored inclusion mode.
- Moving between all three choices must preserve both include and exclude trees and all selected values.
- The Excluded customers navigation item uses warning styling whenever an exclusion criterion has been authored, including an incomplete criterion. The badge count must represent actual selected values, not count an empty/incomplete criterion as one selected value. An incomplete exclusion can therefore show count zero while still displaying warning styling and a visible incomplete-state message.
- Keep exclusion semantics fixed-OR. No nested groups, group NOT, or user-editable AND/OR controls in the exclusion editor.
- Exclusions always override inclusion, including All customers mode.
- Keep the shared AppConditionBuilder; do not fork it.

### 3. Repair the direct-customer selection runtime failure

The supplied screenshot shows this exact runtime error in the existing AppGridSelectionDialog flow:

`Cannot read properties of undefined (reading 'id')`

Trace and fix the actual root cause. Do not merely hide the error or add a broad optional-chain that creates empty/duplicate grid IDs.

Inspect the complete path:

- `CustomerPicker` and `queryCustomers` in `preview-target-customers.tsx`
- `queryAdminCustomersGrid` / `loadAdminCustomers`
- `AppGridSelectionDialog`
- `AppDataGrid` row identity and row-data lifecycle

Requirements:

- Every row passed to the grid must have a valid, stable non-empty `id`.
- Empty results must render the grid's normal empty state without throwing.
- A failed/denied query must not be silently misrepresented as a successful empty customer list.
- Do not fabricate customer records or IDs.
- Preserve page-based selection and selected values when moving across pages.
- Add a regression test for the reproduced failure and a successful/empty result path.
- If the failure depends on local runtime/API state, capture the actual stack trace and response shape in evidence; do not guess the cause.

## Implementation scope

Allowed:
- Existing AppMultiSelect implementation and its focused tests.
- Customer-targeting preview component and its focused tests.
- Small, directly necessary Design System/grid adapter correction if the reproduced stack proves it is the root cause.
- Task/evidence documentation.

Forbidden:
- New branches or worktrees.
- New packages/dependencies.
- A second multi-select, condition builder, or customer-specific grid.
- Promotion API/CQRS/Domain/Application/Contracts/Infrastructure integration.
- Durable selection-session implementation.
- SQL, migrations, database reset/seed, edition switch.
- Host `:5088` restart or changes.
- Any new port. Existing Next preview must remain on `:3000`.
- Broad unrelated refactoring or changing other campaign tabs.

## Repository safety and execution

1. Confirm repository, branch, worktree, remote and current HEAD. Expected base is `c22464ed3656280448805ac9a67620d60191404a`.
2. Preserve all user changes and existing untracked evidence. Do not stash, discard, reset, clean, restore, overwrite, or broadly stage.
3. Fetch origin and use only fast-forward-only synchronization. If the branch moved, verify ancestry and preserve all work; never force or rewrite history.
4. Read the existing component, customer-target model, tests and package scripts before editing.
5. Implement once, run focused verification once, and avoid repair loops. If a test reveals a blocker, capture exact diagnostics and stop for the architect rather than weakening tests or architecture guards.
6. Commit and push validated source changes to the same branch `opencode/iso-agents-002`. No new branch/worktree. Do not force-push.
7. Before the time/usage limit, ensure all completed work and evidence are committed and pushed; never leave a misleading PASS report for incomplete work.

## Verification

From `src/frontend`, use the existing lockfile and dependencies:

- `npm run test:condition-builder`
- `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-model-customers.test.ts`
- Run the new focused AppMultiSelect tests using the existing test command/harness.
- `npm run typecheck`
- Build once only if required for the existing preview.

Browser/visual checks:

- FA/RTL and EN/LTR at 1440px, 1024px and 390px.
- Exactly one three-choice customer-target navigation row.
- All customers, Dynamic selection and Excluded customers switch correctly.
- Include/exclude state survives switching between all three choices.
- Membership and Customer group dropdowns show options vertically, search correctly, retain hidden selections and show a bounded vertical summary.
- More than four selected values show four labels plus a remaining-count line, not a large tag cloud.
- Direct-customer dialog opens without runtime errors, loads real rows when available, supports search/pagination and retains selections across pages.
- Empty/denied/error states are distinct and safe.
- No horizontal overflow, clipped dropdown, broken RTL/LTR alignment or undersized touch targets.
- Exclusion warning state and selected-value count remain correct for empty, populated and incomplete criteria.
- Exclusions still override All customers and Dynamic selection.

Capture exact screenshot/evidence paths for both locales and desktop/mobile widths.

## Preview handoff

Use the existing Tooba Next process on `:3000` only after verifying it belongs to this worktree. Use HMR when possible. Build/restart only if required and only the verified process. Do not kill an unidentified process or allocate another port.

Preview URL:

`http://127.0.0.1:3000/fa/admin/promotions/design-preview?previewOwner=marketplace-admin`

## Final report

Return:

- initial/final HEAD, branch, fast-forward result and worktree status;
- source commit(s) and push confirmation;
- changed files;
- focused test, component test, typecheck and build results;
- root cause and regression evidence for the undefined-id runtime error;
- verified preview process and URL;
- visual results for each locale and viewport;
- screenshot/evidence paths;
- exact blockers and next action;
- explicit confirmation that no backend/API, migration, database, Host, port, branch or worktree was changed.

Stop at `STOP_FOR_OWNER_VISUAL_REVIEW`. Do not proceed to the next campaign tab until the owner approves this revised customer-target design.

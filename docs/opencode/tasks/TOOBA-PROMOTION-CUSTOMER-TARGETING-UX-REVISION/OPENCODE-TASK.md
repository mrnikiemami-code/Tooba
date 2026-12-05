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


## Owner follow-up — full advanced search and server-side “select all matching” (2026-12-05)

**Authority:** This section extends the owner-approved requirements above and is mandatory.  
**Repository inspection:** the current shared `AppGridSelectionDialog` explicitly configures `pickerCapabilities.advancedFilter = false`; therefore its modal currently suppresses the existing `AdvancedFilterDrawer`. Its `checked` state is a browser `Map<string,T>` and `onConfirm` returns every selected row. This is not acceptable for 15,000+ selected customers. `GridServerQuery` already carries `search`, column `filters`, `advancedFilter`, `sorts`, `page` and `pageSize`; `toHostGridQuery` already maps the advanced expression to the existing server contract. `AppDataGrid` defaults to page-only selection; preserve that behavior.

### A. Full existing grid search in the modal

The customer picker must reuse the exact existing AppDataGrid search path, not implement a second filter UI or a reduced query dialect:

- Global search.
- Existing per-column/header filters.
- Existing AdvancedFilterDrawer + AdvancedFilterBuilder, including the existing field/operator/value controls and AND/OR connectors.
- The same `GridServerQuery` and `toHostGridQuery` serialization used by the regular table.
- Search/filter fields must be explicitly defined for the customer columns and validated by the owning server query handler.
- Enable `advancedFilter` in picker capabilities and pass the existing advanced filter column metadata through the existing legacy-grid bridge.
- Do not add export, column manager or saved-view functionality solely to satisfy “advanced search”; those are separate grid capabilities and remain opt-in.

### B. Distinguish page selection from all matching results

Keep the grid header checkbox semantics honest and unchanged: it selects only the currently loaded page (normally 20 rows). Do not reinterpret AG Grid “select all filtered” events as selecting every server page.

Add a separate, explicit action near the result count:

**Persian label:** `انتخاب همه نتایج مطابق فیلتر`  
**English label:** `Select all results matching filters`

The action applies to the complete result set across all pages, not just the current page. Show the exact server result count and a confirmation before applying. The action must also work when the matching set spans 100+ pages. When no filter is active, clearly show that it means all records in the current authorized picker scope and require the same explicit confirmation.

### C. Server-owned selection; never transfer 15,000 IDs through the browser

The browser must not:
- fetch all matching IDs;
- keep all selected rows in a `Map<string,T>`;
- post `ids: string[]` containing 15,000 IDs;
- receive 15,000 row objects in `onConfirm`.

Introduce/reuse a generic server-backed selection adapter for `AppGridSelectionDialog` (no Promotion-specific imports in Design System). The adapter contract should support opening a temporary selection session, adding/removing individual IDs or bounded explicit batches (maximum 200 IDs per API request), adding all results matching a filter, paging through selected rows, reading count/status, committing and cancelling the session.

For explicit checkbox selection on the current page, send only changed IDs (bounded to 200 per request). For “Select all results matching filters”, send one server command containing the normalized filter/query snapshot and selection-session reference — **not an IDs array**.

The filter snapshot must include:
- global search text;
- all active column/header filters;
- the complete normalized advanced-filter expression (including connectors);
- the authorized fixed context/scope (tenant, market, store, ownership and any customer visibility boundary).

It must exclude:
- current page number and page size;
- sort order;
- column layout and presentation-only state.

The same filter predicate must drive the visible grid result count and the bulk selection operation. Never rebuild or approximate the filter in the browser.

### D. Server-side resolution and persistence

The server must:
1. Authenticate/authorize the actor and revalidate the campaign/version and the complete customer scope.
2. Validate allowed fields/operators and normalize the submitted filter using the existing query contract.
3. Ask the owning customer-data module through its Contracts/read gateway for a stable snapshot of matching customer IDs. Do not access a foreign DbContext, cross-schema join, or foreign Infrastructure/Application implementation.
4. Resolve IDs server-side using a bounded cursor/stream and bounded internal batches (maximum 200 IDs per batch unless an existing, measured contract explicitly supports a different safe bound). Do not load the full 15,000+ ID set into application memory.
5. Persist the resolved IDs in the Promotion-owned temporary selection session, with a unique key/deduplication rule so previously selected customers are not counted twice.
6. Return only operation/session ID, exact matched/added/selected counts, state and progress metadata. Never return the full ID set.

Use an immutable query snapshot/cursor (or equivalent source-module snapshot contract) so a customer entering/leaving the filter while the operation is running cannot produce an ambiguous half-old/half-new result. The final selected set is a fixed snapshot of customer IDs at the time the user confirmed the action; it must not silently become a live query that changes when customer names or attributes change.

For large operations, use the repository's existing background execution mechanism if one is already available; otherwise first verify that a bounded server-side command safely fits the existing request budget. Do not introduce a new queue/worker infrastructure without architect approval. The operation must be idempotent and resumable or safely discardable on failure; do not expose partial results as completed selection.

### E. Session, union and edit semantics

- The modal works against a temporary server-side selection session. Cancel discards the uncommitted session; confirm commits/attaches its reference to the campaign version. Do not mutate the saved campaign selection before confirmation.
- Manual selections and all-matching selections form a deduplicated union.
- Selecting all current matches must not remove selections outside the current filter.
- Changing the filter after selecting all must not retroactively change the already selected snapshot.
- A user can deselect individual rows from the selected-items tab; selected items are read from the server with normal pagination.
- Clearing the selection is an explicit session operation.
- On completion, the caller receives a small reference such as `{ selectionId, selectedCount }`, not `readonly T[]`.
- Existing bounded page-selection behavior remains unchanged for other AppDataGrid consumers.

### F. Required UI states

Show:
- exact match count from the server;
- selected count from the selection session;
- confirmation text that explicitly says all matching records across all pages will be selected;
- processing/progress state while server resolves the snapshot;
- completed state with the exact added count;
- distinct empty, denied, failed and cancelled states;
- a safe retry path using the same idempotency/operation reference.

The selected-items tab must page from the server; it must never download the entire selected set to render the count or list.

### G. Acceptance tests for 15,000+ records

At minimum prove:
- A search yielding 15,000 records across 750 pages at page size 20 can be selected with one all-matching command.
- The browser request contains normalized filters + session reference and contains no 15,000-ID array.
- Browser memory/state contains only current page rows plus selection reference/count, not all selected rows.
- The exact matching count and final selected count agree.
- Existing manually selected IDs outside the filter remain selected.
- Duplicate IDs are not double-counted.
- Changing the filter after bulk selection does not change the saved snapshot.
- Deselecting one row after bulk selection works.
- Cancel does not commit the temporary selection.
- Failure midway does not report success or expose a partial set as complete; retry is idempotent.
- Authorization and tenant/market/store scope cannot be bypassed by crafting a filter.
- Existing page-only header checkbox still selects only the current page.
- Advanced search (global search, header filters and advanced drawer) reaches the same backend predicate as the normal grid.
- Empty and denied results remain distinguishable.

The previous task's general verification, visual review, branch/worktree safety and stop conditions remain in force.


## Execution-scope clarification — preview first, backend only after owner approval

The sections above define the mandatory **target UX and server-side architecture contract**. They do not override the original owner-approved design-only boundary for this task.

For this current revision task, OpenCode may implement only:
- the shared AppMultiSelect visual/interaction correction;
- the single-row customer target navigation;
- enabling the existing advanced-search UI in the customer picker;
- the explicit “Select all results matching filters” preview interaction and confirmation/count/progress/error states;
- a generic TypeScript selection-adapter interface in the Design System, if required to keep the UI contract honest;
- a deterministic preview-only adapter/fixture that returns operation/session references and counts, never a 15,000-ID array;
- the direct-customer picker runtime bug fix if its root cause is entirely in the current frontend preview path;
- focused frontend tests, typecheck, preview and evidence.

For this task, the preview adapter is not a production implementation and must be clearly isolated from runtime APIs. Do not add or call Promotion/Party endpoints, CQRS handlers, durable selection-session storage, background jobs, SQL, migrations, or database changes. Do not imply that the 15,000 IDs were actually persisted by the preview fixture.

The server-side snapshot, Contracts/read-gateway, bounded streaming, idempotency, temporary selection session, commit/cancel and progress behavior in sections C–F are the **architectural acceptance contract for a separate implementation task**. After the owner approves the visual preview, the architect will issue that backend task. This preserves the owner's “design first, integration later” decision and prevents OpenCode from expanding scope.

Final status for this task must distinguish:
- PREVIEW_VERIFIED (UI and preview adapter only);
- BACKEND_NOT_IMPLEMENTED_BY_DESIGN (expected, not a defect);
- STOP_FOR_OWNER_VISUAL_REVIEW.

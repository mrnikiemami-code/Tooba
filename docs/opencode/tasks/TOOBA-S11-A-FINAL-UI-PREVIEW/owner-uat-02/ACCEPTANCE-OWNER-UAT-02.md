# TOOBA-S11-A-OWNER-UAT-02-SHARED-GRID-CLOSURE — Acceptance

- Date: 2026-12-10
- Branch: `opencode/iso-agents-002`
- Required HEAD (or descendant): `b04927957dff2aa898371504ac2593187c5d2f44` — verified ancestor of the deployed `1db02bd9f`
- Environment: existing worktree, Next.js `:3000` (fresh production build of the deployed HEAD), Host `:5088`
- Source corrections: deployed as committed by the architect — **no component was redesigned or reimplemented in this task**. Added files are verification scripts + evidence only.
- Result: **G01, G02, G04, G05, G06, G07, G09, G10 PASS. G03 has one real FAIL (column-header filter popover layering). G08 is PASS except its popup-positioning bullet that fails for the same reason.**

## Verification summary

| Gate | Result | Evidence |
|---|---|---|
| Typecheck | PASS | run in task; output in transcript |
| Focused promotion tests + shared grid tests | 111/112 — 1 pre-existing test-assertion bug (see G10) | `evidence-focused-tests.log` |
| Architecture guards | 8/11 — unchanged pre-existing debt (FE-FOLDER-001/002, FE-SIZE); zero references to preview/shared-dialog files | `evidence-architecture-guards.log` |
| Consolidated build | PASS — compiled successfully in 8.6 s | `evidence-frontend-build.log` |
| Shared grid verifier (G01–G06, G08) | 33 checks, 1 FAIL (G03-03) | `shared-grid-evidence.json`, `evidence-shared-grid.log` |
| Shared usage verifier (G07) | 5/5 PASS | `shared-usages-evidence.json`, `evidence-shared-usages.log` |
| OWNER-UAT-01 regression (G09) | PASS — compact languages PASS; currency/ownership 17/17 | `evidence-uat01-compact.log`, `evidence-uat01-currency-ownership.log` |
| Runtime | Host 200, fa/en/ru preview 200, real customer POSTs 200 | `evidence-server-health.log`, `shared-grid-evidence.json` |

## G01 — Stable dialog dimensions: PASS

Outer dialog rect measured in-browser at 1440×900 for every state: all items, selected tab with zero, one and three selected, empty search results, advanced-filter results (8 → 1 row), plus induced loading and induced-error states. All rects were identical: `x=127, y=66, w=1152, h=768`; loading/error height also 768. Max delta = 0 px (≤ 1 px required). Evidence: `G01-03`, `G01-04`, `G01-05`, `G01-filtered-results.png`, `G01-induced-error-state.png`.
The loading/error states were induced only by Playwright network interception for layout measurement; real flows were measured against the live Host data.

## G02 — Actual button functionality: PASS

Real, unforced clicks: row checkboxes (1 → 3 selections), remove selected row (3 → 2), tab switching, clear selection (→ 0), confirm (dialog closes; campaign form shows the transferred count), cancel (dialog closes; previous selection kept), close via native Escape (dialog closes; selection kept), and reopen (confirmed selection preserved). Closed contained dialogs are not hit-testable and repeated open/close works.
Evidence: `G02-01` … `G02-07`, `G05-04`. Note: the shared dialog intentionally has no × button (`showCloseButton:false`); “Close” is the native Escape path.

## G03 — Advanced filter layering: FAIL (one item)

PASS: advanced filter opens in a nested native modal above the picker; underlying picker stays open and non-interactive; field, operator and value controls are clickable; add condition (1→2), remove (2→1), Apply, Reset (rows return to 8), close button, Escape closing only the filter, and control returning to the open picker all work. Existing selection survived the filter session (`G02` confirm shows the preserved count).

FAIL — **column-header filter popups are not usable inside the picker.** The app-owned `ColumnFilterPopover` (`src/frontend/design-system/app-data-grid/column-filter-popover.tsx`) portals its panel to `document.body` (`<Portal>`), so inside the picker’s native modal the panel renders *behind* the dialog: the panel exists and is visible, but `elementFromPoint` over its controls returns an `ag-cell` from the dialog, and real clicks on its controls/close button are intercepted. Measured: `hasPanel=true, insidePicker=false, checkboxHitTestable=false, hitClass="ag-cell…"` (`G03-03`), screenshot `G03-header-filter-popup-layering.png`. The architect fix bound *AG Grid* popups to the owning dialog but not this app-owned popover. Not fixed here per “do not redesign or reimplement”; reported for architect correction.

## G04 — Scrolling and layout: PASS

At 1440, 768 and 390 px, and for en/ru: exactly one scrollable region inside the picker (the grid body); the dialog itself never scrolls; `body` overflow locked to hidden while open and restored after close; header/footer visible with confirm reachable by hit-test; no dialog geometry change when switching tabs (delta 0); no page horizontal scrolling. Advanced-filter level has its own single scroll area inside the native filter modal. Evidence: `G04-1440/768/390/en/ru`, screenshots `G04-*-picker.png`.

## G05 — Target customer picker (owner’s primary report): PASS

Path: Campaign → Target Customers → Dynamic Selection → Direct Customer → Manage Customers. Customer rows load from the live service (8 real rows); quick search filters correctly (1 row for «آزمون»); advanced filtering works (orders > 2 → 1 of 8); individual selection, selected tab, and confirm transfer back to the form all work; Cancel discards draft changes; reopening preserves confirmed selections; “Select all matching results” prepares the server-selection preview, the dialog confirm transfers it (bulk count 8), and the browser holds only the session-reference marker (2 manual rows), never the 8 matching IDs. Evidence: `G05-01..05`, `G05-customer-selection-confirmed.png`.

## G06 — Host connectivity: PASS (no infrastructure failure)

- Host health `:5088/health` → 200.
- Next proxy: `/v1/admin/dev-context` 200, `/v1/admin/access-control/me/capabilities` 200; `/v1/languages` 200.
- Actual customer query: `POST /v1/admin/customers/query` → 200 with real rows (`customerUserId` GUIDs, e.g. `01a0996c-…`), 8 customers, observed through the browser (16 successful queries during the run).
- No `host-unreachable`/«ارتباط با سرور برقرار نشد» banner in the picker.
- Direct curl without the dev actor header returns 401 on admin endpoints — expected authentication behavior, not an outage; the authenticated browser path returns data.
No new API, Host, database or port was introduced; no fixture rows were fabricated.

## G07 — Shared component regression: PASS

Inventory of `AppGridSelectionDialog` callers: preview target customers, preview owner offer selector, preview owner reference picker (product/variant/brand/category/seller/…), production `campaign-audience-reference-picker`, production `customer-audience-members-panel`, and the `AppMultiSelectServer` wrapper.
Verified representative flows with real clicks: offer picker (rows load, select, confirm, closes), product picker (qualifying-quantity → product, select/confirm), variant picker (switch item kind → variant, select/confirm), excluded-customers picker (select/confirm, count updates). Contract observation: customer query `pageSize=20`; no ID arrays in request bodies (`idArrays=false`); the large all-matching selection uses the session-reference marker (G05). The pre-existing server-selection unit contracts pass except one broken assertion (G10).
Evidence: `G07-01..05`, screenshots `G07-offer/product/excluded-customers`.

## G08 — Multilingual and RTL: PASS except popup positioning bullet

- Persian RTL and English/Russian LTR dialog direction correct; registry-defined content-language direction verified in UAT-01 (ar-SA rtl, de-DE ltr).
- Filter drawer direction and side correct (rtl → end, ltr → start); footer alignment correct; advanced-filter dropdowns positioned/functional.
- FAIL: column-header filter *popup* positioning inside the modal is the same G03 defect (portal to body → behind the dialog). Closed-set evaluation: G08 direction/alignment/drawer/footer/dropdowns PASS; “dropdown and popup positioning” FAIL for the header popup only.
- No new hard-coded language restrictions were introduced (labels come from existing centralized resources; ru falls back centrally to en where no ru resource exists).

## G09 — Previous OWNER-UAT-01: PASS

`verify-compact-languages.cjs` → PASS (10 registry languages, one visible name input, UI stays RTL). `verify-currency-ownership.cjs` → 17/17 PASS (inheritance, lock/unlock, ownership contexts, no mutating requests). UAT-01 corrections remain intact.

## G10 — Technical verification: PASS with one pre-existing test bug

- Frontend typecheck: PASS.
- Focused tests: 111/112. The single failure is a **pre-existing test-code bug**, not a product regression: `server-selection.test.ts:52` asserts `Object.keys(...).sort()` equals `["revision","selectionId","selectedCount","state"]`, which is not sorted order (`selectedCount` < `selectionId` lexicographically). The test file is untouched since `89c61bab6` (2026-12-05); the shared-dialog changes do not touch this module. Not modified here.
- Architecture guards: 8/11, only the documented pre-existing debt; no preview/shared-dialog file appears in violations.
- One consolidated production build: compiled successfully (8.6 s); server restarted and verified.
- Real browser screenshots stored under this task; prior evidence untouched.

## Status

`OWNER-UAT-02 ACCEPTED EXCEPT G03 COLUMN-HEADER FILTER POPOVER (AND THE MATCHING G08 POPUP-POSITIONING BULLET)` — deployment verified, no regressions, one real shared-component layering defect remains for architect correction. No source was changed by this verification task.

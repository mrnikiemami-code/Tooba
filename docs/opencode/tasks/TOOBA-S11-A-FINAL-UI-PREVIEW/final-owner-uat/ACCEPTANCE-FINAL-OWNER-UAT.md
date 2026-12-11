# TOOBA-S11-A-FINAL-OWNER-UAT-CLOSURE — Acceptance

- Branch: `opencode/iso-agents-002`; baseline and all four required architect commits verified as ancestors (`evidence-git-scope.log`).
- Environment: existing Next `:3000` (fresh production build of the final source), Host `:5088`; no new infrastructure.
- Source changes: the immutable-condition-type contract plus one central header-indicator fix (see below). The four architect corrections were deployed unchanged.
- Status: **STOP_FOR_OWNER_FINAL_UAT** — all mandatory gates verified in the browser; the only failing test is the previously documented `server-selection.test.ts` assertion bug.

## Implemented source changes

1. **Immutable condition type (central + consumers)**
   - `design-system/app-condition-builder/AppConditionBuilder.tsx`: editor contract now exposes `typeLocked: true`; existing cards render `data-condition-type-locked`; the shared header owns the fixed type title and the single operator.
   - `preview-owner-condition-editor.tsx`: removed the condition-type selector and inline operator from existing cards (operator lives only in the shared header).
   - `preview-owner-dynamic-selector.tsx`: removed the per-leaf field/type selector; leaves edit operator/references/bounds only.
   - `preview-rule-builder.tsx`: removed the redundant owner-condition summary and the legacy type-conversion workflow; legacy cards keep their fixed type and remain editable, with guidance to delete/re-add to change type.
   - Customer preview and production customer-tree editors already had no in-card type selector; they inherit the central contract.
   - New focused test: `app-condition-builder.mount.test.tsx` asserts the locked attribute, the single header operator, no type select in existing cards, and `typeLocked` propagation.

2. **Central header active-filter indicator** — `design-system/app-data-grid/use-header-refresh.ts` (new) updates AG Grid `context` and refreshes headers when app-owned filters change, so the active filter indicator is truthful. `AppDataGrid.tsx` size remains at the architect's pre-existing 1095 lines (shrink-only debt unchanged).

3. **Header-filter closure harness** — stabilized the architect verifier without weakening assertions: wait for the controlled checkbox state to commit before Apply, and horizontally scroll the virtualized grid so the status column exists at 390 px.

## Acceptance matrix

| ID | Result | Evidence |
|---|---|---|
| G01 | PASS — baseline + four architect commits are ancestors of HEAD | `evidence-git-scope.log` |
| G02 | PASS — central confirmation modal opens and responds (confirm/cancel) | `feedback-select-all-confirmation.png`; `selection-feedback-evidence.json` G02-1/2 |
| G03 | PASS — success toast visible above the modal, pointer-events none, auto-dismisses | `feedback-success-toast.png`; G03-1/2 |
| G04 | PASS — blocking errors use the central MessageBox and return to the picker | `feedback-blocking-error-modal.png`; G04-1 |
| G05 | PASS — select-all and cancel-filtered-selection are mutually exclusive; manual selections survive filtering | `feedback-filtered-selection-selected.png`, `feedback-filtered-selection-cancelled.png`; G05-1/2 |
| G06 | PASS — select-all primary / clear danger / disabled-with-no-matches distinguishable | G06-1/2/3 |
| G07 | PASS — grid shows «فعال» while the filter and API keep `Active` | `condition-membership-group.png`; G07-1/2 |
| G08 | PASS — header filters with real clicks (apply/clear/Escape/close), stable dimensions, 1440/768/390, fa/en/ru | `evidence-header-filter-closure.log` 5/5 |
| G09 | PASS — Escape closes only the topmost overlay (confirmation, header filter) | G09-1; header-closure log |
| G10 | PASS — condition type selector exists only in the add workflow | `condition-model-evidence.json` G10-1 |
| G11 | PASS — existing cards have no type-changing dropdown | G11-1 |
| G12 | PASS — dynamic selector leaves have fixed field types | `condition-offer-dynamic-nested.png`; G12-1 |
| G13 | PASS — operator rendered exactly once, in the shared header | G13-1 |
| G14 | PASS — operator change preserves values/meaning | G19-1 (value retained across between→gt) |
| G15 | PASS — delete and re-add condition workflow works | G15-1 |
| G16 | PASS — direct and dynamic Offer selection functional | G16-1 |
| G17 | PASS — direct customer, membership and group selection functional | `condition-membership-group.png`; G17-1 |
| G18 | PASS — excluded customer criteria functional | `condition-excluded-customer.png`; G18-1 |
| G19 | PASS — numeric conditions and between bounds functional | `condition-numeric-bounds.png`; G19-1 |
| G20 | PASS — nested groups, ALL/ANY/NOT and limits functional | G20-1 |
| G21 | PASS — legacy conditions preserved and editable without conversion | G21-1/2 |
| G22 | PASS — registry languages, RTL/LTR, mobile and currency inheritance preserved | UAT-01 compact PASS; currency 17/17; `condition-en-ltr.png`, `condition-ru-ru.png`, `condition-mobile-390-rtl.png`, G22-1 |
| G23 | PASS — picker dimensions and single-scroll regression pass | architect `verify-shared-grid.cjs` 37/37; `evidence-shared-grid.log` |
| G24 | PASS with documented known failure — typecheck clean; focused model tests 117/118; mount/targeting 15/15 incl. new central test; guards 8/11 (pre-existing debt only); build compiled | `evidence-focused-tests.log`, `evidence-architecture-guards.log`, `evidence-frontend-build.log` |

## Known failures / debt (documented, not introduced here)

- `server-selection.test.ts` — “15,000 selected records…”: the test compares `Object.keys(...).sort()` to an unsorted expected array; broken assertion since 2026-12-05, module untouched. Not modified or skipped.
- Architecture guards: the same pre-existing FE-FOLDER-001/FE-FOLDER-002 and FE-SIZE debt, including `AppDataGrid.tsx` `OVERSIZED_GROWTH` introduced by the architect picker work; this task kept it at the same size (1095 lines vs. architect's 1095).

## Screenshots (`final-owner-uat/`)

`direct-customer-criterion-fa.png`, `condition-membership-group.png`, `feedback-select-all-confirmation.png`, `feedback-success-toast.png`, `feedback-filtered-selection-selected.png`, `feedback-filtered-selection-cancelled.png`, `feedback-blocking-error-modal.png`, `condition-numeric.png`, `condition-numeric-bounds.png`, `condition-offer-dynamic-nested.png`, `condition-excluded-customer.png`, `condition-en-ltr.png`, `condition-ru-ru.png`, `condition-mobile-390-rtl.png`, `layout-desktop-en-ltr.png`, plus header-filter closure screenshots in `owner-uat-02/header-filter-closure/evidence/`.

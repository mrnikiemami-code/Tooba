---
name: tooba-form-design
description: Form geometry, RTL and multilingual form rules for Tooba. Use whenever a task adds or changes a form, field, grid row, selector or dialog. Enforces shared controls and real right-to-left behaviour instead of a mirrored screenshot.
---

# Tooba Form Design

Ground every decision in real approved Tooba forms. Find the canonical implementation with Graphify and source search **before** choosing component names or APIs.

## Shared controls are mandatory

Use the existing approved controls: the central remote-searchable combobox, `AppDataGrid`, `AppGridSelectionDialog`, `AppMultiSelect`, the established modal/dialog, Toast and MessageBox, and the shared form fields.

Never create a second grid, selector, notification surface, form system, popup layout or globally overridden style. Never modify a global selection dialog to satisfy one feature without explicit owner approval for the shared surface.

## Geometry and alignment

- Matching fields in one row share deliberate grid sizing, height and label baseline.
- Numeric and percentage controls align visually with the comboboxes beside them.
- Currency suffix stays separate from the number.
- Grouped borders are clean and complete; no redundant nested boxes.
- No horizontal overflow at the approved viewport.
- Button positions and row heights stay stable across state changes.
- Opening an edit or selection modal must not change the underlying form width.

## RTL is behaviour, not a mirror

- Direction comes from the central locale provider, never a per-component override.
- Use logical CSS spacing and alignment, not hardcoded left/right.
- Label and value direction stay correct for the active language.
- Column and action ordering is consistent, including first/last navigation arrows.
- Keyboard traversal and scroll follow the active direction.
- Currencies and digits are never mixed within one value.
- Dates render through the central calendar with Persian separators and display digits.
- Canonical machine numbers remain untouched underneath the presentation layer.

## States

Loading, empty, error, disabled and validation states are defined with local i18n keys. Field errors render inline **without geometry flicker**. Transient success uses the canonical toast; blocking errors use the canonical MessageBox. Icon-only actions carry accessible labels and confirmations where required.

## Evidence a worker must return

- The approved reference route, commit and source components used.
- The changed geometry stated explicitly (row heights, label baseline, control widths).
- Every locale key added, with the actual language catalogs that received it.
- Anything not actually verified in a browser marked `UNVERIFIED`.

A static audit can detect probable design problems. It cannot establish real browser alignment. Never claim a screenshot PASS that was not produced. Where an owner has deferred browser design retesting, record it explicitly as `DEFERRED_BY_OWNER` instead of silently passing.

## Negative examples (do not do these)

- Flipping a screenshot to look RTL while the CSS still uses `margin-left`.
- Adding a hardcoded color, padding or radius to one field.
- Loading every record into a selector instead of using server search and scroll paging.
- Rebuilding an approved form's JSX because a rewrite felt cleaner.

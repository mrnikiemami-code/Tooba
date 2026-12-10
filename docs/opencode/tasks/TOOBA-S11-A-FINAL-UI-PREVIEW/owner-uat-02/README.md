# Shared grid selection dialog — owner UAT 02
Source correction only; runtime NOT_RUN. Baseline 3c402fa59c3c1d1665dc0f5f55ba1b3d38834d6a (includes architect UAT 01 and Claude single-scroll commit 24ce0d0a).

Owner reports: dialog shrinks in selected tab; customer picker cancel/confirm unresponsive; advanced filter appears behind picker; screenshot includes host-unreachable.

Source audit:
- contained Dialog had height fit-content and inline display:flex even while closed; this permits a closed dialog to paint/intercept input. Make contained height stable, limited by viewport, and hide explicitly when closed. Suppress controlled-close duplicate callback.
- Keep one scrolling grid region; fixed footer and tabs. Mount picker grid only when open, so hidden grids cannot fetch or create detached overlays.
- AppDataGrid sent AG Grid popups to document.body even inside a native modal. Bind popup parent to the actual owning dialog (no document-global first-open-dialog guess).
- AdvancedFilterDrawer attempted to portal to the first dialog[open]; this can be wrong in nested/modal trees and a non-native overlay is not independently modal. For a grid inside a native modal, use a nested native dialog with dedicated top layer; Escape closes only the filter, apply/close return to picker. Normal page grid keeps existing body drawer. No z-index escalation.
- Auto-height CSS is scoped to the explicitly opted-in grid rather than all descendants.
- host-unreachable is a distinct data/transport failure. No fake customers, no new API, no changes to Host or database; verify the existing customer read route and health in the local environment before claiming data access works.

Acceptance to execute on existing port 3000 (do not overwrite historical evidence):
1. Customer, offer, and existing production-style shared picker: measure dialog width/height for all, zero selected, one selected, selected tab, empty, error, loading. Same outer bounds within 1px for fixed viewport.
2. Test actual cancel/confirm clicks without force; verify parent selection and closed state. Check closed dialogs are not rendered/hit-testable; test repeated open/close.
3. Advanced filter: actual click, top layer visible over picker, actual field/operator/value interaction, Apply, Cancel/Close and Escape separately. Verify parent modal remains open; focus returns and grid remains interactive. Column header popup inside picker must also be clickable.
4. Test 1440 and 390 widths, FA RTL and EN LTR; one vertical scrollbar per active modal level, footer always reachable, background locked/restored.
5. Regress other shared picker usages, typecheck, focused tests, architecture guards, one build, real screenshots. Preserve all S11-A UAT 01 changes and prior evidence. Verify existing Host health and customer query response; no fake success, report a real blocker if service is unreachable.

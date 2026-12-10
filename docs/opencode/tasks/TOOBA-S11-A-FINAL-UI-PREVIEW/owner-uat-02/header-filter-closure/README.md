# Owner UAT 02 — final column-filter correction

Baseline: 18b8b7420a8e32206d4356db5c6fc36d2c093b88. Source correction only; runtime NOT_RUN.

The UAT evidence G03-03 shows an app-owned ColumnFilterPopover mounted on document.body behind its native selection dialog. The fix resolves the nearest owning open dialog from the actual header trigger and uses that portal target on desktop and mobile. Normal page grids retain their body portal. Desktop geometry is constrained to the owner/viewport, respecting RTL; Escape is consumed by the popup before native dialog cancellation. No global z-index or shared selection behavior changes.

Run the new verify-header-filter-closure.cjs once after fast-forward, typecheck, focused checks and a single build on existing :3000. It checks actual checkbox, Apply, Clear, Escape, close and stable dimensions at 1440/768/390, fa/en/ru. Preserve all earlier evidence. Also verify date/text/number header filters where available, ordinary non-modal grid filters, and selection/advanced-filter regression. No fake rows or force clicks. A failed prior server-selection.test.ts assertion remains documented separately; not modified in this scope. UAT-02 is not fully accepted until G03/G08 pass with actual evidence.

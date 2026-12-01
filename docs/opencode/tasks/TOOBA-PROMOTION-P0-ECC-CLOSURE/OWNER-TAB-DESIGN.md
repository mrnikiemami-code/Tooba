# Owner-approved tab-by-tab design — P0 campaign basics (2026-12-01)

Same goal: TOOBA-PROMOTION-P0-ECC-CLOSURE. This is a design decision receipt, not a new task, production implementation, or acceptance certificate. Owner accepted the removal of rule management from Basic, conditional owner presentation, and removal of coupon code from Basic. Proceed with review of Scope next; do not reopen approved Basic design without a concrete conflict.

## Basic — layout (reading order, RTL mirrored in English)
- Row 1: campaign name (wide, required), read-only status + version adjacent.
- Row 2: searchable currency selector; owner selector only in Marketplace admin (authorized platform/seller choices). When owner is hidden, the currency may use the available row width.
- Row 3: start and end date/time, matched widths. Persian/Jalali in fa, Gregorian in en, reuse the standard date picker and timezone handling; preserve canonical instant and avoid silently treating local input as UTC.
- Row 4: activation method (automatic / coupon). Coupon code itself is NOT in Basic; defer its exact destination/UX to Conditions review (proposed there).
- Last row: optional full-width description. Responsive single column, aligned labels, no clipping, no oversized blank space.
- No rule list, add/remove/duplicate/rename/select controls in Basic. Preserve rules and their IDs; manage rules with condition/reward context; exact presentation to be finalized in the later tabs. No rule capability deletion.

## Semantics
- SingleStore owner is derived from trusted store context, hidden. Marketplace seller owner is derived from authenticated seller context and not editable; Marketplace authorized admin can select platform or seller. Owner identifies authority/responsibility, not eligible seller scope or funding party. A seller owner must not gain authority over another seller's offers. Current PreviewBasic incorrectly maps owner edits to scope.sellerIds: separate these concerns; do not silently rewrite eligibility/exclusions. Production ownership authorization is backend-owned.
- Currency selection must reference the existing currency authority/table by stable identifier, with localized display name/code; no new table, arbitrary free-text codes, or fixed IRR UI. Preview may use explicitly labeled fixture choices only until real currency integration; no fabricated live linkage. Enforce matching currency for monetary amounts and simulation, no implicit FX.
- New campaign starts Draft v1. Incomplete draft may be saved; activation/publication only after all applicable tabs validate (including coupon where required), not merely Basic validation. Active version remains immutable and effective until a valid replacement is published; increment by exactly 1 for each successful publication of a changed active campaign, not on draft edits or failed/retried/no-op publication. Existing active revision retained. This is the target behavior; not a claim that runtime exists.
- Errors shown beside the relevant field or on the applicable tab; missing coupon/rule must not be shown as a Basic field error.

## Verification pending
Current code examined: preview-basic.tsx, design-preview-screen.tsx, preview-model-base.ts. Current fixed IRR, native datetime-local, owner-as-scope, rule list and coupon location need correction. Tab 1 implementation/build/Playwright have NOT been executed for this receipt. Preserve original 119 acceptance IDs, architecture guards, existing ports/Host/DB, two editions and current branch; no production runtime change in P0. Verify fa/en layout desktop/mobile and read-only, currency reference, ownership independence, date round-trip, draft/publication gates, and continuity of rules/coupon. Other tabs not approved by this receipt.

# Shared Condition Builder + Target Customers — design-preview evidence

Task: `TOOBA-PROMOTION-P0-ECC-CLOSURE`, scope Shared Condition Builder and Target Customers only. Design preview; no production Domain/Host/DB/port/branch/configuration change. Base `a26c641744a2125840e7661fb3cf61f1cbb1a29d`.

## Approved architecture decisions recorded here
- `campaign.targetCustomers` is the one campaign-level customer-targeting source: mode `all | selected`, an inclusion tree, and an exclusion tree. Customer targeting is not stored in rule conditions.
- Exclusions are evaluated first and always win. `selected` with no include conditions never matches all customers; it fails closed (`customer-target-requires-selection`). `all` is an explicit radio choice.
- Conditions keeps product eligibility, purchase history, first purchase and transactional facts. Customer-specific membership/group/organization fields are removed from the Conditions field picker. The old `کالاها و مشتریان` (product Scope) tab was removed from the preview workspace per owner instruction; product eligibility remains in Conditions and no production scope migration was performed.
- Reward targets remain independent; Target Customers does not change reward target selectors.
- The shared condition builder is an App-owned design-system component backed by React Query Builder. The shared selection dialog is built on the existing `AppDataGrid` and existing customer columns/API; no parallel grid was built. Category assignment code and behavior were not modified.

## React Query Builder installation
- `react-querybuilder@8.29.0`, license MIT, peer dependency `react >=18`; verified against React 19 / Next 15.1.6 with `npm run build` PASS.
- Package lock updated. No separate query engine, SQL, script or arbitrary evaluator was added.

## Implemented surfaces
- `AppConditionBuilder`: AND/OR/NOT, nested groups, typed field/operator selection, multi-value editors, custom customer editor, FA/EN labels, RTL/LTR, DS tokens, responsive stack.
- `AppGridSelectionDialog`: existing AppDataGrid, all/selected tabs, multiple checkbox selection, count, confirm/cancel, stable IDs, optional initial selection, de-duplicated selection across tab switches and page data updates.
- Target Customers tab: professional segmented header with two explicit panes.
  - `انتخاب مشتری`: all/selected radio, inclusion and exclusion builders with only membership level, customer group and direct customer selection. The old `مشتریان مشمول کمپین` heading/hint was removed. The direct-customer editor shows only a selected count and action, not removable chips or a "no customer selected" sentence.
  - `انتخاب شده ها`: an AppDataGrid table (Orders-style) in RTL/LTR derived from the direct-customer values in the campaign-level include tree. The preview root reserves a stable scrollbar gutter, so switching panes does not change the page width. Columns are `نام مشتری` (first, unpinned so RTL places it at the right), `کد مشتری`, `گروه مشتری`, `سطح عضویت`; widths are readable/resizable with no max-width clipping. No parallel grid and no removable tags. Advanced filter is enabled for all four columns.
  - Customer code is stable and display-safe (`C-######`); group and membership level use the preview sample profile and are explicitly labeled as preview sample data.
- `AppMultiSelect` is now a public Design System component with an in-popup search input, selected labels/count and stable string[] value, reusable outside promotions; condition value editors use it.
- Condition value editors are compact aligned multi-select combos; remove actions are red trash icons; nested groups use alternating info/warning side tint; the condition rule grid aligns field/operator/value controls at the same top line.
- Read-only summary shows the customer target mode and include/exclude counts without editable controls.
- Customer picker uses the existing authorized customer columns and `queryAdminCustomersGrid`; because the DEV Host POST `/v1/admin/customers/query` currently returns 500 `BadHttpRequestException`, the preview falls back to the existing authorized GET `/v1/admin/customers` plus the bounded client query adapter. This is labeled here as a preview fallback, not a production claim.

## Verification results
- `npm run typecheck`: PASS.
- Focused promotion model tests (includes new customer-target tests and selected-customer derivation): **66/66 PASS**.
- Category regression: `category-products-panel.test.ts` 9/9 PASS; `npm run test:category-tree` 78/78 PASS. Category panel source was not changed.
- `openspec validate promotion-composable-engine-p0 --strict`: valid.
- `npm run test:architecture`: 26 pre-existing actual / 0 expected; no new oversized-growth entry from this change (AppDataGrid pagination extracted to keep the shared file at its baseline; new files <800). No architecture guard was weakened.
- `npm run build` (Next): PASS.
- `customers-playwright.cjs`: **57/57 PASS**, FA/EN, desktop 1024 and mobile 390, no horizontal overflow; tested the removed heading/hint, professional segmented header, both Target Customers panes (`انتخاب مشتری` / `انتخاب شده ها`), RTL first column `نام مشتری`, `کد مشتری`/`گروه مشتری`/`سطح عضویت` values, advanced filter on the selected table, stable page width between panes, Orders-style selected-customer table, public multi-select search/filtering, no removable customer tags, no direct-editor empty sentence, AND/OR/NOT, nested group, colored group tint, red remove icon, aligned field/operator/value controls, multiple membership values, explicit exclusion, picker all/selected tabs, multi-selection retained across tab switches, count/confirm, read-only target summary, and Conditions source excluding customer fields. Evidence: `lanes/customers-playwright-result.json`.
- `basic-playwright.cjs`: **43/43 PASS** after the new customer tab, removal of the `کالاها و مشتریان` tab, and removal of Basic activation. Evidence: `lanes/basic-playwright-result.json`.

## Remaining blockers
- The authorized Host customer **server GridQuery** endpoint returns 500 in the current DEV Host; server-side search/filter/sort/pagination could not be proven through it. The preview uses the existing authorized GET adapter as fallback. No Host change was made (forbidden).
- Only 8 authorized customer rows are available, so real cross-page selection retention is not exercised in Playwright; retention across page data updates/tab switches is implemented and verified with the available rows.
- The current authorized customer payload has no group or membership-level fields; the selected table's group/tier values are deterministic preview sample enrichment and must be replaced by the owning backend contract before production.
- Production customer facts, backend ownership authorization, publication and audit persistence remain out of P0 design-preview scope.
- The full original 119-case matrix is not claimed by this lane; original acceptance files are preserved and other tabs were not redesigned.

## Preview
- URL: `http://127.0.0.1:3000/fa/admin/promotions/design-preview` (EN: `/en/...`).
- Served build restarted on port 3000; Host 5088 unchanged.




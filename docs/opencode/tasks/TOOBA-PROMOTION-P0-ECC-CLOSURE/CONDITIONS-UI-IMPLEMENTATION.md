# Conditions tab — React implementation plan and first structural increment

Baseline: `eafaf697960e774bc394a8a2153150de1fb4cb88`. Authority: COMPOSABLE-PROMOTION-ENGINE §12.1–12.12, OWNER-TAB-DESIGN and OpenSpec design. No new commercial decision; no Domain, DB, runtime, build or acceptance claim.

## Layout
- Single vertical reading order in both languages; title and Add rule at inline-start, count at inline-end. Independent cards with rule name, validation state and condition count. Selected card contains its own condition editor, never a detached shared editor. The selection does not change RuleId.
- Rule create/duplicate must be blocked if ANY rule has incomplete conditions. Saving a draft remains possible. Editing/removing an incomplete rule is permitted, except last rule or unresolved benefit references. No silent cascading deletion. Other tabs select a stable RuleId only; do not author rules. Coupon activation remains separate from predicates; exact coupon-code placement is still open, so preserve current placement pending owner decision.
- Shared tree editor: AND/OR groups; unary NOT applied to predicate or group; nested operator edits replace exactly the target node, not the root. Bounds 8 levels/256 nodes. Use logical alignment, compact controls, keyboard labels and mobile single-column layout; verify at 390/1024 and FA/EN. No hardcoded visual palette.
- Final condition editor will use a closed registry of 19 families. Legacy fixture predicates must not be silently dropped or reinterpreted; preserve and explicitly flag for reconciliation. Do not introduce a second evaluator.

## Field layout and component reuse (binding owner decisions)
| ID | Shared control | Additional fields and operator contract |
|---|---|---|
| 01 Offer | Direct / dynamic selector | Direct server-paged Offer grid, any/all/none. Dynamic same-Offer AND/OR/NOT over Product, Variant, Brand, Category, Seller, SalePrice with explicit currency, Market, Currency. No expansion into IDs. |
| 02 Variant | Direct / dynamic selector | Direct Variant references; dynamic product and attributes of the same variant; four selection operators. |
| 03 Brand | Reference selection | Four operators; one value for equals/not equals, one or more for membership. |
| 04 Category | Reference selection | Four operators; include descendants switch, no expansion. |
| 05 Seller | Reference selection | Four operators; authorized seller scope, not campaign ownership. |
| 06 Market | Reference selection | Four operators; existing markets only. |
| 07 Currency | Reference selection | Four operators; existing currency authority. |
| 08 First purchase | Purchase scope | Platform/store or one seller; SingleStore store only. No negative operator; use NOT group. |
| 09 Past order count | History numeric | Scope; all history / last N days / from-to; seven operators; nonnegative integer. |
| 10 Past purchase amount | History numeric | Same as 09; explicit comparison currency, nonnegative exact decimal; authoritative historic FX only in later runtime. |
| 11 Cart amount | Cart numeric | All cart or one seller; seven operators; amount and currency, before campaign and excluding shipping/tax. |
| 12 Cart line count | Cart numeric | Same scope; seven operators; integer. |
| 13 Cart total quantity | Cart numeric | Same scope; seven operators; compatible quantity units only. |
| 14 Cart weight | Cart numeric | Same scope; seven operators; weight unit. |
| 15 Shipping method | Scoped reference | All cart or one seller; four set operators with exact singleton equality and intersection/disjoint membership. |
| 16 Payment method | Reference selection | Store/platform only; four operators; authoritative Payment reference. |
| 17 Weekday | Small reference selection | Seven stable day IDs, four operators, local day ordering; no seller or date. |
| 18 Time range | Time-only input | Start/end clock time, overnight supported; no date/seller. |
| 19 Qualifying purchase quantity | Item selector + numeric | Product OR Variant, one or more stable refs, seven numeric operators; independent qualifying quantity; gifts excluded. |

Four operators: equals, not equals, includes any, excludes all. Seven numeric operators: equals, not equals, greater, greater-or-equal, less, less-or-equal, between. No UI invention of unresolved boundary or commercial execution semantics. Amounts must remain exact representations; do not use JS floating-point for new monetary design.

## Reference picker contract
Reuse actual Design System grid/search controls and owner APIs after contract audit. Initial/search page <=20, 300ms debounce, cancel/ignore stale responses, stable order and authorization. Hydrate selected names by stable reference via bounded batches; manage selection in paged grid with total count and summary, never thousands of chips or raw IDs. Distinguish loading/empty/error/retry. For large direct sets, bounded membership operations must be designed with the owner; do not fetch all rows or expand dynamic selections. Missing endpoint is a blocker, not a fabricated production adapter. Existing fixtures remain explicitly sample-only until migration. 1,000 sellers / 500,000 products is a target, not measured capacity.

## First increment — code review status
Implemented structural rule cards, authoring boundary, creation/duplication gates in controls and handlers, conservative referenced-rule deletion block, nested group replacement, NOT arity control and bounded add/wrap checks, stricter existing numeric validation. Current predicate editors and model still require replacement/reconciliation for the 19-family registry, complete operator semantics, scalable picker contracts, typed selector/purchase/history/cart/time controls, localized labels and fixture compatibility. The existing preview evaluator is not a runtime authority. Do not claim complete or send a final build/test handoff until these are implemented and independently audited against AQ-01..08. No tests/build/browser run in this increment. Existing 119 cases remain unchanged; add acceptance coverage for each condition, card/gate/tree, legacy data preservation, picker scale, authorization, edition and responsive/RTL behavior.

## Second increment — typed editor and reference picker

- New registry exposes exactly 19 owner condition types for new predicates, plus typed nested selector fields limited by Offer/Variant. It stores P0 UI-only metadata on the existing preview node and deep-clones it; legacy fixture predicates are preserved and require explicit conversion. Legacy simulator returns Unknown for a tree containing new authoring rather than interpreting it as old fields. No production runtime changes.
- Shared field editors: reference, selection operators, decimal string bounds, historical scope/window, currency, cart scope/weight, time-only range, product/variant qualifying quantity. The new nested selector uses typed fields and AND/OR/NOT, not expressions or catalog expansion.
- Existing Offer, Variant, Product, Seller, Pricing currency and Payment clients reused. The common picker uses Design System Dialog/Checkbox/Input/Button, bounded pages of 20, debounce and stale-response discard, selection count and paged selected items. It does NOT claim compliance with the final AppDataGrid requirement or large-set server-side membership and selected-name hydration yet. Cached labels are display-only. Product client conflates HTTP failure and empty result. Brand/category/market/shipping are explicitly sample-only pending correct owner paging contracts; Variant attribute selector unavailable pending typed axis/option adapter. Never fake a live result for them.
- Remaining: replace the legacy editor's old type list with a read-only legacy receipt + explicit conversion; consolidate dynamic and main tree renderer; full server-side selection management, hydration and picker contract review; real authenticated edition/context; exact shipping method identity and attribute references; complete read-only grouped condition details and central i18n. Scope-specific and unresolved runtime semantics remain gated. Review architecture file-size constraints, component tests, 19-condition matrix and browser evidence before handoff. No test/build/runtime performed. 

## Third increment — reference recovery and review (source only)
- Brand and category now read their existing Catalog-authorized search endpoints only after a nonempty query. They expose no server page/total contract; broad responses request a narrower search. This is not full server pagination or bounded network-payload proof.
- Attribute editor browses axes/options through Catalog's existing product variant editor endpoint, retains stable definition/option identifiers and a separate browse-product reference; it never invents a product predicate. This endpoint returns a product-local collection, not general paginated attribute search. Product picker uses existing published-product endpoint with opt-in strict error handling; previous callers unchanged.
- Shipping reads the canonical authorized one-level method catalog (stable methodCode), not Offer's eligibility endpoint: the latter returns empty without both responsibility and shippingTypeId. Actual seller-scope selected checkout facts and mapping to method identity remain runtime contract work; catalog read is not permission/economic eligibility evidence.
- Shared picker remains a bounded preview Dialog with Design System controls, page size 20 for actual paged endpoints and a selected-count view; it does not implement final canonical AppDataGrid bulk selection, server-side selected membership/hydration, full taxonomies paging or measured scale. Market stays explicitly sample-only: Pricing MarketCode supports normalized open codes, but no configured market-list reference was established in reviewed source. No false live market list.
- Improved operator cardinality, scope change clearing shipping references, dynamic attribute IDs, read-only grouped summary and preservation of legacy predicates. Existing preview-only language and edition switches remain fixtures and are not authority. Tests authored, NOT_RUN. AQ-01/03/05/06/07 remain partial until actual shared-control/locale/architecture review and build. AQ-02/04/08 source scope unchanged for backend; existing read paths remain owner-authorized, runtime checks not claimed.
- Build validation may proceed on this candidate to surface compile/render/contract issues, but no tab closure/architect ACCEPT or P1 authorization. Do not move to benefits. OpenCode bridge and Wake list_projects both returned internal errors; local environment preflight unavailable. 

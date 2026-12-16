# TOOBA-S11-A — Final Single-Campaign Correction — Closure

- Authoritative task: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-CORRECTION-SINGLE-CAMPAIGN.md`
- Repository: `mrnikiemami-code/Tooba` · Branch `opencode/iso-agents-002`
- Required architect commit: `dadd211d98d95c6f027f720834565e81663afa08` (HEAD after fast-forward; verified ancestor)
- Previous baseline: `b65c58a243ce4ccba17a1a254602f666cf45d49e`
- Frontend build: `3fmLTfXUL9PqurqgMOkYM` (official `npm run build` + `next start`)
- Browser evidence: `browser-evidence.json` — **16/16 checks pass, 0 console errors**, max payload array 20
- Preview: `http://127.0.0.1:3000/fa/admin/promotions/design-preview` · Host `http://localhost:5088` healthy
- Final status: **READY_FOR_OWNER_SINGLE_CAMPAIGN_RETEST** with one explicit, locked-component blocker below (`BLOCKED_SHARED_COMPONENT` — modal pagination visibility)

## 1. Restored single-campaign architecture

- RuleBar is no longer rendered anywhere; no rule name, active-rule selector, add/duplicate/delete, rule counter, or rule terminology remains in any of the eight tabs (browser scan of every tab found 0 forbidden controls and 0 rule-terminology matches). Remaining central copy that named a "rule" in visible validation/simulator strings was reworded to campaign wording (fa/en/ru).
- Internal single-rule adapter (`rules:[{id,name,condition,rewards,itemScope}]`, activeRuleId mirror) is preserved for resolver/simulator/persistence compatibility; new campaigns create exactly one internal entry and expose no creation route for additional rules. Duplicate still clones a whole campaign (new campaign/benefit ids, zeroed usage).
- Historical multi-rule drafts remain preserved and open read-only with the explicit legacy read-only notice (no merge, deletion, or scope widening).
- Empty-root condition policy gap reported: the existing accepted condition contract treats an empty condition group as incomplete at validation/execution; no fake condition is inserted and the empty Conditions tab renders with no premature errors (see policy gap below).

## 2. Conditions appearance and quantity editor

- Reused architect source: compact header, removed inline issue lists/badges/premature red errors. Browser: empty Conditions tab shows 0 alerts/visible error text (`SC02-conditions-empty-clean`), compact 168-char layout.
- Eligible-product quantity condition (`SC03-quantity-compact-3-products`): visible only for 1..20 distinct eligible products; one compact two-column table (product name + required quantity) with exactly 3 adjacent inputs for 3 products, localized digits (`۲,۳,۱`), no scalar amount field, no operator selector (minimum `>=` semantics fixed), no product picker, no visible red error/alert after opening.
- 22-product scope (`SC04-quantity-21-hidden-blocked-preserved`): add-option hidden, existing condition blocked with central message (not deleted/weakened), review blocks; switching back to the original 3-product direct scope restores rows and localized values `۲,۳,۱`. Items selection itself is never blocked by the condition threshold.
- FA/EN/RU and desktop/mobile Conditions screenshots captured (`SC11-conditions-*`, 6 checks pass, no overflow, correct RTL/LTR).

## 3. Selection beyond 20 (page size 20 is not a capacity cap)

- 1440×900 (`SC05-selection-beyond-20`) and 1366×768 (`SC10-select-beyond-20-1366x768`): selected 20 products on page 1, advanced to page 2, selected 2 more (count 22), returned to page 1 with all 20 page-1 selections intact, confirmed, and verified committed Items scope products = 22. Offer picker repeated with 20 page-1 + 2 page-2 selections and back-navigation intact (cancelled to preserve product scope). Max request array stayed 20 (≤200 delta bound); selection queue stability/flicker behavior unchanged from UAT-03.
- **`BLOCKED_SHARED_COMPONENT` — pager visibility without scrolling**: the shared `AppGridSelectionDialog` renders `<AppDataGrid {...allGrid} autoHeight ...>` inside its `min-h-0 flex-1 overflow-auto` body, so `AppGridPaginationFooter` sits after the 20 auto-height rows inside the scroll content. Measured in Chromium: at 1440×900 the pager buttons' top is ~1516px (viewport 900, `inViewport=false`); at 1366×768 top ~1466px (viewport 768, `inViewport=false`). Pager works via inner scroll/Playwright action and selection beyond 20 commits correctly. Root cause is in the locked shared modal/grid layout (`browser-evidence.json → pagerVisibility`, screenshots `selection-22-page1-fa-1440.png` / `-1366.png`); per the owner lock those components were not modified (zero diff, `locked-components-diff.txt`). No duplicate pager or CSS override was introduced.

## 4. Preserved accepted functionality

- Percentage, fixed amount (once / per-unit / repeating complete combination with 50-product cap), special-price 60-target cap, pagination, group pricing, localized monetary inputs, stable dialog, gifts/funding architecture remain in place; `SC09-preserved-benefits` confirms fixed + set-price rewards coexist on the single rule. Previous UAT-01/02/03 evidence remains untouched.
- 194 focused tests (up from 192) + 114 shared-grid/condition tests + 10 i18n parity tests pass.

## 5. Two outstanding financial/validation corrections

**Complete-combination allocation** (`preview-model-rewards.ts`, tests in `preview-fixed-combination.test.ts`):
- Repetitions still `min_i floor(purchased_i / required_i)`, capped by authored repeat cap.
- Consumed units are now computed deterministically (`required_i × repetitions`, consumed line-by-line in cart order) and the fixed amount is capped by **consumed eligible subtotal** and allocated only across lines with consumed units via exact `previewAllocate` (extras receive zero discount). Example: 2/3/1 requirements with 6/7/4 purchased consumes 4/6/2 units; prices 100/1000/10 yield benefit 6,420 (not the full eligible subtotal); high-extra-subtotal and repeat-cap tests assert extras are never discounted.
- Eligible lines spanning multiple sellers fail closed (0, evidence `unsupported-mixed-seller`); non-integer quantities fail closed (`unsupported-mixed-unit`); no settlement or mixed-unit policy is invented. Excluded/ineligible lines never enter consumed allocation.

**Invalid monetary input blocking** (`MoneyInput` controlled invalid text + workspace/limits wiring):
- `MoneyInput` now supports controlled `invalidText` so malformed text survives pagination/tab unmount and keeps fields visibly invalid without overwriting the stored canonical amount.
- Fixed amount (`SC06`): valid `1200000` renders `۱٬۲۰۰٬۰۰۰`; pasted malformed `12,34` stays visibly invalid (`aria-invalid=true`); Save is blocked with central money-invalid message and no benefit is saved; repair + Save succeeds.
- Special price (`SC07`, 48 real Offers → 3 pages): invalid group price disables group-apply; malformed off-page row value persists across page navigation (`12,34` still present after returning), blocks Save with central message, cancel confirms no stale benefit was persisted; normal valid group pricing/save resumes (row count 1 → 2).
- Limits (`SC08`): invalid individual-cap input blocks review with central money-invalid message even after tab unmount; repairing the field clears the blocker and review resumes.
- Shipping, cashback and tier fixed-component money inputs propagate the same invalid state into benefit save validation.

## Test / build / lock status

| Item | Result | Evidence |
|---|---|---|
| `tsc --noEmit` | clean | `typecheck.log` |
| Focused promotion + i18n tests | **194 passed / 0 failed** | `focused-tests.log` |
| Shared grid/data-grid/condition tests | **114 passed / 0 failed** | `shared-grid-tests.log` |
| Promotion i18n parity | **10 passed / 0 failed** | `promotion-i18n.log` |
| Official `npm run build` | success `3fmLTfXUL9PqurqgMOkYM` | `frontend-build.log` |
| Host / Next health | `ok` / 200 | `health-host-5088.json`, `health-next-3000.json` |
| Locked shared selection components diff vs `b65c58a24` | **0 lines** (AppGridSelectionDialog, AppDataGrid, overlays/core, features/admin-promotions selection APIs) | `locked-components-diff.txt` |

## Remaining limitations / reported gaps

- **BLOCKED_SHARED_COMPONENT** — shared modal pager requires inner scroll to become visible; not changed per owner lock.
- Empty root condition semantics remain "incomplete" under the existing accepted condition contract; no fake condition inserted (policy gap reported, not silently changed).
- 500K live scale, seller participation pagination, authoritative bundle catalog, durable campaign persistence and production checkout/settlement remain outside this preview task; preview-only bundle behavior stays labelled and fail-closed.

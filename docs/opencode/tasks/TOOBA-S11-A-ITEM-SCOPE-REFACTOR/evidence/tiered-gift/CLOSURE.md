# TOOBA S11-A — Tiered Benefit & Gift Offer — Closure

- Authoritative task: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-TIERED-AND-GIFT-DESIGN.md`
- Required architect SHA: `09071bf7519d0aae1540a78206f4957aac72cfad` (fast-forwarded; verified ancestor)
- Branch: `opencode/iso-agents-002`
- Frontend build: `hzGKBc0lHZDYt8ZOEVgGs` (official fast build + refreshed Next `:3000`; Host `:5088` healthy)
- Browser evidence: `browser-evidence.json` — **18/18 checks pass, 0 console errors**
- Status: **READY_FOR_OWNER_TIERED_UAT** with explicit **`BLOCKED_GIFT_OFFER_CONTRACT`** (separated below)

## GOAL 1 — Compact tier editor (actual browser, T01/T04)

- Existing benefit dialog only; no rule management (single-campaign preserved).
- Top compact row: two direct radio groups `مبنای پله [تعداد خرید | مبلغ خرید]` and `نحوه محاسبه [پله نهایی | تجمیعی]`; defaults for new draft quantity + final; existing mode/basis retained when editing; no dropdown/select anywhere in the tier editor (`T01-top-controls-summary-table-clean`: 2+2 radios, 0 selects, 0 checkboxes/repeat/add-component controls).
- One full-width summary table with columns `پله | بازه خرید | مزایا | عملیات`; one compact row per tier; concise localized summary (`5٪ تخفیف · 100000`); blank draft shows dash; newly added tier opens immediately; **ten tiers with exactly one expanded editor** verified (`T01-ten-tiers-one-expanded-editor`).
- Active editor expands directly below its summary row: heading `ویرایش پله N`, compact two-column From/To row, percentage and fixed amount side by side (optional; empty absent), gifts section below. Cancel restores prior tier state (`T01-cancel-restores-tier`); edit commits and updates summary (`T01-edit-commits-summary`); delete uses central confirmation and the next added tier gets a fresh stable id (`T01-delete-and-add-stable-id`).
- No Include Upper checkbox, no global repeat controls, no per-component type dropdown, no sample Offer dropdown in new authoring. Legacy tier rewards (no `tierVersion: 2`) render a read-only legacy panel preserving their shape with an explicit repair-confirmation action; non-convertible legacy (repeat, open bounds, gift-choice, multiple same-kind) is preserved read-only with explicit blocked explanation; explicit conversion maps `[from,to)` to inclusive `from..to-1` and never silently reinterprets.
- Validation (T04): inclusive overlap (`10..20` vs `20..30`) blocks finish; invalid/reversed/zero/missing bounds blocked; missing/invalid benefits blocked; invalid money input on a previously valid fixed value stays visibly invalid and blocks finish; repair resumes; a collapsed/incomplete tier blocks benefit save/review with central message; basis switch shows central confirmation, cancel preserves basis+tiers, confirm resets to one empty tier of the chosen basis (no example values).
- Localized/registry money and numerics: fixed amounts and amount-mode bounds/gift-free money editors use the central `MoneyInput` with trusted campaign precision; quantity/percentage/gift-qty use localized digits through the central culture registry; currency suffix follows the previous UAT-03 suffix layout fix (architect commit `ed4c2f5b6`).
- Locales/responsive: FA/EN/RU 1440 and 390 screenshots with correct dir and no horizontal overflow (`T01-locale-*` 6/6 checks).

## GOAL 2 — Correct calculation (versioned new semantics; model/engine tests)

New tier rewards carry `design.tierVersion = 2`; legacy tier rewards without that marker continue through the unchanged historical evaluator. Central helper `preview-tier-v2.ts` owns validation, bounds/overlap, summaries (via helper fields in UI), evaluator, repair conversion and gift provenance. `previewRewardUsesItemScope` treats v2 amount-based tiers as item-bearing so both quantity and purchase-amount bases use **only eligible paid Items-scope lines**.

- **Final mode**: only the unique tier containing the inclusive value applies; its percentage applies to the whole eligible subtotal; fixed amount and gifts apply once; no match (gap/beyond last) → zero.
- **Cumulative mode**: every tier with `eligibleValue >= inclusive from` is reached; percentage applies only to its covered portion (quantity: `min(q,to)-from+1` units via exact deterministic weighted-minor formula; amount: inclusive quantum `min(value,to)-from+1` spend); fixed amount and gifts accrue once per reached tier; total cash capped by eligible subtotal; gaps and above-last keep earlier reached benefits (architect convention disclosed).
- Mandatory example verified at full preview engine level (`previewSimulate`, T02 model/engine tests in `preview-tier-v2.test.ts`):
  - 25 units × 100,000 IRR; tiers 1–10 / 11–20 / 21–30.
  - Final: **800,000 IRR**, gifts `[Toothbrush ×1]`.
  - Cumulative: **850,000 IRR**, gifts `[Shampoo ×1, Soap ×2, Toothbrush ×1]`.
  - Transitions 10/11/20/21/30/31, zero, singleton `[2,2]`, gap (1–5, 8–10) with cumulative keeping tier 1, eligible-only subtotal ignoring unrelated lines, amount basis inclusive quanta, cash capped at eligible subtotal, exact funding reconciliation (platform 100% of cash only; affinity to gift valuation never mixed into cash discount).
- Validation: complete bounds, positive whole/allowed safe ints, reversal/zero/overlap rejection, at most one percentage and one fixed per tier, positive benefits, duplicate gift Offer rejection, repeat/open-bound rejection, gift authorization/pending gate.
- Legacy compatibility: historical tier evaluator/validation tests remain green; explicit repair conversion tested; participation material fingerprint includes tier gifts/quantities/mode and scope fingerprints (`TIER-V2 tier gifts/quantities and mode participate in the material participation fingerprint`).

## GOAL 3 — Gift Offer selection — **`BLOCKED_GIFT_OFFER_CONTRACT`**

**Blocker evidence (audited at baseline):**
- Backend Offer/Catalog contracts contain no gift capability (`sale-only / sale+gift / gift-only`) or authorized gift-offer read endpoint (`src/backend/Modules/Offer/Tooba.Offer.Contracts/Ports`, `Catalog/Tooba.Catalog.Contracts/Ports`).
- Database schema `offer.offers` has no capability/gift columns (columns enumerated: offer_id, catalog_variant_id, seller_party_id, seller_sku, status, channel, timestamps, return policy, min/max order qty, fulfillment fields, fingerprint, shipping mode).
- `condition-reference-api.ts` reference kinds are `seller|brand|category|product|variant|market|offer`; the offer reference is an unfiltered sale list, not a gift-capable authorized supply contract.
- ADR `PROMO-GIFT-OFFER-VALUATION-001` additionally requires trusted supplier authorization/agreement and Funding-owned approved gift valuation authority/amount; those endpoints/contracts are not present.

**Implemented reusable boundary instead of fabrication:**
- New promotion-local `preview-gift-offer-adapter.ts`: single adapter contract (`readPage`, `resolveSelected`, `validateSelection`, contract metadata/audit) returning explicit `{status:"pending", rows:[], total:0, code:"BLOCKED_GIFT_OFFER_CONTRACT"}`; no sale Offer is admitted as gift; no sample fixture is saved as a valid gift or awarded.
- Tier editor gift section: `BLOCKED_GIFT_OFFER_CONTRACT` note; `افزودن هدیه` opens the **existing central `AppGridSelectionDialog`** (`tier-gift-picker`) with product/variant/seller/gift-capability columns, search and paging controls, and an explicit pending empty state (0 fabricated rows); selected gift rows (only from explicit legacy/pending data) show product/variant/seller/quantity/remove and are blocked by validation until an authorized contract exists.
- Existing callers audited and documented in adapter metadata: gift-product legacy fixture dropdown, gift-bundle preview bundle fixture, gift-choice legacy options, buy-N gift-line flows — all intentionally unchanged pending the authoritative capability/valuation contract; no fake bundle/gift identity introduced.
- Gift valuation remains in Funding per ADR; no gift valuation is included in cash discount; missing authorization/valuation fails closed with pending/blocked state.

## Acceptance summary (T01–T05)

| Item | Result | Evidence |
|---|---|---|
| T01 compact tier UI, 10 tiers, one editor, add/edit/delete/cancel, stable IDs, RTL/LTR, locales | PASS (browser) | `browser-evidence.json` T01-* (12 checks); screenshots `tier-*-fa-1440.png`, `tier-editor-{fa,en,ru}-{1440,390}.png` |
| T02 calculation modes, boundaries, examples, caps, funding, legacy | PASS (model/engine actual preview evaluator; gift awards labelled pending unless synthetic authorized fixture flag) | `preview-tier-v2.test.ts` 6/6 pass; mandatory 800k/850k, 10/11/20/21/30/31, gap, zero, singleton, eligible-only, amount basis, cap, legacy/repair, fingerprint |
| T03 gift picker central modal, search/paging/supplier/capability filters, authorized selection | **BLOCKED_GIFT_OFFER_CONTRACT** for real authorized selection; pending/empty central-modal state verified actual browser; model validation/authorized-fixture evaluation verified | `T03-gift-picker-central-pending-no-fabrication`; adapter audit + blocker evidence above |
| T04 validation, invalid money offscreen, bounds/overlap, basis-switch cancel/reset, preserve legacy/invalidation | PASS | `T04-*` browser checks; `preview-tier-v2.test.ts` validation/fingerprint tests |
| T05 typecheck, regressions, i18n, official build, preview refresh, health, push | PASS | see below |

## Test / build / lock

- `tsc --noEmit`: clean
- Focused promotion+i18n tests: **202 passed / 0 failed** (was 196 before new tier-v2 tests; previous accepted suites retained)
- Shared grid/condition tests: **114 passed / 0 failed**
- Promotion i18n parity: **10 passed / 0 failed**
- Official `npm run build`: success, build `hzGKBc0lHZDYt8ZOEVgGs`; Next `:3000` 200, Host `:5088` `{"status":"ok"}`
- Shared selection components unchanged in this task (zero diff vs baseline `09071bf7519d0aae1540a78206f4957aac72cfad` for design-system/app-grid-selection, app-data-grid, overlays/core; only promotion-local files + central messages/test changed; `money-input.tsx` untouched in this task).

## Remaining limitations / blockers

- **BLOCKED_GIFT_OFFER_CONTRACT** (above): real authorized gift-capable Offer catalog, supplier agreement and approved gift valuation contract are missing; tier gift selection is an explicit pending adapter boundary, never a fabricated award.
- Production unit-allocation policy for mixed-price quantity cumulative tiers remains preview weighted-minor approximation (deterministic exact minor allocation); unsupported mixed-unit/mixed-supplier gift supply fails closed.
- 500K live scale, seller pagination, durable campaign persistence and production checkout/settlement remain out of scope and not claimed complete.

Residual compile fix: the architect source drop had a missing comma in the Russian `fixedCombinationSelectItems` message; corrected so TypeScript compiles.

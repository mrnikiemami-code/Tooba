# Owner funding partner registry / seller consent — acceptance record

Task: `OWNER-FUNDING-PARTNER-REGISTRY-SELLER-CONSENT-FINAL`
Authority: owner UAT decision 2026-12-19
Branch / worktree: `opencode/iso-agents-002` @ `:3000` (frontend), `:5088` (Host untouched)
Final candidate build id: `GvZfqnK03FwlhKtxGI9fS`

This record covers only a **design-preview correction plus grounded contract/operational plans**. It does not claim real partner or seller activation and does not claim production green. No Limits tab was entered or modified.

## Scope actually changed (preview + central copy only)
- `src/frontend/app/admin/promotions/design-preview/*` — funding model, partner resolution, participation model, simulator.
- `src/frontend/lib/i18n/promotion-preview-messages-{fa,en,ru}.ts`, `promotion-simulator-messages.ts` — central dictionaries.
- No `src/backend` change. No `design-system` change. No shared `AppGridSelectionDialog` / `MoneyInput` / `MessageBox` / `Card` primitive / global CSS / pager modification. No Limits change.

## Requirement closure

### R1 — Partner master data (selection of registered active identity; no per-campaign approval)
- Preview partner selection now resolves from `PREVIEW_PARTNER_REFERENCES` = `PREVIEW_PARTNERS`, filtering on `active`. The former fake per-campaign agreement/expiry/pending cycle (`funding-agreement-required`) is gone for new authoring; an inactive registered sample is reported as inactive (`funding-partner-inactive` → "این شریک تجاری فعال نیست.") and is not offered in the picker; an unknown id is rejected fail-closed.
- Duplicate identity rejected even at zero share; distinct partner rows remain repeatable; platform/seller at most one role each.
- Exact 0–100 with ≤2 decimals, sum exactly 10000 BPS, no auto-normalize.
- `settlementSupportsMultiplePartners` remains **false** (never blanket-true); partner multiple settlement still fails closed in preview.
- Legacy v1/v2 draft data remains readable/authorization intact.
- Real master contract: recorded as **not delivered** — see "State 2" below.

### R2 — Compact final business form (no developer narrative)
- Sections "تأمین مالی کمپین", "تأمین مالی مزایا" (only with meaningful eligible benefit), "تأیید مشارکت فروشندگان" (only when applicable); no empty decorative blocks.
- Compact "روش تأمین مالی" selector (پلتفرم / فروشنده / شریک تجاری / تأمین مشترک); single fixed payer = 100%.
- Shared table columns "تأمین‌کننده | نام | سهم (%) | عملیات"; repeated compact "افزودن شریک".
- One total line "جمع سهم‌ها: ۱۰۰٪"; wrong total is one clear message; row errors are precise, not a misleading aggregate red.
- Technical/badge/banner jargon removed from the normal business form. Existing visual system retained; full width; FA/EN/RU localized; FA 390 no overflow.

### R3 — Stage-aware seller participation
- Stage 1 draft (scope not configured): single sentence "ابتدا کالاهای مشمول کمپین را مشخص کنید." + optional Items navigation. No fake 0/0/0 dashboard, table or filters.
- Stage 2 ready: "فروشندگان مشمول: [count]" from authoritative total; optional read-only paged seller list (no raw UUID, no response controls); "مهلت پاسخ فروشندگان" jalali deadline; consent sentence "کمپین فقط برای فروشندگانی اجرا می‌شود که مشارکت را تأیید کنند."
- Stage 3 review/send: ONE simulated authorized action in the preview scenario state; no real dispatch, no scheduler/notification claim; deadline required before send, no unsolicited red on untouched draft.
- Stage 4 monitoring: useful totals + paged "فروشنده | سهم فروشنده | وضعیت"; "بدون پاسخ" after cutoff; "نیازمند تأیید مجدد" only when nonzero; no admin answer-on-behalf; 0 accepted blocks activation with one explicit message.
- Simulator owns the explicit sample seller-response control ("شبیه‌سازی پاسخ فروشنده").

### R4 — Actual simulated money per named partner
- The canonical model (`previewSimulate` → `previewSimulatedFundingByParty`) is connected to the simulator.
- Exact per-party vector proven at model level: 1,000,000 IRR at 30/20/20/15/15 → 300,000 / 200,000 / 200,000 / 150,000 / 150,000 (test "FUNDING R4: 1,000,000 IRR splits into exact per-party simulated money"), plus odd-total reconciliation.
- **Honesty correction:** when nothing is genuinely fired (editable preview drafts are always drafts → `not-active`), the card no longer prints a vacuous "reconciled over zero". It shows an explicit `sim-money-unavailable` state; when settled it renders per-party localized name + percentage + actual amount. Zero/unvalued is distinct; no real settlement.
- Loyalty-points / non-monetary outcomes remain fail-closed.

### R5 — Gates (run on the integrated candidate)
| Gate | Result |
| --- | --- |
| Focused funding model suite (`preview-funding-model.test.ts`) | 24/24 pass |
| Item-scope / participation model (`preview-model-item-scope.test.ts`) | 19/19 pass |
| i18n suite (`npm run test:i18n`) | 30/30 pass |
| `tsc --noEmit` | clean (exit 0) |
| Frontend `test:architecture` | 3 known reds; **no increase**: FE-FOLDER-001=23, FE-FOLDER-002=9, FE-SIZE=15 (identical to baseline; the 4 OVERSIZED_GROWTH files are all outside this change) |
| Host `ArchitectureBoundaryTests` | **NOT rerun** — preview-only change, zero `src/backend` edits; unchanged-input receipt applies (no new backend rebuild per plan) |
| Official final Fast Build (`next build`) | success, BUILD_ID `GvZfqnK03FwlhKtxGI9fS` |
| Browser walkthrough (real Chromium, FA/EN/RU, 1440/1280/390) | 38/38 pass, 0 fail, 0 console errors |

## The three distinct states (R5)
1. **Design-preview correction — DELIVERED (gated).** The funding/participation/simulator UX above is implemented and proven by the walkthrough on candidate `GvZfqnK03FwlhKtxGI9fS`.
2. **Real partner master / settlement contract — NOT delivered (planned only).** There is no authoritative commercial-partner capability/reference/edit flow today: `PartyCapabilityCodes.cs` enumerates only `Seller`, `Agency`, `CorporateBuyer` (no `Partner`); the owning module for a partner master and its settlement/valuation contract has not been built. Preview uses explicitly isolated registered active sample partners, not real Party data. Concrete implementation plan (typed public contract under the owning Party/Settlement/Promotion module, CQRS, authorized bounded paged search, exact-ID resolution, activate/deactivate, locale display, permission + audit, historical reference preservation) is recorded and requires separate architect authorization before any new DB/runtime writes. Not fabricated, not claimed delivered.
3. **Real seller directory / participation operational coverage — BLOCKED (separate).** DEV has 10 parties, 0 Seller-capability; seller `totalCount=0`. The preview seller flow is proven against isolated sample data only. Real end-to-end seller search/select/reopen/rapid A→B/zero/error coverage is **BLOCKED** pending legitimate DEV seller provisioning via the existing official admin/onboarding API under separate authorization (no direct SQL/migration, no production write, no unauthorized seed, no new DB). Reported as BLOCKED, not as "no defect proven".

## Constraints honored
- No Limits redesign / no entry into Limits.
- Current branch/worktree `:3000`/`:5088`; no new branch/worktree/port/DB/migration/Docker rebuild; no production writes.
- No auto-dispatch.
- Previously accepted tabs/components preserved; only verified shared seller-reference correctness and scoped simulator money rendering touched beyond funding.
- No shared `AppGridSelectionDialog`/`MoneyInput`/`MessageBox`/`Card`/global CSS/pager edits.
- No blanket `true` for `settlementSupportsMultiplePartners`.
- No raw logs/PNGs committed to git; curated evidence only.
- No claim of real partner/seller activation or production green.

## Owner UAT path (`:3000`)
`/{fa|en|ru}/admin/promotions/design-preview` → tab "مشارکت و تأمین مالی".
Authored states the walkthrough drives: Stage-1 scope-missing, Stage-2 ready + seller list, Stage-4 monitoring, five-funder funding (platform 30 / seller 20 / alpha 20 / gamma 20 → rebalanced 15/15), and the simulator live split + money state.

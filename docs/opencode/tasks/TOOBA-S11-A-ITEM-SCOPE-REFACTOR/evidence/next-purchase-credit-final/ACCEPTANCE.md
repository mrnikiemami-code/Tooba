# TOOBA — Next Purchase Credit Final Acceptance

## Identity
- Repository: `mrnikiemami-code/Tooba`
- Branch: `opencode/iso-agents-002`
- Baseline / architect SHA: `4cf4087f3b278401b0f752dc0d16bbbbd6d2288b`
- Final source SHA: `4b041a7bbf3d2ec8f04cb1a8afee3b228992bcee`
- Specification: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-NEXT-PURCHASE-CREDIT.md`
- Final status: `READY_FOR_OWNER_NEXT_PURCHASE_CREDIT_UAT` (design-preview authoring and model only; see contract blockers below)
- Saved design-draft persistence only. No publish, issuance, checkout readiness, or real redemption claim.

## Build and runtime evidence
- Typecheck: exit 0 (`typecheck.log`)
- Focused credit financial model tests: 7/7 pass (`focused-credit-tests.log`)
- All design-preview tests: 188/188 pass (`all-design-preview-tests.log`)
- Preview i18n/parity suite: pass (`i18n-parity.log`)
- Final official Fast Build: exit 0, Build ID `yeUUs7MSyFHH1OaT1nye-` (`build.log`)
- Next server refreshed on existing port 3000 (PID 19444, `http://localhost:3000/fa/admin/promotions/design-preview` HTTP 200)
- Host backend preserved on existing port 5088 (`/health` -> `{"status":"ok"}`, PID 31420)
- `runtime-health.json`, `next-3000.log`, `next-3000.err.log`

## Financial model evidence (automated, not browser)
File: `src/frontend/app/admin/promotions/design-preview/preview-model-credit-financial.test.ts`
- Mandatory example: eligible merchandise 10,000,000 + ineligible 4,000,000 + shipping 300,000; direct discount 2,000,000 -> net eligible basis 8,000,000; 10% credit = 800,000; optional cap 500,000 -> 500,000; order payable 12,300,000 unchanged; direct line discounts `[2,000,000, 0]`; funding reconciles exactly to awarded credit; simulation consistency true.
- Fixed 9,000,000 credit capped to net eligible 8,000,000 (`credit-capped-to-net`); zero eligible net -> credit rejected `no-benefit` with `credit-zero-net`, payable unchanged.
- Order independence across campaign/reward ordering and priority; stacking of multiple credit campaigns sums awarded credit and respects budget (`budget-partial`).
- No payable leakage: credit allocations tracked separately; payable benefits/lines identical with and without credit. Historical nonpayable allocation leak corrected: scoped nonpayable credit/gift allocations (including legacy v1 repeated gift-card reward) no longer enter payable `lineDiscounts`; legacy data and gross summary terms remain preserved.
- Fail-closed: missing `finalLineDiscountsMinor` -> benefit 0 `credit-awaiting-net-basis`; invalid policies (rate 0/negative/>100%/excess precision, zero/negative/fractional amount, zero/negative/fractional cap, cap in amount mode, invalid/missing expiry, non-wallet destination, repeat enabled) -> benefit 0 `credit-policy-invalid`; ambiguous best-of / group-exclusive candidate with direct+credit -> both rejected `conflict-fail-closed` (`best-of:credit-net-basis`, `${groupKey}:credit-net-basis`).
- Material terms fingerprint changes across rate/cap/expiry/mode variants; simulation does not mutate campaign input.
- New benefit draft defaults: percentage, rate 0 invalid, wallet destination, `creditVersion: 2`, cap null (unlimited), expiry 30 days; validation clean for valid v2, flags cap 0, cap in amount mode, legacy gift-card destination; empty expiry null valid.

## Actual browser evidence (real Chromium)
Script: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/verify-next-purchase-credit.cjs`
Result: 65/65 checks pass, 0 console/page errors (`browser-checks.json`, `browser-run.log`, 18 screenshots in `screenshots/`).
- FA desktop 1440:
  - Initial inventory: 2 segmented radiogroups, 0 selects, percentage + 30 days preselected, optional cap input present, amount/days absent, separate `%` and currency suffix spans, single policy note, no repeat control, no status/destination dropdown, no extra catalog cards.
  - Invalid rejection (save blocked and review blocked): initial zero rate, raw malformed rate `abc` (raw retained, aria-invalid), rate >100%, rate 0, negative, excess precision, rate 101, cap zero, cap negative/malformed/excess precision, custom days empty/zero/fraction/negative/malformed; empty cap treated as unlimited valid.
  - Mode switching: amount <-> percentage preserves rate/cap/custom days, clears irrelevant errors, no stale amount saved.
  - Valid save/reopen: 10% + cap 500,000 + custom 45 days summary `10% · حداکثر ۵۰۰٬۰۰۰ ریال · ۴۵ روز`; switch to unlimited summary `بدون انقضا`; fixed 2,000,000 default 30 days summary `۲٬۰۰۰٬۰۰۰ ریال · ۳۰ روز`; reopen editor values localized and persisted; cancel does not mutate rows.
  - Legacy P32 fixture: read-only summary preserved (200,000, no v2 form/selects), explicit confirmation dialog, cancel keeps legacy value and no v2 fields, confirm converts to fixed 200,000 + 30 days editor view (state bug found during acceptance and fixed; editor cancel leaves persisted legacy row unchanged with no silent conversion).
- EN desktop 1440: localized title/legends/labels/policy, percentage 12.5 + cap 500,000 + custom 45 days summary `Future purchase credit · 12.5% · Max 500,000 · 45 days`, reopen localized, fixed 2,000,000 default `30 days`, separate currency suffix.
- RU desktop 1440: localized title/legends/labels/policy, localized decimal typing `12,5`, unlimited summary `12,5% · Без срока`, reopen localized, fixed 200,000 custom 15 days summary `15 дн.`.
- FA mobile 390: no horizontal overflow in default, custom-days and saved-row states; fields/suffix/radiogroups within viewport; save/reopen values 10% + 7 days.
- Previous benefit regressions: percentage save, fixed save, shipping editor 2 groups/0 selects/percentage save, gift and tier editors open/cancel cleanly.
- Screenshots cover FA default/review-blocked/saved/reopen/fixed/legacy read-only/legacy confirm/legacy repaired/row unchanged, EN saved/two benefits, RU saved/two benefits, mobile editor/reopen, regression benefits.

## Lifecycle and real contract blockers (separate from design-preview acceptance)
- `BLOCKED_CREDIT_LIFECYCLE_CONTRACT`: No authoritative order payment, delivery, partial-delivery/return-window completion, cancellation/return recalculation, Wallet posting/reversal/idempotency, Returns or Settlement integration contracts exist in this repository/preview. Lifecycle behavior (pending after successful payment, release only after authoritative delivery and completed return window, expiry from release, cancellation/return reversal and spent-credit reconciliation) is therefore not executable or claimed here. Preview code performs no network, storage, or business writes (boundary test). Design authoring may save a draft only; real issuance/review execution remains blocked pending approved contracts and policy.
- `BLOCKED_CREDIT_REDEMPTION_SCOPE_CONTRACT`: No authoritative Wallet/Funding redemption-scope contract exists. No default all-marketplace redemption and no cash withdrawal are assumed or implemented; redemption scope is not a UI selector. Real redemption and cross-seller fund clearing remain blocked.
- Preview facts limitation: the preview cart/model has no tax field and no paid-vs-gift line flags; tax exclusion is structural (no tax exists in the preview model), gifts are reward outcomes rather than cart lines, and ineligible goods are excluded via scope lines. Tax and paid-vs-gift status cannot be inferred from available preview facts; no tax/wallet/settlement contract is invented and no checkout/settlement readiness is claimed.
- Release duration policy (30 days default preview convention, explicit no-expiry or positive custom whole days, expiry measured from release) is proposed for owner acceptance; no real return-window duration, seller entitlement, or real expiration timestamps are fabricated.

## Constraints preserved
- No new branch, worktree, port, database, migration, or Docker rebuild.
- Host :5088 untouched and healthy; existing Next :3000 restarted with final production build.
- No shared component, modal, grid, pager, global style, or unrelated redesign changes.
- Previously accepted evidence and pre-existing dirty log files/untracked work preserved untouched.
- Acceptance found one repair-confirmation local state mismatch (expiry view stayed custom instead of 30 days); fixed in `preview-benefit-fields.tsx`, re-ran typecheck/focused/all tests/i18n, final official Fast Build, Next refresh and full browser suite.

## Owner decision
Stop here for owner acceptance: `READY_FOR_OWNER_NEXT_PURCHASE_CREDIT_UAT`.

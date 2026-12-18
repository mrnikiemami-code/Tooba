# TOOBA — Final Loyalty Points Benefit Acceptance

## Identity
- Repository: `mrnikiemami-code/Tooba`
- Branch: `opencode/iso-agents-002`
- Baseline accepted credit SHA: `120750ae9c64fd324240f93accc693bc79d6bac9`
- Required architect SHA / baseline HEAD: `431d64daf53f135a99e0b35bfcb5819e523729ec`
- Architect source/tests through: `db5fcd29fd6a1f8df210686412d12c89f0561f3a`
- Final source SHA: `06bf2293dbabff26892374fc549e229194dad53d`
- Specification: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-LOYALTY-POINTS-FINAL.md`
- Final status: `READY_FOR_OWNER_LOYALTY_POINTS_UAT` (design-preview authoring/model only; see operational contract blockers below)
- Preview URL: `http://localhost:3000/fa/admin/promotions/design-preview`
- Saved design-draft persistence only. No real issuance, accrual, reserve, redemption, expiry, ledger write, publish, or settlement claim.

## Build and runtime evidence
- Typecheck: exit 0 (`typecheck.log`)
- Focused loyalty financial model tests: 10/10 pass (`focused-loyalty-tests.log`)
- All design-preview tests: 199/199 pass (`all-design-preview-tests.log`)
- Preview i18n/parity suite: 6/6 pass (`i18n-parity.log`)
- Final official Fast Build (ONE): exit 0, Build ID `4WGELCwMmxyA1wbtoZXvJ` (`build.log`)
- Next server refreshed on existing port 3000 (PID 10364, `http://localhost:3000/fa/admin/promotions/design-preview` HTTP 200)
- Host backend preserved on existing port 5088 (`/health` -> `{"status":"ok"}`, PID 31420)
- `runtime-health.json`, `next-3000.log`, empty `next-3000.err.log`
- No new branch, worktree, port, database, migration, or Docker rebuild.

## Model evidence (automated model tests, NOT browser)
File: `src/frontend/app/admin/promotions/design-preview/preview-model-loyalty-financial.test.ts`
- Mandatory example: 2,500,000 IRR net eligible purchase, 1,000,000 IRR increment, 10 points per increment = 20 points (not 25/30); unrelated seller line 4,000,000 and shipping 300,000 excluded; order payable 6,800,000 unchanged; line discount 0; monetary benefit/funding 0; evidence `loyalty-basis:net-merchandise`, `loyalty-net:2500000`, `points:multiplier`, `loyalty-once`, `loyalty-estimated`, `loyalty-pending-program`, `points-separate-from-monetary`, `scope-targets`; simulation consistency true.
- Spend boundaries: 999,999 -> no points (`loyalty-below-increment`, rejected `no-benefit`); 1,000,000 -> 10; 1,999,999 -> 10; 2,000,000 -> 20; 2,500,000 -> 20; 3,000,001 -> 30. Payable and funding remain unchanged.
- Fixed mode: 50 points awarded once per qualifying order across two scoped lines, not per item or line (`points:fixed`), zero monetary effect.
- Final net basis: direct discount applied before loyalty; 3,000,000 eligible minus 1,000,000 direct = 2,000,000 basis -> 20 points regardless of campaign/reward order and priority; lineResults identical. Direct discount on unrelated seller line does not reduce eligible basis (stays 2,500,000 -> 20).
- Coexistence: direct 500,000 + deferred credit 10% (basis 2,000,000 -> 200,000 nonpayable) + 20 points; deferred credit and points do not deduct each other; only direct 500,000 reduces payable; monetary funding 700,000 reconciles; monetary totals identical with or without the loyalty reward.
- Zero/invalid/overflow/missing facts: full direct discount -> net 0 -> rejected `loyalty-zero-net`, payable 300,000; missing `finalLineDiscountsMinor` -> points null + `loyalty-awaiting-net-basis` (no gross fallback); negative/NaN/Infinity discount -> `loyalty-base-invalid`; 15 invalid policy variants (fixed 0/-5/1.5/NaN/Infinity/unsafe, spend 0/-1/1.5, increment 0/negative/fractional/unsafe/NaN, repeatEnabled true) -> `loyalty-policy-invalid`, no fired points; `Math.floor`/multiply overflow on MAX_SAFE_INTEGER cart -> rejected `loyalty-overflow`, no silent saturation; unsafe line totals -> `loyalty-base-invalid`.
- Fail-closed point valuation: monetary campaign budget, final limited budget, final benefit amount cap -> rejected `conflict-fail-closed` detail `loyalty-budget-valuation`; shared co-funding -> rejected `no-benefit` detail `loyalty-cofunding-valuation`; best-of and group-exclusive with monetary reward -> both candidates rejected `conflict-fail-closed` (`best-of:loyalty-points-valuation`, `grp:loyalty-points-valuation`); no synthetic point-to-currency value, no unknown-value winner.
- Seller participation via existing consent/fingerprint: accepted (fingerprint-matched) awards 20 points with zero monetary effect; declined and no-response reject `condition-not-met` detail `seller-not-admitted`.
- Legacy compatibility: v1 fixed 75 -> 75; legacy gross multiplier 1.5 on 10,000,000 -> 1500 (`points:multiplier`); legacy records retain repeat terms and monetary budget without v2 conversion or new guards; `previewLoyaltyIsVersioned` distinguishes v1/v2; simulation never mutates campaign input and is deterministic.
- Fingerprint and validation: material terms fingerprint changes for fixed 50/51, spend 10 per 1,000,000, spend 10 per 2,000,000, spend 11 per 1,000,000; new draft defaults `loyaltyVersion: 2`, fixed mode, zero points/increment, non-repeatable, `loyalty-zero` blocking; valid v2 fixed/spend drafts clean; invalid drafts flagged.
- Boundary test confirms preview code performs no network, storage, or business writes (`i18n-parity.log`).

## Actual browser evidence (real Chromium, NOT model-only)
Script: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/verify-loyalty-points.cjs`
Result: 56/56 checks pass, 0 console/page errors (`browser-checks.json`, `browser-run.log`, 18 screenshots in `screenshots/`).
- FA desktop 1440:
  - Defaults: one segmented radiogroup, 0 selects, fixed mode preselected, single points field only (no spend increment field), localized heading «امتیاز وفاداری», legend «نحوه محاسبه امتیاز», labels «امتیاز ثابت» / «به ازای مبلغ خرید», single policy note; empty/zero blocks save.
  - Invalid rejection: raw `abc` retained with aria-invalid and blocks save; hidden raw (switch fixed/spend with invalid raw) still blocks benefit save and review; returning to mode restores raw invalid; numeric matrix zero/fraction/negative/malformed/overflow blocked.
  - Valid save/reopen/cancel: fixed 50 saved once and reopened localized; switch to spend preserves 50, fields 1000000/10; switch back/forth preserves valid values; spend summary «امتیاز وفاداری 10 امتیاز به ازای هر 1000000 ریال»; reopen shows localized `۱٬۰۰۰٬۰۰۰` / `۱۰` with `ریال` suffix; cancel no mutation; second fixed 50 loyalty row coexists; currency suffix span non-overlapping and inside 1440 viewport; two loyalty rows localized.
- FA legacy P33: read-only legacy summary `2 ×` with legacy note, 0 radios, 0 increment/points inputs, 0 selects; explicit conversion confirmation dialog text preserved; cancel keeps legacy row; confirm converts to v2 multiplier with empty increment/points (requires re-entry), empty save blocked; editor cancel after confirm leaves persisted legacy row unchanged; reopen confirm + fill 10/1000000 saves v2 spend summary `10 امتیاز به ازای هر 1000000` (template P33 inherits an empty campaign currency by existing preview design, so no currency suffix in this fixture; IRR suffix verified on campaigns with campaign currency set below).
- EN desktop 1440: localized title/legend/labels/policy; fixed 50 summary `50 points`; spend summary `10 points per 1000000 Iranian Rial`; reopen values `1,000,000` / `10`; mode preserved.
- RU desktop 1440: localized title/legend/labels/policy; fixed 50 summary `50 баллов`; spend summary `10 баллов за 1 000 000 Iranian Rial`; reopen `1 000 000` / `10`.
- FA mobile 390: fixed and spend editors have no horizontal overflow (`scrollWidth 390 == clientWidth 390`), radiogroup/points/increment/suffix all within 390 viewport and suffix disjoint from input; saved row no overflow; reopen localized values.
- Previous benefit regressions: credit/cashback editor preserved (2 radiogroups, 0 selects); percentage save 10%; fixed amount save 100000 «ریال»; shipping editor 2 radiogroups/0 selects/save preserved; gift, tier and set-price editors open/cancel (set-price control reported unavailable by existing design) — no regression.
- Screenshots cover FA default/review-blocked/saved fixed/reopen/spend-filled/saved spend/reopen/two loyalty rows/legacy read-only/legacy confirm/legacy repaired editor/row unchanged/legacy saved/regression benefits, EN and RU saved two loyalty benefits, mobile spend editor/reopen.

## Operational loyalty contract blockers (separate from design-preview acceptance)
- `BLOCKED_LOYALTY_PROGRAM_CONTRACT`: No authoritative platform Loyalty Club contracts exist in this repository/preview for member/program eligibility, earning and release timing, return/cancellation reversal and idempotency, points expiry, or redemption. Promotion has no real membership/club or Wallet dependency, issues no order events, performs no ledger writes, program issuance, or settlement; no seller-specific loyalty program is invented. Preview authoring saves a draft only; no real points issuance or publish execution is claimed. Real accrual/posting/redemption remains blocked pending approved contracts and policy.
- `BLOCKED_LOYALTY_FUNDING_VALUATION_CONTRACT`: No authoritative point cost, funding, or valuation contract exists. Monetary budgets/caps, shared co-funding, and value-based stacking/best-of/group-exclusive comparisons with points fail closed with explicit evidence (`loyalty-budget-valuation`, `loyalty-cofunding-valuation`, `loyalty-points-valuation`) rather than fabricating point value. No point-to-currency conversion is invented. For non-IRR currencies where canonical minor precision differs from whole-unit spend increment authoring, the editor fails closed (`loyalty-precision-unsupported`) instead of guessing; spend increments are supported for IRR whole rials (payload stores canonical minor units).
- Preview facts limitation: the preview cart/model has no tax field and no paid-vs-gift line flags; tax exclusion is structural (no tax exists in the preview model), gifts are reward outcomes rather than cart lines, and unrelated/ineligible goods are excluded via the existing Items scope and seller consent. Tax and paid-vs-gift status cannot be inferred from available preview facts; no tax, wallet, loyalty program, or settlement contract is invented and no checkout/settlement readiness is claimed.
- Existing open gift/shipping/credit/tier blockers are not expanded or claimed resolved here.

## Constraints preserved
- No new branch, worktree, port, database, migration, or Docker rebuild.
- Host :5088 untouched and healthy; existing Next :3000 refreshed with the single final official production build.
- No shared component (MoneyInput, MessageBox/overlays), central modal, grid, pager, global CSS, or unrelated redesign changes; no independent seller loyalty program.
- Architect UI preserved: compact segmented control, fixed / per-purchase-amount modes, positive integer points, localized MoneyInput and currency suffix, no dropdown, no redundant repeat controls.
- Previously accepted evidence, pre-existing dirty log files, and untracked work preserved untouched; no accepted evidence directory overwritten.
- No architecture size issue requiring separate report was identified in the loyalty evaluator/editor changes.

## Owner decision
Stop here for owner acceptance: `READY_FOR_OWNER_LOYALTY_POINTS_UAT`.

# TOOBA-S11-A-OWNER-UAT-01-PREVIEW — Acceptance

- Date: 2026-12-10
- Branch: `opencode/iso-agents-002`
- Required architect SHA: `3c402fa59c3c1d1665dc0f5f55ba1b3d38834d6a` (contains `aa698b5a4`, `b794ce1cc`, `3c402fa59`)
- Deployed branch HEAD: `b04927957` — a newer architect commit (`owner-uat-02` picker/modal fixes) landed during verification and was preserved via rebase; the required SHA is an ancestor of the deployed HEAD (verified in `evidence-server-health.log`).
- Environment: existing worktree, Next.js `:3000` (fresh production build of the deployed HEAD), Host `:5088`
- Source corrections: **not modified by this task** — deployment and verification only. The only added files are verification scripts and evidence.

## Verification summary

| Gate | Result | Evidence |
|---|---|---|
| Frontend typecheck | PASS (exit 0) | run in this task, output below |
| New model tests (`preview-registry-name`, `preview-currency-model`) | PASS — 6/6 | `evidence-focused-tests.log` |
| Full preview model suite | PASS — 100/100 | `evidence-focused-tests.log` |
| Architecture guards | 8/11 pass; 3 failures are the unchanged pre-existing debt (FE-FOLDER-001/002, FE-SIZE); zero matches for `design-preview`/preview files | `evidence-architecture-guards.log` |
| Consolidated build | PASS — compiled successfully in 12.2 s | `evidence-frontend-build.log` |
| Architect browser verifier (U01) | PASS — 10 registry languages, 1 visible name input, RTL UI | `evidence-compact-languages.log` |
| U01/U02/U03 browser verification | PASS — 17/17 checks | `currency-ownership-evidence.json`, `evidence-currency-ownership.log` |
| Runtime availability | fa/en/ru + both owner contexts 200; Host health 200 | `evidence-server-health.log` |
| Mutating `/v1` requests during verification | none | `currency-ownership-evidence.json` (`network: []`) |
| Backend / database changes | NONE | `evidence-server-health.log` |

`verify-compact-languages.cjs` (architect) is the authority for the compact-language design. The historical A48 assertion that required simultaneous name inputs is **superseded for this UX**; the old evidence remains untouched.

## U01 — Multilingual design

| Criterion | Result | Evidence |
|---|---|---|
| Exactly one visible campaign-name input | PASS | architect script (`visibleNameInputs: 1`); U01-01 |
| Content language selected from the Central Language Registry | PASS | 10 intercepted registry languages drive the selector; U01-01 |
| No fixed FA/EN/RU list | PASS | injected de/ar/tr/fr/it/es/ja/pt/nl/pl all appear |
| Changing content language does not change interface language | PASS | U01-03 (`fa-IR` unchanged; page title unchanged) |
| Each translation retains its independent value | PASS | architect script round-trip; U01-02 |
| Missing translations are not populated from another language | PASS | U01-02 (de/ar inputs empty before first edit) |
| Translation completion count is accurate | PASS | U01-04 (2/10), U01-05 (10/10), Persian-digit formatted |
| Completed languages are marked in the selector | PASS | U01-04 (`✓` on exactly 2 options), U01-05 (all 10) |
| Ten registered languages do not expand the form | PASS | one input with 10 languages; screenshot `U01-u01-basic-compact-10-languages.png` |
| Correct RTL/LTR direction for the selected content language | PASS | U01-02 (ar-SA → `rtl`, de-DE → `ltr`) |
| Campaign heading, list and read-only view resolve registry-based names | PASS | U01-06 + `U01-u01-readonly-name.png` |

## U02 — Campaign currency consistency

| Criterion | Result | Evidence |
|---|---|---|
| Currency condition inherits campaign IRR | PASS | U02-01 (inherited block, no operator/currency picker) |
| Cart amount condition inherits IRR | PASS | U02-02 |
| Historical purchase amount condition inherits IRR | PASS | U02-03 |
| Dynamic offer currency filter inherits IRR | PASS | U02-04; screenshot `U02-inherited-currency-conditions.png` |
| Dynamic offer sale-price condition inherits IRR | PASS | U02-04 (sale price leaf shows inherited IRR + amount) |
| No independent contradictory currency selection | PASS | inherited display is read-only; U02-01 (`selects=0` inside currency condition) |
| Currency-dependent conditions prevent changing the campaign currency | PASS | U02-05 (selector disabled + lock note); `U02-currency-locked.png` |
| Removing those conditions restores currency change | PASS | U02-06 (all conditions removed → enabled, note gone); `U02-currency-unlocked.png` |
| Existing inconsistent conditions show a visible warning and repair action | NOT_RUN (browser) | Not reachable from the current UI: new authorship always inherits the campaign currency and the currency selector is locked while currency-dependent conditions exist. Detection/repair is covered by `preview-currency-model.test.ts` (mismatch detection; repair clears incompatible thresholds). |
| Repairing an incompatible monetary condition clears its previous amount | NOT_RUN (browser) | Same reachability limitation; asserted by `previewAlignConditionCurrency` test (same-currency amounts preserved, different-currency amounts cleared) |
| No implicit currency conversion | PASS | No conversion code; alignment clears instead of reinterpreting; unit tests |
| Review does not accept a contradictory currency condition as valid | NOT_RUN (browser) | Validation adds `basicCurrencyConflict` and review redirects to Basic on errors, but a contradictory draft cannot be produced in-preview; covered by unit-tested mismatch function + source path |

## U03 — Campaign ownership

| Criterion | Result | Evidence |
|---|---|---|
| Marketplace admin: choose platform or a sample seller | PASS | U03-01 (`seller-1` then platform) |
| Seller-owned campaign uses the seller edition (funding/simulator) | PASS | U03-01 → funding default mode `seller`; U03-02 |
| Marketplace seller context: current seller is fixed, not editable | PASS | U03-02 (no owner selector; «دیجی‌کالای نمونه»); `U03-marketplace-seller-context.png` |
| SingleStore context: store is fixed | PASS | U03-03 (no owner selector; «فروشگاه»); `U03-single-store-context.png` |
| Ownership is clearly distinct from funding | PASS | Owner hint «مالک ... الزاماً تأمین‌کننده هزینه تخفیف نیست» and funding shares remain in Funding (`U03-admin-owner-seller-funding.png`) |
| Actual authority/scope enforcement | Deferred (documented) | Integration scope; preview shows clarity only |

## Notes / limitations

- U02 mismatch/repair and review-rejection rows are NOT_RUN in the browser because the preview cannot author a conflicting currency once authorship inherits and locks. Their logic is unit-tested (6/6 new tests, 100/100 total). No source was changed to manufacture a fixture, per the "do not reimplement" instruction.
- Historical evidence (including the original A48 run) is preserved unchanged.
- All U01/U02/U03 checks were re-executed on the final deployed HEAD (`b04927957`) after preserving the concurrent architect commit; results are identical (U01 verifier PASS, 17/17 UAT checks PASS).
- No backend, API, database, or runtime-engine changes were made or exercised; all observed `/v1` calls were GET.

## Status

`STOP_FOR_OWNER_VISUAL_UAT` — corrections deployed; U01 fully verified, U02/U03 verified for all reachable preview flows with three browser-unreachable mismatch rows reported NOT_RUN and covered by unit tests.

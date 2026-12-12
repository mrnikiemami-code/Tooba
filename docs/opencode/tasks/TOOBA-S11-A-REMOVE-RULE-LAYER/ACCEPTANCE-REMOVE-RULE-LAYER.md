# TOOBA-S11-A-REMOVE-RULE-LAYER — Acceptance

- Branch: `opencode/iso-agents-002`; baseline `73ae8e64a113a8dbbee259c2c3be118f515ab1c0` verified ancestor.
- Environment: existing Next `:3000` (production build of final source), Host `:5088`; no new infrastructure.
- Status: **STOP_FOR_OWNER_FINAL_UAT**

## What changed

- The campaign is the single authoring unit. `PreviewCampaign` now has one authoritative `condition` tree and one `rewards` collection; the optional `rules` authoring field was removed from the model, clone, duplicate and screen state.
- Removed the entire Rule authoring layer from the UX: rule name, add/delete/duplicate/select/active rule, rule management cards, rule navigation, standalone rule creation, rule IDs/references, rule counters and rule-specific validation copy.
- Conditions bind directly to the campaign via the shared `AppConditionBuilder` (component/file renamed from rule builder to condition builder); immutable condition types and all approved controls are unchanged.
- Benefits bind directly to the campaign; the Rule selector/reference was removed from benefit status.
- Funding lists per-benefit rows directly (no Rule grouping/IDs); exact-100% and agreement validation preserved.
- Limits bind directly to the campaign (no Rule selection).
- Simulator receives campaign-level currency/edition/combination configuration; scenario fixtures unchanged.
- Final tab order: اطلاعات پایه → شرایط دریافت → مشتریان هدف → مزایای تخفیف → تأمین مالی → محدودیت‌ها → آزمایش تخفیف.
- Compatibility adapter: `previewCampaignRules(campaign)` remains for internal simulation/revision-snapshot readers and always returns the campaign's single unit. No backend Rule contract was touched; no migrations.
- No legacy multi-rule fixtures existed in the preview; the eight single-unit fixtures keep their original condition-benefit relationships (fixture-integrity evidence: 8 campaigns, 0 with `rules`, 1 unit each, simulator evaluates all 8).

## Acceptance matrix

| ID | Result | Evidence |
|---|---|---|
| G01 | PASS — no visible Rule authoring controls; final 7-tab order | `campaign-only-evidence.json` G01-1/2; screenshot `conditions-campaign-level.png` |
| G02 | PASS — conditions bound to campaign, persist across tabs | G02-1 (`before=2; after=2`) |
| G03 | PASS — multiple benefits in one campaign; no rule reference | G03-1/2 (`benefits=3`) |
| G04 | PASS — per-benefit funding + override, no rule grouping | G04-1 (`rows=3; editors=1; ruleHeaders=0`); `funding-campaign-level.png` |
| G05 | PASS — limits bound to campaign, no rule selector | G05-1 (`ruleSelectors=0`); `limits-campaign-level.png` |
| G06 | PASS — simulator uses campaign-level configuration | G06-1 (combination badge follows Basic) |
| G07 | PASS — create/edit/duplicate/save/read-only flows | G07-1 (`condition/benefits copied`), G07-2 (read-only Conditions/Benefits, no rules); `readonly-campaign-level.png` |
| G08 | PASS — no loss of fixture semantics | `evidence-fixture-integrity.json`; focused model suite 118/118 |
| G09 | PASS — currency regression | `evidence-uat01-currency-ownership.log` 17/17 (no independent currency condition; Basic-only + inherited display) |
| G10 | PASS — central language registry preserved | `evidence-uat01-compact.log` (10 languages, one input) |
| G11 | PASS — RTL/LTR at 1440, 768, 390 | G11-fa/en entries in evidence (no horizontal scroll, 7 tabs) |
| G12 | PASS — all three ownership contexts | G12-single-store / G12-marketplace-seller (7 tabs; funding modes 3 vs 4) |
| G13 | PASS — TypeScript typecheck | `evidence-typecheck.log` |
| G14 | PASS — focused regression tests | `evidence-focused-tests.log` 118/118; `evidence-mount-tests.log` 5/5; immutable-condition regression 16/16 (`evidence-condition-regression.log`) |
| G15 | PASS — production build | `evidence-frontend-build.log` (compiled successfully) |
| G16 | PASS — existing preview deployed | `evidence-git-scope.log` (fa/en/ru and both owner contexts 200; Host 200) |

## Tests updated (approved behavior only)

- `preview-model-conditions.test.ts` FD09 now asserts the campaign-level single unit and multiple benefits inside it (replaces the obsolete multi-rule test).
- Prior verifiers updated only for obsolete selectors/contract: owner-uat-01 currency verifier now asserts Basic-only currency (no independent currency condition) and localized inherited currency; final-owner-uat condition verifier uses `nav-conditions`/campaign condition-tree testids and no independent currency filter.

## Remaining issues

- Pre-existing architecture debt only: FE-FOLDER-001/002 and FE-SIZE (including `AppDataGrid.tsx` oversize growth from the architect picker work; unchanged by this task). No functional blockers.
- No backend/API/database changes, no new ports/hosts, no S11-B work.

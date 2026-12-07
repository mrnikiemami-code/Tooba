# S07 final integration execution evidence

Task: `TOOBA-S07-FINAL-INTEGRATION-EXECUTION`
Source handoff: `8b2aa23e74330e1194982bb501065720de4edf18`
Branch: `opencode/iso-agents-002`
Worktree: existing only. No backend rebuild/test, migration, dependency, database, branch or Host change.

## Verification commands

| Check | Command | Result |
|---|---|---|
| Focused S07 | `node --experimental-strip-types --test features/admin-promotions/api/campaign-customer-selection.test.ts` | 8/8 PASS |
| Customer targeting | `npm run test:customer-targeting` | 16/16 + 6/6 + 8/8 PASS |
| Grid | `npm run test:grid` | 101/101 PASS after one stale source-guard correction |
| Typecheck | `npm run typecheck` | PASS |
| Architecture | `npm run test:architecture` | 8/11 PASS, 3 pre-existing debt failures (below) |
| Build | `npm run build` | PASS; `/admin/promotions/design-preview` compiled |

Evidence: `s07-focused-test.txt`, `s07-customer-targeting.txt`, `s07-grid-final.txt`, `s07-typecheck-final.txt`, `s07-architecture-final.txt`, `s07-build.txt`.

## Bounded corrections (S07 scope, no expectations weakened)
1. `search-commit.test.ts` source regex was stale after the S07 AppDataGrid debounce dependency changed from `pickerOptions` to `pickerOptions?.searchDebounceMs`; updated the guard to match actual source. All grid assertions remain.
2. `AdvancedFilterDrawer` rendered a body portal behind a native modal dialog, so the advanced filter action was not clickable inside the S07 selection dialog. The drawer now portals into the active `dialog[open]`; actual advanced filter then issued the real candidate request. No product contract or authorization logic changed.

## Runtime integration (actual Host :5088 + Next :3000)
Disposable DEV campaign `a99949b3-55e2-4ba5-8ada-65c7d2b898d5`, persisted direct-customer criterion `4a479ab9-5917-4dbd-9516-2e76c397246e`, platform admin actor `01a036c2-970e-7000-8eb7-94bf5cc2d8db`. Campaign/tree created under owner-approved fixture discipline; no operational campaign, existing account or grant was modified.

- Actual initial committed count: `0`.
- Before session begin: only committed GET. `POST edit-sessions` occurred before every `/candidates/query`.
- Actual candidate page: `8` rows, `pageSize=20`; probe body held `8` IDs (bounded `<=20`).
- Quick search `TB266`: `7` actual rows; cleared search restored `8`.
- Advanced filter `name contains TB266`: actual request with `advancedFilter`; `7` rows; clear restored `8`.
- Select-all authoritative preview: `matchingCount=8`, 64-hex fingerprint `E0F06FA1A6AF96ABCA4ED05887437E701500B6EABB85516B5D0D517419E15EFF`; select-all sent `expectedMatchingCount=8` and the same fingerprint; staged `memberCount=8`; confirm persisted `8` with campaign revision `3`, set revision `2`.
- Reopened selected-only page: exactly the same `8` persisted IDs.
- Individual removal: staged `7`; confirm persisted `7`; reopened selected page exactly `7`, removed ID absent.
- Bulk clear: staged `0`; confirm persisted `0`.
- Cancel after staging one addition: session cancelled, committed membership remained `0`.
- Same-operation retry: two identical delta requests with the same UUID both returned `200` at revision `2` (no duplicate mutation).
- Stale revision: delta with `expectedRevision=99` returned `409 promotion.authoring.revision_conflict`.
- Selection across pages at API level: page 1 and page 2 with `pageSize=1`, one selected ID from each page; selected-only pages reported total `2` and distinct rows.
- Oversized delta with `201` IDs returned `400 validation.failed`.
- Trigger displayed only a bounded count, not customer IDs or mass chips; unit coverage holds 15,000 selections to one count.
- Actual runtime population is `8`, not 15k/500k. Mocked/previous provider scale remains separate, not claimed as live integrated scale here.
- FA runtime UI was `dir="rtl"`; registry localization/mount tests cover EN/LTR and third-culture fallback/direction. No new UI language branch added.
- Unit source covers operation retry/recovery paths; browser-level ambiguous transport injection was not separately run.
- Existing local-mode AppMultiSelect tests passed unchanged.

Evidence: `s07-runtime-final.json` (zero committed -> select-all 8), `s07-runtime-continuation.json` (selected reread, removal, clear, cancel, retry, conflict, pages, bound), screenshots `s07-final-*.png`, `s07-built-preview.png`. Customer contact values were masked in screenshots and removed from committed JSON.

## Preview
Used S07 URL:

`http://127.0.0.1:3000/admin/promotions/design-preview?s07Campaign=a99949b3-55e2-4ba5-8ada-65c7d2b898d5&s07Criterion=4a479ab9-5917-4dbd-9516-2e76c397246e&s07Side=include`

After the required build, the existing Next preview was restarted on `:3000` (PID `3740`); Host `:5088` remained PID `15948`. The built review page loaded, opened the real Host dialog, and the advanced filter action worked. Ordinary `/admin/promotions/design-preview` remained the normal preview (`s07-built-normal-preview.png`, `normalReview=0`). See `s07-built-preview.json`.

## Architecture debts (pre-existing, not introduced by S07)
- `FE-FOLDER-001`: 23 existing flat `app/admin` files.
- `FE-FOLDER-002`: 9 existing `admin-api` exports.
- `FE-SIZE`: 13 existing oversized/growth files (shipping/returns/stories/admin-api/operational groups).
None of the S07 changed files or new S07 feature files appear in these failures. No baseline was edited or masked.

## Cleanup
Fixture cleanup transaction deleted the disposable campaign and all owned trees, selection sets, sessions and matching operations; post-delete counts:
```text
campaigns|trees|sets|sessions
0|0|0|0
```
Journal removed after verified cleanup. Host `:5088` and Next `:3000` remain listening. No S08 work started.

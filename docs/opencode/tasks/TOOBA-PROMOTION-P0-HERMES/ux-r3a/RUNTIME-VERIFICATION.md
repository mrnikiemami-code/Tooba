# R3A — runtime verification record

Candidate: `7df8639b44c6944c47a6ae3eebc63e3eb7497e01` (architect HEAD, fast-forwarded from `3d4db0bb6`).
Executed: 2026-11-30, on the existing Windows workspace. Existing ports only: Next `:3000`, Host `:5088`.
No new port, host, database, branch or worktree. No screenshots. No delegation, no external agent.

## Status of the seven R3A acceptance cases

| Case | Status | Evidence |
| --- | --- | --- |
| UX01-A — Campaign list uses canonical AppDataGrid | **FAIL** | Grid, 8 column headers, 8 data rows, 0 `<article>` cards, 7 pager controls — all good. **But the search input does not filter**: typing a non-matching term leaves 9 rows (header + 8) unchanged at 300 ms, 800 ms and 2 000 ms, and no empty state appears. See "Defect D1". |
| UX02-A — Separate list and workspace | **PASS** | View opens read-only with zero inputs in the workspace; back returns to the list; "+ new" yields an empty name field; name survives tab navigation; save returns to list; reopening is blank. |
| UX03-A — Searchable condition selection | **PASS** | Leaf exposes three `aria-haspopup="listbox"` pickers (`فیلد`, `مقادیر`, `فیلد شرط تازه`). Value picker opens a real `role="listbox"` with 5 options; typing `zzz` narrows it to 0; selecting adds a removable chip; chip removal works; `Escape` dismisses the picker. |
| UX04-A — Condition safety | **PASS** | Simulator states the limitation in both languages ("شبیه‌سازی فرضی … وضعیت نامشخص هنوز اثبات نشده است"); no preview source file claims tri-state correctness (0 offenders). |
| UX06-A — Usage read-only | **PASS** | `limit-consumed`, `limit-used`, `limit-customer-used` each contain 0 `input/select/textarea`. |
| UX10-A — Responsive locale | **PASS** | 6 combinations (1440×900, 1024×768, 390×844 × FA/EN): `dir` correct in all, page `scrollWidth ≤ clientWidth` in all. |
| UX11-A — Build and environment | **PASS** | Served HTML references local `BUILD_ID kcR5PQrhN_EWuZgLS24ne`; route returns 200 on `:3000`; `NODE_ENV` unset; only `:3000` and `:5088` listening. |

Console: **PASS** — zero page errors and zero console errors across the smoke run.

Totals: **6 PASS, 1 FAIL, 0 NOT_RUN** of the seven cases.

## Defect D1 — grid search does not filter (not fixed: outside the preview route)

- Symptom: the search input accepts text (`value = "zzzqqq"` confirmed) but the grid keeps all 8 rows at 300 / 800 / 2 000 ms and renders no empty state.
- Where it lives: the input is `design-system/data-grid/DataGrid.tsx:239-247` and it does call `setQuery({...current, search})`; the re-query effect is keyed on `[query, queryAdapter]` (`DataGrid.tsx:111`); and `executeGridQuery` does apply `query.search` (`query-engine.ts:96-98`). The preview supplies a correct adapter (`preview-campaign-list.tsx:36-37`). So the break is in the shared grid path, not in the preview's own code.
- Why it was not patched: this task authorises fixes only for defects **within the preview route**. Changing `DataGrid`/`AppDataGrid`/the legacy bridge would alter every admin grid in both editions, which is a product change, not a preview fix. It is reported, not patched.
- Effect on the case: UX01-A's own wording includes "search/sort/filter and change page", so the case cannot pass while search is inert.

## Build defect fixed (D2)

`src/frontend/app/admin/promotions/design-preview/design-preview-screen.tsx:79` had one extra `}` closing the
`onClick` arrow, which made the whole file unparseable:

```
tsc: error TS1003: Identifier expected (79,285) … TS17002 Expected corresponding JSX closing tag
```

`next build` could not succeed, so no runtime verification of R3A was possible at all. Removed the extra
brace (one character). After the fix: `tsc --noEmit` exit **0**, `next build` exit **0**. This is a
build-blocking defect inside the preview route, so it is in scope.

## Environment note (D3)

`:3000` was serving `next start` from a **different worktree** (`SarvNewVer`, production build from
2026-11-22) which predates the preview route and returned 404. This workspace had no build. Resolution:
built this workspace, then controlled restart of `:3000` onto this worktree's build (same port, no new
process family). `:3010`, which this workspace used in an earlier issue, was shut down; it is not
listening.

## What these runs do not prove

- Every matrix case outside the seven above remains **NOT_RUN**, and the design obligations listed in
  `SOURCE-RECEIPT.md` (multi-rule campaigns, scope/filter/exclusions, typed tri-state, multiple rewards
  per tier, funding duplication, complete simulator, 35-pattern semantics, scale design, R2 doc
  reconciliation) are still open. Nothing here claims full P0 completion.
- Grid sorting, advanced filters, saved views and paging behaviour were observed to exist but their
  semantics were not exercised, because UX01-A already fails on search.
- No visual judgement is made; this is DOM/behaviour evidence only.
- R2 evidence is historical and is not proof for R3A.

## Cost

No external delegation and no external agent were used; all work was done in this session with local
tooling. The runtime does not expose token or dollar accounting for the session, so **no verified cost
figure can be claimed**. The instruction's sub-$0.25 target was not measured, only respected in method
(no subagent sessions were spawned).

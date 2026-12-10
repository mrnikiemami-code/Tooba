# TOOBA-S08-FINAL-ACCEPTANCE — correction closure matrix

- Verified source SHA: `554563595623d367cb5644237ccdcbf5a07c9494` (fast-forwarded only; backend unchanged since the architect correction)
- Host: existing SingleStore DEV deployment on :5088 (health 200). Frontend: one build (`frontend-build.log`, compiled successfully) and one refresh of the existing Next instance on :3000.
- All checks executed against the real Host and PostgreSQL with identifiable disposable fixtures (`S08F1796880653`); no mock responses used as proof.

## Frontend verification

| Command | Result | Evidence |
|---|---|---|
| `npm run typecheck` | exit 0, no diagnostics | `typecheck.log` |
| focused: adapter + request-headers + messages + admin/vendor nav tests | 27/27 passed | `focused-tests.log` |
| `npm run test:grid` | 101/101 | `test-grid.log` |
| `npm run test:customer-targeting` | 40/40 + 6/6 + 14/14 | `test-customer-targeting.log` |
| `npm run test:customer-selection-s07` | 8/8 + 5/5 | `test-s07.log` |
| `npm run test:architecture` | 8 passed / 3 failed — exactly the pre-existing `FE-FOLDER-001`, `FE-FOLDER-002`, `FE-SIZE` baseline (zero new failures) | `test-architecture.log` |
| `npm run build` | compiled successfully in 11.3s; Next refreshed | `frontend-build.log`, `next-3000.*.log` |

## F01–F18

| ID | Acceptance | Status | Evidence |
|---|---|---|---|
| F01 | Real admin customer-audience navigation from the shell | PASS | `audience-acceptance.json` F01 |
| F02 | Seller navigation and correct seller identity | NOT_RUN — existing deployment is SingleStore; the seller live UI needs an authorized Marketplace context and no second deployment may be created. Static nav/identity assertions pass in `panel-nav-integrity` and `audience-request-headers` tests. | `test-*`, matrix note |
| F03 | Select a customer who is not already a member | PASS — one candidate page (≤20), nonmember selected | F03 |
| F04 | Cancel selection without database mutation | PASS — 0 assignment POSTs, 0 members | F04 |
| F05 | Confirm selection and independently verify persisted membership | PASS — one POST with exact id + revision 0, changedCount 1, exact owner reread | F05, `f05-confirm-receipt-fa.png` |
| F06 | Unchecking performs no write | PASS — 0 POSTs between check/uncheck | F06 |
| F07 | Add/remove group and set/replace/clear level | PASS — each action bound to the opened reference; exact changed counts | F07a–F07d |
| F08 | Accurate assignment history and revision | PASS — revision 4, 3 periods, closed group + closed LVL + current LVL2; history panel rendered | F08, F08b |
| F09 | Explicit selection bounded to 200 customers | PASS — focused adapter tests assert the 200 cap; browser run kept batches ≤1 | F09 |
| F10 | No complete membership enumeration in browser | PASS — 0 member-page requests beyond page 1; hydrate batches all ≤20; assignment batches ≤200; max payload 1 | F10, `audience-acceptance.json` network log |
| F11 | Bulk preview, prepare, cancel and commit | PASS — preview/prepare/commit with filter; cancel left 0 members; commit changed 3 of matched 3 | F11, F11a |
| F12 | Stable bulk operation ID and authoritative receipt | PASS — commit and prepare share `17e8af33-c1af-4bfd-9327-cb26606ea9b9`; replay returns the identical durable receipt with no extra mutation | F12, F12b |
| F13 | Mixed include/exclude campaign save and independent reopen | PASS — 200 save with exact LVL include leaf and GRP exclude leaf (parented to the exclude root); fresh context reopen and owner GET agree; campaign revision 2 | `campaign-acceptance.json`, `f13-*.png` |
| F14 | Real nonempty group-search request and narrowed results | PASS — owner search returns the exact single group and two levels; picker narrowed to the typed tag | `f14-owner-search.json`, `campaign-acceptance.json` F14 |
| F15 | Actual Persian, English and Russian feature resources | PASS — real fa/en/ru strings rendered from the feature map | F15-fa/en/ru, `f15-locale-*.png` |
| F16 | RTL/LTR and responsive 1440/768/480/360 | PASS — 12/12 zero overflow; fa `rtl`, en/ru `ltr` | F16-*, `f16-*.png` |
| F17 | Exact fixture cleanup and independent verification | PASS — checkouts 0, states 0, active masters 0, campaign rows 0; references retired 1→2 | `cleanup-journal.json` |
| F18 | No new architecture regression | PASS — Host architecture delta recorded as a strict subset of the baseline; FE architecture identical 3 | `runtime/host-architecture-s08b.trx`, `test-architecture.log` |

## Baseline delta

- Host architecture: 1371 passed / 94 failed / 1465 total; the 94 failed names are a strict subset of the recorded 97-name baseline (0 new names).
- FE architecture: 8 passed / 3 failed, identical names (`FE-FOLDER-001`, `FE-FOLDER-002`, `FE-SIZE`). `ProductVariantMatrixTests` untouched and not re-run (pre-existing, not waived).
- Prior accepted evidence (45-route/6 HTTP, 21×2 CA provider, 6×2 Promotion provider, 500K, typed eligibility, B06 mixed HTTP) retained and not repeated, per the closure document.

## Bulk receipt

`{"operationId":"17e8af33-c1af-4bfd-9327-cb26606ea9b9","matchedCount":3,"changedCount":3,"selectionFingerprint":"C056172E5A4B6A75D000EECE31A7E2AD1CC4FD5B251E11BDBC6E9…"}`

## Failures / NOT_RUN

- F02: NOT_RUN (SingleStore deployment; no Marketplace seller browser context permitted).
- All other F-cases PASS. No product defect reproduced; no source edit was made by the executor.

# TOOBA-S08-A — reference authoring activation evidence (canonical execution at a575dd85b)

Date: 2026-12-09. Branch: `opencode/iso-agents-002`. Source HEAD executed: `a575dd85b1469aeea213783892b20b7c2737e367`.
Executor role: run the architect handover, do not develop. No new branch, worktree, database, port, Docker image or migration.
Existing Host :5088 (Development, debug, a575dd85b build) and existing Next :3000 were used unchanged.

## Execution results (step 2 — build and tests)

| Item | Result | Evidence |
|---|---|---|
| Solution build once | PASS 0 Errors (546 warnings, pre-existing) | `solution-build.log` (13.44 s) |
| `CustomerAudiencePrivateHttpTests` (opt-in, TOOBA_S08_HTTP_OPT_IN=CONFIRMED_DEV, both editions) | PASS 4 / Fail 0 / Skipped 0 | `ca-private-http.log`, `ca-private-http.trx` (32 s) |
| — route inventory theory × 2 editions (39 routes, exact owner×operation set) | PASS | same TRX |
| — real HTTP authority theory × 2 editions (headerless/denied/unavailable, registry label IDs, owner isolation, independent manage grant, retirement revision) | PASS | same TRX |
| `HostModuleEndpointOwnershipTests` + impacted Promotion guards | PASS 13 / 13 | `guards.log`, `guards.trx` |

Environment for the tests: `TOOBA_S08_HTTP_OPT_IN=CONFIRMED_DEV`, `TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP=1`, `TOOBA_S08_HTTP_MARKET=IR`, `TOOBA_S06_AUTH_PG_PORT=5432`, `TOOBA_S06_AUTH_PG_SYSTEM_ID=7644592530349551654`, `TOOBA_S06_AUTH_ALPHA_CONNECTION`/`TOOBA_S06_AUTH_MARKETPLACE_CONNECTION` pointing at the two existing DEV databases (DEV secret kept out of the repository). Both editions ran against the same two verified DEV database identities (tooba_alpha, tooba_marketplace); migrations already applied, zero pending.

## Reference seed and cleanup (steps 4, 6)

`SEED-REAL-REFERENCES.cjs` (existing architect runner, unmodified) executed against the real owner API with the existing DEV platform-admin actor `01a036c2-970e-7000-8eb7-94bf5cc2d8db`, existing DEV Host header `localhost:5088`, edition `tooba_alpha`.

- Tag: `S08A-8A47576AE32E`, manifest `owner-references.json` (write-once, preserved).
- Level: `01a25a07-f065-7000-ad16-7ada4ca9abea` (code `S08A-8A47576AE32E-L01`), labels in all 3 active registry languages (fa/en/ru).
- CustomerGroups: 21 (`S08A-8A47576AE32E-G01..G21`), ids recorded in manifest, labels fa/en/ru.
- Confirmed at prepare: both active scopes empty beforehand (totalCount 0), so no unrelated records were touched; headerless list 401/403; POST prepare 22 creates + 20+1 paging + resolve + search assertions all passed (`seed-prepare.log`).
- Retire (level) — `seed-retire.log`: retire 200 (revision 1→2), stale retire 409 `customer-audience.conflict`, active search totalCount 0.
- Cleanup (remaining 21 groups) — `seed-cleanup.log`, exit 0: each group retired non-destructively (200, revision +1), stale retire 409 `customer-audience.conflict`, active search 0.
- Independent post-cleanup verification (direct Host calls, pageSize 20 which is the accepted maximum):

| Kind | activeOnly=true | activeOnly=false | active among inactive |
|---|---|---|---|
| MembershipLevel | 0 | 1 (retired level) | 0 |
| CustomerGroup | 0 | 21 (retired groups) | 0 |

Retired records remain intentionally as historical DEV data (1 level + 21 groups, inactive). No rows were hard-deleted, and no rows outside tag `S08A-8A47576AE32E` matched either listing.

## Browser acceptance (step 5 — real DEV data)

Script: Playwright (headless Chrome) against the real Next :3000 / Host :5088, `?s08Workspace=1` and `?s08Campaign=`.
Campaign created: `2d1f49fa-42eb-4cc9-bcb0-a4d04e72dd89` (POST 201). Evidence: `browser-acceptance-ra6.json` (ra1–ra5 were iterative attempts of the same script and are retained unmodified; ra6 is the final complete run), screenshots `00`–`10`.

| Check | Result | Data |
|---|---|---|
| Create real campaign | PASS 201 | `checks.createStatus` |
| MembershipLevel picker is the small AppMultiSelect (`total <= 20`, real total 1) | PASS | `s08-audience-small` visible; search by tag → 1 row; confirm enabled |
| CustomerGroup picker is the large AppGridSelectionDialog (21 > 20) | PASS | 21 role rows; pager `قبلی ۱ ۲ بعدی`; count widget text captured |
| Page 20+1 paging | PASS | page 1 20 rows, page 2 1 row (asserted in seed) and pager controls rendered |
| Search narrows | PASS | group search by tag prefix re-renders fewer rows |
| Select-all-filtered (bounded) | PASS | control `انتخاب همه نتایج مطابق فیلتر` clicked with exclude-remaining bound |
| Mixed inclusion/exclusion | PASS | saved tree has `include` group(`all`) with membership_level + 21 customer_group + exclude side group(`any`) |
| Save tree | PASS 200 | revision 2; server tree has `membership_level:include` and 21 `customer_group` nodes, all 21 seeded ids present |
| Independent reopen (`?s08Campaign=`) | PASS | refs re-resolved via `resolve` route (200/200); editor renders tag labels |
| fa / en / ru real seed labels | PASS | `locale_fa/en/ru.labels` each contain the real seeded label text for that language |
| RTL responsive 1440/768/480/360 | PASS | `dir=rtl`; tabs 341/213/125/85 × 44 px; horizontal overflow 0 at all widths |
| Authorization via real Host | PASS | headerless GET 401 (`admin.actor.missing`), denied actor 403 (`admin.authorization.denied`) |
| Stale revision | PASS 409 | `promotion.authoring.revision_conflict` |

No default/mock preview data was used; the unique tag `S08A-8A47576AE32E` appears only because of real seeded rows.

## Retired-reference acceptance (step 6)

Evidence: `retire-acceptance.json`, screenshots `11-retired-reopen.png`, `12-retired-picker.png`.

| Check | Result | Data |
|---|---|---|
| Retired level still identifiable on independent reopen of campaign `2d1f49fa…` | PASS | tag `S08A-8A47576AE32E` still rendered inside the membership_level criterion |
| Retired level not selectable for new targeting | PASS | active list (`activeOnly=true`, search tag) totalCount 0; active picker offers no membership level |
| Stored label retained after retire | PASS | `resolve` returns the level `isActive:false`, revision 2, all three fa/en/ru labels intact |
| Negative admission | PASS 400 | re-saving the tree that references the retired level was rejected (`validation.failed`) |
| Stale retire | PASS 409 | `customer-audience.conflict` |

Note on negative save semantics: the re-save used the campaign's own unmodified tree (the level was retired after the successful ra6 save), and the Host rejected it with 400 `validation.failed`. This is the observed admission behavior at the current source; it is recorded as-is, not interpreted further.

## Disposable campaigns created during acceptance

`2d1f49fa-42eb-4cc9-bcb0-a4d04e72dd89` (plus earlier iteration campaigns) live in the DEV database and reference only test-owned references. Per the handover, references were retired by exact code instead of deleting or rewriting campaign rows; no campaign data outside these test campaigns was modified.

## Evidence reconciliation / NOT_RUN / baseline

- **NOT_RUN:** `AudienceBulkClosureSupplementTests` supplementary cases (bulk engine not part of this handover); the 6 Promotion opt-in skips remain skipped; S08-B not started; schema-1 economic execution not run.
- **CA offline count reconciliation:** an earlier offline TRX listed 52 CA tests vs. 51 in the recorded suite; the only difference was `Maintenance_registration_is_explicit_and_disabled_by_default`. That test is orthogonal to this handover and was not re-executed; no assertion was changed.
- **Baseline debt unchanged:** 94 Host architecture guard failures, 3 frontend test failures, ProductVariantMatrix baseline failures — none re-run or touched (no affected dependency).
- **Prior evidence preserved:** the accepted 500K lifecycle PASS evidence, `evidence/final-closure/*`, and the six opt-in Promotion skips are untouched; only the host log was appended to by this execution.
- **Host log scan:** all non-2xx entries in `host-5088.log` are the expected negative-path requests (401/403/409/400 from authorization and stale/negative admission probes) plus the known Development "Language bootstrap skipped" startup notice.

## Source and evidence identity

- Source SHA executed: `a575dd85b1469aeea213783892b20b7c2737e367`.
- Evidence directory: `docs/opencode/tasks/TOOBA-S08-A/evidence/reference-activation/` (this file is the index; all JSON/log/png below it belong to one run sequence).
- No source code was modified in this execution; the worktree diff is evidence-only (see commit for the exact change set).

## Stop

Architect review required. S08-B was not started and production routes were not activated.

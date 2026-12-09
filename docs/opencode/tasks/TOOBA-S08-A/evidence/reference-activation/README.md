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
| Mixed inclusion/exclusion (structure) | PARTIAL — see closure below | ra6 tree saved only the `include` group(`all`) with membership_level + 21 customer_group; the `exclude` root was empty (`treeSaveResponse` / `treeServer.nodes` = `group:exclude` only) |
| Save tree | PASS 200 | revision 2; server tree has `membership_level:include` and 21 `customer_group` nodes, all 21 seeded ids present |
| Independent reopen (`?s08Campaign=`) | PASS | refs re-resolved via `resolve` route (200/200); editor renders tag labels |
| fa / en / ru real seed labels | PASS | `locale_fa/en/ru.labels` each contain the real seeded label text for that language |
| RTL responsive 1440/768/480/360 | PASS | `dir=rtl`; tabs 341/213/125/85 × 44 px; horizontal overflow 0 at all widths |
| Authorization via real Host | PASS | headerless GET 401 (`admin.actor.missing`), denied actor 403 (`admin.authorization.denied`) |
| Stale revision | PASS 409 | `promotion.authoring.revision_conflict` |

No default/mock preview data was used; the unique tag `S08A-8A47576AE32E` appears only because of real seeded rows.

## Exclude-side content closure (correction of the ra6 claim)

The ra6 table above originally claimed PASS for "mixed inclusion/exclusion". That was wrong: the ra6 run saved an empty exclude root. This section supersedes that row; ra6 evidence is kept unmodified.

What was done, in order:

1. Reactivated the seeded level `01a25a07-f065-7000-ad16-7ada4ca9abea` through the existing owner route `POST /v1/admin/customer-audience/references/MembershipLevel/{id}/reactivate` (200, revision 2→3). Retirement stays non-destructive; reactivation restores the same identity and code.
2. Discovered that a typed leaf placed directly under the exclude root with `parentId: null` is rejected by the domain rule `node.Side == "exclude" && node.ParentId is not null → Invalid` in `CampaignCustomerTargetTree.Validate` while the editor's exclude tree renders all criterion cards under the exclude root. The editor's save path is the one that succeeds. Details and the source reference are in the "Open findings" section.
3. Created fresh ACTIVE references after campaign creation (owner API, all three registry languages): membership level and customer group with code prefix `S08A-EXCLUDED-<campaign8>`, plus one API probe group `S08A-EXCL-X01` used only for a tree-API rejection probe.
4. Final UI run (campaign `a932841a-1335-453c-ae83-8d78ae323b60`): on the **exclude** tab, added the membership level (small multi-select, searched by tag) and the customer group (small merged multi-select because the active group list is ≤ 20 after cleanup), saved with the editor's own save button, reopened independently.

Evidence: `exclude-ui-acceptance.json`, screenshots `17d-exclude-group-small.png` (group picker), `18-exclude-tree-before-save.png`, `19-exclude-saved.png`, `20-exclude-reopen.png`. The level picker state is captured in the same JSON (`levelPicker.options/picked`); the grid branch of the exclude picker (`s08-audience-grid`) is latent in this run because more than 20 active groups were not present — its include-side twin on ra6 is the larger-picker evidence.

| Check | Result | Data |
|---|---|---|
| Exclude picker offers the new active level / group by tag | PASS | `levelPicker.options`, `groupPicker.options` each contain `S08A-EXCLUDED-A932841A` |
| Editor exclude tab shows both criteria | PASS | `excludeTreeText`: `سطح عضویت — …` + `گروه مشتریان — …`, connector `یا`, header `۲ مورد` |
| UI save accepted | PASS 200 | `uiSaveStatus` |
| Persisted tree (UI response and independent GET) | PASS | `group:exclude:root` + `membership_level:exclude:child` + `customer_group:exclude:child` + `group:include:root`; `savedNodes == serverNodes` |
| Independent reopen of the campaign | PASS | `reopenExcludeShowsStamp: true`, two stamped criteria in the exclude tab (`reopenExcludeLeafCount: 2`) |
| Re-save of the persisted tree after retiring the fixtures | 400 `campaign.validation` | `exclude-resave-after-retire.json` (both campaigns, revision unchanged) |

Cleanup: every reference created for this closure was retired by exact id/code within its scope (7 records, `exclude-closure-references.json`), non-destructively; the reactivated level was retired again (revision 4). Final active counts: MembershipLevel 0, CustomerGroup 0. The original `owner-references.json` manifest is untouched. Campaign rows are kept as historical DEV data, as in the original handover.

Honest limits of this closure:

- The ra6 mixed claim is corrected: the original ra6 save had **zero** exclude content.
- The include side in this closure campaign is the unmodified empty include root; the include-side content (membership level + 21 groups through both picker sizes) remains covered by ra6 on campaign `2d1f49fa…`, not by this campaign.
- The exclusion here is authored against references with **zero assigned members** and the typed entity path is NOT_RUN (no member or entity exists) — the persisted targeting content is verified, not the runtime matching of customers.
- The exclusions were retired right after the run, so the current campaign row keeps the retired labels exactly as the ra6 campaign does.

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

## Open findings (found during the exclude closure, not fixed — architect decision required)

1. **Exclude topology mismatch between domain and editor.** `CampaignCustomerTargetTree.Validate` requires every exclude non-group node to have `parentId: null` and rejects exclude groups that have a parent, but the editor (`campaign-customer-tree-editor.tsx`, `allowGroups={side === "include"}`) renders exclude criterion cards under the exclude root group, and its save output (`parentId = exclude root`) is what the Host accepted in `exclude-ui-acceptance.json` (`serverNodes` = `group:exclude:root` + two `…:exclude:child` leaves). A tree-API PUT of the same leaf directly under the exclude root with `parentId: null` is rejected with 400 `campaign.validation` (probes against `fd4a90e9…` and `c05f14f2…`, including with the freshly created active group `S08A-EXCL-X01`), while the child shape is accepted. Whether `CampaignCustomerTargetingPolicy.EvaluateExcludeAsync` (which walks `Children(tree, ExcludeRoot.Id)` and treats a visible group as `any` over its children) and `Validate` agree on the intended shape is an architecture question. No source was changed in this execution.
2. **Typed criteria admission fails closed whenever the terminal world/`market` context is unavailable.** `RequireTypedCriteriaAdmissibleAsync` throws `campaign.validation` when `grant.Market` and the store market are both empty. In the reactivation window a leaf already admitted by the editor (the campaign-level tree had been saved minutes earlier) was rejected by a direct API PUT of the same shape, while the editor path saved successfully; the running process environment could not be read (`Win32_Process.Environment` empty for the dev process), so the root cause was not isolated. Recorded as a fail-closed observation, not a regression claim.
3. **Manifest gap carried over from the earlier window.** The group `S08A-8A47576AE32E-X01` (`01a25a32-48f7-7000-b3e7-e7af3092d996`) created during the earlier exclude experiments is not in `owner-references.json` (and its creation is not in the preserved Host log). It was retired in this closure (revision 1→2) and is listed in `exclude-closure-references.json` for completeness.

None of these three findings validates or supersedes the architect's consolidated-gate requirements for a persisted nonempty exclude (exact leaf ID+side, exclusion precedence in economic evaluation, nonempty group-search request/response); they only record what this runtime demonstrates.

## Disposable campaigns created during acceptance

`2d1f49fa-42eb-4cc9-bcb0-a4d04e72dd89` (ra6), the ra1–ra5 iterations, the exclude-experiment campaigns (`5dc97c41…`, `f4bd73c0…`, `fd4a90e9…`, `c05f14f2…`) and the exclude-UI closure campaigns (`431ccdca…`, `73f4dbfa…`, `a932841a…`) live in the DEV database and reference only test-owned references. Per the handover, references were retired by exact code instead of deleting or rewriting campaign rows; no campaign data outside these test campaigns was modified.

## Evidence reconciliation / NOT_RUN / baseline

- **NOT_RUN:** `AudienceBulkClosureSupplementTests` supplementary cases (bulk engine not part of this handover); the 6 Promotion opt-in skips remain skipped; S08-B not started; schema-1 economic execution not run.
- **CA offline count reconciliation:** an earlier offline TRX listed 52 CA tests vs. 51 in the recorded suite; the only difference was `Maintenance_registration_is_explicit_and_disabled_by_default`. That test is orthogonal to this handover and was not re-executed; no assertion was changed.
- **Baseline debt unchanged:** 94 Host architecture guard failures, 3 frontend test failures, ProductVariantMatrix baseline failures — none re-run or touched (no affected dependency).
- **Prior evidence preserved:** the accepted 500K lifecycle PASS evidence, `evidence/final-closure/*`, and the six opt-in Promotion skips are untouched; only the host log was appended to by this execution.
- **Host log scan:** all non-2xx entries in `host-5088.log` are the expected negative-path requests (401/403/409/400 from authorization and stale/negative admission probes) plus the known Development "Language bootstrap skipped" startup notice.

## Source and evidence identity

- Source SHA executed: `a575dd85b1469aeea213783892b20b7c2737e367`; the exclude closure was executed against the same running Host binary (build 2026-12-09 12:21, started 12:29), no rebuild or restart.
- Evidence directory: `docs/opencode/tasks/TOOBA-S08-A/evidence/reference-activation/` (this file is the index; all JSON/log/png below it belong to one run sequence).
- No source code was modified in this execution; the worktree diff is evidence-only (see commit for the exact change set).

## Stop

Architect review required. S08-B was not started and production routes were not activated.

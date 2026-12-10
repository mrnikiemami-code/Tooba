# TOOBA-S08-B — B01–B10 acceptance matrix (final)

Implementation source SHA at gate execution: `8beb3c729f324f4b2f727b8adaa5bdd41d45de2b` (branch `opencode/iso-agents-002`, remote verified with `git ls-remote`).
Reviewed handover tip: `dbaa86675250ee3b315e268c010e3da5cbe2cd39`. Previous checkpoint: `ca71eb8fae7164af788740ea4e8c1b4f0fed5b6d`.
All commands ran against the existing DEV services (Host :5088 SingleStore dev deployment, Next :3000 prebuilt, PostgreSQL `postgres-db` with `tooba_alpha` / `tooba_marketplace`). Connection strings and DEV passwords are supplied from the verified local configuration and never written to evidence.

## Status summary

| Gate | Status | Evidence |
|---|---|---|
| B01 preflight | PASS | `B01-preflight/` (clean status, SHA, identities, services) |
| B02 build + guards | PASS (delta zero; baseline failures unchanged) | `runtime/build-*.log`, `runtime/host-ownership*`, `runtime/promotion-guards*`, `runtime/frontend-typecheck-s08b.log`, `runtime/host-architecture*`, `runtime/fe-architecture-s08b.log` |
| B03 management browser/API | PASS | `runtime/ca-mgmt*`, `browser/audience-*.png`, `browser/visual-check-s08b.json`, S08-A accepted management evidence |
| B04 member/assignment | PASS | `runtime/ca-private-http*` (real module both editions), `browser/audience-members-*`, `browser/audience-assignment-dialog-*` |
| B05 bulk API/scale | PASS | `runtime/ca-bulk-provider-{alpha,marketplace}*`, `runtime/promotion-provider-{alpha,marketplace}*`, dependency diff below |
| B06 campaign mixed tree | PASS | `runtime/campaign-mixed-tree*`, `runtime/campaign-http*`, `runtime/campaign-auth*`, S08-A exclude UI evidence |
| B07 typed eligibility | PASS (schema-0 behavior intact, schema-1 execution closed) | `runtime/eligibility-postgres*` both editions |
| B08 UI locales/overflow | PASS (automated); owner visual confirmation pending | `browser/` (13 checks), FE suites below |
| B09 cleanup | PASS | `B09-cleanup/cleanup-journal.json` |
| B10 reconciliation | PASS with pre-existing baseline carried | this file, `runtime/host-architecture-s08b.trx`, `runtime/fe-architecture-s08b.log` |

## B02 — build and guards

| Command (abridged) | Result |
|---|---|
| `dotnet build src/backend/Host/Tooba.Host.Tests/Tooba.Host.Tests.csproj -p:UseSharedCompilation=false` | 0 errors |
| `dotnet test ... --filter FullyQualifiedName~HostModuleEndpointOwnershipTests` | 3/3 passed |
| `dotnet build src/backend/Modules/Promotion/Tooba.Promotion.Tests/...` then test `PromotionArchitectureGuardTests` | 3/3 passed |
| `npm run typecheck` | exit 0 |
| Prebuilt `.next` (BUILD_ID newer than every changed frontend file) served unchanged; Next refreshed on :3000 only after it stopped | `runtime/next-3000-s08b.log` |
| `dotnet test ... --filter FullyQualifiedName~Tooba.Host.Tests.Architecture` | 1371 passed / 94 failed / 1465 total — failure set is a strict subset of the recorded 97-name baseline (0 new names; 3 baseline names now pass) |
| `npm run test:architecture` | 8 passed / 3 failed — identical pre-existing baseline (`FE-FOLDER-001`, `FE-FOLDER-002`, `FE-SIZE`) |

## B03 — management lifecycle (real HTTP, both editions)

`runtime/ca-private-http-s08b.trx` — 6/6 passed (`[InlineData(false)]` alpha/`tooba_alpha` + `[InlineData(true)]` marketplace/`tooba_marketplace`).

| Assertion | Result |
|---|---|
| POST create normalizes code, persists 3 real registry labels, revision 1 active | PASS |
| Duplicate code → 409 `customer-audience.conflict` | PASS |
| Labels without the default registry language → 400 `customer-audience.language_invalid` | PASS |
| Active list and resolve agree on the same independent state | PASS |
| PUT labels expectedRevision 1 → revision 2; independent resolve shows new texts; stale revision → 409 | PASS |
| Retire → inactive, revision+1; second retire (stale) → 409 conflict; retire on inactive → 409 `customer-audience.retired`; active list 0; resolve still reports inactive | PASS |
| Reactivate → active revision+1; stale and already-active attempts → 409 | PASS |
| Separate roles: view-only/manage/assign capability revocations and real tuple denials; platform/admin-seller/seller boundaries (from `Real_module_routes...` both editions) | PASS |
| Registry error title resolved for every active culture plus `*` fallback | PASS (recorded in test output) |

Browser: real Host :5088 + Next :3000, real admin identity from `/v1/admin/dev-context`; references `S08B-UI-LVL`/`S08B-UI-GRP` created through the real API with fa/en/ru labels, listed and retired non-destructively (see B09).

## B04 — member/assignment (real HTTP, both editions)

Same TRX (6/6). Covered: admission from real Order checkouts; level set/replace with closed+current periods; group add/remove; no-op add returns `changedCount 0` without a duplicate period; stale customer revision → 409; retired target assignment → 409 `customer-audience.retired`; exact scoped member page/filter/paging (21 rows → 20+1); foreign owner/market/tenant rejection; owner outage (tuple fault) → 503 `admin.authorization.unavailable`; assignment history current + closed via `GET /assignments/{customer}?currentOnly=false`; independent reread after each step.

Member/assignment candidate routes: 45-route inventory (3 owners × 15 operations) asserted exactly, six new `assignment-candidates` routes with owner prefix, page cap 20, hydrate cap 1..20, dedupe/empty rejection, market/seller scope isolation, `order.view` + `customeraudience.view` authorization, body-owner spoof ignored.

## B05 — bulk lifecycle and scale

| Suite (both editions) | Result |
|---|---|
| `AudienceBulkProviderTests` incl. `AudienceBulkClosureSupplementTests`: interruption rollback, expiry/confirm single terminal outcome, bounded worker drain, fairness/idle, 15K+500K measured cleanup | 21/21 + 21/21 |
| `CampaignCustomerProviderTests` six opt-in cases (typed save/market binding, delta replay, all-matching rollback/retry, 15K, 500K, sparse large selection) | 6/6 + 6/6 |
| Measured cleanup | alpha: 15000→9 rounds/115 ms, 500000→251 rounds/4958 ms; marketplace: 15000→9 rounds/181 ms, 500000→251 rounds/5441 ms |

Dependency diff vs reviewed tip `dbaa86675` for CustomerAudience/Order/Promotion backend: only additive candidate files (`AudienceCandidateDirectory.cs`, `AudienceCandidateEndpoints.cs`, port + DI + csproj). The bulk engine, Order filtering and Promotion selection code are unchanged, so the previously accepted 500K evidence required no repeat beyond the supplement re-run above.
Replay semantics: prepare/commit replay returns byte-identical receipts in the same suite (`BulkAsync`); cancel asserted; changed-population/revision conflicts are covered by the module fingerprint tests and the supplement's expiry race.

## B06 — campaign mixed include+exclude (real HTTP)

`runtime/campaign-mixed-tree-s08b.trx` 1/1, `runtime/campaign-http-s08b.trx` 2 passed (existing seller isolation + mixed tree), `runtime/campaign-auth-s08b.trx` 2/2 both editions.

| Assertion | Result |
|---|---|
| PUT tree with include root(direct + membership_level) and exclude root(customer_group leaf as direct child of the exclude root) → 200, campaign revision 2 | PASS |
| Independent reopen from a fresh Host/factory instance returns the exact 5 persisted nodes with exact IDs, sides, parents and kinds (exclusion leaf rendered on side `exclude`) | PASS (raw response captured in TRX output) |
| Stale campaign revision save → 409 `promotion.authoring.revision_conflict` | PASS |
| Wrong trusted market (deployment market TR vs campaign IR) → 400 `campaign.validation`; missing trusted market → 503 `admin.authorization.unavailable` | PASS |
| Retiring the referenced group keeps historical tree display (GET 200 still yields the leaf) and blocks new admission (save → 400 `campaign.validation`) | PASS |
| 20+1 paging and narrow nonempty group search with exact counts | PASS (candidate/member routes; search `totalCount` assertions) |

Direct API vs UI comparison: the successful UI save path is the same `PUT /v1/{admin|seller}/promotion-campaigns/{id}/customer-targeting/tree` contract with the same authorized owner/actor/market/revision; S08-A `exclude-ui-acceptance.json` records the UI request/response and this gate re-proves the contract independently.

## B07 — typed eligibility (real Postgres, both editions)

`runtime/eligibility-postgres-s08b.trx` 2/2. Real `CampaignCustomerMembershipDirectory` reads the persisted tree; real `AudienceMembershipDirectory` probes persisted membership rows in the edition scope (SingleStore platform scope `(store-alpha, IR, null)`; Marketplace seller scope `(null, IR, seller)`).

| Assertion | Result |
|---|---|
| Untyped campaign with no tree → factory returns null (schema-0 eligibility unchanged) | PASS |
| Eligible buyer (level + direct set, no exclusion) → true; excluded buyer (also group member) → false (exclusion priority) | PASS |
| Include `all`: level without direct membership → false; Party-ID substitution for the trusted CustomerUserId → false | PASS |
| Exactly 2 owner probes per buyer evaluation (one per typed leaf), each on the buyer identity; no population enumeration | PASS |
| Economic Party-ID path on a typed campaign → `campaign.validation` (schema-1 activation stays closed) | PASS |
| Owner outage → `campaign.validation`, never a silent match | PASS |
| Wrong market/seller factory call → rejected | PASS |
| Unknown negative exclusion leaf with `not_in` → false (cannot widen) | PASS |
| Retired include reference → no buyer admitted | PASS |

## B08 — UI locales and overflow

| Check | Result |
|---|---|
| fa (RTL) + en + ru (LTR) at 1440/768/480/360; `scrollWidth <= clientWidth`, no page errors | 12/12 checks, 0 overflow (`browser/visual-check-s08b.json`) |
| Reference list renders real registry labels for the current locale | screenshots `browser/audience-{fa,en,ru}-*.png` |
| Members panel + assignment dialog open, search typed via keyboard | `browser/audience-members-*`, `browser/audience-assignment-dialog-*` |
| Denied member read renders the localized failure state without false success | `browser/audience-members-denied-fa-1440.png` |
| Focused regressions | adapter 4/4, grid 101/101, customer-targeting 60/60, S07 13/13 |

## B09 — cleanup

`B09-cleanup/cleanup-journal.json`: `S08B-UI-LVL` and `S08B-UI-GRP` retired by exact id (revision 1→2); active search returns 0; history retained; no hard delete or broad SQL. Every automated fixture deleted its journaled exact IDs, asserted absence and removed its journal (0 residual journals, 0 unfinished operations).

## B10 — reconciliation and baseline

| Baseline item | Delta |
|---|---|
| 94 Host architecture guard failures | None — current 94 failed names ⊆ recorded 97-name baseline (3 baseline names now pass) |
| 3 FE architecture guards (`FE-FOLDER-001/002`, `FE-SIZE`) | None — identical names |
| `ProductVariantMatrixTests` | Pre-existing failure, untouched dependency; not re-run, not waived |
| Required cases hidden under skip | None for B01–B10; two opt-in sketches (CampaignCustomerAuthorizationHttpTests) were executed with their documented opt-ins (2/2) |

Schema-1 economic execution remains explicitly outside S08-B; the typed eligibility contract is exercised only through its independent `MatchesCustomerAsync` boundary.

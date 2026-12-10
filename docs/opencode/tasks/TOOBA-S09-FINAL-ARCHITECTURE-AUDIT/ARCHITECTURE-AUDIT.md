# TOOBA-S09 — Final S08 closure and architecture/performance audit

- Base SHA: `5cca436910ef2e398b6560e62bb27bb756858626` (required base; fast-forward only)
- Runtime evidence basis: source `554563595623d367cb5644237ccdcbf5a07c9494`, evidence commit `9387c9e0ab00d76a4579e47c8efc4ad96caf3144`
- Source delta between the evidence run and this base: **zero** (`git diff 554563595..5cca43691 -- src/` is empty; the later commits are docs-only). Accepted S08 runtime evidence therefore applies unchanged; this audit performed **source review first** and ran no build/test.
- Method: exact candidate diff inspection (`git diff dbaa8667..HEAD -- src/`), owner-path and project-reference inspection, contract/cap trace, and reuse of the committed S08 evidence. No new test framework, no speculative refactor, no runtime repeat.

## PART A — S08 membership boundary decision

| # | Decision | Verification against source | Status |
|---|---|---|---|
| 1 | Any number of membership levels may be defined | No per-kind quota exists: `AudienceMaster.Create` validates only code/labels (`AudienceMaster.cs:48-60`); list/create have no count cap; the 256-node limit is campaign topology (`CampaignCustomerTargetTree.MaximumNodes`), not level count | VERIFIED |
| 2 | At most one current level per customer per owner scope | Partial unique index `ux_audience_current_level` on `(tenant_key, market, seller_key, customer_user_id)` where `kind = 1 AND "to" IS NULL` (`AudienceAssignmentPeriodMapping.cs:26-28`; migration `20261208070532_InitialCustomerAudience.cs:104`) | VERIFIED |
| 3 | Assigning another level closes the previous period and preserves history | `ApplyBatchAsync` ends the current period before starting the new one (`AudienceAssignmentDirectory.cs:79-87`); browser F07c plus owner history showed closed LVL + current LVL2 with revision 4 | VERIFIED |
| 4 | Customers may belong to multiple groups simultaneously | Group uniqueness is per reference: `ux_audience_current_group` includes `reference_id` (`AudienceAssignmentPeriodMapping.cs:29-30`; migration line 105) | VERIFIED |
| 5 | Campaigns may target multiple membership levels | Tree validation permits repeated `membership_level` leaves; the editor wraps multiple picked levels into an `any`-group (`campaign-customer-tree-editor.tsx:172-179`); admission chunks ≤200 (`CampaignCustomerMembershipDirectory.cs:37-40`) | VERIFIED |
| 6 | Promotion consumes current membership; it does not calculate qualification | `AudienceMembershipDirectory.ProbeAsync` returns membership only when the master is active and a period has `to IS NULL` (`AudienceMembershipDirectory.cs:18-31`); `CampaignCustomerEligibilityPolicy` only probes and boolean-composes (`CampaignCustomerEligibilityPolicy.cs:39-110`) | VERIFIED |
| 7 | Automatic qualification, purchase rules, upgrade/downgrade, expiration and renewal belong to the future Customer Loyalty Club | No qualification/points/tier/upgrade/downgrade/renewal source exists (repository grep finds none); the only expiry path is staged bulk-operation cleanup (`AudienceBulkExpiryWorker`), never membership expiry | VERIFIED (not implemented, by design) |
| 8 | Promotion development remains independent of the future Loyalty Club | Promotion references only `*.Contracts` of existing modules (`Tooba.Promotion.Infrastructure.csproj:22-31`); CustomerAudience has no Promotion reference; no loyalty type exists to depend on | VERIFIED |

No Loyalty Club code was added. Residual Marketplace seller browser acceptance and owner visual acceptance remain explicitly pending.

## PART B — AQ-01…AQ-08 audit (task definitions)

Canonical quality-gate dimensions (`docs/opencode/ARCHITECT-QUALITY-GATE.md`) are mapped where they overlap; the labels below follow the S09 brief.

| AQ | Standard | Verdict | Evidence |
|---|---|---|---|
| AQ-01 | Module boundaries and contracts | PASS | Layering: Endpoints → Application → Domain, Contracts stable; foreign access is Contracts-only (`CustomerAudience.Application.csproj:10-13`, `Infrastructure.csproj:12-15`, `Endpoints.csproj:9-14`, `Promotion.Infrastructure.csproj:22-31`). No foreign DbContext appears in CustomerAudience or Promotion (grep empty). Cross-module seams are contracts: `IAudienceCandidateDirectory` → `IAdminCustomerSelectionSource` (`AudienceCandidateDirectory.cs`), `ICustomerAudienceMembershipEligibility` / `ICustomerAudienceDirectory` (`CampaignCustomerMembershipDirectory.cs:29-67`). Shared ordered batching lives in `BuildingBlocks.Grid.OrderedSelectionBatches` (used by both engines) |
| AQ-02 | Endpoint purity | PASS | Candidate routes authorize, validate shape/caps, dispatch MediatR and map results only (`AudienceCandidateEndpoints.cs:26-57`); no DbContext/SQL in endpoint projects (grep empty); canonical owner mapping at `AudienceEndpoints.cs:21-42` with thin handlers |
| AQ-03 | Transactions, concurrency and idempotency | PASS | Explicit assignment: serializable transaction + revision-guarded state (`AudienceAssignmentDirectory.cs:25-54`; `AudienceCustomerState.cs:33-44`) + DB uniqueness. Bulk: serializable commit, fingerprint and target-revision checks, committed receipt replay without touching customers (`AudienceBulkCommitDirectory.cs:37-56`), stable operation UUID and expiry/cancel semantics; worker lifecycle serializable (`AudienceBulkLifecycleDirectory.cs:119`). Evidence: supplement interruption/expiry-race/replay tests (21×2) and browser F12b durable replay |
| AQ-04 | Authority, tenant, seller, market and edition isolation | PASS | `AudienceAccess.RequireAsync` derives actor/owner from the route authority, checks edition/tenant, resolves seller vs admin-seller, and fails closed (`AudienceAccess.cs:24-70`); operation→permission map at 25-33; candidate scope comes only from the authorized grant (`AudienceCandidateEndpoints.cs:33-35,48-50`); campaign seller-owner and market binding fail closed (`CampaignCustomerAccess.cs:44-110`, `CampaignCustomerEditStore.cs:224-234`); missing/unknown market → unavailable, never a fallback |
| AQ-05 | Observability | PASS (with tracked gap) | Stable semantic error catalogs (`AudienceErrorCatalog.cs:10-17`; `PromotionErrorCatalogContributor.cs:21-29`); standardized problem responses with `traceId`/`correlationId` (captured 403/400 payloads in S08 evidence); module-call tracing for effective access (`CampaignCustomerAccess.cs:122`); structured worker logs with target/failure isolation (`AudienceBulkExpiryWorker.cs:63-80`). Gap tracked under debt: no domain audit/outbox event is emitted for membership mutations; traceability relies on HTTP correlation IDs, receipts and provider instrumentation in tests |
| AQ-06 | Migration safety | PASS | Two additive explicit migrations (`20261208070532_InitialCustomerAudience`, `20261208080101_AddAudienceBulkOperations`) with uniqueness/index guards; no `EnsureCreated`/startup `Migrate` in module source; provider tests assert the migration is applied (`AudienceBulkProviderTests.cs:358`). DEV schema applied via the existing migrator only |
| AQ-07 | Background worker safety | PASS | Opt-in registration only (`CustomerAudienceModule.cs:28-29`); tenant/edition/connection identity verified against the poll target before work (`AudienceBulkExpiryWorker.cs:39-46`); bounded passes (20 × 2000 rows) with a 200-row interactive cleanup limit (`AudienceBulkLifecycleDirectory.cs:17-18`); per-target and per-cycle failure isolation; invalid interval refuses to start. Supplement tests prove bounded drain, fairness, idle path and one-terminal-outcome expiry race |
| AQ-08 | Performance and scalability | PASS | See cardinality/request-budget table; server-side enforcement of page 20 / hydrate 20 / admission 200 / delta 200 / batch 200; large selections are streamed and staged by the owner (`OrderedSelectionBatches`, `AudienceBulkStagedCustomer`); measured 15K/500K drain remains accepted (alpha 9/251 rounds, 500K ≈5.0 s; marketplace 9/251 rounds, ≈5.4 s) and is not invalidated because no dependency changed |

## Cardinality and request-budget audit (affected data paths)

Client-side retention means what the browser holds after the call completes. "Total" = authorized population size.

| Data path | Max requests | Request cardinality | Response cardinality | Client retention | DB behavior | Worst case vs total |
|---|---|---|---|---|---|---|
| Candidate page (`queryAdapter`) | 1 | page ≤20, filters refused | ≤20 rows + exact total | current page only | Order aggregate count + page + bounded hydrate; ServerSide paging | O(page); one aggregate scan server-side |
| Member list / reference list / history | 1 per page | page ≤20, search ≤128 | ≤20 rows | one page | indexed scoped queries, repeatable-read snapshots | O(page) client |
| Explicit target resolution (`readTargets`) | ≤1 hydrate + ≤20 history GET per batch of 20 | ids ≤20 distinct | hydrate ≤20; each history = current periods ≤20 | touched identities only | hydrate by id list; single-statement current-period read per identity | bounded by explicit selection (≤200), **not** by total |
| Explicit confirm (`POST /assignments`) | 1 | ≤200 identities with revisions | ≤200 receipt rows + changedCount | receipt count only | one serializable transaction; admission ≤200; period writes O(n) | O(n≤200) |
| Uncheck / cancel (explicit) | 0 | — | — | local pending map | none | O(1) |
| Bulk preview | 1 | filter only (no IDs) | counts + fingerprints | counts/fingerprints | predicate normalized by Order; count query | O(1) client; DB count O(N) indexed |
| Bulk prepare | 1 per retry | filter + frozen preview | operation id/revision/expiry/count | receipt scalars | serializable stage of up to matched (streamed in 200s) | client O(1); server staged O(matched) |
| Bulk commit / cancel | 1 / 1 | selection identity + expected revision | authoritative changed/matched count | scalars | serializable commit, receipt replay path | client O(1) |
| Campaign tree read/save | 1 | ≤256 topology nodes; no customer IDs | ≤256 nodes | definition only | one row read/replace under campaign lock | O(nodes) |
| Campaign picker references | 1 per page or local filter (≤20 total options) | page ≤20 | ≤20 rows | page/options | scoped reference list | O(page) |
| Campaign session candidates/selected/probe/delta/select-all | 1 per action | page ≤20; probe ≤20; delta ≤200; select-all = filter + fingerprints | page ≤20; delta receipt | page + session counters | session-bound reads; streamed staged matching | client O(page/≤200); server streamed |
| Promotion runtime eligibility | 1 probe per typed leaf per buyer | buyer identity + reference | boolean | none | single-statement owner probe | O(leaves), never O(population) |

Invariant checks (all satisfied):
- Browser page/probe ≤20 — `AdminCustomersGridReader.cs:111,164`, `AudienceCandidateEndpoints.cs:44`, `CampaignCustomerPagePolicy.cs:10,13-14,20`, client constants (`server-selection.ts:3`, `audience-candidate-api.ts:27`).
- Explicit mutation ≤200 — `AudienceAssignmentDirectory.cs:25,62`, `AdminCustomersGridReader.cs:150`, `CampaignCustomerDeltaPolicy.cs:9,13`.
- Large selections server-owned — `OrderedSelectionBatches.cs:7-19`, `AudienceBulkStagedCustomer`, streaming `ReadMatchingCustomerUserIdsAsync`.
- All-matching sends a filter — bulk `preview`/`prepare` carry filter+fingerprints only; browser network log shows no ID arrays for the bulk path.
- No browser page-chasing/unbounded accumulation — no loop over pages in feature code (grep); `audience-population.ts` reads one page plus touched identities only.
- No N+1 proportional to total population — all per-identity reads are bounded by the ≤20 probe or ≤200 explicit cap.
- No duplicate selection engine — shared dialog/adapter contract plus shared `OrderedSelectionBatches`; owner-local persistence/receipts by module policy (`docs/architecture/S08-SELECTION-REUSE-AUDIT.md`).
- No authorization fallback — every owner failure maps to denied/unavailable, never permissive (`AudienceAccess`, `CampaignCustomerAccess`).

Observed run budget (S08 evidence, multi-action browser run): 89 `/v1` requests total — 24 candidate queries, 7 one-ID hydrates, 5 one-ID explicit assignment POSTs, 6 bulk calls, 12 member-page requests (zero beyond page 1), 8 current-only history reads, 34 reference calls. No request carried more than one identity.

## Reused acceptance evidence (not repeated)

- 45-route/6 real-HTTP both editions; management lifecycle both editions; candidate contract both editions (`docs/opencode/tasks/TOOBA-S08-B/evidence/runtime/`).
- Audience bulk provider 21×2 including 15K/500K measured drain; Promotion provider 6×2.
- B06 mixed include/exclude HTTP (both editions) and B07 typed eligibility over real Postgres (both editions).
- Correction-closure frontend suites (typecheck, 27 focused, grid 101, targeting 60, S07 13), browser F01–F18 evidence, network log.

## Actual defects and debt delta (compared by violation, not by test name)

- New source defects found in this review: **none**.
- FE size debt delta vs the S08-A baseline: `AppGridSelectionDialog.tsx` 835 → 840 (+5 lines, above the 800 new-file threshold). All other size/folder violation values are byte-identical to the S08-A run (`admin-api.ts 1399/1002`, shipping panel 1210/884, three OVERSIZED_GROWTH files, eight pre-existing NEW_OVERSIZED files). The three failing guard names and their violation paths are otherwise unchanged.
- Host architecture: the 94 failing guards are the same name set recorded before (strict subset of the 97-name baseline; 3 baseline names now pass). No S08 source path participates in those failures.
- `ProductVariantMatrixTests`: pre-existing failure, untouched dependency; not re-run, not waived.

## Remaining architecture debt

1. `AppGridSelectionDialog` size debt (840 lines) — +5 introduced by S08 corrections; targeted structural cleanup recommended before further growth.
2. Pre-existing FE oversized files (admin-api.ts, shipping/returns/story screens, delivery panels) and the two folder guards — unrelated to S08, uncertified.
3. 94 pre-existing Host architecture guard failures (EOL/legacy modules).
4. No domain audit/outbox event for audience membership mutations (observability gap, not an approved S08 requirement).
5. Explicit assignment has no durable operation identity; ambiguous transport failure requires authoritative reread and is surfaced in the UI (accepted design, documented in the correction closure).
6. Explicit 200-identity selection costs up to ~210 HTTP calls (10 hydrate + 200 current-history reads); bounded by the explicit cap and deliberately not full-population. A batch revision read is a possible future optimization, not required now.
7. Maintenance worker is disabled by default and its live cadence is proven by tests, not a long-running DEV observation.

## Residual UAT limitations (carried, unchanged)

- F02: Marketplace seller live browser acceptance NOT_RUN (SingleStore deployment; no second deployment permitted). Static navigation/header tests and dual-edition backend coverage exist.
- F14: the browser trace contains empty-search reference requests only; the small picker filters locally. The nonempty owner search request/response is recorded at API level (`evidence/correction-closure/f14-owner-search.json`); a large-picker nonempty network query was not demonstrated.
- Owner visual acceptance remains pending.
- Schema-1 economic execution remains explicitly out of scope and guarded (`CampaignCustomerEligibilityPolicy.MatchesAsync` refuses typed targeting on the economic Party-ID path).

## Readiness for S10

Source architecture is ready to proceed: module/contract boundaries, endpoint purity, transactional/idempotent mutation semantics, scope isolation, migrations, worker safety and the performance invariants all pass source review with reused runtime evidence; the eight S08 membership decisions hold in source. Conditions carried into S10: do not implement the Customer Loyalty Club; keep schema-1 economic activation guarded; track the listed debt and residual UAT explicitly; the +5 dialog size debt should be paid down before adding further shared-dialog complexity.

**STOP_FOR_ARCHITECT_REVIEW** — S10 not started. No application source was modified by this audit.

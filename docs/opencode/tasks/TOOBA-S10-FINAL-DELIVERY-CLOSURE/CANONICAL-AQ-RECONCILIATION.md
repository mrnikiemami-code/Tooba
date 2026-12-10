# TOOBA-S10 — canonical AQ-01..AQ-08 reconciliation

Standards source: `docs/opencode/ARCHITECT-QUALITY-GATE.md` (canonical eight gates). The S09 operational checklist (module boundaries, endpoint purity, transactions, isolation, observability, migrations, workers, performance) is preserved in `docs/opencode/tasks/TOOBA-S09-FINAL-ARCHITECTURE-AUDIT/ARCHITECTURE-AUDIT.md`; it is **not** canonically labeled acceptance. This document reconciles the actual S08-affected source and evidence against the canonical gate. Verdicts below are worker findings; canonical acceptance requires the architect-authored review and machine receipt.

## Canonical matrix

| Canonical gate | Worker verdict | Evidence and exact source refs | Open issue |
|---|---|---|---|
| AQ-01 Central multilingual architecture | PASS (scoped) | Feature resources fa/en/ru with culture lookup and fallback (`src/frontend/lib/i18n/customer-audience-messages.ts`, `customer-audience-messages.test.ts`); registry locale/direction/culture drive the screen (`features/admin-customer-audience/index.tsx`, members panel `Intl` formatting); server error titles resolved from the active Language Registry for every active culture plus `*` fallback (S08 HTTP test output, `evidence/runtime/ca-private-http-s08b.trx`); browser F15 shows actual fa/en/ru strings and F16 shows `rtl`/`ltr` at four widths (`evidence/correction-closure/`). No feature-local locale authority or hard-coded FA/EN authority in the S08 scope | Shared legacy `AppDataGrid` chrome still ships fa/en resource defaults (pre-existing platform debt documented in `docs/architecture/PROMOTION-REFERENCE-SCALE-DECISIONS.md`); not introduced by S08 and not certified here |
| AQ-02 Clean backend layering | PASS | Domain invariants and period rules (`AudienceMaster`, `AudienceCustomerState`, `AudienceAssignmentPeriod`); Application ports/use cases; stable Contracts; Infrastructure directories; thin endpoints; localized error catalogs (`AudienceErrorCatalog.cs:10-17`); permission and transaction boundaries traced in S09 audit | none in scope |
| AQ-03 Clean frontend layering | PASS | Routes compose only (`app/admin/customer-audience/page.tsx`, `app/vendor-panel/customer-audience/page.tsx`); feature owns behavior (`features/admin-customer-audience`); typed clients/adapters own transport (`audience-api.ts`, `audience-candidate-api.ts`, `audience-bulk-api.ts`, `audience-assignment-adapter.ts`); shared components render (`AppGridSelectionDialog`, `AppMultiSelect`, `AppDataGrid`); domain policy server-owned (eligibility in Promotion/owner modules) | none in scope |
| AQ-04 CQRS | **BLOCKED (canonical)** | The 13 canonical audience operations dispatch MediatR (`ISender`) with `Result` semantics (`AudienceEndpoints.cs`), but the two S08 candidate read routes call the Application port directly and construct `Result.Success` in the endpoint: `src/backend/Modules/CustomerAudience/Tooba.CustomerAudience.Endpoints/Admin/AudienceCandidateEndpoints.cs:35` (`candidates.ReadCandidatePageAsync`) and `:49` (`candidates.ReadByUserIdsAsync`), injecting `IAudienceCandidateDirectory` at `:28`/`:41`. No MediatR query exists for these reads; the endpoint is the handler. | Genuine handler/mediator bypass on `/assignment-candidates/query|hydrate`. Substantive correction is architect-owned (add the two bounded queries + handler through the existing `AudienceOperation` pipeline, or record a formal read-model exception). Not corrected by this executor |
| AQ-05 Component reuse | PASS | Reuses `AppGridSelectionDialog` + `AppGridServerSelectionAdapter`, `AppMultiSelect`, shared grid and i18n registry; no second picker/selection engine; shared ordered batching `BuildingBlocks.Grid.OrderedSelectionBatches` used by both owners; policy locked in `docs/architecture/S08-SELECTION-REUSE-AUDIT.md` | shared-dialog size debt below (AQ-07) |
| AQ-06 Physical folder and namespace ownership | PASS (scoped, with platform debt) | Feature files live under `src/frontend/features/admin-customer-audience/**`; routes compose; backend files inside canonical module capability folders; no cross-feature deep imports at module level. The feature imports header helpers from route-layer modules (`audience-api.ts:6-7` → `app/admin/admin-api.ts`, `app/vendor-panel/seller-api.ts`) | The same deep-import convention exists in other features (admin-customers, admin-promotions, admin-dashboard). Stable shared-entrypoint extraction is platform-wide debt, not an S08-specific new violation |
| AQ-07 Responsibility and source-size discipline | **OPEN / FAIL (canonical)** | Existing guard `npm run test:architecture` remains red with the same three names; actual violation list unchanged except the dialog: `AppGridSelectionDialog.tsx` guard run reports 840 > 800 (`evidence/correction-closure/test-architecture.log`; S08-A baseline 835), current physical `wc -l` 839. All other violation values identical to baseline (`admin-api.ts 1399/1002`, shipping panel 1210/884, etc.). No exception or baseline change was made | +5 lines of S08-attributable growth on a pre-existing oversized shared component. Architect-owned structural cleanup; guard must stay unmodified |
| AQ-08 Module separation and clean Host | PASS | Contracts-only foreign references (`Tooba.CustomerAudience.*.csproj`, `Tooba.Promotion.Infrastructure.csproj:22-31`); no foreign DbContext (grep empty); no Host production change in the entire S08 scope (only Host test files); Host remains composition-only | none in scope |

## Actual remaining blockers (canonical)

1. **AQ-04 mediator bypass** — two candidate read routes (`AudienceCandidateEndpoints.cs:35,49`; port injected at `:28,41`). Owner: architect. Effect: canonical CQRS gate cannot pass as-is.
2. **AQ-07 open size debt** — `AppGridSelectionDialog.tsx` 840 vs 800 (guard) / 839 physical; the guard is red pre-existing and S08 added +5. Owner: architect (structural cleanup; no baseline change authorized).
3. **AQ-01 shared-grid centralization** and **AQ-06 stable-entrypoint conventions** are carried platform debt, not new S08 violations; they require an architect decision if canonical certification is pursued at platform scope.

## Performance and cardinality confirmation (source inspection)

- Page/probe max 20: `AdminCustomersGridReader.cs:111,164`; `AudienceCandidateEndpoints.cs:44`; `CampaignCustomerPagePolicy.cs:10,13-14,20`; client `server-selection.ts:3`, `audience-candidate-api.ts:27`.
- Explicit mutation max 200: `AudienceAssignmentDirectory.cs:25,62`; `AdminCustomersGridReader.cs:150`; `CampaignCustomerDeltaPolicy.cs:9,13`.
- Large selection server-owned: streaming `ReadMatchingCustomerUserIdsAsync`, staged `AudienceBulkStagedCustomer`, `OrderedSelectionBatches.BatchSize=200`.
- All-matching sends filter + operation identity: bulk selection identities carry fingerprints and counts; no ID population (browser network evidence).
- No unbounded browser enumeration or population-dependent client memory: no page loops in feature source; one page + touched identities ≤200; corrected closure evidence: 89 requests, zero member pages beyond page 1, seven one-ID hydrates, five one-ID explicit assignments (architect recount: 22 reference calls + 5 other).
- No duplicate selection engine: shared adapter contract and shared batch primitive; owner-local persistence by policy.
- 15K/500K evidence reused unchanged (no affected dependency): audience provider 21×2 with drain rounds 9/251 (≈5.0 s alpha, ≈5.4 s marketplace). These are cleanup/drain measurements over real CustomerAudience PostgreSQL with a synthetic Order stream, not end-to-end selection latency or live 500K browser population.

## Remaining acceptance items

| Item | Status | Reason / next action |
|---|---|---|
| Marketplace seller browser acceptance | NOT_RUN | Existing deployment is SingleStore; no Marketplace Host may be created. Dual-edition backend and static nav/header tests exist. Requires an authorized Marketplace UAT environment |
| Large reference picker, nonempty server-side search | **PASS (executed in S10)** | 21 disposable groups forced the paginated grid; `search=S10P-2` returned `totalCount 2` with exact codes; fixtures retired 21/21 and campaign deleted (`large-picker-acceptance.json`) |
| Owner visual acceptance | PENDING (owner) | Requires owner confirmation; automated fa/en/ru and RTL/LTR checks pass |
| Shared dialog size debt | OPEN | AQ-07 above; architect-owned cleanup |
| Existing architecture baseline failures | RECORDED | Host 94 failing guard names unchanged (strict subset of the 97 baseline); FE 3 unchanged names with the actual violation list compared, not just names |

## Business boundaries preserved

Unlimited level definitions; at most one current level per customer per scope (unique partial index); multiple simultaneous groups (reference-scoped uniqueness); historical periods retained (replace/remove/clear end periods); Promotion consumes current membership only. No Loyalty Club code; Schema-1 economic execution remains guarded (`CampaignCustomerEligibilityPolicy.MatchesAsync` refuses typed targeting on the Party-ID path).

## Owner UAT checklist

1. Open `http://localhost:3000/fa/admin/customer-audience` (fa, en, ru) — manage references, labels, retire/reactivate, members, assignment dialog.
2. Configure the existing Host as the SingleStore DEV deployment; confirm the preview URL below renders.
3. Campaign mixed include/exclude save and reopen through `/fa/admin/promotions/design-preview?s08Campaign=<draft id>`.
4. Confirm the residual Marketplace seller UI in an authorized Marketplace UAT environment.
5. Accept or reject the two canonical open items above (AQ-04 mediator bypass, AQ-07 dialog size).

## Preview

- Admin audience: `http://localhost:3000/fa/admin/customer-audience` (en/ru locale prefix supported; optional `?sellerPartyId=<guid>` admin-seller scope)
- Promotion campaign targeting preview: `http://localhost:3000/fa/admin/promotions/design-preview` (existing design-preview route)
- Services verified healthy at evidence time (`s10-services-and-sizedebt.txt`).

## Architect review gate

- Tool self-test executed: `architect-review-gate.cjs --self-test` → **PASS (positive fixture + 14 negative controls)**; log committed (`architect-review-gate-self-test.log`).
- Prepared inputs: `ARCHITECT-REVIEW-INPUTS.json` (this directory) with actual base/candidate/evidence SHAs and evidence blob IDs.
- Gate run status: **NOT_RUN** — no architect-authored `ARCHITECT-REVIEW.json`, no issued v1.1.0 `ACCEPTANCE-MATRIX.json` for this custom S08 package, and no independent architect decision exist. Nothing in this task asserts ACCEPT or a successful gate receipt.

## S10 final validation amendment (corrections at `b3f242c0`)

- **AQ-04 status: PASS**, superseding the earlier BLOCKED finding. `AudienceCandidateEndpoints.cs` now injects `ISender` and dispatches `ReadAudienceCandidatePageQuery` / `HydrateAudienceCandidatesQuery`; handlers live in `Tooba.CustomerAudience.Application/Assignments/Queries/AudienceCandidateQueries.cs` and return `Result<T>` through `AudienceOperation`, preserving scope and caps. New tests: `AudienceCandidateQueryTests` (bounds/scope/error, directory untouched on invalid input) and the `AudiencePresentationTests` mediator-injection regression; 4/4 passed.
- **AQ-07 status: PASS (scoped)**, superseding the earlier OPEN/FAIL. `AppGridSelectionDialog.tsx` is 795 guard-counted lines (physical 794) and `ServerAllMatchingPanels.tsx` 95 (physical 94); the dialog no longer appears in the size-guard violation output. Remaining `FE-FOLDER-001/002` and other oversized-file violations are unchanged pre-existing unrelated debt; no guard/baseline change.
- Everything else in this document remains as recorded; the two canonical blockers are resolved and no longer block S10 delivery.

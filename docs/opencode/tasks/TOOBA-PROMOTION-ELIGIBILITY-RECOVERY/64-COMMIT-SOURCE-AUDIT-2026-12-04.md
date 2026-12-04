# TOOBA Promotion Eligibility — 64-Commit Source Audit (2026-12-04)

**Audit status:** SOURCE AUDIT RECORDED; implementation remains PARTIAL. Build, test execution, database migration application and runtime acceptance were NOT RUN in this audit.

**Repository:** mrnikiemami-code/Tooba  
**Branch:** opencode/iso-agents-002  
**Audited range:** 7740f3199136e01b86c8304e347b9eb70f2f01c1 → ef46c2cd1b83a20dda438639767439fd4fbb8df3  
**Compare result:** 64 commits ahead, 0 behind; 165 changed files; +13,240 / -563 lines (13,803 changed lines).  
**Method:** GitHub commit comparison and direct source/document inspection at the audited HEAD. This is not a local worktree diff and does not certify runtime behavior.

## 1. Executive conclusion

The 64 commits form a substantial, coherent Promotion eligibility authoring workstream; they are not merely a UI-only change. They include owner-approved condition decisions, a React design preview, reference-query and SQL-boundary changes, a large Promotion-owned authoring foundation, durable large-selection edit sessions, migrations, tests/guards and recovery documentation.

The key distinction is:

- **Backend authoring foundation:** materially present in source, including campaign/rule/version identities, typed condition nodes, CQRS handlers, authenticated admin/seller routes, normalized selection sets and sparse edit sessions.
- **React conditions UI:** a meaningful owner-specific preview/editor and reference picker are present, but the campaign screen still uses fixture-backed React state. The UI is not yet connected end-to-end to the durable Promotion draft, condition-tree and selection-edit-session APIs.
- **Acceptance:** no build, automated test run, migration application, live API proof or measured 500,000-member performance proof was established by this audit.

Do not discard or recreate the work already present. Continue from this exact branch tip and close the identified integration gaps.

## 2. Exact change inventory

| Area | Files | Added | Deleted |
|---|---:|---:|---:|
| Architecture documentation | 3 | 349 | 0 |
| Task and recovery documentation | 6 | 1542 | 0 |
| OpenSpec | 1 | 21 | 0 |
| Backend Promotion | 82 | 9726 | 27 |
| Backend Catalog | 12 | 231 | 86 |
| Backend Party | 10 | 111 | 0 |
| Backend Offer | 8 | 124 | 1 |
| Backend Host | 6 | 123 | 6 |
| Backend Fulfillment | 3 | 29 | 0 |
| Backend Payment | 3 | 28 | 0 |
| Backend StoreContext | 1 | 5 | 1 |
| Frontend Promotion preview | 18 | 886 | 183 |
| Frontend Design System | 5 | 59 | 258 |
| Frontend feature APIs | 3 | 0 | 0 |
| Frontend i18n | 3 | 0 | 0 |
| Other frontend | 1 | 6 | 1 |

**Total:** 165 files, +13,240 additions, -563 deletions.

### 2.1 Migration source files

Eight additive Promotion migration source files are present in the audited range. Each has its Designer counterpart; the Promotion model snapshot is also updated.

- 20261204120000_PromotionConditionAuthoringFoundation
- 20261204121000_PromotionConditionMembershipCount
- 20261204122000_PromotionAuthoringRuleSchema
- 20261204123000_CommercialCampaignAuthoring
- 20261204124000_PromotionScalarConditions
- 20261204125000_PromotionReferenceSetConditions
- 20261204126000_PromotionQualifyingQuantity
- 20261204127000_PromotionSelectionEditSessions

These are source artifacts only. No claim is made that they were applied to either existing DEV database.

### 2.2 Test and architecture-guard source files

15 test/guard source files are added or changed in the comparison range. This is evidence that test coverage was authored or adjusted, not that the tests were executed.

- src/backend/Host/Tooba.Host.Tests/Architecture/PromotionModuleAmsc001W2StructureGuardTests.cs
- src/backend/Host/Tooba.Host.Tests/Architecture/PromotionModuleAmsc001W3CertGuardTests.cs
- src/backend/Host/Tooba.Host.Tests/Architecture/PromotionModuleAmsc001W3R3CertGuardTests.cs
- src/backend/Host/Tooba.Host.Tests/PromotionReferenceQueryBoundaryTests.cs
- src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/CommercialCampaignAuthoringTests.cs
- src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/PromotionAuthoringDraftCqrsTests.cs
- src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/PromotionAuthoringInvariantTests.cs
- src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/PromotionAuthoringMigrationMetadataTests.cs
- src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/PromotionConditionTreeCqrsTests.cs
- src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/PromotionMembershipCqrsTests.cs
- src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/PromotionQualifyingQuantityTests.cs
- src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/PromotionReferenceSetConditionTests.cs
- src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/PromotionScalarConditionTests.cs
- src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/PromotionScalarReferenceAdmissionTests.cs
- src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/PromotionSelectionEditSessionTests.cs

## 3. What the 64 commits implemented

### 3.1 Owner-approved product and condition design

The initial design commits record the owner's 19 condition types and their boundaries:

1. Offer
2. Variant
3. Brand
4. Category
5. Seller
6. Market
7. Currency
8. First purchase
9. Past order count
10. Past purchase amount
11. Cart amount
12. Cart line count
13. Cart total quantity
14. Cart weight
15. Shipping method
16. Payment method
17. Weekday
18. Time-of-day range
19. Qualifying purchase quantity

The design also records nested AND / OR / NOT groups, store/seller scope constraints, direct and dynamic Offer selection, and separation of recurring benefit behavior from eligibility. Existing owner-approved architecture/task documents remain authoritative; this audit does not redefine those decisions.

### 3.2 React conditions preview and editor

The comparison includes a dedicated owner-condition model and UI sources:

- owner condition type/operator metadata and validation;
- condition editor and typed controls;
- dynamic Offer/Variant selector and variant-attribute UI;
- reference picker and visible-page label resolution;
- condition summary and read-only rendering;
- rule-management and preview tree-builder changes;
- Persian/English preview text resources.

The shared AppGridSelectionDialog is reused by the owner reference picker. Reference page size is 20 and the picker configures a 300 ms search debounce.

**Important source-level gap:** the campaign screen initializes campaigns from PREVIEW_CAMPAIGNS and keeps campaigns/draft in React useState. Save/lifecycle actions update that in-memory preview state. This is not durable campaign authoring.

The owner picker still accepts and emits OwnerRef[]; its displayed selected count is derived from value.length. This is not the new server-owned selection-set count. The durable edit-session API is not called by the current picker. Therefore cross-page selection, server-authoritative count and bounded delta behavior are not yet proven end-to-end in React.

An existing generic design-system AppConditionBuilder is present at src/frontend/design-system/app-condition-builder/AppConditionBuilder.tsx. The new owner-specific editor uses a separate OwnerConditionEditor and its own OwnerCondition model. This audit does not assume the generic builder is a drop-in replacement; the architect must explicitly decide whether to extend/reuse it or document why the typed Promotion editor remains separate. Do not create a third builder.

### 3.3 Reference APIs, SQL filtering and module ownership

The commits add or modify owner-module reference queries and adapters for Catalog, Party, Offer, Payment, Fulfillment and StoreContext.

Notable source changes include:

- Brand search filtering/projection/order/limit moved into the Catalog query before materialization; the legacy result cap is retained.
- Category search is performed in SQL and only matching rows plus required ancestors are fetched in bounded ID batches. The no-search full-tree behavior is intentionally distinct from the new paged promotion picker.
- A new Catalog reference reader supports paged brand/category/product/variant reference reads.
- Party seller reference queries, Offer exact-ID/list references, active Payment references and canonical Shipping references are exposed through their owning modules.
- Configured allowed-market references are carried through StoreContext/Offer without replacing the existing effective-market semantics.
- Promotion feature reference transport is typed and bounded; selected visible-page references can be resolved in one owning query rather than an N+1 sequence.

**Performance limitation:** source filtering is materially improved, but actual PostgreSQL query plans, rows read, index inventory, Unicode/case/fallback parity, p50/p95 latency and realistic 500k-product/1k-seller load remain unmeasured. Do not call the 500k target proven.

### 3.4 Promotion-owned backend authoring

The backend changes are concentrated in the Promotion module and preserve Promotion as the owner of its authoring/persistence behavior.

The source adds or extends:

- CommercialCampaign and independent campaign rule identity;
- composable PromotionDefinition isolation from legacy definitions;
- PromotionVersion with revision/state;
- PromotionConditionNode tree and typed scalar, reference-set and qualifying-quantity operands;
- Promotion-owned Application ports, commands, queries and handlers;
- Infrastructure stores, mappings, adapters and DI registration;
- thin Promotion admin and seller authoring endpoints with authorization/seller scope;
- expected-revision and concurrency handling;
- migration/model snapshot and behavior/metadata tests.

The inspected authoring endpoint surface includes draft create/read, condition-node append/read, campaign rule append/read, and selection edit-session begin/read/page/probe/delta/confirm/cancel operations.

The source does **not** establish a complete campaign/condition editing product workflow. In particular, full condition-node update/delete/reorder, all campaign metadata update/duplicate/archive/delete operations, and complete dynamic-selector persistence are not proven by the inspected authoring surface.

No promotion evaluation, publication or financial execution behavior is enabled by this authoring slice. Keep that boundary intact.

### 3.5 Durable large selection and edit sessions

The backend now has a version-owned PromotionConditionSelectionSet with:

- stable selection-set identity and reference kind;
- normalized membership rows keyed by selection_set_id/reference_id;
- server-owned count and revision;
- a maximum static membership cardinality of 500,000 (singleton equality/direct-target constraints remain stricter);
- bounded membership reads of at most 20 IDs;
- membership probes of at most 20 IDs;
- edit deltas of at most 200 IDs, validated through owner lookups.

PromotionSelectionEditSession captures base version/set revisions and stores sparse staged overrides. An absent override inherits the base set; staged true/false rows represent selected/unselected. Confirm applies the delta transactionally and advances revisions; cancel removes the overlay without mutating the base set. Expired-session cleanup is present as a bounded store operation and is invoked opportunistically from edit-session creation.

This is the right architectural direction for avoiding a 500,000-ID browser payload or cloning the whole set for each edit. However, the React owner picker still holds OwnerRef[] and does not call these session endpoints. No measured 500k-member runtime or concurrency/load proof exists.

## 4. Findings that remain open

| Area | Audited source finding | Remaining work |
|---|---|---|
| React persistence | Preview screen uses fixture-backed local state | Connect campaign/rule/version create, read and save to Promotion APIs; independent server reread |
| Condition tree | Append/read CQRS exists | Complete update/delete/reorder and targeted subtree editing with revision semantics |
| Selection UI | Picker uses OwnerRef[] and client-derived count | Connect begin/page/probe/delta/confirm/cancel session APIs; server count; cross-page state; no full ID arrays |
| Dynamic selectors | React selector UI exists | Persist typed dynamic predicates and validate their domain semantics in Promotion |
| Campaign lifecycle | Campaign/rule create/read operations exist | Complete required basic-field edits and lifecycle operations without bypassing domain rules |
| Localization | Registry culture/direction is consumed by picker shell; owner labels/controls still contain fa/en-specific types and dictionaries | Resolve all UI labels and grid resources through central Language Registry and all registered language resources; do not treat registry support as proof translations exist |
| Shared builder | Generic AppConditionBuilder exists separately | Decide reuse/extension versus justified typed Promotion-specific editor; prevent a third parallel builder |
| Reference scale | SQL-side filtering and bounded API source exist | Inspect real SQL plans/indexes and measure realistic large data, including broad searches and deep pages |
| Runtime integrity | Migration/guard/test source exists | Execute final candidate tests, architecture guards, provider/EF parity, API authorization/concurrency and both-edition runtime checks |

## 5. Eight architecture standards — source audit only

These are not certified PASS results. The following is the architect's source-level disposition; all runtime/guard execution evidence remains NOT RUN.

| Standard | Source-level disposition | Closure still required |
|---|---|---|
| AQ-01 — localization/registry | PARTIAL | Owner-condition labels/controls still fa/en-bound; verify all registered language resources and fallback behavior |
| AQ-02 — domain/module ownership/security | SOURCE PRESENT, RUNTIME NOT RUN | Independently verify actor/seller/edition ownership, transaction and unauthorized access paths |
| AQ-03 — feature API boundary | PARTIAL | Reference transport exists; connect feature UI to authoring/session transport without route-local persistence logic |
| AQ-04 — CQRS | SOURCE PRESENT, RUNTIME NOT RUN | Execute command/query tests and verify no endpoint bypasses Application/domain invariants |
| AQ-05 — shared UI/adjacent consumers | PARTIAL | Shared selection dialog is reused; resolve condition-builder reuse and regression-test existing dialog consumers |
| AQ-06 — canonical folders/namespaces | SOURCE/GUARD CHANGES PRESENT, NOT RUN | Execute exact path/namespace and migration metadata guards on the final candidate |
| AQ-07 — size/cohesion/guards | NOT CERTIFIED | Review component cohesion and execute all size/architecture guards; do not weaken limits |
| AQ-08 — cross-module boundaries | SOURCE BOUNDARIES PRESENT, RUNTIME NOT RUN | Verify Contracts-only cross-module access, owner query authorization and no foreign DbContext/schema joins |

## 6. Recovery and branch-history reconciliation

The earlier recovery checkpoint's 13-commit / 33-file report ending at fa3640d was accurate for that earlier recovery slice. It is historical and is not the current branch tip.

The current active branch was verified at ef46c2cd. The 64-commit range audited here begins at 7740f319 and includes the later React, reference, Promotion authoring, migration and documentation work. This later range contains frontend files; it supersedes any interpretation that the current branch still has no frontend changes.

This does **not** prove that a prior local uncommitted diff was recovered. The audit proves what is committed and visible on GitHub at the audited HEAD only. The prior local worktree status/diff was not available to this source audit.

## 7. Ordered architect continuation plan

1. Re-read this audit, the owner-approved 19-condition requirements, the 84-case task matrix and the existing 119-case parent matrix. Preserve original matrices; append evidence rather than rewriting expected cases.
2. Connect the current React campaign/condition editor to the Promotion draft/version/tree APIs. Replace fixture-only save/lifecycle behavior with durable writes and independent rereads.
3. Connect the owner picker to the durable selection edit-session endpoints. The browser may hold only the visible page and bounded pending delta; counts remain server-derived. Keep page size 20 and delta batch maximum 200.
4. Persist dynamic Offer/Variant selector predicates as typed Promotion-owned domain data; do not expand dynamic predicates into hundreds of thousands of IDs.
5. Complete condition-tree update/delete/reorder and required campaign metadata operations with domain invariants, expected revisions and authorization.
6. Complete all-language Language Registry integration and decide the shared AppConditionBuilder reuse boundary.
7. Perform the architect's full source review against AQ-01..AQ-08, existing guards, contracts, namespaces, module ownership, migration model/snapshot and both-edition constraints.
8. Only after source completion, issue OpenCode one bounded execution task for focused tests, architecture guards, final build and authorized migrations on both existing DEV databases. Use existing Host/ports/databases only; no new branch/worktree/Host/port/database. Record actual backup, migration, test, build and runtime evidence. No production mutation.

## 8. Explicit non-claims

- No build was run in this audit.
- No automated test or architecture guard was executed in this audit.
- No migration was applied to SingleStore or Marketplace DEV databases.
- No Host/Next restart was performed.
- No end-to-end React-to-authoring API persistence was demonstrated.
- No 500,000-member load, memory, query-plan or latency measurement was performed.
- No eight-standard acceptance or final feature acceptance is claimed.

## Appendix A — all 64 commits in the audited range

- 82fa435536 — docs(promotion): record owner-approved 19 conditions and direct/dynamic Offer selector design
- 71a6ce3f36 — docs(promotion): approve shared selection conditions 02–07
- 2224847f53 — docs(promotion): approve first purchase scope and bounded server-side pickers
- 934e38a7a8 — docs(promotion): approve historical purchase count and multi-currency spend conditions
- 3e87d26a50 — docs(promotion): approve shared cart metrics at platform or single-seller scope
- 4da5f43781 — docs(promotion): approve shipping set operators and recurring time conditions
- eafaf69796 — docs(promotion): finalize condition designs and recurring benefit separation
- 12810eaf66 — feat(promotion-preview): start owner-approved conditions card layout and rule guards
- 4b58b3e780 — feat(promotion-preview): implement nineteen typed condition authoring forms and bounded reference selection
- 71249dcb02 — feat(promotion-preview): reconcile owner references and condition summaries for build review
- 7821c4e31e — docs(promotion): prepare bounded conditions build-validation draft and case coverage
- b9c91cc742 — feat(promotion-preview): standardize condition pickers and protect rule authoring boundaries
- 3827586b52 — feat(references): add bounded owner queries, localized errors and selected-page resolution
- 3a47da45b4 — docs(promotion): refresh bounded validation draft for owner reference endpoints
- 39319d909f — fix(catalog): filter legacy brand and category searches in persistence
- c584c835fc — fix(offer): fail closed on unresolved effective market
- 3f558b76fb — feat(store-context): expose scoped configured market references without changing effective market
- 4f32890c07 — refactor(promotion): place bounded reference transport in feature and localize picker resources
- 8cdf5a5538 — docs(promotion): authorize DEV migration scope and bind durable selection design before dispatch
- 7e39339048 — feat(promotion): add version-owned condition and indexed membership foundation
- 447fb7060c — feat(promotion): implement bounded version-locked membership persistence operations
- 61ed871460 — fix(promotion): align new EF model snapshots with certified domain namespaces
- 278322cb30 — fix(promotion): harden membership rollback and add offline EF migration verification
- 713ef5f4a6 — fix(promotion): resolve picker resources from central registry culture
- 32e5bbc6c0 — fix(promotion): distinguish stale authoring revision from legacy rejection
- 4e6bb0929c — fix(i18n): centralize shared grid resources and picker culture
- b302bf4e57 — feat(promotion): owner reference admission and scoped membership CQRS
- a9001d8a89 — test(promotion): guard membership admission and exact lookup batches
- d06e9c1855 — test(architecture): enumerate exact promotion command and query homes
- 2abd41ff46 — feat(promotion): isolate composable drafts from legacy execution
- 935103219d — Add scoped composable promotion draft creation and independent read
- 4535fd35b6 — Add revision-serialized condition tree authoring and bounded reads
- d04d485351 — Enforce unary NOT in domain and cover tree authoring CQRS
- 7732c33381 — Record consolidated promotion architect audit and remaining work ledger
- 84f2a6a0f7 — Enforce condition tree capacity and persisted seller ownership for admission
- b12fb12117 — Add commercial campaign ownership for independent promotion rule drafts
- 404520e0d4 — Persist typed scalar promotion condition operands with owner admission
- 0aaad9f504 — Separate campaign queries and cover scalar scope and currency boundaries
- 10a41abaed — Repair literal scalar SQL constraint in EF mapping and frozen models
- 08620a8599 — Add five typed reference set conditions and bounded owner lookups
- 0d6b2e4ee6 — Add typed qualifying quantity conditions with scalable membership
- cfc22fdc2c — Allow qualifying quantity nodes to own bounded membership rows
- c3c8db2dff — Complete qualifying quantity readback and architecture migration guard
- d06bcb5ec8 — Permit multi-item qualifying quantity sets and enforce positive thresholds
- f12b990c6f — Correct qualifying quantity SQL invariants and reversible migration
- e90bfe61b3 — Keep qualifying membership helpers outside the EF persistence model
- 4edf107c56 — Rebuild qualifying quantity migration with explicit reversible SQL
- 06fcb047e5 — Add version-owned selection sets and cancellable edit-session schema
- 311cc77569 — Align selection-set unique index and frozen model metadata
- eda2f71db8 — Implement bounded Promotion selection edit sessions and CQRS operations
- c54f95848f — Fix selection edit lifecycle and test atomic session workflow
- 5575686311 — Complete tracked entity cleanup for selection edit transactions
- 8c19e6c6bb — Expose authenticated Promotion draft selection session endpoints
- afaa686699 — Harden selection session scoping and lifecycle invariants
- b1096d6cf5 — Align endpoint namespace and migration snapshot with selection-set model
- 79cbe6cc3c — Remove obsolete endpoint root file and tighten edit-session predicates
- cb6cf40c5a — Update Promotion invariant and tree tests for explicit selection sets
- f0be8cab20 — Update qualifying-quantity tests for selection-set ownership
- d339a269eb — Correct selection edit cancellation revision assertion
- fa3640d240 — Strengthen selection-set reference-kind integrity constraints
- cb87bb7a76 — docs(promotion): record eligibility recovery checkpoint and outstanding diff gap
- b71e5fab8f — docs(promotion): clarify recovery checkpoint commit and branch lineage
- e27b332c23 — docs(architecture): lock Promotion recovery workflow without Bridge
- ef46c2cd1b — docs(promotion): record no-Bridge recovery and incremental commit workflow

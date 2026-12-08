# S08.1 — Selection reuse audit and owner decision (2026-12-08)

Status: OWNER-DIRECTED / SOURCE AUDIT; S08 OPEN. Audited branch `opencode/iso-agents-002`, head `0fff2e080ace26d04f74ba05f05b1398ef06c32f`. Do not restart S01–S07 or claim fresh runtime evidence.

## Existing verified work and boundaries

- S01–S05: persisted campaign sets, sparse session edits, all-matching, exact delta/replay/cleanup. [Scale evidence](../opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-S01-S05-AUDIT/SCALE-EVIDENCE.md): 5/5 each existing edition, 15k and 500k synthetic Promotion harness (not live HTTP at scale).
- S06: [lifecycle](../opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-S01-S05-AUDIT/S06-LIFECYCLE-FINAL-EVIDENCE.md) 29/29 each edition; [seller isolation](../opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-S01-S05-AUDIT/S06-SELLER-FIXTURE-FINAL-EVIDENCE.md) 1/1 private deterministic Host fixture, not real production seller login. Preserve scope, authorization and receipts; no claim of production outage evidence.
- S07: [final integration](../opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-S01-S05-AUDIT/S07-FINAL-INTEGRATION-EVIDENCE.md) 8/8 focused, 30/30 customer targeting, 101/101 grid, typecheck/build PASS; live population 8; three pre-existing FE architecture debts remain.
- Existing UI: `AppMultiSelect`, `AppGridSelectionDialog`, `AppGridServerSelectionAdapter`, shared grid and condition builder. Existing design `preview-target-customers.tsx` uses a grid dialog for direct customers and small local multiselect for group/level fixture options. Its ordinary design fixture is not a persisted live reference directory.
- Existing authoritative population: `Order.Contracts.Admin.IAdminCustomerSelectionSource` (normalize predicate/fingerprint, count, bounded candidate page, explicit admission and streaming). Never duplicate the Order query, filters, or customer PII.
- Existing Promotion-owned persistence: `ICampaignCustomerEditStore`, `CampaignCustomerEditStore.*`, `CampaignCustomerMatchingBatch`, `CampaignCustomerMatchingOperation`, campaign scope, direct criterion, sparse set and operation receipts. These are NOT generic cross-module database contracts. Never create fake campaigns, expose Promotion tables to CustomerAudience, or move domain rules/foreign SQL to BuildingBlocks.

## Owner-locked component choice

**At most 20 total eligible reference options: use existing AppMultiSelect in local mode. More than 20: use existing AppGridSelectionDialog with paginated server query.** Membership levels and customer-group master references are normally small, and the current design already uses AppMultiSelect for them. This is a UI threshold, not permission to introduce an unrequested business maximum of 20 levels/groups or hardcode fixture data. Determine size from the authoritative scoped total count (not visible/filtered page length or number selected); if unknown, loading, incomplete or above 20, use paginated mode or wait until known, never truncate or silently drop selected/retired values. Choose stable mode while the picker is open; revalidate when reopened. Preserve the existing visual design, search, Select All, compact summary, language registry, RTL/LTR and accessible behavior. For customer populations and group membership assignment use AppGridSelectionDialog with its existing server-selection adapter contract, page <=20, probe <=20, delta <=200, server-owned selection/receipt; no mass customer IDs in browser. Do not create another picker. Small reference catalog is not the same as large membership population.

## Correction of prior checkpoint

`0fff2e080` reused Order but introduced a second bounded enumeration loop in AudienceBulkPreviewDirectory. Extract only truly owner-neutral mechanics from the proven implementation when there are real consumers; preserve existing Promotion persistence/transaction/authorization and test expectations. Classification revision and target revision digest are CustomerAudience-specific and may remain; they are not a replacement for shared filter fingerprint. No broad generic persistence rewrite by default: assess ownership, atomicity and scope before extracting session/receipt policy; each owner retains local writes and receipts. Existing preview is internal, not route-enabled and not accepted. No repeated rebuilding of existing selection features.

## Ordered continuation

1. S08.1: minimal reusable selection primitives; reconcile preview with Order normalization and shared mechanics, freeze UI rules. No change to accepted Promotion behavior.
2. S08.2: verify CustomerAudience build/architecture/EF model parity, generated SQL and explicit migration on both authorized existing DEV editions only (no new DB/port/branch).
3. S08.3: finish module authorization, real HTTP and assignment semantics; all-or-nothing bulk commit with durable operation identity, reauthorization, conflict/replay/cleanup; no repeated public 200-row writes. Reference-centric paged members. Stop for architect/owner review.
4. S08.4: real management UI; retain current design and size-aware existing picker.
5. S08.5: connect shared dialog/adapter to assignment; regression and owner visual review.
6. S08.6: persist typed group/level IDs in Promotion tree with exact scope and active reference admission, save/reopen, retired historical display. Resolve campaign market scope explicitly. Stop for architect/owner review.
7. S08.7: bounded effective membership contract for executable discount eligibility, explicit retired policy, fail closed on owner outage, no cross-module join.
8. S08.8: consolidated evidence, both editions, 15k/500k assignment-specific correctness and performance, localization third language, regression and cleanup. Final review; no S09 until accepted.

Before any new work read this audit, existing code and evidence; search for equivalent implementation first. Record source vs verified state separately. No baseline weakening, no automatic route activation, no new branch/port/database, commit and verify push on existing branch at coherent checkpoints. Local bridge unavailable at audit; tests/migration NOT_RUN.

## S08.1 source correction checkpoint

Extracted the existing Promotion bounded ordered UUID loop to `BuildingBlocks.Grid.OrderedSelectionBatches`. Both the existing Promotion wrapper and CustomerAudience internal preview now use it. Preserve Promotion's capacity, conflict codes, stage/transaction and exact expected count; CustomerAudience supplies its own revision digest and conflict mapping. Order still owns query normalization, scope and customer source. Invalid grid predicates are translated to audience validation errors. Existing Promotion tests unchanged; new common tests authored for unknown total, 0/20/200/201/15k/500k, duplicate across boundary, count drift and cancellation. No shared persistence table, generic session rewrite, route, migration or UI change. Static source only, tests/build NOT_RUN. Next validate with existing provider tests; continue business-owned assignment and reference wiring, not selection infrastructure reimplementation.

# S11 F07 — architect checkpoint

Base: 787d84a3bc79e55250817010b62c82020131de30. Scope: Promotion only; architect branch only. No local checkout or runtime access.

## Implemented source slice
- Existing authorized commercial campaign collection returns a scalar latest-revision summary for at most 20 owner-scoped rows. The count, page, latest revision metadata and limits reads share RepeatableRead; no per-campaign full contract or condition/member hydration. A naked campaign uses draft header metadata.
- Operational grid requests exactly the displayed page; full workspace is fetched only on explicit open. Missing/malformed summaries and short pages fail closed. No fixture substitution, no client-wide list materialization. Full workspace edit checks the newly read lifecycle.
- Unsupported global search, filters, sorts, exports and selection are disabled for the operational grid rather than incorrectly operating on one page; fixture grid behavior remains separate. Scope/type columns were not authoritative on the old operational list and are not fabricated. Server-backed search/sort/filter and genuine scope summary may be restored by a scoped follow-up.
- Regression source tests assert one GET for page 2, zero-cap preservation, owner validation, missing/invalid summary and short-page rejection.

## Remaining F07 acceptance (OPEN / NOT_RUN)
1. Run PostgreSQL DEV provider tests for exact owner, latest revision, no revision, limit mode and deterministic page order; measure SQL count independent of page size (count + page + revision + limits). Verify native grid pagination, empty state, retry, owner switch, write refresh and edit on page 2.
2. Run focused frontend test operational-list.test.ts, existing S11 tests, typecheck and build. No tests executed by architect.
3. CampaignContractStore.BuildPersistedScopeAsync still hydrates all condition members for fingerprint/eligibility and CampaignParticipationTerms still exposes member IDs. Implement revision-bound seller-relevant paged member reads and immutable selection reference/revision/count without weakening the existing acceptance/fingerprint logic (coordinate F05 historical terms).
4. Demonstrate 500,000-member actual-provider evidence (bounded browser payloads, bounded queries/memory, integrity, owner/market/currency/kind/count/revision, stale and foreign references rejected). No 500k claim or F07 closure until evidence.
5. Do not modify baseline/guards, other modules, worker branch or merge without review. Preserve F01/F02 behavior and request/caching fixes.

Status: source slice only, NOT_RUN; F07 not closed.

## Second checkpoint — bounded seller-letter read

- The existing fingerprint verification is unchanged. For seller-letter/current-terms reads, the persisted selection counts and empty-reference check execute in SQL; selection identity, node, revision and count are returned. Inline IDs are limited to 20 total authored members. Legacy offer intersection is checked in SQL for large read-only scopes. Confirmation recipient derivation still uses the original full scope resolver; no fake scope is passed to it.
- New seller-authorized CQRS read `GET /v1/seller/promotion-participation-requests/{requestId}/scope-members`: request owner comes from the established authorizer. Exact letter revision ID, fingerprint, kind, copied set identity, set revision and count must match within RepeatableRead. Page size fixed 20, deterministic persisted ID order, exact page length checked. It returns **authored scope terms for the authenticated recipient**, not a live seller inventory/eligibility projection. No arbitrary condition set or stale revision fallback.
- Seller UI retains existing inline small scopes and lets the recipient explicitly page one large selection at a time. Typed client validates the echoes, size, duplicate/invalid IDs, and rejects oversized inline scopes. Existing shared messages/buttons used.
- Regression source cases cover 41 members / pages 20+20+1, owner rejection, mismatched revision/fingerprint/kind/set/count, and browser metadata-only shape for declared 500,000 members.

## Acceptance still pending
NOT_RUN: actual DEV PostgreSQL 500,000 rows; compile/typecheck and focused tests, existing guards and browser interaction. Measure SQL count and memory; verify 500k last page, foreign/stale revision, owner/currency/market/kind/count against the provider, and list paging. The 500k client fixture verifies protocol only, not provider capacity. Confirmation still enumerates full members in the owning service; seller-specific eligibility filtering (as distinct from the authored letter) needs separate review, and F05 historical snapshots remain fail-closed when fingerprint does not verify. No weakening of acceptance or disclosure of another seller's letter; do not mark F07 PASS or merge on the basis of this source checkpoint alone.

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

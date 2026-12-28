# S13 — Independent architect final-delta review (BLOCK)

Date: 2026-12-28 | Branch: `opencode/iso-agents-002`

- Exact tested candidate and evidence checkpoint as reported by Claude, independently confirmed on remote: `e26c894ba846ed24088714d298afce998fcf5eb8`.
- Delta base: `88880b27aebd2a1d70c3f0f2b1f92357b0e70c03`; compare is ahead 7, 3 changed paths only (29 additions/3 deletions production, 9 added test-fixture lines, 58 additions/1 deletion plan). Earlier architect repairs remain recorded in plan.md.
- Independent decision for final delta: **SOURCE_REVIEW_PASS**. No new product finding in those two technical changes. No production code, tests, migration, matrix, guard or baseline altered by this review.

## Examined changes and technical result

- `src/backend/Modules/Promotion/Tooba.Promotion.Infrastructure/Directories/CampaignEligibilitySnapshotReader.cs` (RuleDescriptor, lines 157–164 and bounded descriptor query lines 216–237): PostgreSQL projection uses parameterized revision IDs and limit, `length(payload::text)` instead of incorrect jsonb translation, narrow no-body projection, work and payload charged before actual payload use. In-memory path remains distinct. No cross-module schema, new per-item query or change of owner/revision authority in this delta.
- `src/backend/Host/Tooba.Host.Tests/CampaignCartPriceIntegrityTests.cs`: valid hierarchy/attribute/primary-category fixture preparation follows existing Catalog guard; no removal of price-integrity assertions. `plan.md` records the actual worker checkpoint and earlier failures, remedies and SHA lineage.
- Worker report at candidate: DEV Prepare/parity for both existing editions, authorized stable Marketplace StoreId and genuine A/B witness (64/64); targeted 90 PASS/0 FAIL/0 SKIP (Promotion 34, Host 24, Offer 32), earlier unaffected results reused, live Redis reported PASS, relevant backend guards PASS, incremental offline Graphify PASS. These are **reported execution results**, not independently rerun from the owner's machine. Neither the prior 316 passes nor the new 90 are summed as unique tests. No additional replay, load test, browser, evidence pack or rebuild requested.

## AQ disposition for the final delta

AQ-01/03/05: NOT_APPLICABLE to these two code/test changes (no locale/error text, frontend, UI or design-system delta). AQ-02/04/06/07/08: final-delta source review satisfies layering, bounded query/read semantics, owner directory, cohesive size, and module/Host separation; the worker's relevant results are documented in plan.md. Full-candidate formal eight-AQ receipt remains unissued: raw evidence and complete mandatory matrix are not independently verifiable from the branch.

## Formal acceptance decision: S13_FORMAL_ACCEPTANCE_BLOCKED

1. **S12 prerequisite receipt missing.** The current S12 task directory contains only plan.md, whose authoritative top status remains OPEN/NOT_RUN and requires successful applicable acceptance before S13. S13's successful two-edition lifecycle, StoreId and owner witness materially resolve the earlier blocker; they do not by themselves prove the remaining S12 requirements (e.g. previously required query-plan/candidate/card coverage and owner-dependent timezone/FX where applicable). No valid S12 acceptance receipt or reusable results for the outstanding clauses were located in its current task directory. Do not rerun work already proven; first recover any already existing valid results from authorized runner records.
2. **Mandatory architect gate not executed / no issued machine-readable matrix in S13 task directory.** Current task directory contains only the integrated plan.md with prose P01–P35/T01–T09; no issued machine-readable matrix, raw evidence commit or executable independent ACCEPT receipt found. Delivery method hard dependency gate §owner directive 2026-11-26 and `docs/opencode/test-infra/ARCHITECT-REVIEW-GATE.md` require exact immutable matrix, actual base/tested candidate/evidence and successful `architect-review-gate.cjs` (and acceptance verifier). This review is BLOCK, not an ACCEPT-shaped JSON. No synthetic/post-hoc matrix, invented raw evidence, simulated exit 0 or waiver. Remote-only architect does not have the owner's checkout or fenced runner outputs.

**Recovery / handoff:** retain the tested candidate, all genuine results, existing scope and closed product-fix cycle. Recover the existing S12 acceptance and immutable S13 acceptance inputs/log references if they exist; otherwise the owner must explicitly resolve the documented acceptance-contract gap. Only required missing checks may be considered, never a blanket rerun. No new worker repair task, no production changes, no economic gate, no Wallet/Order/award, no S14. This records a successful final-delta technical source review, not final product acceptance or `ARCHITECT_ACCEPT_S13`.

## S12 prior technical acceptance recovered (2026-12-28)

Owner provided the earlier architect technical acceptance screenshot at `db95df4262660de15a44d1ae3aa3adff4ea473d4`; commit and ancestry verified, and owner explicitly states S12 accepted. Refer to [S12 review](../TOOBA-PROMOTION-S12-ELIGIBILITY/ARCHITECT-REVIEW.md) for recorded prior acceptance and conditional separate DEV-maintenance decision. S12 product/source repair cycle is closed; do not issue repeat S12 tests solely for this handoff. S12 formal executable independent receipt and S13's own mandatory gate remain unverified; no invented S12/S13 gate PASS or change to economic/S14 status.

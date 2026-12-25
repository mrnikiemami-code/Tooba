# S11 F07 — targeted integrated acceptance handoff

Status: SOURCE CANDIDATE / NOT_RUN / STOP_FOR_ARCHITECT. Executor: Claude, authorized existing DEV only.
Scope: Promotion F07; no S12, no outside-Promotion refactor, no changed guards/baselines, no main.
Operational admin route: /fa/admin/promotions/campaigns (not /fa/admin/promotions).
This merge integrates architect source bef2ddab6c847f7d96546f2856b635c5397da7f6 and worker evidence/test head 14c81609e68392064035dc19e49e1334b599d881.
Fetch and fast-forward only, verify actual remote HEAD and clean working tree; record exact tested merge SHA.
Earlier S11 evidence from 14c81609e68392064035dc19e49e1334b599d881 is provenance, not a new PASS for the merged source.

## Source delivered
- Server-paged scalar campaign list, exact owner/revision and no per-row full contract hydration; only fetch workspace on open.
- Authenticated revision/fingerprint/set-bound seller letter paging (20), metadata-only large terms, current seller relevance as separate projection.
- Direct confirmation distinct/intersection in Promotion SQL, exact member batches <=200, bounded active Offer/Price/Catalog reads; large dynamic confirmation now probes stored selection membership in the owning transaction rather than hydrating its IDs. Preserves conjunction intersection/negative union and general AND/OR/NOT fallback incl. null brand and context.
- No new public browser dynamic selector or cross-module database access. Distinct recipient set retained. Cross-module reads are not a distributed snapshot; product expansion and category fan-out must be measured. No claim of provider performance before measurement. Existing unsupported operational grid global operations stay disabled, not page-local approximations.

## Run fast, fail honestly
1. Follow repository AGENTS.md and immutable S11 acceptance. Compile backend Promotion and run its focused tests: CampaignParticipationStoreTests, StoredScopeMatcherTests, CampaignCustomerProviderTests, ItemScopeResolver tests and existing contract/owner/regression tests; explicitly enable existing authorized DEV provider tests, never count SKIP as PASS. Test on exact merged source; if a mechanical fix is needed, commit it separately and retest affected cases. Report semantics regressions to architect.
2. Run actual DEV 500,000-member test, no inline IDs, first/last page exact count, owner/stale/foreign revision/fingerprint/set/kind/count rejection, cleanup. Also exercise actual confirmation and real Offer/Price/Catalog recipient derivation with direct union/intersection and dynamic large selection; compare exact recipient set against known controlled fixtures, include overlapping vs disjoint category sets, OR/NOT, exclusions, null brand, missing price/Catalog, seller owner isolation and market/currency/channel. Prove no member hydration or ID payload growth, record SQL query count/max rows or batch, elapsed and peak memory including 500k actual-provider evidence; if separate large dynamic provider proof is missing, add test in Promotion scope or report NOT_RUN, do not claim closure. Verify no unauthorized cross-module DB access.
3. Frontend targeted operational-list.test.ts, seller-participation-api.test.ts, existing Promotion mount/request-identity/fixture isolation tests, TypeScript; browser authenticated DEV route /fa/admin/promotions/campaigns page 2, empty/retry/owner switch/write refresh/open-edit, seller letter page and current relevance. Record actual API payload size, request count, seller authorization and returned page. Capture F01/F02 regression evidence on changed paths: atomic rollback, stale 409, snapshot and seller A/B/actor spoof/replay/cache isolation, using existing authorized DEV only.
4. Run unchanged applicable architecture guards; compare 8 pass / 3 pre-existing failures (FE-FOLDER-001 23, FE-FOLDER-002 9, FE-SIZE 15) from prior evidence, no new findings. Final Fast Build once after source freeze per AGENTS.md if required. Do not hide provider skips.
5. Commit/push sanitized evidence to the tested branch, including command lines, exit, PASS/FAIL/SKIP/NOT_RUN counts, run ID, elapsed, exact tested SHA, SQL/payload/memory evidence, cleanup and remote parity. Record gaps, not synthetic PASS. Stop for independent architect acceptance. No automatic phase progression.

F07 source is staged for validation, not independently accepted. F04–F09 other than this source slice and AQ gates remain governed by existing acceptance.

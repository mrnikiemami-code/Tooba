# S11 F01/F02 — architect review checkpoint (2026-12-25)

**Decision: BLOCKED — not architecture ACCEPT.** Source review supports the core F01 and F02 implementation; shared frontend transport/cache correction and independently traceable evidence remain. This is a scoped handoff checkpoint, not a successful machine acceptance receipt or authorization for a subsequent dependent task.

- Worker branch: `opencode/iso-agents-002`
- Issued base: `c18a5f5ca636e06d2d22501bfc59d01e02d9626a`
- Candidate: `837b03a6c802a4d72f135e7d25074a92a36d80c3`; remote branch head independently checked against this SHA.
- Architect parallel branch before this checkpoint: `de7ce5499cd0332a2c03d0e4ad7b074011399ad0` (`architect/s11-f04-f09-parallel`).
- Remote compare: one worker commit, 29 paths, 27 modified and 2 added. Backend production logic unchanged by this worker commit; only two XML documentation comments in the existing Promotion migration.
- Review method: GitHub remote file/commit/compare reads only, at pinned refs; no access to worker local repository, DEV database, server, or raw execution artifacts. Graphify report and DEV proof artifact not present at the candidate commit (remote file lookup failed); no local Graphify or test execution by architect. No push CI workflow runs or combined status entries returned for the candidate. No changes to worker branch, guards, baselines, architecture locks, Host, or immutable task inputs. No merge attempted.
- Read current AGENTS.md, delivery assurance, architect quality gate and delivery method. Reviewed candidate diff and targeted owning source. The complete graph-first, independent runtime, all-AQ and machine review-gate requirements cannot be certified remotely from the available artifacts. Do not treat this checkpoint as the canonical completed ARCHITECT-REVIEW.md/json pair.

## F01 — source corroborated, runtime acceptance pending

- Promotion Endpoints `Authoring/CampaignContractEndpoints.cs:18–55` maps platform, admin-seller and seller owner scopes; workspace mutation goes through `CampaignCustomerAccess.RequireAsync(..., true)` and `SaveCampaignWorkspaceCommand`, not a sequence of browser mutations.
- Promotion Infrastructure `Persistence/CampaignWorkspaceTransaction.cs`: owner transaction uses serializable isolation, rejects existing changes/transactions, commits only after work returns and checks tracker, clears tracker in finally; borrowed store transactions cannot commit/dispose outer transaction. Uncommitted transaction is disposed on failure; concurrency, serialization and documented DB conflicts are mapped.
- `Directories/CampaignContractStore.cs:279–293,341–466`: preserves the previous confirmed/published revision, records supersession; transition checks campaign revision, current revision identity and allowed transition before saving, in a serializable transaction.
- FE `operational/operational-controller.ts:505–565` validates opened revision/owner, maps inputs then uses one saveWorkspace call followed by independent read; lines 273–280 check coherence.
- No new backend semantic change to review in worker diff. The specific live rollback, stale-write and preserved-revision guarantees are reported, not independently executed or proven by a committed raw artifact. Complete CQRS command/validator/project dependency and exact mandatory test-ID acceptance audit remains open.

## F02 — source corroborated, integration correction and proof pending

- `app/vendor-panel/coupons/commercial-campaign-review.tsx:27–91` mounts the same approved workspace and runtime/catalog contexts with seller owner/lane, scoped authenticated request, cancellation and actor-key remount, not a second eight-tab design.
- `approved/partner-runtime-context.tsx`, `api/benefit-offer-selection-scope.ts`, `api/seller-promotion-reference-api.ts` and `operational/operational-catalog.ts` introduce seller-lane transport and route-aware reads. The new reference/selection tests use controlled transport responses; they cannot replace real owner endpoint proof.
- `CampaignCustomerAccess.cs:38–105`: server establishes caller and population seller, actor and permissions, including required global promotion/order read and promotion manage for writes, with server market; no client owner field is authoritative. Reported A/B cross-owner 404 and actor mismatch 403 still require raw runtime evidence.
- Important clarification: although the report says seller has no standalone /confirm endpoint, `CampaignContractEndpoints.cs:22–32,58–64` explicitly maps seller POST /v1/seller/promotion-campaigns/{campaignId}/contract/transitions and authorizes mutation; `CampaignContractStore.cs:378–410` includes transition to confirmed, and `design-preview-screen.tsx:492–509,649–653` uses contract confirmation. Do not infer seller cannot confirm from absence of a standalone /confirm route. Check exact intended lifecycle authority and take the corresponding focused positive/negative test at final validation; no policy change inferred here. F05 remains out of scope.
- Some seller reference types are unavailable/empty in `seller-promotion-reference-api.ts:217–229`; this is not proof of complete operational mapping of every approved tab. Treat unimplemented reference/gift/field/participation connections as F04/F06/F05, rather than closing them via F02 basic authoring proof.

### R1 — confirmed shared frontend transport/cache source gap; preserve architect's existing F08 repair

Expected control: operational request unavailable means fail closed; a result from a previous transport must not display after a request identity change.

Candidate `approved/preview-item-scope-resolution.ts:91–103,118–180,206–245,256–265`: operational request is nullable; null is converted to undefined and passed to API clients, which use ambient admin default request (`api/item-scope-api.ts:127–135,212–215,247–264`). Scope resolution caches ready results on serialized commercial key (includes seller/lane but excludes request identity); request changes restart effect but reuse same-key ready result, and rendered memo does not check request identity. The seller route key remount mitigates actor-switch case but does not make shared hook fail-closed by design. `approved/preview-benefits-workspace.tsx:375` likewise converts missing runtime request to default selection transport. No cross-owner server disclosure is asserted; this is a source-level fallback/stale-read defect, independent of runtime exploitability.

Root cause classification: verified shared transport/cache handling; worker trace not accessible, so why it survived review/testing is unknown. Existing parallel architect F08 code at de7ce549 already includes explicit request identity in the cache and rejects null operational transport (same resolution file around lines 89–156). Do not duplicate or overwrite those changes: architect owns semantic integration, retaining worker seller lane scope and request path with architect's fail-closed/no-stale-snapshot controls. During integrated validation add/retain focused negative cases: explicit null operational transport never invokes ambient admin, old same-key ready result invalidated when request changes, seller scope routes remain seller-owned. Check all related price/roster/selection adapters, not only the one hook. No guard changes or new parallel form. The preventive control is executable transport/context identity coverage; no governance/template change warranted on current known evidence.

## Worker-reported evidence ledger (not independently verified)

| Check | Reported result |
|---|---|
| DEV Marketplace / tooba_marketplace / runId my2bxx4k | 123/123, exit 0; independent workspace read, duplicate-benefit rollback, stale revision 409, confirmed revision retained, replay isolation, A/B owner isolation and forged header rejection |
| Seller reference + selection scope tests | 14/14 |
| admin promotions | 5/5 |
| seller | 13/13 |
| i18n | 36/36 |
| customer targeting + condition builder + mount | 67/67 |
| API/operational admin promotions | 30/30 |
| frontend tsc | exit 0 |
| Promotion Campaign backend filter | 125 passed / 0 failed / 7 DB-gated skipped (not passes) |
| architecture guards | 8 pass / 3 fail, reported pre-existing FE-FOLDER-001 (23 admin files), FE-FOLDER-002 (9 admin-api exports), FE-SIZE (15 files). No changed paths implicated per worker, not independently verified without baseline/candidate logs |
| offline Graphify | exit 0, 68,487 nodes / 267,190 edges / 920 communities; gitignored |

R2 evidence/control gap: `.tmp-dev-dual-edition/f01-f02-proof-result.json` and graph reports are gitignored and cannot be read at candidate SHA. Worker narrative is available, CI statuses/runs are empty through connector. This is a provenance/availability gap, not proof that tests failed or were not run. Executor should publish existing sanitized proof/check ledger (candidate SHA, commands, run ID, per-check results, failures and skips) and baseline/candidate guard output or links to stable authorized artifacts, without committing secrets, DB backups or ignored runtime directories. Do not rerun already captured DEV checks solely for documentation if valid raw evidence survives; rerun affected focused tests on integrated correction and mandatory acceptance checks against final exact candidate. Baseline debt must be distinguished by actual output; no new violations or weakening guard/baseline.

## AQ checkpoint — source corroboration is not a gate PASS

| Gate | Status | Reason |
|---|---|---|
| AQ-01 | NOT_RUN | Shared approved UI/locale wiring and reported i18n tests; actual registry/locale/RTL proof not independently checked. |
| AQ-02 | NOT_RUN | Transaction and owner endpoint source reviewed; complete dependency/validator and raw rollback evidence unavailable. |
| AQ-03 | FAIL | R1 shared operational ambient default/stale cache source issue; correction must survive integration. |
| AQ-04 | NOT_RUN | Endpoint MediatR CQRS boundary source visible; full handlers/validators and mandatory test evidence not audited. |
| AQ-05 | NOT_RUN | Same workspace verified in seller route; adjacent shared reuse and actual UI behavior not fully audited. |
| AQ-06 | NOT_RUN | New transport/test in owning feature; full dependency/folder guard baseline output unavailable. |
| AQ-07 | FAIL | Worker reports three guard failures; baseline attribution remains unverified; final guard receipts unavailable. |
| AQ-08 | NOT_RUN | No Host changes and only migration comments in backend diff; full relevant guard/dependency evidence not verified. |

## Integration handoff (not a merge approval)

The worker and architect branch changed the following ten common paths (remote compare; overlap is not a verified textual conflict):
- `src/frontend/features/admin-promotions/approved/preview-benefits-workspace.tsx`
- `src/frontend/features/admin-promotions/approved/preview-condition-builder.tsx`
- `src/frontend/features/admin-promotions/approved/preview-funding-participation.tsx`
- `src/frontend/features/admin-promotions/approved/preview-item-scope-resolution.ts`
- `src/frontend/features/admin-promotions/approved/preview-items-tab.tsx`
- `src/frontend/features/admin-promotions/approved/preview-participation-derived.ts`
- `src/frontend/features/admin-promotions/approved/preview-scoped-price-data.ts`
- `src/frontend/features/admin-promotions/approved/preview-scoped-price-editor.tsx`
- `src/frontend/features/admin-promotions/approved/preview-set-price-fields.tsx`
- `src/frontend/features/admin-promotions/operational/operational-gift-adapter.ts`

Preserve worker F01/F02 changes and parallel F04–F09 changes; integrate semantically (not whole-file ours/theirs). Keep both branches immutable until authorized integration. Follow current delivery method, immutable mandatory tests and final machine-checked ARCHITECT-REVIEW.md/json receipt, bound to the integrated SHA. No acceptance of F03–F09, S11, or S12 is implied. No automatic next task or infrastructure/orchestration work.

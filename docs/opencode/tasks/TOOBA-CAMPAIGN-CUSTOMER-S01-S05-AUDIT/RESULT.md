# S01–S05 exact-candidate validation result

Status: **BLOCKED_EVIDENCE / not accepted**. Source candidate `219c13cf9` (contains production source `6002d7ac1` and docs `f1c698a61`). Branch `opencode/iso-agents-002`.

## Executed
- Backend `dotnet test Tooba.Promotion.Tests`: **120/120 PASS**, 0 fail (`promotion-tests.log`, TRX `s01-s05.trx`).
- Frontend:
  - `npm run test:customer-targeting`: **PASS**
  - `npm run typecheck`: **PASS**
  - `npm run build`: **PASS**
  - `npm run test:grid`: **FAIL** — legacy source-inspection expectations (`PAGE_SIZES = [10,25,50,100,1000]` and debounce search pattern); no runtime failure proven (`grid-tests.log`).
  - `npm run test:architecture`: **FAIL** — pre-existing FE-FOLDER-001/002 + FE-SIZE (13 identities); no Payment/customer-specific product failure identified (`architecture.log`).
- Migrations applied once through canonical `Prepare` to both `tooba_alpha` and `tooba_marketplace`:
  - `20261206040000_CampaignCustomerMatchingOperations`
  - `20261206043000_CampaignCustomerSessionScope`
  - `20261206045000_CampaignCustomerDeltaReceipts`
  - `20261206050000_CampaignCustomerTargetTree`
  Independent verification both DBs: migration history contains all four; customer tables present including `campaign_customer_matching_operations`, `campaign_customer_selection_sets/members`, `campaign_customer_edit_sessions/members`, `campaign_customer_target_trees`; 6 FKs. No prior successful migration repeated.
- Host :5088 and Next :3000 health 200; SingleStore restored. No new port/Host/DB/branch/worktree.

## Not executed / evidence gaps
- Internal CQRS/provider validation (persisted tree linkage, grant binding/reauthorization, deltas/receipts/rollback/concurrency, independent SQL reread): **NOT_RUN** in this run.
- 15,000 selected and 500,000-scale read/intersection/performance/plans/memory: **NOT_RUN**.
- Active third-registry-locale preview/browser evidence and connected UI: **NOT_RUN**; preview remains fixture-only.
- No public S06 HTTP routes or authorization resolution simulated.

## AQ-01..AQ-08 exact disposition
- AQ-01 Localization: **FAIL** (source audit: local FA/EN preview metadata and missing active third-locale runtime).
- AQ-02 Backend/auth/data: **FAIL** (source audit: real grant resolution/revocation/HTTP negatives absent; provider not executed).
- AQ-03 Frontend ownership: **FAIL** (preview fixture lifecycle is non-durable; connected adapter not executed).
- AQ-04 CQRS/contracts: **NOT_RUN** (internal/provider/HTTP integration unexecuted).
- AQ-05 Shared selector/grid: **FAIL** (`test:grid` red; server-mode/adjacent consumers not executed).
- AQ-06 Architecture/structure: **NOT_RUN** (canonical backend guard and DI resolution not executed; frontend architecture is red).
- AQ-07 Scale/LOC/debt: **FAIL** (scale absent; frontend architecture 13 size identities).
- AQ-08 Contracts/Host boundary: **NOT_RUN** (architecture guard/DI not executed).

## Blockers
F01 session scope/grant reauthorization, F02 durable tree attachment, F03 selected-first scalability and bounded cleanup, F04 registry authority/connected adapter, F05 durable delta/clear receipts exactness, F06 candidate build (mechanical docs corrected), F07 exact-SHA evidence binding, F08 retention worker. No acceptance or machine gate receipt.

Raw: `promotion-tests.log`, `customer-targeting.log`, `grid-tests.log`, `typecheck.log`, `architecture.log`, `build.log`, `prepare.log`, `db-alpha-verify.log`, `db-marketplace-verify.log`.

Preview: `http://127.0.0.1:3000/fa/admin/promotions/design-preview?previewOwner=marketplace-admin`.

STOP_FOR_ARCHITECT.

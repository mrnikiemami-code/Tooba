# S01–S05 final validation — exact candidate 5a92ad76a

Status: **BLOCKED_EVIDENCE / not accepted**. Candidate `5a92ad76ab5414060598d92bfc1867824ec79631`; prior migrations not repeated; no new infrastructure.

## Executed
- `npm run test:grid`: **101/101 PASS**, exit 0 (`grid-final.txt`).
- `npm run test:customer-targeting`: **PASS**, exit 0 (`customer-targeting-final.txt`).
- `npm run typecheck`: **PASS**, exit 0 (`typecheck-final.txt`).
- `promotion-tests` focused/full: **120/120 PASS** (prior exact source; `promotion-tests-final.txt` + TRX `s01-s05.trx`).
- Promotion backend architecture guards: **3/3 PASS** (`promotion-architecture-final.txt`).
- Host architecture/composition/DI focused: **24/25**, one pre-existing failure:
  `AdminPanelCompositionTests.Every_admin_media_dam_handler_invokes_server_authorization` expected 3, actual 5; unrelated media-DAM inventory (`host-architecture-di-final.txt`).
- Frontend architecture: **exit 1**, exact 13 current identities / 23 folder / 9 export; no customer or promotion path in the violations. Baseline file `docs/evidence/TB-TMAR-FE-BASELINE/frontend-source-size-baseline.json` is unchanged from pre-S01 (0af16d4). Current identities are the existing TF-013 set; no baseline/guard edit (`architecture-final.txt`).
- Next build was previously PASS and not repeated; existing Host :5088 and Next :3000 healthy; SingleStore restored.

## Migrations (applied earlier, verified current)
Both `tooba_alpha` and `tooba_marketplace` contain:
- `20261206040000_CampaignCustomerMatchingOperations`
- `20261206043000_CampaignCustomerSessionScope`
- `20261206045000_CampaignCustomerDeltaReceipts`
- `20261206050000_CampaignCustomerTargetTree`
Independent tables: `campaign_customer_matching_operations`, `campaign_customer_selection_sets/members`, `campaign_customer_edit_sessions/members`, `campaign_customer_target_trees`; 6 FKs. No migration repeated in this validation.

## NOT_RUN (no fabrication)
- Real internal provider/CQRS/relational evidence: persisted tree linkage, grant/revocation, delta/clear replay receipts, concurrency/rollback, committed reread via owning queries — **NOT_RUN** (no executable provider harness in this candidate).
- 15,000-selected and 500,000-scale measured SQL plan/latency/memory/cancellation — **NOT_RUN**.
- Third active registry locale browser/API and connected UI — **NOT_RUN** (preview remains fixture-only).
- Public authorized HTTP/S06 surface excluded by handoff.

## AQ-01..08
- AQ-01 **FAIL** (registry/legacy local-label source gaps).
- AQ-02 **FAIL** (real authenticated grant/reauthorization and provider negatives absent).
- AQ-03 **FAIL** (durable feature adapter/connected preview absent).
- AQ-04 **NOT_RUN** (provider/HTTP integration unexecuted).
- AQ-05 **FAIL** (server-mode/adjacent shared selector not executed; frontend architecture red).
- AQ-06 **NOT_RUN** (canonical full backend guards/DI not clean).
- AQ-07 **FAIL** (scale/profile evidence absent; 13 size identities remain).
- AQ-08 **NOT_RUN** (machine review gate not run).

## Evidence
`grid-final.txt`, `customer-targeting-final.txt`, `typecheck-final.txt`, `promotion-tests-final.txt`, `promotion-architecture-final.txt`, `host-architecture-di-final.txt`, `architecture-final.txt`, `RESULT.md`, `s01-s05.trx` local.

Preview: `http://127.0.0.1:3000/fa/admin/promotions/design-preview?previewOwner=marketplace-admin`.

STOP_FOR_ARCHITECT.


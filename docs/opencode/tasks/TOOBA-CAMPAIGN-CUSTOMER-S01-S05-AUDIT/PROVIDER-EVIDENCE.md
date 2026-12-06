# Targeted provider execution — 4 real PostgreSQL tests

Candidate: `f0fea7b1cb5694f002d5220aaa5022c73240ddca`; branch `opencode/iso-agents-002`.
No source/build/migration changes in this validation.

## Verified environment
- Existing container `postgres-db`, existing `127.0.0.1:5432`.
- `tooba_alpha` via existing tenant-alpha connection and `tooba_marketplace` via existing marketplace connection; env opt-in `CONFIRMED_DEV`; env unset after each run.
- Existing Promotion migrations already current; not reapplied.

## Four tests (each edition)
1. `Tree_delta_replay_scope_confirm_cancel_and_independent_reread`
2. `All_matching_rollback_and_concurrent_retry_preserve_exact_membership`
3. `Fifteen_thousand_selected_are_staged_paged_and_committed`
4. `Five_hundred_thousand_selected_are_staged_paged_and_committed`

## Results
- `tooba_alpha`: **Passed 4, Failed 0, Skipped 0, Total 4**, duration **51 s** (compile + run), exit 0.
  - TRX: `customer-provider-alpha.trx`; raw: `customer-provider-alpha.txt`.
- `tooba_marketplace`: **Passed 4, Failed 0, Skipped 0, Total 4**, duration **51 s**, `--no-build`, exit 0.
  - TRX: `customer-provider-marketplace.trx`; raw: `customer-provider-marketplace.txt`.
- Test-owned cleanup is implemented in the harness; no committed membership/receipt cleanup loss observed. No credentials are stored in these artifacts.

## Boundary
This closes the provider harness gate only. Other real Order-provider/authenticated-HTTP/connected-UI evidence and full AQ acceptance remain separate; no S06 was started. Previously passed grid 101/101, Promotion 120/120, typecheck/build and migrations are not repeated.

STOP_FOR_ARCHITECT.

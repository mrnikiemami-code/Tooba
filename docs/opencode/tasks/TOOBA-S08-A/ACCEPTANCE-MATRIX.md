# S08-A final acceptance matrix

Source: `20cb5c203d930f4124d04066e0b4eb4e1a29bec2` (equals `origin/opencode/iso-agents-002` at start of
execution). Branch `opencode/iso-agents-002`. Date 2026-12-09. Services: existing Host `:5088`, Next `:3000`.

Status legend: PASS (executed, asserted), FAIL (executed, failed), NOT_RUN (not executed or unavailable),
BLOCKED (depends on an unmet prerequisite).

## §2 Backend verification (22 items)

| # | Item | Result | Evidence |
| --- | --- | --- | --- |
| 1 | Backend build (`dotnet build src/backend/Tooba.slnx`) | Checked incidentally — the Host test binary built and executed; a dedicated `dotnet build` log was NOT_RUN for this gate (no backend production source changed) | `host-foundation-runtime-final.trx` build outcome |
| 2 | `Tooba.Promotion.Tests` | PASS — 139/0/5 skip | `SCHEMA-1-EXECUTION-DEPENDENCY.md` |
| 3 | `Tooba.CustomerAudience.Tests` | PASS — 52/0/20 skip | `SCHEMA-1-EXECUTION-DEPENDENCY.md` |
| 4 | `MerchandisingCampaignFoundationTests` (real PostgreSQL) | PASS | `evidence/tests/host-foundation-runtime-final.trx` |
| 5 | `MerchandisingCampaignRuntimeTests` (real PostgreSQL) | PASS | same TRX |
| 6 | Marketing pin persisted across sessions | PASS (foundation; unchanged by this gate) | same TRX |
| 7 | Typed target tree persistence (camelCase round-trip) | PASS (runtime) | same TRX |
| 8 | Schema-0 guards unchanged | PASS — no schema-0 sources touched | `git diff --name-only 20cb5c203..HEAD` is empty before this commit; schema-0 guard tables in `SCHEMA-1-EXECUTION-DEPENDENCY.md` |
| 9 | Schema-1 economic execution disabled | PASS (guard preserved) | `SCHEMA-1-EXECUTION-DEPENDENCY.md` |
| 10 | Admission of membership_level / customer_group leaves at save | PASS (runtime) | TRX |
| 11 | Negative operators cannot widen on unknown references | PASS (Promotion suite) | `Tooba.Promotion.Tests` |
| 12 | Empty direct inclusion cannot admit a buyer | PASS (Promotion suite) | `Tooba.Promotion.Tests` |
| 13 | Empty direct exclusion has no effect | PASS (Promotion suite) | `Tooba.Promotion.Tests` |
| 14 | Selected mode rejects incomplete include groups | PASS (Promotion suite) | `Tooba.Promotion.Tests` |
| 15 | Exclusion priority | PASS (Promotion suite) | `Tooba.Promotion.Tests` |
| 16 | Order provider membership probes on real PostgreSQL (alpha + marketplace) | PASS — `AdminCustomerSelectionProviderTests` scope/filter/page/admission against real order population | `evidence/tests/order-*` |
| 17 | Alias/cross-module SQL banned — no cross-module SQL added | PASS (no SQL added; only test code touched) | `git diff --stat` of committed change |
| 18 | `ProductVariantMatrixTests` failure triaged | FAIL (pre-existing) | `evidence/baseline/matrix-at-source-head-20cb5c203.trx` shows the identical failure at `20cb5c203` |
| 19 | Merchant price qualifier enum updated | PASS (assertion corrected to actual `[Base, MerchandisingCampaign]`) | `MerchandisingCampaignFoundationTests` test 17; stale assertion entered `b3d96fed1` (2026-09-19), enum member added `ccc90672d` (2026-09-20) |
| 20 | Path list follows physical namespace layout | PASS (test 21 paths updated to `Merchandising/…` from `1d064a9e0`) | same file |
| 21 | Host Architecture guard suite | FAIL (96 pre-existing) — same 96 fail on the unmodified tree at HEAD | `host-affected-final.trx` (all failed tests are in `Tooba.Host.Tests.Architecture`) |
| 22 | Inactive axis DEV test | NOT_RUN — Skipped (opt-in DEV catalog DB) | `host-affected-final.trx` NotExecuted |

## §3 Frontend

| Item | Result | Evidence |
| --- | --- | --- |
| `npm run typecheck` | PASS — exit 0 | `evidence/tests/fe-typecheck-final.log` |
| `test:customer-targeting` | PASS — 33/33, 6/6, 14/14 | `fe-customer-targeting-final.log` |
| `test:grid` | PASS — 101/101 | `fe-grid-final.log` |
| `test:customer-selection-s07` | PASS — 8/8, 5/5 | `fe-customer-selection-s07-final.log` |

## §6 500K closure

| Requirement | Alpha | Marketplace | Notes |
| --- | --- | --- | --- |
| Schema fixture (real PostgreSQL 16, Testcontainers) | FAIL (teardown) | FAIL (teardown) | Test body aborts in `Fixture.DisposeAsync` → `DrainAsync` with `NpgsqlException` / `System.TimeoutException: Timeout during reading attempt`. |
| Preview 500000 | PASS | PASS | `2752 ms / 2501 cmds` (alpha), `5120 ms / 2501 cmds` (mkt). |
| Stage 500000 | PASS | PASS | `6983 ms / 5003 cmds` (alpha), `6874 ms / 5003 cmds` (mkt). |
| Confirm 500000 | PASS | PASS | peak working set ≤ 135.7 MB (alpha), ≤ 135.4 MB (mkt); managed heap ≤ 21.2 MB. |
| Independent exact reread | PASS | PASS | `711 ms` (alpha), `863 ms` (mkt). |
| Idempotent replay | PASS | PASS | The test's replay path is inside the body before dispose (same run); fulfils before teardown. |
| Member pagination | PASS | PASS | "large member page ... exact admitted total=499999" — exact pagination returned the admitted total on both editions. |
| Receipts | PASS | PASS | Fixture recorded operation rows and status before teardown failure. |
| Bounded teardown | FAIL | FAIL | The drain-timeout is the failing link; it remains within the fixture's existing bounded `DrainAsync` batch loop, but the loop does not complete in the existing read timeout. |
| Zero residual | PASS — verified externally | PASS — verified externally | `recover-residual.sql` + `recover-residual.log`: all six audit tables 0. |
| Elapsed / SQL / memory / cleanup capture | PASS | PASS | captured in `Standard Output Messages`. |
| "PASS only if teardown and independent post-cleanup verification also succeed" | **FAIL** | **FAIL** | Teardown is the unmet conjunct. Test outcome is FAIL by specification; recovery cleanup succeeded independently (see `recovery/RECOVERY-CLOSURE.md` for the identity-verified cleanup protocol). |

The root cause of the Npgsql read-timeout in teardown is **not proven**; the prior SQLSTATE 53200 claim is
carried forward as unproven.

## §7 Outstanding evidence reconciliation

| Item | Result | Evidence |
| --- | --- | --- |
| Frontend tree mount failure | PASS — mount tests 33/33, 6/6, 14/14 | `fe-customer-targeting-final.log` |
| Order provider suite failure | PASS — 1/1 alpha, 1/1 marketplace real PostgreSQL opt-in | `evidence/tests/order-*` |
| NOT_RUN cases | Reconciled — see "Remaining skip/not-run" below | `host-affected-final.trx`, this matrix |
| Host merchandising PriceQualifierKind | PASS — assertion aligned to actual enum after root-cause commit `ccc90672d` (added the `MerchandisingCampaign` member; AuthoredPrice contract still has no campaign scalar) | `MerchandisingCampaignFoundationTests` test 17 |
| Actual source of Host assertion failure | identified: test 17 written `b3d96fed1` one day before the enum member `ccc90672d`; the assertion was never updated for the new member | git history; see EVIDENCE-INDEX |

## Remaining skip / not-run

1. `evidence/alpha-500k` and `evidence/marketplace-500k`: teardown failed → §6 is FAIL by specification
   (the economic behaviour, reread, pagination, receipts all pass; only the drain/teardown conjunct fails).
2. `ProductVariantMatrixTests.Matrix_generation_reconcile_readiness_and_category_impact`: pre-existing failure;
   re-proven at `20cb5c203`.
3. Host Architecture guards: 96 pre-existing failures; not touched; 0 EOL-only changes retained.
4. `CatalogWorkspaceInactiveAxisDevTests`: Skipped by policy (needs DEV opt-in DB).
5. RTL `en` run: the interface `EN` toggle switches the preview chrome but the customers copy served from the
   admin registry remains Persian; true English registry copy requires a registry `en-US` active locale, which
   the DEV `/v1/languages` response does not currently activate. Reported as a limitation, not PASS.

## §8 Deliverables

- Code corrections (two), `MerchandisingCampaignRuntimeTests` fixture repaired to satisfy the pre-existing
  catalog variant schema guard.
- Evidence under `docs/opencode/tasks/TOOBA-S08-A/evidence/` and `recovery/`.
- This matrix and `EVIDENCE-INDEX.md`.
- No new branch, worktree, port, database or schema-1 economic execution. Temporary baseline checkout (not a
  branch, not the `.claude` worktree) used only to prove pre-existence and removed.

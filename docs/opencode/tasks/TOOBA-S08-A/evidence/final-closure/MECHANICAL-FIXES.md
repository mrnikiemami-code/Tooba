# S08-A final closure — mechanical execution fixes (recorded separately)

Date: 2026-12-09. Source HEAD: `e2cbd702a30e2df524ad242b87e23e1008f401e1`. Branch `opencode/iso-agents-002`.
No production source, assertion, architecture guard or test was changed in this window. Only the
execution-side items below were required to run the mandated gates. Every item is narrow and mechanical.

## 1. Stale Host on :5088 replaced by the current-head build

- Observed: the process listening on `127.0.0.1:5088` was an earlier build (pre-`e2cbd702a`); the
  designer-preview admin routes and the correction `7bc8fa930` were not present.
- Action: stopped that Host process and started the current-head DEBUG build on the same Host `:5088` with the
  same DEV configuration. Port, Host, database and Next `:3000` were preserved; no new process shape was added.
- Evidence: `host-stale/host-5088.log` (old), `host-current/host-5088.log` (current), `host-5088-new-build.log`.

## 2. Backend build with the Host still running

- `dotnet build src/backend/Tooba.slnx` failed with MSB3021/MSB3027 file locks while the old Host was running.
  Preserved verbatim as `backend/solution-build-locked-output.log` (334 lock lines).
- After stopping the stale Host, the dedicated build succeeded: `backend/solution-build.log`
  (Build succeeded, 0 Error(s), 546 Warning(s), 11.54 s). No source edited to obtain it.
- The build log's restore step reports `Tooba.BuildingBlocks.csproj` as missing; it is a non-buildable
  no-target placeholder in this tree and is not part of the build graph.

## 3. 500K provider lifecycle environment (test-only opt-in, unchanged code)

- Existing opt-in gate `TOOBA_CUSTOMER_PROVIDER_OPT_IN=CONFIRMED_DEV` was used as designed; the connection,
  DB, host and port guard variables (`TOOBA_CUSTOMER_PROVIDER_CONNECTION/DB/HOST/PORT`) pointed at the local
  `postgres-db` container (`host=localhost`, `port=5432`, password as configured in the DEV container) and each
  run was bound to one edition (`TOOBA_CUSTOMER_PROVIDER_DB=tooba_alpha` / `tooba_marketplace`) with the
  `TOOBA_S08_PG_SYSTEM_ID=7644592530349551654` identity check. No new database or container was created; both
  databases are the existing DEV ones (backups in `backup-preflight.txt`).
- The 15K smoke run used the same opt-in wrapper.

## 4. Marketplace Order provider scope

- `tooba_marketplace` has exactly 3 checkout rows, all under `seller_party_id=22222222-2222-2222-2222-222222222222`.
- Two other candidate seller scopes returned "no checkout customers" (exit 1) and are preserved verbatim in
  `order-marketplace/SCOPE-CORRECTION.txt`; the provider test was then run against the real scope
  `22222222-2222-2222-2222-222222222222` (exit 0, `order-marketplace/test.log`). This is a true value from the
  database, not a synthetic identity; the alpha scope and both editions' passes are in `order-alpha/` and
  `order-marketplace/`.

## 5. psql in-container role

- `psql` inside `postgres-db` needs `-U admin` (container `POSTGRES_USER=admin`). A first zero-residual probe
  without it produced role errors; the recorded evidence uses `-U admin`.

## 6. Exploratory probe campaign cleanup (before the final run)

- An exploratory browser probe created a throwaway campaign (exact identity recorded) that was removed by
  exact-identity `DELETE` of its 3 rows; `browser/probe-campaigns-before-cleanup.txt` and
  `browser/probe-cleanup.txt` record the before/after. No other campaign was touched.

## 7. Acceptance scope selection

- Seller-scoped workspace (`?s08Workspace=1&s08Seller=…`) returns 404 on this Host build: the seller promotion
  routes and the CustomerAudience endpoint module are deliberately unmapped (see §blocker below). The acceptance
  therefore used the real platform scope `?s08Workspace=1` over `/v1/admin/promotion-campaigns`. This is an
  entry-path choice, not an assertion change.

## 8. Not fixed (reported, not repaired)

- `src/backend/Host/Tooba.Host/Program.cs:520` — "CustomerAudience routes remain unmapped until verified schema
  and authority checks." Left as-is (architecture decision; unmapping is not a mechanical fix).
- 94 pre-existing Host architecture guard failures (`host/host-architecture.trx`, all
  `Tooba.Host.Tests.Architecture`), 3 pre-existing frontend architecture guard failures
  (`frontend/architecture.log`), and the pre-existing `ProductVariantMatrixTests` failure
  (`evidence/baseline/matrix-at-source-head-20cb5c203.trx`) were not touched or waived; see the reconciled matrix.

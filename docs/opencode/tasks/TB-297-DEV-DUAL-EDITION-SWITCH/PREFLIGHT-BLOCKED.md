# TB-297 commissioning preflight — BLOCKED before any switch

Candidate `28155a8de6bf87e2ad0e3a57bfae6678ef069fc9`.
PostgreSQL system id `7644592530349551654`; existing DBs `tooba_alpha`, `tooba_marketplace`, `tooba_messaging`.
Existing SingleStore Host :5088 PID `27076` provenance `edition=SingleStore, deploymentId=dev-singlestore, tenantId=store-alpha`; Next :3000 PID `16052`, BUILD_ID `NFIexR0swNsfJAbNUa-lx`; both `/health` and `/fa` 200. **SingleStore remains active.**

## Blocker 1 — pre-existing nonempty Marketplace DB is not owned by this workflow
`tooba_marketplace` already exists with **74 schema relations**, but it is **not current** (e.g. `offer.offer_history` absent) and has no `.tmp-dev-dual-edition/marketplace-provisioning.json` or `prepared.json`.
`powershell -File scripts/dev/switch-edition.ps1 -Action Prepare -NoBrowser` built Host/runner, verified SingleStore status, then refused exactly:
`Nonempty Marketplace DB is not owned by this workflow.` (line 200)
The DB was **not reset, dropped, migrated or backed up by this workflow**; Marketplace provisioning never ran. Per TASK this is the required fail-closed result, not a reason to reset.

## Blocker 2 — task-introduced Host source guards fail
Focused Host tests: **36/38 passed, 2 failed** (MigrationRunner 7/7 passed).
- `Tooba.Host.Tests.Architecture.HostDevelopmentAmcGuardTests.Program_invokes_marketplace_bootstrap_only_in_Development`
  → "MarketplaceDevelopmentBootstrap must remain behind IsDevelopment()" (HostDevelopmentAmcGuardTests.cs:114).
- `Tooba.Host.Tests.Development.MarketplaceSellableSeedBootstrapTests.Host_bootstrap_delegates_the_seed_instead_of_owning_business_data`
  → `Assert.DoesNotContain` found `SaveChanges` (MarketplaceSellableSeedBootstrapTests.cs:86).
Both are architect-owned framework/guard violations in the candidate source; worker made no product changes.

## Mechanical launcher correction (allowed, one)
`scripts/dev/switch-edition.ps1` used `System.Data.Common.DbConnectionStringBuilder`, which rejects the PostgreSQL `Host` keyword (`Keyword not supported: 'Host'.`). Replaced only that parse with a local `Connection-Part` splitter for `Host`/`Database`; connection values remain private and unprinted. No business behavior changed.

## Safe work completed
- SingleStore alpha backup created: `.tmp-dev-dual-edition/tooba_alpha-dcefe7ba5a25465999ec2b801e52f9da.dump`, SHA256 `3D72F9E8208A084A4C526E944793101B48D88FFC019614FAF71AD24FED04DB39`.
- Alpha MigrationRunner status: all 33 module entries `pendingMigrations: []` (zero pending); schema heads current.
- Both one-click launchers fail safely with `Run Prepare once; Switch never builds.` and do not stop the Host or open a browser.
- No product-code changes, no screenshots, no new DB/host, no grants, no Marketplace mutation.

## S01–S12
S01 PASS (alpha preserved/backup/status); S02 BLOCKED (pre-existing unowned nonempty Marketplace DB); S03–S11 NOT_RUN; S12 FAIL (two task-introduced Host guard failures) with health PASS.

## Required architect action
1. Decide/authorize disposition of the pre-existing `tooba_marketplace` (verified backup + explicit adoption or removal), or correct the workflow ownership evidence.
2. Repair the two Host guard violations (`Program` Development guard placement; sellable seed delegating without `SaveChanges`).
3. Reissue commissioning; no reset or product change was made here.

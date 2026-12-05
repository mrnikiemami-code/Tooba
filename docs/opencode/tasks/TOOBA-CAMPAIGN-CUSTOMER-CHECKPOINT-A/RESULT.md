# TOOBA-CAMPAIGN-CUSTOMER-CHECKPOINT-A — result

Status: **BLOCKED_EVIDENCE** — one required metadata case fails; migrations applied and verified, but no checkpoint acceptance is claimed.

- Branch: `opencode/iso-agents-002`; base/HEAD before work `4cbedfbc7d3fdaecc4cdcecbef7daae4064ba0ed`; ancestor `2180b3a5a` confirmed.
- Working tree: pre-existing unrelated evidence files preserved.
- Source compile correction: XML-documentation comments only in Promotion Domain/Infrastructure public and migration members needed by the enforced CS1591 gate; no behavior, schema, test, guard or baseline change.

## Matrix
- A01 Build: **PASS** — affected projects compile (22/23 focused tests executed; one metadata failure below).
- A02 S02 selection domain: **PASS** — CampaignCustomerSelectionSetTests passed in the focused run.
- A03 S03 lifecycle: **PASS** — CampaignCustomerEditSessionTests passed in the focused run.
- A04 metadata: **FAIL** — `PromotionAuthoringMigrationMetadataTests.New_authoring_tables_match_the_frozen_snapshot`: expected index `ix_promotion_condition_selection_sets_promotion...` is absent from the actual model. This is a substantive metadata parity defect; snapshot was not rewritten.
- A05 migrations: **PASS** — canonical `Prepare` applied exactly:
  - `20261205153000_CampaignCustomerSelectionFoundation`
  - `20261205164000_CampaignCustomerEditSessions`
  to both `tooba_alpha` and `tooba_marketplace`.
  Independent PostgreSQL verification: both history IDs present; four tables (`campaign_customer_selection_sets`, `campaign_customer_selection_members`, `campaign_customer_edit_sessions`, `campaign_customer_edit_members`); 4 FKs; 9 indexes in each. Existing rule tables/data preserved.
- A06 preview smoke: **PASS (fixture only)** — existing Next `:3000`, route reachable, customer panel present with 3-role tab list; screenshot `preview-customer-1440.png`. Not connected to S02/S03 persistence.
- A07 gaps: **REPORTED** — no public authorized API, staged admission/full persisted tree/expiry cleanup/independent store provider/15k/500k connected selection or connected UI; NOT_RUN/deferred.

## Focused execution
`dotnet test Promotion.Tests --filter ...` → Failed 1, Passed 22, Skipped 0, Total 23 (TRX `checkpoint-a.trx`).
Promotion architecture guards → Passed 3/3.
Host `:5088` and Next `:3000` use existing infrastructure; no new port/DB/branch/worktree. SingleStore restored.

## AQ disposition (bounded checkpoint)
- AQ-01 build: PASS.
- AQ-02 domain tests: PASS for executed S02/S03 cases; A04 metadata part FAIL.
- AQ-03 migration: DB application PASS; metadata parity FAIL.
- AQ-04 data safety: PASS — additive migrations applied once; no downgrade/manual schema; backups from canonical Prepare retained.
- AQ-05 fixture UI smoke: PASS; connected UI NOT_RUN.
- AQ-06 evidence: PARTIAL/BLOCKED — A04 and deferred cases remain.
- AQ-07 focused architecture guards: PASS 3/3.
- AQ-08 OpenSpec/independent acceptance: NOT_RUN — verification-only, no new OpenSpec; no self-acceptance.

## Preview and identities
- URL: `http://127.0.0.1:3000/fa/admin/promotions/design-preview?previewOwner=marketplace-admin`
- SingleStore Host `:5088`; Next `:3000`; existing PostgreSQL container.
- Raw logs: `focused-test.log`, `architecture-guards.log`, `prepare.log`, `db-alpha-verify.log`, `db-marketplace-verify.log`, `preview-smoke.log`.

## Blockers / next
1. A04 frozen-model index mismatch requires architect repair; not mechanically changed.
2. Independent store-provider write/reread, public authorized API, connected lifecycle, expiry cleanup, scale and connected UI remain deferred to later slices.
3. No S04 implementation performed.

STOP_FOR_ARCHITECT.

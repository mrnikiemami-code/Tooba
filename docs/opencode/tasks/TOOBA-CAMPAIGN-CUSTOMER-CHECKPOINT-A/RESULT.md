# TOOBA-CAMPAIGN-CUSTOMER-CHECKPOINT-A — result (continuation)

Status: **READY_FOR_ARCHITECT_REVIEW** for the executed Checkpoint A cases; independent/deferred slice work remains explicitly NOT_RUN.

- Branch: `opencode/iso-agents-002`; base pulled to `be26d5c2c1a8830086ac145b213c9af58e33dbf4` (architect HEAD `9005bc19c` included).
- Prior unrelated evidence files preserved.
- Source compile correction: XML documentation comments only for CS1591 enforcement; no behavior/schema/test/guard change.

## Matrix
- A01 Build: **PASS**.
- A02 S02 selection domain: **PASS** (focused suite).
- A03 S03 lifecycle: **PASS** (focused suite).
- A04 metadata: **PASS** — new composite FK index test and frozen-model parity now pass; 24/24 focused tests.
- A05 migrations: **PASS** — prior migrations not repeated; only `20261205195000_PromotionSelectionSetForeignKeyIndex` applied once to both `tooba_alpha` and `tooba_marketplace`. Independent history and `pg_indexes` verification show the exact btree index on `(promotion_version_id,node_id,node_depth)` in both.
- A06 preview smoke: **PASS (fixture-only)** — existing Next :3000 route, customer panel/tab list; no connected-selection claim.
- A07 gaps: **REPORTED** — public authorized selection API, staged admission/full tree persistence, expiry cleanup, independent store-provider write/reread, 15k/500k scale and connected UI remain NOT_RUN/deferred.

## Raw evidence
- `focused-test-continuation.log` → `Passed! 24, Failed 0, Total 24`; TRX `checkpoint-a-continuation.trx`.
- `architecture-guards.log` → `Passed! 3/3` (prior applicable guards).
- `prepare-continuation.log` → Promotion current `20261205195000...` both editions; 0 errors.
- `db-alpha-195000.log`, `db-marketplace-195000.log` → history + exact index definition.
- Preview: `http://127.0.0.1:3000/fa/admin/promotions/design-preview?previewOwner=marketplace-admin`; Host :5088, Next :3000 healthy; SingleStore restored.
- Screenshot: `preview-customer-1440.png`.

## AQ-01..08 disposition (bounded)
- AQ-01 build: PASS.
- AQ-02 domain tests: PASS (24/24).
- AQ-03 migration/metadata: PASS.
- AQ-04 data safety: PASS — additive only, backups, no downgrade/manual edits.
- AQ-05 fixture UI: PASS; connected UI NOT_RUN.
- AQ-06 evidence: PASS for this checkpoint; deferred slice gaps explicit.
- AQ-07 focused architecture guards: PASS 3/3.
- AQ-08 independent/OpenSpec acceptance: NOT_RUN — verification-only; no new OpenSpec/self-acceptance.

## Blockers / next
Connected API/UI, independent store-provider tests, expiry cleanup, full tree linkage and 15k/500k scale remain for later slices. No S04 implementation.

STOP_FOR_ARCHITECT.

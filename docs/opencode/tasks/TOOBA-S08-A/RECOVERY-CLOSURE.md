# S08-A exact-identity fixture recovery — closure record

Date: 2026-12-08. Base: fdd9b4b27387e3de7ca8d77aaf2fb5b936b82591 (origin/opencode/iso-agents-002, fast-forwarded, no local source edits for this step).

## Backup
- Fresh pre-recovery backup: `pg_dump -Fc` inside postgres-db, listing via `pg_restore -l`, restore into scratch DB `tooba_prec_run` with `pg_restore --exit-on-error` OK. sha256 `ae0d9b901958678ef9d9630864c4dce19e23c1bd6b56563b687267d654f142cc`, 14201239 bytes. Not committed (contains data).
- Recorded pre-run backup `5c1cdc86…396a` (3677177 B) was restored into scratch `tooba_prec_check` from the container artifact; identity in the restored copy matched live Alpha on every fixture key. The original artifact was not retained on disk, so byte equality with `ae0d9b9…` cannot be asserted; disclosed in BACKUP-AND-IDENTITY.txt.

## Exact identity (single synthetic market)
market `T2b726ae4eabc412`, tenant `store-alpha`, seller all-zeros, actor `3b2c9c70-…214c`, operation `084405c8-…a9f4` (action 3, reference G1 `3092a5f4-…7290`, status 2, matched=changed=500000), masters L1 `22eec643-…2b8a`, L2 `0335c62a-…4fa8`, G1 `3092a5f4-…7290`, G2 `b23cb743-…ecc3`. Zero other T-prefixed markets for the tenant/seller; zero prepared transactions.

## Recovery (see recover.cjs)
Exact-key deletes only, dependency order, committed CTE batches of <=5000 rows with per-batch bounded progress: staging (0 rows), periods (500000 total, of which 15000 had been removed by an interrupted earlier drain and 485000 by the final run), states (500000), then the single operation, four labels and four masters via exact-key RETURNING deletes (1/4/4).

## Verification (see verify.cjs / verify.log)
Read-only post-recovery pass: every fixture key 0, market-scoped tables 0, no other T-prefix markets, 0 prepared transactions, unrelated counts equal to recorded baseline. `RECOVERY_OK`.

## Disclosures
- Multiple correction attempts preceded the final drain (psql RETURNING mis-parse in an early node script interrupted after 15000 periods; two aborted runs stopped by a state-orphan pre-check). No write outside the exact fixture scope was attempted by any run.
- Two scratch databases were created temporarily inside postgres-db (`tooba_prec_check`, `tooba_prec_run`) for restore verification only; both dropped after verification.
- SQLSTATE 53200 root cause remains unproven; this record does not claim it resolved. The 500k teardown change in fdd9b4b27 is the covered path for the next Alpha run.

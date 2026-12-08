# S08 final recovery: architect source closure

Parent evidence: 4dbe76f178f8b89507e3dfeeff85f1e4a974a641. This was BLOCKED_EVIDENCE; reported 26 PASS is not independently accepted. Promotion authority is not CustomerAudience authority.

| Known obstacle | Source treatment | Runtime proof |
|---|---|---|
| 500k timeout at post-upsert join count | exact transaction-local selected and changed sets; no post-write rediscovery; guarded cardinality; standard command timeout unchanged | NOT_RUN |
| HTTP prepare 400 | explicit test-only lifetime policy (3600 seconds); exact DTO echo and response diagnostics | NOT_RUN |
| member-read and denial | real Host private test includes group and level, page 20+1, seller/market isolation and order.view denial | NOT_RUN |
| large member read repeated selected-ID queries | capped small-reference decision; ordered intersection for >2000; synthetic large-page exact count and bounded SQL test | NOT_RUN |
| raw 23505/timeout behavior | narrow structured owner conflict and provider timeout classification; 503 central catalog and resources; cancellation not swallowed | NOT_RUN |
| worker fairness, fixture safety | actual scoped worker poll timing, bounded rounds, retained receipts; all tenant-wide supplemental tests refuse unrelated due operations | NOT_RUN |
| closure directory collision and missing evidence | exact HEAD-specific directory, independent pre/post public probes, actual TRX discovery, strict catalog/history/backup preflight, raw evidence hashes | NOT_RUN |

SQL performance is an engineering candidate, not a measured pass. The previous PostgreSQL read timeout is proved but the actual plan was not captured, so no claim of confirmed planner root cause. Both existing editions must exercise the changed production path. No local worktree access, build, DB operation or service restart by architect. No S08.4 until accepted. Existing migration files and 30-case matrix unchanged. Prior reports and raw evidence preserved. No new permanent tables, global planner setting, ports, branches or databases.

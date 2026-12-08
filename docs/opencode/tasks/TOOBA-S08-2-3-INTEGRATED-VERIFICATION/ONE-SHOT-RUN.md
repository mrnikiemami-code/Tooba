# One-shot executor — S08.2/S08.3 closure

This replaces the open-ended execution instructions in ARCHITECT-CLOSURE-PLAN.md, not the frozen matrix or requirements. Architect prepared actual provider, interruption, worker and private HTTP test code; no worker design or product changes are requested.

1. On existing branch opencode/iso-agents-002, git pull --ff-only.
2. Execute from repository root: node docs/opencode/tasks/TOOBA-S08-2-3-INTEGRATED-VERIFICATION/RUN-CLOSURE.cjs <exact issued HEAD supplied by architect>. Use the actual full SHA supplied in the handoff. No retry or new source edit. The script validates inputs and existing DEV identity, runs incremental builds, tests, checks, existing DB backup and read-only runner status/plan, collects evidence in closure/. It refuses unsafe writes. A nonzero exit is an evidence outcome, not a request to repair.
3. Commit only closure/ evidence. Push existing branch, verify remote SHA. Report candidate, commit, 30-case ledger counts, exact remaining blockers, duration. STOP_FOR_ARCHITECT. Never start S08.4 or self-approve.

Existing broad Order failures and architecture baseline debt are not waived; focused relevant checks run, historical evidence preserved. The ledger is mechanical and conservative; independent architect reviews exact proof, prior migration application, locale, fairness, all AQ checks, and final closure. No migration apply, new DB/port/branch, Docker rebuild, public activation, or permanent grant. Private Host fixture uses existing DEV identity and grant mechanisms only. No production authentication claim. Script has not been executed by architect (GitHub-only access).

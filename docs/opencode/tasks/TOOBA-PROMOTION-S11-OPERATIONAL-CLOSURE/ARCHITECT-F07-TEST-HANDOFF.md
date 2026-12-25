# S11 F07 — minimal targeted acceptance handoff (supersedes prior broad test run)

Executor: Claude. Branch: `opencode/iso-agents-002`. Source: `66f28fe1efe18f608157d74a20ad998f9d38c071`; this handoff is documentation-only. Fetch/fast-forward, verify clean tree and exact HEAD; use existing authorized DEV only. Operational route: `/fa/admin/promotions/campaigns`.
Scope: F07 only. Do not rerun the integrated 123 DEV checks, full FE/BE suites, full S11, or Fast Build for this targeted handoff (unless immutable mandatory repository instructions require it; report that separately). No S12, no unrelated fixes, baseline edits, infrastructure, or main changes.

## One focused run
- Backend: one filtered test invocation compiling Promotion and running `StoredScopeMatcherTests`, `CampaignParticipationStoreTests` (contains direct union/intersection, dynamic probe, exact letter paging/ownership and confirmation regressions), and the specifically named DEV provider test `F07_half_million_authored_members_return_only_exact_seller_letter_pages`. Enable its existing DEV gate; actual 500k rows, first/last bounded page, authorization and cleanup. Do not run other generic 500k staging or unrelated provider tests. Record PASS/FAIL/SKIP, elapsed and available SQL/page/payload/memory measurements; any unmeasured criterion stays NOT_RUN.
- Frontend: one focused existing runner invocation for `operational-list.test.ts` and `seller-participation-api.test.ts`, plus one TypeScript noEmit check. No full frontend suite or build.
- One short real DEV smoke using existing test-owned fixtures: open operational page 2, verify bounded list and open/edit on demand; read seller letter page and deny foreign/stale access; confirm Direct and Dynamic expected exact recipients (real Offer/Price/Catalog), including one affected rollback or stale rejection and seller isolation. Prefer combined existing cases, not a separate F01/F02 run. Capture bounded requests and candidate results. If existing fixture/proof does not cover a required large dynamic/provider criterion, mark it NOT_RUN for architect; do not spend this handoff constructing a new large fixture or changing semantics. Never substitute the 500k authored-letter test for proof of dynamic confirmation at scale.
- Run the existing architecture guard command once (cheap baseline comparison: 8 PASS / 3 known unrelated failures; no changes to guards or baseline) if available. No new violation accepted.

## Finish
Commit/push one concise sanitized evidence ledger in this task directory: exact tested SHA, commands/exits, PASS/FAIL/SKIP/NOT_RUN, elapsed, actual 500k provider result and cleanup, exact scope/recipient/owner results, guard delta and gaps. Do not fabricate or promote prior evidence to fresh PASS. Standard repo safeguards apply. Stop at the first semantic blocker and report it; no speculative fixes or broad test expansion. Mechanical test/compile issue: record and return, or fix only when unambiguous and strictly in Promotion scope, with separate commit and affected rerun.

Prior integrated evidence at `14c81609e68392064035dc19e49e1334b599d881` stays valid for its recorded source only. This is the **minimal F07 validation pass**, not a waiver of immutable AQ or final integrated acceptance gates. F07 remains OPEN until independent architect acceptance; any missing proof remains open.

Terminal: `STOP_FOR_ARCHITECT`. 

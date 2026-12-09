# S08-A independent architect source correction

Base: 1acb9c24152e69385f76b1ae7cf9ce566d25a6cd. Branch: opencode/iso-agents-002.
Status: SOURCE_CORRECTED — runtime acceptance outstanding. No local access, build, migrations, service restart or DB writes were performed by the architect.

## Source decisions

- EF no-tracking market binding explicitly persists Market; first typed save uses the trusted grant market or current StoreContext for platform scope. Pinned campaigns reject mismatched market for tree/session operations; legacy unpinned platform grants keep their existing owner-wide semantics.
- Runtime typed scope is per campaign; no seller substitution for platform-owned references, no cross-module SQL. Unknown/retired references are distinct from valid non-members. Negative operators cannot widen on unknown references.
- Independent targeting requires a trusted Customer User ID. The existing economic Party ID is not accepted as proof. Direct selection membership uses the campaign-owned committed set and a bounded single-buyer query. Empty direct inclusion cannot admit a buyer; empty direct exclusion has no effect. All mode ignores hidden inclusion; selected mode rejects incomplete include groups; exclusion has priority.
- Schema-1 activation/economic guards and checkout contracts remain unchanged. This package does not provide schema-1 checkout execution.
- Authoring obtains real owner references via authorized list/resolve. Page size 20; resolve batches <=200; registry labels; <=20 uses AppMultiSelect, larger uses AppGridSelectionDialog. All matching reference selection is explicit and capped by the existing 256-node topology budget; it does not download any customer population. Existing reference ID uniqueness across the tree is retained. The direct customer server-owned selection path is preserved.
- Existing tests were extended and new regression sources added, including real PostgreSQL market persistence and UI mount save/reopen. None was executed by the architect.

## Single consolidated execution gate (existing worktree/branch and existing services only)

Use the final remote source SHA. Verify fast-forward and source integrity. Run the affected backend build and targeted tests, including the provider market save/reopen and owner membership probes in both editions with existing explicitly authorized DEV databases. Run affected TypeScript and frontend model/API/mount/grid tests. Verify browser authoring, RTL, real references, small/large selection and exact save/reopen. Preserve previous evidence and report all skips/failures. Verify the existing 500K provider lifecycle including teardown and exact fixture cleanup against the final source; retain existing timeouts and prior evidence. Confirm earlier 26/30 matrix outstanding items (FE tree mount, Order suite and NOT_RUN cases) are explicitly reconciled. Determine the actual baseline for the Host merchandising failure without waiving it or weakening the assertion. No new branch, worktree, ports, database or schema-1 economic execution. Do not begin S08-B until architect acceptance.

Existing Alpha diagnostic confirms 500K preview/stage/commit/reread; prior teardown failed and subsequent exact-key recovery succeeded. No complete post-correction 500K PASS is claimed. Runtime evidence must identify source SHA and exact tests, including negative scope cases, all-mode/exclusions, owner outage, retired references and legacy guard behavior.

# ISO-RULES — Task layer loader
For a concrete OpenCode task `<Task-ID>` ALSO read, in order:
0. `docs/opencode/DEV-HOST-TEST-POLICY.md` and any task-local owner authorization addenda (higher precedence than older environment clauses).
1. `docs/opencode/tasks/<Task-ID>/TASK.md`
2. `docs/opencode/tasks/<Task-ID>/REQUIREMENTS.json` and `ACCEPTANCE-MATRIX.json` (when issued)
3. task-local OpenSpec change under `openspec/changes/**` referenced by the task
4. any paths named in TASK as in-scope source
5. Matching task-type pack only:
   - backend → `06-backend-layer.md`
   - frontend → `07-frontend-layer.md`
   - AMSC/architecture relocate/certify (explicit) → `08-amsc-layer.md`

For every new task and owner-authorized continuation, apply [ARCHITECT-DELIVERY-METHOD §3B](../ARCHITECT-DELIVERY-METHOD.md#3b-owner-directive-2026-12-03--bounded-fast-development-and-visible-build-progress-binding): explicit execution plan, focused tests/HMR where appropriate, one final build per candidate, visible bounded progress and retry limits. Keep mandatory acceptance and all eight AQ gates intact.

Do not load historical AGENTS story dump. Full historical AGENTS remains on branch `main` only.
Do not load unrelated past task evidence unless the issued TASK names it.
This worktree remains optional until architect activation for general product execution.

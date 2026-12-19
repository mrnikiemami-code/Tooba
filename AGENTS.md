# TOOBA OpenCode isolated AGENTS (branch `opencode/iso-agents-002`)

Short always-on loader for OpenCode workers. Full historical `AGENTS.md` remains on `main` only.
This worktree is an **execution environment**, not a separate product architecture.

## Always-on (read with the read tool before other work)
0. `docs/opencode/DEV-HOST-TEST-POLICY.md` — standing owner authority, read FIRST; overrides older task/OpenSpec isolation and migration permission clauses for confirmed DEV.
1. `docs/opencode/iso-rules/01-architecture.md`
2. `docs/opencode/iso-rules/02-security-permissions.md`
3. `docs/opencode/iso-rules/03-openspec.md`
4. `docs/opencode/iso-rules/04-opencode-acceptance.md`
5. `docs/opencode/iso-rules/05-task-layer.md`

## Task-type packs (read only when the issued task matches)
- Backend feature/fix → `docs/opencode/iso-rules/06-backend-layer.md` then `.cursor/skills/tooba-backend-feature/SKILL.md`
- Frontend feature/fix → `docs/opencode/iso-rules/07-frontend-layer.md` then `.cursor/skills/tooba-frontend-feature/SKILL.md`
- Explicit AMSC / module completion → `docs/opencode/iso-rules/08-amsc-layer.md` (never auto-start AMSC)

## Non-negotiables
- Exact issued REQs cannot be dropped; Worker PASS ≠ Architect ACCEPT ≠ owner acceptance.
- Persistence claims need owning command + independent reread.
- Existing DEV Host 5088, Next 3000, tooba_alpha only: in-scope migrations, test deletion/reset, fixture writes and controlled restart already authorized. Verify target/build and restorable backup for destructive operations; no new Host/DB/Testcontainers or repeated approval. Production remains forbidden.
- Missing authorized contracts/endpoints, in-scope build/test failures and ordinary implementation gaps are work, not terminal blockers. Follow delivery method §0A; isolate genuine undecided policies and continue every independent safe slice.
- STOP_FOR_ARCHITECT is terminal, not an intermediate checkpoint. A task-wide BLOCKED requires exact evidence of a global blocker or exhausted independent work.
- Do not rewrite main-tree `AGENTS.md`, Host, or invent parallel architecture.
- New OpenCode tasks use `TOOBA-OPENCODE-DELIVERY-V1@1.5.3` and end with `STOP_FOR_ARCHITECT` when required.

## Out of always-on scope
Do not auto-load historical story dumps or unrelated past tasks.

## Mandatory architect-owned correction and acceptance gate (owner directive v1.5.0)
Read the current `docs/opencode/ARCHITECT-DELIVERY-METHOD.md` and `docs/opencode/ARCHITECT-QUALITY-GATE.md` on every handoff/recovery. After STOP_FOR_ARCHITECT, the architect owns substantive product and test/guard corrections; OpenCode validates exact commits and makes only the narrow mechanical compile fixes permitted by v1.5.2, with separate commit and evidence. Before acceptance or next dependent goal require architect-authored `ARCHITECT-REVIEW.md`, `ARCHITECT-REVIEW.json` and successful `docs/opencode/test-infra/architect-review-gate.cjs` receipt, bound to actual Git diff, all eight AQ checks, immutable mandatory tests and raw evidence. No worker self-approval, no unchecked applicable gate, no repeated repair tickets. See `docs/opencode/test-infra/ARCHITECT-REVIEW-GATE.md`. Preserve main/Cursor and immutable task inputs.

## Scoped test scheduling clarification (delivery v1.5.1)
For TB-296 P1-A/B/C only, follow the owner-authorized phase development release and deferred test ledger in `docs/opencode/tasks/TB-296-R10-OFFER-PRODUCTION-READINESS/ARCHITECT-PHASE-TEST-SCHEDULING.md`. This narrow exception permits isolated B development before final predecessor ACCEPT, and isolated C evidence assembly. It does not waive independent source review, focused checks, architecture requirements, the full original matrices, or the final machine-checked architect acceptance gate. All other tasks retain the existing hard gate.

## Mechanical compile fixes (delivery v1.5.2)
Follow the owner-authorized mechanical-correction rule in `docs/opencode/ARCHITECT-DELIVERY-METHOD.md`. OpenCode fixes obvious local syntax and unambiguous mechanical compile errors during the same validation task without stopping for architect approval. No semantic, architecture, authorization, localization-authority, test/guard/baseline or contract edits. Record exact diff and rerun affected checks; independent architect acceptance remains mandatory. This overrides earlier blanket validation-only edit wording only within that narrow scope.

## Low-risk local corrections (v1.5.3)
Follow the current delivery method: worker fixes mechanical and unambiguous local presentation/test-harness defects in the same goal. Architect retains substantive result semantics, data/security, domain, central locale and architecture repairs. No weakening assertions, bypassing dialogs, unsafe fixture cleanup or stopping independent safe cases. Exact separate correction/evidence commits required.

## graphify

This worktree maintains a local, zero-API-cost code knowledge graph at `graphify-out/graph.json` (built with `GRAPHIFY_BACKEND=none` and `graphify extract . --code-only`; scoped via `.graphifyignore`).

When the user types `/graphify`, use the installed graphify skill (`.claude/skills/graphify/SKILL.md`, `.opencode/skills/graphify/SKILL.md`, `.hermes/skills/graphify/SKILL.md`, or `.cursor/rules/graphify.mdc`) before doing anything else.

Mandatory rules (apply to Claude, Cursor, OpenCode, Hermes, and every spawned subagent/specialist):
- **Orient from the graph BEFORE analyzing any task**: When `graphify-out/graph.json` exists, run `graphify query "<question>" --budget 1200 --depth 2` (or `graphify path "<A>" "<B>"`, `graphify explain "<symbol>"`, `graphify affected "<symbol>"`, `graphify god-nodes --top 10`) BEFORE your first raw `Read`, `Grep`, `Glob`, or shell file search, and include this requirement in every subagent/specialist prompt that explores code. Read raw source files only after graph orientation locates the target files/lines.
- **Offline / zero API cost only**: Keep `GRAPHIFY_BACKEND=none` and `--code-only` (`graphify extract . --code-only` for initial/full build). Never send source, secrets, `.env`, or `appsettings*.json` to any external LLM/cloud service for graph extraction or labeling.
- **Incremental update after source edits**: After modifying source code, run `graphify update .` (with `GRAPHIFY_BACKEND=none`) to incrementally refresh `graphify-out/graph.json` via local AST parsing with zero API cost.
- **Token & Git hygiene**: Never read `graphify-out/graph.json` or `graphify-out/manifest.json` in full (use scoped `query`/`path`/`explain`; read `graphify-out/GRAPH_REPORT.md` only for broad hub review when needed). Keep `graphify-out/` gitignored per `docs/architecture/TOOBA-GIT-HYGIENE.md`; `.graphifyignore` stays versioned.
- **Authority preserved (no rule override)**: Graphify is structural orientation, not authority. Always verify final claims in actual source files, and never override or weaken existing `AGENTS.md`, ECC, OpenSpec, `docs/opencode/iso-rules/*`, or Tooba architecture guards (`ArchitectureBoundaryTests`, `ARCHITECT-QUALITY-GATE.md`).


## Paperclip-managed Tooba work — owner operating standard (2026-12-19)
When assigned a Paperclip task on the existing `opencode/iso-agents-002` worktree, before dispatch/edits read `docs/architecture/TOOBA-AI-ORCHESTRATION-STANDARD.md` and the issued task/receipt requirements. Hermes coordinates the approved dependency queue, scope/resource leases, Git integration and test receipts as the architect's execution arm; all capable workers (including optional Cursor) may execute disjoint ready tasks. No self-dispatch, conflicting writes, or bypass of the original eight AQ criteria, actual guards, ECC, Graphify, architect review, owner UAT or Git hygiene. Scope-specific Paperclip scheduling/routing replaces only conflicting historical single-team/main routing; standalone protocols remain. Policy registration is not runtime activation.

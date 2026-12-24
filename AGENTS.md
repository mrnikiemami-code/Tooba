# TOOBA AGENTS — active execution guide (branch `opencode/iso-agents-002`)

Short operational guide for the active team: **one Chief Architect + Claude as executor**. This is an
execution environment, not a separate product architecture. Historical protocols, Paperclip/Hermes and
the former six-agent roster are retired from the mandatory reading cycle; the files remain on disk as
history and are not automatically loaded. Existing architecture locks, guard requirements, permissions,
and immutable issued-task acceptance rules remain binding.

## Governing principle
Full executive authority inside the approved scope, strict architecture, minimal ceremony.
One architect handoff at the end; no ceremony loops in between.

## Read before starting (active only)
- `docs/architecture/TOOBA-DELIVERY-ASSURANCE.md` — primary delivery standard (planning, execution, acceptance).
- `docs/architecture/FRONTEND-ARCHITECTURE-STANDARD.md` — frontend standard (for any frontend change).
- `docs/opencode/ARCHITECT-QUALITY-GATE.md` — all eight AQ-01 through AQ-08 are mandatory for product changes and architect acceptance; apply each relevant check, with evidence or an explicit justified N/A.
- The issued task itself.
- Architecture skill pack only when the task matches: backend → `.cursor/skills/tooba-backend-feature/SKILL.md`; frontend → `.cursor/skills/tooba-frontend-feature/SKILL.md`. Existing skills are authoritative; do not install new ones.

Historical files (old iso-rules packs, retired orchestrations, past task dumps) stay on disk but are
**not** part of the mandatory reading cycle. Consult one only if the issued task explicitly names it.

## Preserved architecture invariants (must not weaken)
CQRS, DDD, Contracts, Design System, RTL, multilingualism, security/authorization, and the approved
design remain mandatory. Do not rewrite the main-tree `AGENTS.md`, Host, architecture guards, or
invent parallel architecture. Never weaken assertions, guard coverage, or baselines to hide a violation.
For relevant frontend changes, run the existing `npm run test:architecture` guards as required by AQ-07;
run the applicable backend architecture guards for backend changes. Ordinary in-scope failures are work
for the executor, not a reason for intermediate handoff. The independent architect owns final acceptance;
no applicable AQ may remain FAIL or NOT_RUN at acceptance. Existing issued tasks retain their exact
mandatory tests, independent review and machine-checked acceptance requirements.

## Agent executive independence
Within the issued task scope, fix ALL technical problems yourself, without returning to the architect:
- incomplete or buggy code;
- a needed API/contract endpoint with already-approved behavior;
- compile / typecheck / test errors;
- in-scope, fixable architecture issues;
- development-tool problems.

Escalate to the architect/owner ONLY when:
- a real security blocker exists;
- necessary access is missing;
- an undecided business decision materially affects product behavior.

When escalating one item, keep going on every other independent, safe slice — never stop the whole task.

## دستورات اجرایی استاندارد

All mutating shell on the owner path must go through the fenced runner; read-only commands run directly.
Every command below was verified in this worktree before being recorded.

**Typecheck** (read-only, direct):
```bash
node src/frontend/node_modules/typescript/bin/tsc --noEmit -p src/frontend/tsconfig.json
```

**Focused TypeScript test** (read-only, direct):
```bash
node --experimental-strip-types --test <path>/<name>.test.ts
```

**Focused TSX mount test** (read-only, direct from repo root):
```bash
node src/frontend/node_modules/tsx/dist/cli.mjs --tsconfig src/frontend/tsconfig.mount-tests.json --test <path>/<name>.mount.test.tsx
```

**Fast Build** (`next build`; writes output, so run through `lane`):
```bash
node scripts/orchestration/tooba-orch.mjs lane --resources res:node -- node src/frontend/node_modules/next/dist/bin/next build src/frontend
```
Run the Fast Build only at the end of UI work, not on every step; do not run a full-solution build by default.

**tooba-orch lane** — the only way to run mutating work on the owner path (git writes, builds,
`graphify update`, installs). It acquires a lease on the named resources, runs the argv, then releases:
```bash
node scripts/orchestration/tooba-orch.mjs lane --resources <res1,res2> -- <argv...>
```
- Resources: `res:node`, `res:graph`, `res:read`, `res:git-index`, `res:git-remote`, `res:git-ref`; or `path:<p>`, `res:<name>`, `sem:<name>`.
- Permissions/guards are unchanged: the owner-path hook admits only read-only shell + the fenced runner.
  Mutating or unclassified commands, pipes, `&&`, `;`, `$(...)`, and env-var prefixes are refused. Do not
  loosen, bypass, or alter the guards.

**Graphify (offline / zero API cost):**
- Orient from the existing graph before raw source search/read; then read only the relevant source ranges. Keep `GRAPHIFY_BACKEND=none` and initial/full extraction `--code-only`; never send source or secrets to a cloud graph service.
- Orientation (read-only, direct): `graphify query "<question>" --budget 1200 --depth 2`, `graphify explain "<symbol>"`, `graphify path "<A>" "<B>"`, `graphify affected "<symbol>"`.
- Incremental refresh after a source change (mutating, via lane): `node scripts/orchestration/tooba-orch.mjs lane --resources res:graph -- graphify update .`
- Read `graphify-out/GRAPH_REPORT.md` only for broad hub review; never read `graph.json`/`manifest.json` in full. Graphify is structural orientation, not authority — verify final claims in source.

## Delivery is light and proportional
Tests proportional to task risk/change; one final build only when needed; no duplicate evidence; one
final report and one architect stop. Prior-task mandatory requirements and historical audit
requirements remain preserved. Do not auto-start AMSC or unrelated modules.

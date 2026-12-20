# TOOBA-S11-TEAM-INSTRUCTION — narrow S11 authorization

Status: normative for Paperclip agents working S11 only.
Supersedes: any earlier experimental/readiness instruction in this agent bundle that pointed at
`C:\Users\User\AppData\Local\paperclip-install\readiness\...` (old CANONICAL.md, goals/, lease-manager.ps1).
Owner authorization: 2026-12-21, limited to the scope below. Nothing outside this scope is authorized.

## 1. What this authorization covers (S11 only)

- `TOOBA-PROMOTION-S11-OPERATIONAL-CLOSURE` and its listed S11 acceptance items.
- Benefit authoring contract for the nine approved families, economic bundle preview, tiers,
  funding/limits/coupon/publish-lifecycle contract freeze.
- Additive persistence for S11 contracts, bound to the real existing development DB, defined,
  migrated and validated. No production schema, no new DB, no new port, no new branch or worktree.
- One final build and one consolidated verification pass for the S11 slice.

## 2. What remains forbidden (unchanged; not weakened by this file)

- Production execution stays disabled (`production_execution_enabled=false`). No production source,
  production DB, production deploy.
- No destructive migration, no new database, no Docker rebuild, no restarting or killing
  processes that are not proven task-owned.
- No browser design review loops, no repeated test reruns, no Paperclip re-provisioning or
  re-seeding, no full-suite/regression run for this task.
- No hidden model fallback: the Chief Architect runs `gpt-6.2-sol` only; if it is unavailable the
  agent must stop, never silently downgrade.
- No weakening of the architecture, security or lease gates to make a check pass. A gate that
  blocks is evidence, not an obstacle to route around.
- No fabricated verdicts or receipts. Missing evidence is reported as NOT_RUN/BLOCKED.

## 3. Lease registry and guard (binding for every agent)

- The only lease registry is `node scripts/orchestration/tooba-orch.mjs` in
  `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002` (state in `.tooba-orch/`).
  The old `readiness\lease-manager.ps1` is superseded and must not be used for S11.
- Holder identity comes from the Paperclip run environment (`PAPERCLIP_AGENT_ID`, `PAPERCLIP_RUN_ID`).
  An identified run may not claim another agent's lease; an unidentified run is refused.
- Writes go only to paths covered by your active lease, via the Write/Edit tools. Git index and
  integration belong to the integration lane. Shell commands run through the same fail-closed
  admission, which now also refuses interpreters handed a script (`python x.py`, `node x.js`).
- `tooba-orch.mjs whoami` must show your lease before you write anything.

## 4. Canonical inputs

- `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002\AGENTS.md`
- `docs/architecture/TOOBA-AI-ORCHESTRATION-STANDARD.md`
- `docs/opencode/tasks/TOOBA-PROMOTION-S11-S17-COMPLETION-PLAN.md`
- `docs/opencode/tasks/TOOBA-S11-A/TASK.md` and the S11-A evidence folders already in the repo

## 5. Reporting

One line for acceptance decisions:
`TOOBA-ARCHITECT-VERDICT: APPROVED <task>` or `TOOBA-ARCHITECT-VERDICT: REJECTED <reason>`.
Every completed slice reports: files changed, gate receipts, real test counts, remaining BLOCKED
items with exact reason, and the source/evidence SHA.

# Tooba — Repository Agent Skills (durable registry)

This file is the durable Source of Truth for the repository-owned agent skills.
It exists so that after a Cursor reset / environment wipe / new chat, an agent can
immediately discover which skills exist, when to use them, and where they live —
**without depending on any personal/global Cursor skill store.**

## How a reset agent uses this

1. Read `AGENTS.md` (root) — it points here.
2. Scan the table below for a skill matching the user's intent / trigger phrase.
3. Read the full skill file at `.cursor/skills/<name>/SKILL.md` with the Read tool.
4. Follow that skill exactly. Do not invent requirements or broaden scope.

The skills live **inside this repository** under `.cursor/skills/`. Cursor indexes
them automatically when the workspace is opened, and they are versioned in git, so
they survive any Cursor reinstall, cache clear, or machine change.

## Skills

| Skill | Trigger phrases | File |
| --- | --- | --- |
| `asli-grid` | «اصلی‌گرید», `asli-grid`, «نمای اصلی را پیش‌فرض کن» | `.cursor/skills/asli-grid/SKILL.md` |
| `tooba-backend-feature` | backend feature/add/fix, توسعه فیچر بک‌اند، رفع باگ بک‌اند | `.cursor/skills/tooba-backend-feature/SKILL.md` |
| `tooba-frontend-feature` | frontend feature/add/fix, توسعه فیچر فرانت، اصلاح صفحه | `.cursor/skills/tooba-frontend-feature/SKILL.md` |
| `tooba-architecture-analyze` | analyze a file/capability, decide true module ownership, migration plan | `.cursor/skills/tooba-architecture-analyze/SKILL.md` |
| `tooba-architecture-migrate` | migrate / Host evacuation / ownership correction / decoupling | `.cursor/skills/tooba-architecture-migrate/SKILL.md` |
| `tooba-architecture-structure` | physical/folder structure, .slnx grouping, path↔namespace exactness | `.cursor/skills/tooba-architecture-structure/SKILL.md` |
| `tooba-architecture-complete` | complete/harden a destination module after migration | `.cursor/skills/tooba-architecture-complete/SKILL.md` |
| `tooba-architecture-certify` | certify a module against ARCH-COMPLETE-002 after migration | `.cursor/skills/tooba-architecture-certify/SKILL.md` |
| `tooba-architecture-gates` | AQ-01..AQ-08 architecture quality gates, what evidence each gate needs, why a gate is a blocker | `.cursor/skills/tooba-architecture-gates/SKILL.md` |
| `graphify` | question about the codebase/architecture/file relationships; `graphify-out/` exists; build or query a knowledge graph | `.cursor/skills/graphify/SKILL.md` |

## Skill selection without chat context

- On every authorized change under `src/frontend/**`, run `tooba-frontend-feature` and obey `docs/architecture/FRONTEND-ARCHITECTURE-STANDARD.md`. On authorized changes under `src/backend/**`, run `tooba-backend-feature`. If both areas are in scope, use both. These are preventive day-to-day feature skills, **not** module certification.
- For an explicitly approved architecture-recovery task, the canonical AMSC chain is `Analyze → Migrate → Structure → Certify`, only as authorized by that task. `tooba-architecture-complete` is a **special-purpose repair/hardening skill** for a moved but incomplete destination; it is not a mandatory fifth wave or an automatic trigger.
- Localization is platform-configured **multilingual**, never fixed to FA/EN. Discover current locale configuration, locale resolution and fallback from code/contracts before changing user-facing strings. A `.fa.resx` example is not a language inventory. Preserve existing keys and translation semantics; do not create a parallel i18n system.
- A task's explicit scope and locks control whether implementation is permitted. A skill describes how to execute approved work, not permission to begin work, reset a baseline, recertify an unrelated module, or bypass a frontend freeze.
- To obtain a PASS, use proof and checks applicable to that task. Missing runtime/visual/test evidence must be reported as NOT RUN or UNKNOWN rather than silently assumed.

## `asli-grid` summary

Promotes an Admin `AppDataGrid` saved view named exactly **«اصلی»** into
code-owned grid defaults, then deletes that saved view.

- Reads `user_preference.ui_preferences` for the grid preference key.
- Extracts only: `layout.order`, `layout.widths`, `layout.visibility`, `sorts`,
  `pageSize`.
- Applies them as code defaults (column defs + `defaultQuery`) on the list screen.
- Removes the «اصلی» view afterward.

Related trigger rule: `.cursor/rules/saved-view-asli-defaults.mdc`.

## Notes

- Personal/global skill stores (`C:\Users\<user>\.cursor\skills-cursor`,
  `C:\Users\<user>\.agents\skills`) are convenience mirrors only. The repository
  copy under `.cursor/skills/` is authoritative.
- When adding a new repository skill, add its row to the table above in the same
  commit so the registry never drifts from reality.
- A skill needed by both Cursor and Claude resolves to a **single** file. For
  `graphify`, `.cursor/skills/graphify/` is the only copy in git and the only
  copy on disk. `.claude/skills/graphify` is a directory junction to it, and it
  is **not tracked** — git cannot store a junction (it records the dereferenced
  files as mode 100644), so a clone would land a second plain copy that drifts.
- After a clone, or any time the link is in doubt, rebuild it with the existing
  checker:
  ```
  node scripts/orchestration/tooba-skills.mjs link
  ```
  The command is idempotent. It reports `already_linked` when the junction is
  healthy, `relinked` when it replaced a plain directory (discarding the stale
  copy), and exits non-zero with `canonical_missing` if the canonical skill is
  absent. Verify with `Get-FileHash` on both paths: the hashes must match.
- Edit the `.cursor` file only. Both harnesses see the change through the
  junction.
- `graphify` maintains both a Bash and a PowerShell form of every command block.
  Keep them adjacent and in sync; a platform fix must not leave the other
  platform behind.

---
name: tooba-frontend-feature
description: Authoritative loader for the existing Tooba frontend feature workflow. Use for any authorized frontend feature or bounded UI bug fix under src/frontend. Delegates to the canonical .cursor skill body; does not restate it.
---

# Tooba Frontend Feature (loader)

The canonical, authoritative body of this skill lives at:

```
.cursor/skills/tooba-frontend-feature/SKILL.md
```

**Read that file before acting.** It is the single source of truth. This file exists only so that a Claude Code worker discovers the skill natively; it deliberately contains no second copy of the procedure, so the two can never drift apart.

## Non-negotiables in one paragraph

Route composes, feature owns behavior, a typed adapter owns transport, shared UI owns rendering. No raw fetch or mutation loops inside components. No business rule copied from the server into the client. Use the actual shared components and approved TSX/styling already in the repository rather than inventing parallel ones. Respect the app router structure and the existing state layer.

## Evidence a worker must return

- The route, feature slice and typed adapter touched.
- The actual shared components reused, named exactly.
- The state and data-flow path from user action to the adapter call.
- Locale and RTL handling for every visible string added.
- Anything unverified marked `UNVERIFIED`, never a fabricated PASS.

## Related authority

- `docs/architecture/FRONTEND-ARCHITECTURE-STANDARD.md`
- `docs/architecture/NEXTJS-DESIGN-FIDELITY.md`
- `.claude/skills/tooba-form-design` for any actual form work
- `.claude/skills/tooba-multilingual` for any visible text

## Negative examples (do not do these)

- Introducing a second grid, modal or notification component because the existing one looked awkward.
- Hardcoding a Persian string in a component instead of a locale key.
- Building a new fetch wrapper inside a component.
- Claiming a layout is correct without a real browser check when one is required.

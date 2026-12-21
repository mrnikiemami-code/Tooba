---
name: tooba-backend-feature
description: Authoritative loader for the existing Tooba backend feature workflow. Use for any authorized backend feature or bounded bug fix under src/backend. Delegates to the canonical .cursor skill body; does not restate it.
---

# Tooba Backend Feature (loader)

The canonical, authoritative body of this skill lives at:

```
.cursor/skills/tooba-backend-feature/SKILL.md
```

**Read that file before acting.** It is the single source of truth. This file exists only so that a Claude Code worker discovers the skill natively; it deliberately contains no second copy of the procedure, so the two can never drift apart.

## Non-negotiables in one paragraph

One canonical owning module. `Endpoints -> ISender -> MediatR Command/Query handler -> owning domain/ports -> owning Infrastructure`. Result / SemanticError / ApiResponseFactory on the way out. No business authority in Host, no foreign `Domain`/`Application`/`Infrastructure`/`DbContext` access, no writes inside a read path, no direct directory or DbContext calls from an endpoint. Reuse the existing module capability folders and public contracts before adding anything.

## Evidence a worker must return

- The owning module and the exact capability folders touched.
- The real call chain (endpoint -> request -> handler -> port -> implementation), not just file names.
- Validation and typed error keys added, with the resource catalog entries that back them.
- The focused check actually executed and its exit code.
- Anything unverified marked `UNVERIFIED`, never a fabricated PASS.

## Related authority

- `docs/opencode/ARCHITECT-QUALITY-GATE.md` (AQ-02, AQ-04, AQ-06, AQ-08)
- `docs/architecture/TOOBA-REFERENCE-MODULE-PATTERN.md`
- `.cursor/skills/tooba-architecture-*` for analysis, migration and certification

## Negative examples (do not do these)

- Adding a `DbContext` injection to an endpoint "just this once".
- Putting a rule in the Host because the module boundary felt inconvenient.
- Returning a raw domain entity across a module boundary instead of a Contracts DTO.
- Claiming a feature complete because it compiles.

---
name: tooba-architecture-review
description: All eight AQ gates plus the existing executable guards. Use before proposing a final candidate or when defending a change against an architecture objection.
---

# Tooba Architecture Review (AQ-01 to AQ-08)

Authority: `docs/opencode/ARCHITECT-QUALITY-GATE.md`, `docs/architecture/TOOBA-REFERENCE-MODULE-PATTERN.md`, `docs/opencode/ARCHITECT-DELIVERY-METHOD.md`.

| AQ | Question the reviewer actually asks |
| --- | --- |
| AQ-01 | Is every visible string a central locale key, with direction, calendar and digits from the provider? |
| AQ-02 | Does the owning module own this, with Domain invariants, Application orchestration, Contracts surface and thin Endpoints? |
| AQ-03 | Does the route compose while the feature owns behaviour and the adapter owns transport? |
| AQ-04 | Is this the real `Endpoints -> ISender -> handler -> port -> Infrastructure` chain, wired through DI? |
| AQ-05 | Was existing shared UI, contract and policy reused where it already existed? |
| AQ-06 | Do capability-first paths and namespaces align, with no cross-feature deep imports and no empty folders? |
| AQ-07 | Is responsibility clean and within the existing size/cohesion rules, without artificial splitting? |
| AQ-08 | Is every foreign module reached through Contracts only, with no Host business behaviour? |

These eight gates are **not** the same thing as the eight Host architecture tests. Both matter and neither substitutes for the other.

## Comparing against baseline honestly

Counts alone are not evidence. Compare **test IDs, paths and failure details** before and after. A pre-existing failure that stays identical is baseline debt and must be reported as such by ID. A new failure with the same total count is still a regression.

Never raise a baseline, suppress a check, delete a requirement or weaken a gate to make a change look green.

## Evidence a worker must return

- Which of AQ-01..08 the change touches and how each was satisfied.
- The exact diff scope: files added, modified, deleted, and LOC.
- Owner module and the dependency directions observed.
- Pre-existing failures by ID, and an explicit statement that no new failure was introduced.
- Anything not actually run marked `NOT_RUN`, never `PASS`.

## Negative examples (do not do these)

- "99 failures before and after, so nothing broke" without comparing IDs.
- Declaring AQ-08 satisfied because the build compiles.
- Adding a suppression comment instead of fixing the boundary.
- Marking a mandatory check `PASS` that was never executed.

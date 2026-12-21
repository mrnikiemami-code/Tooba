# Tooba — Architecture Quality Gates (AQ-01..AQ-08)

**Load this skill for every task that can change architecture, module ownership, a public contract,
or a shared component.** It is the worker-side half of the acceptance rule enforced by
`scripts/orchestration/tooba-orch.mjs` (`architectureGateReceipt`): the Chief Architect refuses to
accept a subject unless all eight gates are `PASS` or carry a reasoned `NOT_APPLICABLE`.

A worker cannot substitute for the architect. What a worker must do is make each gate *checkable* —
supply the evidence the architect will ask for, so the gate does not come back `NOT_RUN`.

## The rule

For each gate the review record carries one of:

| Status | Meaning |
| --- | --- |
| `PASS` | Checked, and the evidence below exists for this candidate commit. |
| `NOT_APPLICABLE` | Does not apply to this change **and** a written reason says why. |
| `FAIL` / `NOT_RUN` | Blocks acceptance. Never ship a packet in this state. |

`FAIL` and `NOT_RUN` are not interchangeable with "I didn't get to it". If a gate cannot be
evidenced, say so explicitly; the architect will block the candidate rather than guess.

## The eight gates

### AQ-01 Module ownership
Code lives in the module that owns the capability. Nothing new in `Host` (or any composition root)
beyond wiring.
**Evidence:** the target module path, and for any moved file, a before/after path pair.

### AQ-02 Contract boundaries
Public types, API shapes and events are owned by the module that defines them. No consumer reaches
into another module's internals.
**Evidence:** the contract file touched, and the consumers relying on it.

### AQ-03 CQRS separation
A command never reads the write model to answer a query, and a query never mutates. Read models are
fed by an explicit projection.
**Evidence:** the handler names on each side, and the projection that feeds the read model.

### AQ-04 Component reuse
A new UI component is justified only after checking the design system. Existing components are
preferred over near-duplicates.
**Evidence:** the component you reused, or the search you ran that found nothing suitable.

### AQ-05 Localization and RTL
User-facing strings go through the existing i18n mechanism — never a parallel system, never a
hardcoded language. Layout uses logical properties so RTL works without a mirrored stylesheet.
**Evidence:** the resource keys added, and the RTL-safe property used instead of a physical one.

### AQ-06 Persistence and migration
Schema changes ship with a migration that is reversible or explicitly forward-only, and no manual
database step is required to deploy.
**Evidence:** the migration file and its direction.

### AQ-07 Testability
The change can be verified without a human driving the UI. Existing tests still pass.
**Evidence:** the test names covering the change, or the command that proves it.

### AQ-08 Dependency direction
Dependencies point inward. Infrastructure depends on domain, not the reverse. No new cycle between
modules.
**Evidence:** the project references you added or removed, and confirmation no cycle was introduced.

## Doing this cheaply

Two tools make the evidence cheap to produce, and both run offline without a model call:

- `node scripts/orchestration/tooba-graph-brief.mjs --paths=<leased paths>` — returns the imports
  and dependents of your leased paths from the local Graphify graph. Use it for AQ-01, AQ-02 and
  AQ-08 instead of reading the repository to find out.
- `node scripts/orchestration/tooba-skills.mjs coverage` — shows which skill covers which topic, so
  a gate question maps to a skill rather than to a guess.

## What not to do

- Do not mark a gate `PASS` because the change "looks fine". `PASS` means the evidence exists.
- Do not write a `NOT_APPLICABLE` without a reason; the receipt rejects it.
- Do not attempt to issue the review yourself. Only the Chief Architect can, and its read-only
  contract means it verifies your evidence rather than trusting your summary.

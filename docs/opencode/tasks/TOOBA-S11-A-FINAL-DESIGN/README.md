# TOOBA-S11-A-FINAL-DESIGN — package index

Status: DESIGN ONLY — `STOP_FOR_OWNER_DESIGN_APPROVAL`
Baseline design SHA: `961133e3fbf71b858345516cb4650b0a34f4eb16`
Decisions consumed through: `e5e347d59` (owner amendments §14–§23, funding plan, roadmap)

This package finalizes the UI design for the Benefits tab review and the Funding, Limits and Simulator tabs. It changes **no operational source**: no frontend code, backend, API, database, migration, engine, port, host or Docker change. The consolidated preview and final build happen only after owner approval.

## Contents

| File | Purpose |
|---|---|
| `FINAL-DESIGN.md` | Design of all three tabs with wireframes, states and the exact delta the implementation task must apply to the existing preview |
| `FIELDS-AND-BEHAVIOR.md` | Field/control/source/validation tables for Benefits deltas, Funding, Limits and Simulator |
| `RELATIONS.md` | Conceptual model, ownership boundaries, fixed decision flow (§23.2), data journey and gates |
| `OWNER-DECISIONS.md` | Approved decisions recap, proposed defaults needing approval, open policies (nothing defaulted silently) |
| `ARCHITECTURE-COMPLIANCE.md` | Mapping to §13–§23, FUNDING-DESIGN-PLAN and canonical AQ-01..08, plus scale/security constraints |

## What was reviewed

- The entire post-baseline owner decision set: language (§13), benefit targets (§14), price bases (§15), SetPrice and safety (§16/§16.4), automatic same-item gift removal (§17), business-facing item picker (§17.1), shared catalog bundle (§18), gift choice (§19), shipping (§20), cashback (§21), platform loyalty (§22), simple repetition/composition (§23), funding design plan and roadmap alignment.
- The existing preview capabilities (rewards/tiers/funding/simulator, P01–P35 seeds, shared selectors, registry locale) so the design reuses rather than rewrites accepted sections.

## Next task (after approval)

1. Apply the delta list in `FINAL-DESIGN.md` §7 to the existing `design-preview` feature only.
2. Use fixture catalogs; no backend/API/schema/persistence.
3. Run typecheck, focused preview tests, architecture guards and one build.
4. Capture fa/en/ru RTL/LTR browser evidence for Benefits, Funding, Limits, Simulator and the pending decision labels.
5. Preserve all prior evidence and accepted Conditions/Customers designs.

No S11-B, no S12 and no promotion calculation engine is authorized by this package.

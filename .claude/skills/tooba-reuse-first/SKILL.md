---
name: tooba-reuse-first
description: AQ-03 and AQ-05 search-before-write discipline for Tooba. Use at the start of any implementation task, before creating a component, service, contract or abstraction.
---

# Tooba Reuse First (AQ-03, AQ-05)

Search the repository **before** writing. Most "new" needs in this codebase already have an owner.

## Procedure

1. Query the shared Graphify graph for the capability you are about to build:
   `GRAPHIFY_BACKEND=none graphify query "<capability>"` from the repository root.
2. Read the canonical implementation the graph surfaces, not a similar-looking one.
3. Map what already exists before proposing anything:
   - UI: central forms, grid, modal, combobox, tokens.
   - Frontend: typed adapters, selectors, state slices.
   - Backend: existing contract, port, service and domain policy.
   - Localization: existing keys that already say this.
4. If reuse is genuinely insufficient, state exactly why and what the smallest extension is.
5. If the extension changes a shared component, the Architect owns approval of affected consumers. A worker does not silently change a shared surface.

## Evidence a worker must return

- The graph query actually run and what it returned.
- The existing assets found and the one chosen, named precisely.
- A short justification for anything newly created.
- The consumers of any shared component that changed.

## Negative examples (do not do these)

- Creating `PartnerPicker` when a central remote combobox already exists.
- A new `CampaignService` beside the existing Application handler that already owns the rule.
- A fresh error resource file that duplicates keys already in the module catalog.
- Changing a shared dialog's behaviour to make one screen easier.

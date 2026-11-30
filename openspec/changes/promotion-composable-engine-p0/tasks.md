# Tasks

## Historical design work (not final acceptance)

- [x] Verify Git remote, branch, HEAD and working-tree state; record it.
- [x] Recover canonical P01–P35; earlier claims of missing documents and a constructed catalog are superseded.
- [x] Write the binding design kernel: aggregates, condition-tree shape, reward variants, stacking, funding, limits, money, contracts.
- [x] Produce the source-grounded architecture audit with a seven-axis capability matrix and a 35-row gap table.
- [x] Produce the module ownership and dependency map, including edition isolation.
- [x] Produce the domain model and reference schema, with concurrency, idempotency, indexing and additive migration.
- [x] Produce the versioned contract layer, including legacy v1 compatibility.
- [x] Produce the engine specification and the commercial policy decision tables.
- [x] Produce the security review.
- [x] Produce the production-shaped UX design preview reusing the existing design system.
- [x] Verify the preview in real Chromium; record the evidence and fix the defect it exposed.
- [x] Validate this OpenSpec change.

## Implementation (NOT authorised — requires explicit owner design approval)

- [ ] Independent P0 design acceptance and SCALE-AC10, then owner visual approval.
- [ ] Owner decides the commercial-policy rows marked owner-policy in the financial policy tables.
- [ ] Owner approves the design preview appearance.
- [ ] Implement the versioned aggregate and publish transition.
- [ ] Implement the typed condition tree with publish-time validation.
- [ ] Implement the typed reward set and the allocation/rounding maths.
- [ ] Implement stacking, exclusive groups and the fail-closed conflict path.
- [ ] Implement funding attribution and its invariants.
- [ ] Implement the claim lifecycle, limits, budget and quota with their concurrency guarantees.
- [ ] Implement the v2 evaluation contract and the v1 adapter with shadow comparison.
- [ ] Apply the additive migration to both editions and prove legacy equivalence.
- [ ] Wire checkout, order snapshot, cancellation and refund reversal.
- [ ] Implement the bilingual admin surface from the approved design.
- [ ] Execute the acceptance matrix and record immutable evidence per case.

## Explicitly out of scope

- Any P1 pattern outside the 35-pattern catalog.
- Any change to Pricing, Payment, Fulfillment, Inventory, Order or Party behaviour.
- Any new branch, worktree, database reset or destructive migration.
- Any production implementation before owner design approval.

## Current ECC closure (not accepted)
- [ ] Validate reconciled OpenSpec strictly on exact candidate.
- [ ] Complete applicable immutable FD01–FD19 and 119 acceptance cases; distinguish design, preview and future production proof.
- [ ] Resolve or explicitly gate owner-policy dependencies. No P1 before independent architect and owner approval.

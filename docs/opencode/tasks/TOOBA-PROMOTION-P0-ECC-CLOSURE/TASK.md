# TOOBA-PROMOTION-P0-ECC-CLOSURE
Task-ID: TOOBA-PROMOTION-P0-ECC-CLOSURE
Parent-Task: TOOBA-PROMOTION-P0-FINAL-DESIGN
Repository: mrnikiemami-code/Tooba
Branch: opencode/iso-agents-002
Expected-Base-SHA: 9710a0083ac266184191a17fa9a891907c4c1c12
Channel: existing owner OpenCode/ECC local session
Worker-Id: existing OpenCode primary coordinator
Agent-Type: opencode
Model: existing configured Metis DeepSeek Flash (verify actual, do not alter)
Protocol: TOOBA-OPENCODE-DELIVERY-V1
automaticNextImplementationTask: NONE
Stage: P0 design preview closure only. Owner authorized return to existing OpenCode/ECC; no P1, real backend, migration, DB write, new environment or product Offer modification.

## Scope and evidence
Read existing AGENTS.md, DEV-HOST-TEST-POLICY, ARCHITECT-DELIVERY-METHOD, ARCHITECT-QUALITY-GATE, existing Frontend Design and Impeccable skills, docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/final-design/TASK.md and matrix, FINAL-DESIGN-VERIFICATION.md, FINAL-DOMAIN-DESIGN.md, ../TOOBA-PROMOTION-P0-HERMES/16-ARCHITECT-SCREEN-SPEC.md (relative to this task parent), domain-r3b/ARCHITECT-DESIGN-DECISIONS.md and scale-addendum in Hermes task tree. Preserve all prior history, accepted behavior and original FD01–19. Actual source review confirms comma-separated IDs in preview-scope.tsx, one rule only and placeholder base fields in design-preview-screen.tsx, incomplete tiers and simulator, 28 guard failures including growth in preview-model/preview-i18n; prior 13 Playwright checks are not full FD proof. No redoing prior full audit. No production endpoint, persistence or permission proof claimed; preview is bounded local in-memory only. Real future owners/ports remain Promotion and existing Contracts of Catalog/Offer/Pricing/Inventory/Order/etc; no foreign DB or Host business logic. Pending owner policies remain gated, continue other work.

## ECC coordination
Use actual installed ECC agents and native OpenCode delegation, not invented roles or new configs. One coordinator; up to 4 focused lanes (actual installed agent names in receipt): A architecture/OpenSpec; B preview model/fixtures/semantic tests; C UI on that model (shared contract first); D independent reviewer/tester/evidence. Parallel only disjoint files and read-only review; coordinator owns integration, common interface and shared files. No overlapping edits/builds, no new worktree/branch or Hermes/Cursor invocation. Existing :3000/:5088, do not touch Host/DB; one final sequential build, one controlled frontend restart only if needed. Preserve local .opencode/opencode.json and other user changes; no forced reset/push. No additional task loop. Budget conscious: bounded relevant source retrieval, no redundant agent reviews; report actual invocation count/time/cost only if measured.

## Requirements and acceptance (immutable)
- REQ-FD01: AQ-01 through AQ-08 complete design trace, each with actual owner paths, symbols, negative boundaries, applicability, future implementation oracles. Resolve all binding architect corrections.
- REQ-FD02: Full use-case CQRS map; all relevant commands/queries/handlers/validators/Result/endpoint or contract adapter, auth, transaction and idempotency.
- REQ-FD03: Trusted CommerceContext, existing Checkout/V2 root, preserved legacy status/IDs/semantics, central precision and language, no new guard or foreign DB references.
- REQ-FD04: One resolved design of Campaign -> multiple Rules -> immutable Revisions, typed facts/Unknown, nine benefits, ranges, funding, claim and compensation.
- REQ-FD05: Complete SCALE-AC10 design and verification protocol against SCALE-AC01..09; 1000 distinct sellers, 500000 distinct products, broad campaign and concurrent campaigns.
- REQ-FD06: Existing AppDataGrid list + new/template/standalone, fresh draft, read-only view, lifecycle affordance, compact list and standard row actions.
- REQ-FD07: Seven-tab workflow as owner agreed; meaningful basic fields (name/owner/currency/start/end/automatic or coupon), rule selection and multiple rules, persistent draft state across tabs, clean New.
- REQ-FD08: Qualifying versus benefit scopes, all/filter/direct, exclusions, bounded searchable choices (mock explicitly), dynamic/frozen distinction.
- REQ-FD09: Compact human-readable typed condition builder with AND/OR/NOT, add/remove/nest groups, NOT unary, typed operator/value, bounded AST, Unknown fail-closed.
- REQ-FD10: Nine benefits with plain-language labels, compact reward list, searchable shared picker, multiple rewards per rule, same/different gift/pack/choice, duplicate actual values.
- REQ-FD11: Quantity/spend tiers explicit lower/upper inclusion, AllUnits/Marginal, multiple benefits per tier, repeat cap, decimal quantities and overlap rejection.
- REQ-FD12: Funding choice seller/platform/authorized partner/shared; only shared opens allocation details; each benefit may have distinct authorized funding; funding edited once; budget/usage separate.
- REQ-FD13: Plain-language limits and stacking/coupon policy, separate budget/consumption and settings; gated unresolved commercial decisions.
- REQ-FD14: Editable cart simulator with custom items/qty/customer/shipping/coupon/time/unknown, exact benefit allocations and clear hypothetical label.
- REQ-FD15: All 35 canonical template semantic seeds, searchable picker and actual usable draft; phase/ownership dependency states visible.
- REQ-FD16: Existing seven-tab Offer workspace parity, relevant rule/status summary and central authoring navigation concept with permission/read-only guards.
- REQ-FD17: Professional density: shared controls, RTL action alignment, FA/EN mock only, responsive 1440/1024/390, no native giant list, no repeated warning/raw IDs/dual vertical scroll.
- REQ-FD18: Existing typecheck/build, model tests, architecture guards, real Playwright and strict OpenSpec (changed design spec). Preserve original matrices; report exact SHA/build/commands/results.
- REQ-FD19: Scope protected; no production backend/API/migration/DB write, main/Cursor/OpenCode rules/agents/config/guards untouched; no new env; independent gate.
Exact mandatory test IDs and GIVEN/action/expected/negative/boundary in ACCEPTANCE-MATRIX.json (119 tests); freeze independent per-pattern fixture expectations before executing. All design-only proof grades explicitly distinguished from real browser/model and future production NOT_RUN. Existing acceptance-gate.cjs is persistence-specific (requires tooba_alpha and Host SHA); no fake database/Host proof to satisfy it. Use task-local preview/design evidence validator with exact matrix IDs, source/build binding where applicable, scenario and evidence SHA256, independent expected/observed facts and negative self-tests; do not edit shared checker. No PASS for unexecuted case or rendered-text-only substitute. No raw IDs user-facing; shared searchable multi-select, no commas; labels exactly owner agreed. Use Frontend Design documented entry point for completing already-agreed preview, Impeccable critique and post-check, reconcile OpenSpec design before preview changes; no actual production implementation or final design approval by worker. Existing prototype files only and task-local design docs/spec/evidence; split oversized preview files cohesively and run guard, never weaken baseline. Keep unrelated 26 reported violations out of scope and verify actual before/after. 
## Exit
Complete safe independent cases; isolate only genuine missing commercial decision; do not stop on ordinary coding/test gaps. One integration and consolidated repair/rerun under existing delivery method. Exact per-test ledger, independent raw evidence and checker, all AQ design/preview/production grades separately, actual ECC agents and source/served build, owner policy list. Exit READY_FOR_ARCHITECT_REVIEW or BLOCKED_PREFLIGHT / BLOCKED_IMPLEMENTATION / BLOCKED_EVIDENCE with exact remaining cases and exhausted safe work. STOP_FOR_ARCHITECT; owner visual review and architect gate before P1.

# Claude | S11 SEL-01 | One delivery

Work on opencode/iso-agents-002 from 3a139a481e55999b378cd08eb48f2d62b7ce4e59 or its latest descendant. Execute only this delta. The four repairs in FINAL/plan.md already landed at 96d770a6b2683312921a54d399fe8ae542fb51a0.

1. In src/frontend/features/admin-promotions/approved/preview-customer-selection-reference.ts, parseStaged lines 145–148, build one Set per normalized array. Compare sizes for duplicates and use addIds.some(id => removeSet.has(id)). Keep normalized arrays and order in the payload.
2. In src/backend/Modules/Promotion/Tooba.Promotion.Application/Promotions/Commands/SaveCampaignWorkspaceCommand.cs, ValidStaged lines 209–214, retain null, bound and empty GUID checks before allocation. Build each HashSet<Guid> once, compare counts and use Overlaps. Replace both Distinct scans and the nested list lookup. Expected O(add + remove). Preserve clear, matching, revision, error and 200-item batching semantics. No API or schema change.

Run only affected cases once. Reuse existing tests or add missing assertions in preview-customer-mapper.identity.test.ts and CampaignWorkspaceSaveCommandTests.cs. Accept disjoint mixed edits. Reject duplicates on either side and one cross-list overlap before writes, including case variants in TypeScript.

For the outstanding persistence gap from 96d770a6 only, reuse any valid existing PostgreSQL result. Otherwise use one authorized isolated DEV run to verify forward migration 20261226020000, persisted tier supplier reread, and rollback of staged membership and revision after a later contract failure. No reset or shared data changes. If unavailable, state the blocker and still deliver the code.

No blanket suites, Fast Build, browser replay, 500k workload, screenshots or new evidence docs. Leave F04 policy, Dynamic fixtures, architect receipt and S12 untouched. Use fenced commit/push without force. Return SHA, remote parity, focused outcomes and any blocker in one message.

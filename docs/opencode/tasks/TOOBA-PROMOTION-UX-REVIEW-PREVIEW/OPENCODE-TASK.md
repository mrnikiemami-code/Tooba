# TOOBA-PROMOTION-UX-REVIEW-PREVIEW

Task-ID: TOOBA-PROMOTION-UX-REVIEW-PREVIEW
Repository: mrnikiemami-code/Tooba
Branch: opencode/iso-agents-002
Expected-Remote-Base-SHA: ed8cf83ee611c2276eb0d04ef3cedaa02accd940
Workspace: existing Tooba OpenCode worktree at \`D:\Users\User\source\repos\SarvNewVer-opencode-iso-002\`
Status: PREVIEW_ONLY — architect source committed; owner visual approval pending.
Priority: make the revised «شرایط دریافت» design visible for owner review.

## Goal

Pull and verify the architect's revised Offer selector, Rule-condition editor and Customer targeting UX, then serve the existing design preview for the owner. This task is **not** a redesign or integration task.

Preview route:

\`/admin/promotions/design-preview?previewOwner=marketplace-admin\`

Use the existing Tooba Next preview on port \`:3000\` if it belongs to this worktree. Never allocate another port. Do not touch Host \`:5088\`.

## Required repository recovery

1. Confirm this is the Tooba repository and the current branch is exactly \`opencode/iso-agents-002\`.
2. Record \`git status --short --branch\`, \`git rev-parse HEAD\`, and \`git remote -v\`.
3. Preserve all user changes. If the worktree is dirty, inspect and report exact files before pulling. Do not stash, discard, reset, clean, or overwrite.
4. Fetch origin. Use only \`git pull --ff-only\`. Remote must contain \`ed8cf83ee611c2276eb0d04ef3cedaa02accd940\` or a descendant. If branch identity or ancestry differs, STOP.
5. No branch, worktree, merge, rebase, cherry-pick, force-push or history rewrite.

## Source scope already committed by the architect

Latest shared-component source milestone: `ed8cf83ee611c2276eb0d04ef3cedaa02accd940` (same branch; no new branch/worktree). The architect has also corrected the exact compile-time issues reported by the first OpenCode typecheck: imported `AppConditionTreeNode` into the shared component, imported the existing Design System `Select` into the customer adapter, explicitly narrowed the customer all/any operator, and removed the nonexistent `AppConditionTreeLeaf` barrel export.

- `src/frontend/design-system/app-condition-builder/AppConditionBuilder.tsx`: one generic, typed, reusable visual tree renderer. It owns recursive group layout, all/any controls, NOT wrapping/unwrapping, visible connectors, depth-aware color treatment, immediate condition rows, remove actions and bounded nesting/node counts.
- `condition-tree.ts` and `condition-types.ts`: canonical UI tree contract plus immutable tree operations. NOT around multiple siblings preserves their previous all/any set when toggled on and off.
- `preview-rule-builder.tsx`: Rule condition editing now adapts `PreviewConditionNode` to the shared component. Each Rule remains independent; all/any/NOT exist only inside that Rule. Nested owner selectors are included in the existing depth/node budget.
- `preview-owner-dynamic-selector.tsx`: Offer/Variant dynamic filters now adapt `SelectorGroup`/`SelectorLeaf` to the same shared component. Field/operator/value editors remain domain-specific slots.
- `preview-target-customers.tsx`: customer inclusion and legacy compatibility editing adapt the existing React Query Builder data shape to the same component. Customer exclusions use the same component with fixed OR and no nested group/NOT authoring. The customer persistence/evaluation shape is not replaced.
- `condition-tree.test.ts`: focused tests cover nested add/remove, NOT round-trip, preservation of all/any semantics, and NOT arity. `src/frontend/package.json` exposes `npm run test:condition-builder`.
- The design-system barrel exports the generic component, tree types and immutable helpers.

Architect source commits: `edec944b` (shared component), `30f5beac` (Offer migration), `2d75c8ec` (Rule migration), `6d9969f6` (Customer migration), `058ad37d` (NOT/limit semantics), `3a6ae90f` (nested capacity), and `d2454cce` (nested Rule selector budgets), and `134abd2c` (customer NOT group round-trip preservation), and `ed8cf83e` (TypeScript import, adapter operator typing and barrel-export corrections from OpenCode's first typecheck report).

All three areas now use the same visual component. Domain-specific fields, value pickers, selection dialogs and data models remain owned by their respective feature adapters.

## Verification — one pass, no repair loop

From \`src/frontend\`:

1. Confirm Node/npm versions and dependency availability. Use the existing \`package-lock.json\`; run \`npm ci\` only if dependencies are absent or lockfile state requires it. Do not upgrade packages.
2. Run the shared component structural suite: `npm run test:condition-builder`.
3. Run focused feature tests:
   `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-owner-conditions.test.ts`
   `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-model-customers.test.ts`
4. Run `npm run typecheck`.
5. Do not modify source. If any focused test or typecheck fails, record the exact failure and STOP for the architect. Do not weaken tests or architecture guards.

5. Inspect whether the existing Next process on \`:3000\` belongs to this Tooba worktree:
   - If it is the correct dev server, use HMR; do not rebuild or restart unnecessarily.
   - If it is the correct production preview, run one \`npm run build\` only if required, then restart only that same verified process on \`:3000\`.
   - If no process exists and \`:3000\` is free, start the existing app on \`:3000\`.
   - If the process cannot be identified safely or the port belongs to another app, do not kill it and do not use another port; report the blocker.
6. Use the repository's existing Playwright/browser workflow. Do not add dependencies.

## Required visual checks

Test FA/RTL and EN/LTR at desktop 1440px, tablet 1024px and mobile 390px.

1. Rule independence
   - At least two Rule cards remain independent; there is no AND/OR/NOT control between Rule cards.
   - Inside one Rule, switch the root set between all-of and any-of; verify only that Rule changes.
   - Add a condition from the searchable condition selector and verify its editable row appears immediately.
   - Add a nested set, add conditions inside it, switch its all/any mode, and remove a condition/set.
   - Toggle inverse on one condition and on a nested set. For a set with multiple children, verify the editor preserves the existing inner all/any logic when wrapping it in NOT.
   - Confirm group colors, borders, indentation and connector labels make the tree readable; no raw technical Group/Predicate/Tree vocabulary in the normal path.

2. Offer — direct selection
   - Open the shared grid dialog, search, select across pages, and review selected items in its Selected tab.
   - The main form displays only selected count + Manage. Verify 100 selected Offers do not create 100 tags/chips/rows.
   - Check any / all / none matching choices.

3. Offer — automatic filters
   - Select a field and verify the editable filter row appears immediately.
   - Add a nested set; verify all/any connectors, color-coded set cards, inverse, field/operator/value editing, and remove.
   - Check that an inverse filter inside a set and an inverse nested set preserve the intended tree when edited.

4. Customer targeting
   - All customers, membership levels and direct selection are clear.
   - Membership + direct selection can combine; use Add criterion / Add set in the shared builder to create nested criteria and verify all/any/NOT controls are readable.
   - Exclusions remain separate, fixed-OR and higher priority; verify direct customer selection uses the shared grid dialog and does not render one tag per customer.

5. Layout and accessibility
   - No horizontal overflow, clipped controls, broken alignment, or inaccessible tap targets at the three viewport sizes.
   - Nested groups remain vertically readable on 390px; no horizontal scrolling is introduced.

## Strict non-goals

- No source edits, redesign, architecture decisions or new components.
- No API/CQRS/durable selection-session integration.
- No Domain/Application/Contracts/Infrastructure/API changes.
- No migration, SQL, database reset/seed, edition switch or Host restart.
- No new port, branch, worktree, package, provider/model or OpenCode rule change.
- Do not claim the preview counts are server-owned or that 500,000-member performance has been measured. This remains a fixture/local-state design preview until the later integration milestone.
- Do not commit or push source changes. Evidence may be saved in the existing task evidence folder only if the repository's workflow already supports it.

## Final report

Return:
- workspace path, branch, initial/final HEAD, pull result, worktree cleanliness;
- exact focused test and typecheck results;
- build result (PASS/FAIL/NOT_RUN) and whether it was needed;
- verified Next process identity and preview URL/port;
- visual results for each locale and viewport, including the required Offer/Rule/Customer scenarios;
- evidence paths/screenshots;
- exact blockers and next action;
- explicit confirmation that no source, API, migration, DB, Host, port, branch or worktree was changed.

Stop after the preview is visible and hand the route to the owner. Do not proceed to integration.

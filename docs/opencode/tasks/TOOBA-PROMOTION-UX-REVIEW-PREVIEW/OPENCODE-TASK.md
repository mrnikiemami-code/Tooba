# TOOBA-PROMOTION-UX-REVIEW-PREVIEW

Task-ID: TOOBA-PROMOTION-UX-REVIEW-PREVIEW
Repository: mrnikiemami-code/Tooba
Branch: opencode/iso-agents-002
Expected-Remote-Base-SHA: 9f318633d0449c0eabfb8ed480428e133e431d4e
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
4. Fetch origin. Use only \`git pull --ff-only\`. Remote must contain \`a0bebc9e1a421ca48b4e99f36d6b8377614896b2\` or a descendant. If branch identity or ancestry differs, STOP.
5. No branch, worktree, merge, rebase, cherry-pick, force-push or history rewrite.

## Source scope already committed by the architect

Latest visual source milestone: 9f318633d0449c0eabfb8ed480428e133e431d4e (same branch; no new branch/worktree).

- preview-owner-offer-selector.tsx: direct Offer selection still shows only selected count + Manage; shared AppGridSelectionDialog owns search, paging and selected-item review.
- preview-owner-dynamic-selector.tsx: Offer filters now use a recursive visual query builder. All/any sets, nested sets, per-filter inverse, colored containers, visible and/or connectors, immediate filter creation and remove are supported.
- preview-rule-builder.tsx: each Rule remains independent. Inside one Rule, conditions are authored in a recursive visual tree with all/any sets, nested sets, NOT/inverse, colored group containers, visible connectors, immediate condition creation and remove.
- preview-target-customers.tsx: selected-customer inclusion now uses the shared React Query Builder with nested groups and plain-language combinators; membership and direct customer selection can combine. Exclusions remain a separate fixed-OR flow with the shared grid picker and priority semantics.
- design-system/app-condition-builder/AppConditionBuilder.tsx: nested group containers receive depth-aware colors and visual borders; default behavior is unchanged for other callers.
- preview-i18n-fa.ts / preview-i18n-en.ts: group/combinator wording is plain language rather than raw AND/OR/NOT labels.

Architect source commits in this milestone include d5a132b8, 5676cc25, f3c31418, 8c47d8ed, ad9e9dc8, b27416ee, 17c3782b, 137f9f84, 4f03573a and final source head 9f318633.

## Verification — one pass, no repair loop

From \`src/frontend\`:

1. Confirm Node/npm versions and dependency availability. Use the existing \`package-lock.json\`; run \`npm ci\` only if dependencies are absent or lockfile state requires it. Do not upgrade packages.
2. Run focused tests:
   \`node --experimental-strip-types --test app/admin/promotions/design-preview/preview-owner-conditions.test.ts\`
   \`node --experimental-strip-types --test app/admin/promotions/design-preview/preview-model-customers.test.ts\`
3. Run \`npm run typecheck\`.
4. Do not modify source. If any focused test or typecheck fails, record the exact failure and STOP for the architect. Do not weaken tests or architecture guards.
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
   - Membership + direct selection can combine; use Add rule / Add group to create nested criteria and verify all/any/NOT controls are readable.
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

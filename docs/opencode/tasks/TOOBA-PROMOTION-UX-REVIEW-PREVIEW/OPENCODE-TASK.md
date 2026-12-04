# TOOBA-PROMOTION-UX-REVIEW-PREVIEW

Task-ID: TOOBA-PROMOTION-UX-REVIEW-PREVIEW
Repository: mrnikiemami-code/Tooba
Branch: opencode/iso-agents-002
Expected-Remote-Base-SHA: a0bebc9e1a421ca48b4e99f36d6b8377614896b2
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

- \`preview-owner-offer-selector.tsx\`: count + manage action; no inline selected Offer rows; compact direct/dynamic mode control.
- \`preview-owner-dynamic-selector.tsx\`: flat filter authoring; selecting a field adds its editable filter immediately; plain-language all/any and per-filter inverse control.
- \`preview-rule-builder.tsx\`: selecting a condition adds its editable card immediately; Rule cards remain independent; condition combination is scoped to one Rule.
- \`preview-target-customers.tsx\`: all customers / membership levels / direct selection; membership and direct selection can combine; exclusions have priority; no per-customer tags or inline row list.
- \`design-system/app-condition-builder/AppConditionBuilder.tsx\`: optional flat mode for the existing React Query Builder. Existing default callers are unchanged.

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

Test both preview locales (FA/RTL and EN/LTR) at desktop 1440px, tablet 1024px and mobile 390px.

1. **Rule independence**
   - Two or more Rule cards remain separate; there is no AND/OR/NOT control connecting Rule cards.
   - Inside one Rule, “all conditions / at least one condition” changes only that Rule.
   - Selecting a condition type immediately adds a visible editable card; no separate Add button is required.
   - Per-condition inverse control is understandable and does not expose raw NOT/group/tree vocabulary in the default view.
2. **Offer — direct selection**
   - Open the shared grid dialog, search, select across pages, and review selected items in its Selected tab.
   - The main form displays only the selected count and Manage action. Verify 100 selected Offers do not create 100 tags/chips/rows.
   - Check any / all / none matching choices.
3. **Offer — automatic filters**
   - Selecting a filter field immediately creates an editable filter.
   - Check all filters / at least one filter, field/operator/value editing, per-filter inverse, and remove.
   - Default UI does not expose technical group controls.
4. **Customer targeting**
   - All customers, membership levels and direct selection are clear.
   - Membership + direct selection can be combined; test both root combinators.
   - Exclusions are separate and take priority.
   - Direct customer selection uses the shared grid dialog; the main form shows a count and Manage action, not one tag/row per customer.
5. No horizontal overflow, clipped controls, broken alignment, or inaccessible tap targets at the three viewport sizes.

If browser automation is unavailable, mark visual checks NOT_RUN and provide the exact preview route for owner review.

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

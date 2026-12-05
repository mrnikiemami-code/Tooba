> **SUPERSEDED — DO NOT EXECUTE THIS TASK.**  
> The owner reviewed the preview screenshots on 2026-12-05 and requested a revised shared MultiSelect and unified customer-target navigation. Execute only `docs/opencode/tasks/TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-REVISION/OPENCODE-TASK.md`. This older task remains for historical traceability.

# TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-PREVIEW

Task-ID: TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-PREVIEW  
Repository: mrnikiemami-code/Tooba  
Branch: opencode/iso-agents-002  
Expected-Remote-Base-SHA: 5dcaba7a5f4b2e40eda35c38291d2fbc6122409d  
Workspace: existing Tooba OpenCode worktree at `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`  
Status: PREVIEW_ONLY — architect source committed; owner visual approval pending.  
Priority: show the redesigned «مشتریان هدف» tab for owner review.

## Goal

Prepare and verify the customer-target design committed by the architect. This is a **preview-only** task. Do not redesign, repair source, integrate backend, or proceed to the next campaign tab.

Preview route:

`/admin/promotions/design-preview?previewOwner=marketplace-admin`

Use the existing Tooba Next preview on port `:3000` if it belongs to this worktree. Never allocate another port. Do not touch Host `:5088`.

## Required repository recovery

1. Confirm this is the Tooba repository and the current branch is exactly `opencode/iso-agents-002`.
2. Record `git status --short --branch`, `git rev-parse HEAD`, and `git remote -v`.
3. Preserve all user changes and the three previously reported untracked evidence files. Do not stash, discard, reset, clean, restore, or overwrite.
4. Fetch origin and use only `git pull --ff-only`. Remote must contain `5dcaba7a5f4b2e40eda35c38291d2fbc6122409d` or a descendant. If branch identity/ancestry differs, STOP and report.
5. No new branch/worktree, merge, rebase, cherry-pick, force-push or history rewrite.

## Source scope already committed by the architect

The source milestone is `5dcaba7a5f4b2e40eda35c38291d2fbc6122409d`, with three architect commits after the previous preview baseline:

- `e2200db2` — redesign customer dynamic selection and exclusion tabs.
- `45db18b1` — remove obsolete customer selector helpers.
- `5dcaba7a` — localize the vertical multi-select summary.

Files:
- `src/frontend/app/admin/promotions/design-preview/preview-target-customers.tsx`
- `src/frontend/design-system/app-multi-select/AppMultiSelect.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-model-customers.test.ts`

Design contract:
- Inclusion mode has exactly two top-level choices: **All customers** and **Dynamic selection**.
- The old top-level Membership and Direct-selection buttons are gone.
- Dynamic selection uses the shared `AppConditionBuilder` and one selector with exactly three options: Direct customer selection, Membership level, Customer group.
- Choosing a type immediately creates its editable condition row.
- Direct customer selection uses the existing `AppGridSelectionDialog`; do not render one tag/row per customer.
- Membership and Customer group use the shared Design System `AppMultiSelect`: searchable checkboxes, count in the control, vertical selected-value summary, maximum four visible labels and a remaining-count summary. No comma-separated inline selected-value string.
- Included and Excluded customers are separate tabs. Excluded tab displays a count and switches to warning styling when an exclusion item/criterion exists.
- Exclusions remain fixed-OR, with nested groups and group NOT disabled. Exclusions override inclusion, including All customers mode.
- Rule, Offer and Customer continue to use the same shared `AppConditionBuilder`; do not create another builder or customer-only visual tree.
- This remains a design preview. Do not claim durable Promotion selection state or 500,000-customer performance.

## Verification — one pass, no source repair loop

From `src/frontend`:

1. Confirm Node/npm and dependency availability. Use the existing lockfile; do not upgrade packages. Run `npm ci` only if dependencies are absent or lockfile state requires it.
2. Run `npm run test:condition-builder`.
3. Run the focused customer model suite:
   `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-model-customers.test.ts`
4. Run `npm run typecheck`.
5. Do not edit source. If a test or typecheck fails, capture the exact command and diagnostics and STOP for the architect. Do not weaken tests or architecture guards.

## Preview preparation

1. Identify the existing Next process on `:3000` and verify it belongs to this Tooba worktree.
2. If it is the correct dev server, use HMR; do not rebuild or restart unnecessarily.
3. If it is the correct production preview and the source change is not served, run one `npm run build` only if required, then restart only that same verified process on `:3000`.
4. If no process exists and `:3000` is free, start the existing app on `:3000`.
5. If the process cannot be identified safely or the port belongs to another app, do not kill it and do not use another port; report the blocker.
6. Use the repository's existing browser/Playwright workflow. Do not add dependencies.

## Required visual checks

Test FA/RTL and EN/LTR at 1440px, 1024px and 390px.

### A. Inclusion mode
- Only All customers and Dynamic selection appear as top-level inclusion choices.
- The old Membership-level and Direct-selection top-level buttons are absent.
- All customers mode explains that excluded customers are still omitted.
- Switching between All and Dynamic does not erase the saved in-memory include/exclude trees.

### B. Dynamic selection
- The shared builder is used; no customer-specific parallel builder exists.
- The add-selection combobox contains exactly Direct customer selection, Membership level and Customer group.
- Selecting each option immediately creates one editable condition row.
- Direct selection opens the existing grid dialog, supports search and page-based selection, and shows count/manage rather than per-customer tags.
- Membership level opens the shared searchable multi-select.
- Customer group opens the same shared searchable multi-select with group options.
- The multi-select search filters options; selecting/unselecting updates the count and vertical summary.
- Selected values are displayed one per row, not comma-separated on one line.
- When more than four values are selected, show only four labels and a remaining-count summary; no unbounded tag/row rendering.

### C. Excluded customers tab
- Included and Excluded customers are separate tabs, not vertically stacked cards.
- With no exclusions, the tab is neutral and shows zero.
- Add one or more exclusion values; the tab changes to warning styling and shows the selected count.
- Count reflects selected values; an incomplete newly added criterion must still visibly signal that an exclusion is being authored.
- Exclusion selector offers Direct customer, Membership level and Customer group.
- Exclusion builder remains fixed-OR; no nested-group or group-NOT controls.
- Exclusion matching overrides included customers and All customers mode.
- Switching tabs preserves all selections.

### D. Layout and localization
- FA/RTL and EN/LTR at 1440/1024/390.
- No horizontal overflow, clipped dropdown, broken alignment or tiny tap targets.
- Multi-select option rows and selected summary are vertically readable on mobile.
- The exclusion count and warning state remain visible and understandable.

Capture screenshots/evidence for the customer panel in both locales and at least desktop/mobile widths. Record the exact evidence paths.

## Strict non-goals

- No source edits or local repair loop.
- No new or parallel condition builder or multi-select component.
- No Promotion API/CQRS/durable selection-session integration.
- No Domain/Application/Contracts/Infrastructure/API changes.
- No migration, SQL, database reset/seed, edition switch or Host restart.
- No new port, branch, worktree, package, provider/model or OpenCode rule change.
- Do not claim that preview counts are server-owned or that 500,000-customer performance has been measured.
- Do not commit/push source changes. Preserve any pre-existing untracked evidence.

## Final report

Return:
- workspace, branch, initial/final HEAD, fast-forward result and worktree status;
- exact focused test and typecheck results;
- build result (PASS/FAIL/NOT_RUN) and whether it was needed;
- verified Next process identity and preview URL/port;
- visual results for every scenario, locale and viewport;
- screenshot/evidence paths;
- exact blockers and next action;
- explicit confirmation that no source, Promotion API, migration, DB, Host, port, branch or worktree was changed.

Stop when the preview is visible and hand it to the owner. Do not proceed to the next campaign tab or backend integration.

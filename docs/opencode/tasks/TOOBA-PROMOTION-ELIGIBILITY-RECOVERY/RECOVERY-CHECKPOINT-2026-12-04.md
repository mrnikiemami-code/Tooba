# TOOBA Promotion Eligibility — Recovery Checkpoint (2026-12-04)

**Status:** PARTIAL — the reusable shared visual condition builder is wired into Rule, Offer and Customer preview flows; the customer-target UX redesign and shared vertical multi-select are committed; the customer-specific preview and owner visual approval are pending; Promotion backend/API integration remains deferred; architect continues via GitHub  
**Repository:** `mrnikiemami-code/Tooba`  
**Branch:** `opencode/iso-agents-002`  
**Recovered implementation baseline:** `fa3640d2403d31d7eb4325e523d46e25e909db26`  
**Recovery-report commits:** `cb87bb7a767c0382d25e02e41c05a8da41a97043`, `b71e5fab8f3385709a3c92add9b50a094b9fbf07`  
**Architect workflow directive:** `docs/architecture/TOOBA-ARCHITECT-BOOTSTRAP.md` → “Owner recovery directive — Promotion eligibility conditions / no-Bridge workflow (2026-12-04)”  
**Recovery base:** `4edf107c5645638a5a1fb6fd04c215645392c5a6`  
**Scope:** Promotion campaign tab — «شرایط دریافت»; scalable reference selection and durable draft editing  
**Build / tests / migration:** NOT RUN in this recovery pass  
**Latest source audit:** [64-COMMIT-SOURCE-AUDIT-2026-12-04.md](./64-COMMIT-SOURCE-AUDIT-2026-12-04.md) — audited branch tip at the time of that audit: ef46c2cd1b; 64 commits / 165 files / +13,240 / -563.

## 1. What has been preserved in GitHub

The active branch was behind the already-created candidate chain. It has now been fast-forwarded from `4edf107` to `fa3640d` using an expected-SHA guard and **without force push**. A subsequent compare confirmed the branch and candidate are identical (0 ahead / 0 behind). This checkpoint was then committed on the same branch as `cb87bb7a767c0382d25e02e41c05a8da41a97043`; no new branch was created.

The recovered chain contains these 13 commits:

| Commit | Message |
|---|---|
| `06fcb047e578150722a21e4d6e76dfd2dc25bb91` | Add version-owned selection sets and cancellable edit-session schema |
| `311cc77569c3066375289346ab99983703c9fdf2` | Align selection-set unique index and frozen model metadata |
| `eda2f71db8d76998838523e14e84bda825232de3` | Implement bounded Promotion selection edit sessions and CQRS operations |
| `c54f95848fb0a9535cac9bfffd4e3550f32f942b` | Fix selection edit lifecycle and test atomic session workflow |
| `5575686311367ef7ec685c80a41e061b443c699c` | Complete tracked entity cleanup for selection edit transactions |
| `8c19e6c6bb36daf84966c4db0b4e3531a098c44a` | Expose authenticated Promotion draft selection session endpoints |
| `afaa6866992a197e9c437d2d8f592a84d3c8009e` | Harden selection session scoping and lifecycle invariants |
| `b1096d6cf5218e09d1b562f3fa58683e19dc9b22` | Align endpoint namespace and migration snapshot with selection-set model |
| `79cbe6cc3c4dcbf26cd5538f8c8051c4ae938144` | Remove obsolete endpoint root file and tighten edit-session predicates |
| `cb6cf40c5a3b7554502f1646ff6113484ec12438` | Update Promotion invariant and tree tests for explicit selection sets |
| `f0be8cab20089c5c31fddbcfdc12eaddeeea4aa3` | Update qualifying-quantity tests for selection-set ownership |
| `d339a269ebe35b1f7b50d7d78ee7a90d4061ac5a` | Correct selection edit cancellation revision assertion |
| `fa3640d2403d31d7eb4325e523d46e25e909db26` | Strengthen selection-set reference-kind integrity constraints |

The compare from `4edf107` to `fa3640d` reports **33 changed files, +2,491 / -259 lines**.

## 2. Code that is actually present in the recovered candidate

- Version-owned `PromotionConditionSelectionSet` aggregate and persisted membership.
- Cancellable `PromotionSelectionEditSession` and edit-member records.
- CQRS commands for begin, apply delta, confirm and cancel; queries for edit-session state, probes, paged reads and membership reads.
- Promotion-owned authoring endpoints for the draft selection session.
- Infrastructure membership-store implementation and EF mapping/snapshot updates.
- Additive migration `20261204127000_PromotionSelectionEditSessions`.
- Reference-kind and membership integrity constraints plus focused behavior/metadata tests.
- Qualifying-quantity conditions can own bounded membership rows and support multi-item product/variant targets.

The intended scale boundary recorded in the task/architecture material is server-owned selection membership: page reads are bounded (20), membership changes are batched (up to 200), counts are server-derived, and the browser must not receive hundreds of thousands of selected IDs or render them as tags.

## 3. What this candidate does NOT prove

The 13-commit diff contains backend Promotion/Application/Domain/Endpoints/Infrastructure/tests and architecture documentation. **It contains no changed `src/frontend/**` file.** Therefore it does not prove that the latest React Conditions-tab work described in the previous conversation was committed or recovered.

The branch already contains earlier preview files, including:

- `src/frontend/app/admin/promotions/design-preview/preview-owner-conditions.ts`
- `preview-owner-condition-editor.tsx`
- `preview-owner-condition-controls.tsx`
- `preview-owner-reference-picker.tsx`
- `preview-owner-dynamic-selector.tsx`
- `preview-owner-reference-api.ts`

These are existing branch files, not evidence of the latest uncommitted changes. In particular, the current reference-picker source still declares its locale input as `"fa" | "en"`; this does not satisfy the owner's requirement for all languages through the central Language Registry. The real API/draft/session integration and end-to-end React persistence must be audited rather than assumed.

## 4. Recovery limitation — local working tree

The architect has no usable OpenCode Bridge in this environment. Bridge health/session/message/diff/VCS calls and a new-session attempt returned internal tool errors. **Do not keep retrying Bridge and do not block source completion on it.** Continue architect work directly against the GitHub repository and the existing branch.

Consequently:

- The previous local worktree's `git status` and `git diff` have **not** been observed; the exact uncommitted hunks remain unknown.
- The prior chat activity log does record the workstream: inspecting branches and Promotion sources, implementing the eligibility authoring path, designing remote selection, repairing selection architecture, advancing redesign and adding validation coverage. This is evidence of the work performed, but not a source diff and cannot prove the final contents of uncommitted files.
- Do not claim the uncommitted React work was recovered. The 13-commit backend chain is preserved; reconstruct any missing React work from current GitHub source, requirements and activity notes, and label it as new implementation.
- No reset, clean, stash, checkout, branch creation, worktree creation, or local file deletion was performed by this recovery pass.

**No-Bridge operating rule:** continue source inspection and implementation directly through GitHub on `opencode/iso-agents-002`. Do not wait for, or repeatedly retry, Bridge access. Commit and push each coherent source milestone immediately, then update and commit this checkpoint with its SHA, changed files, decisions and next action.

## 5. Architecture and product constraints to retain

- Keep Promotion as the owning module for its selection-set authoring and persistence.
- Preserve CQRS, Contracts boundaries, module ownership, existing database ownership and current folder/namespace conventions.
- Keep server-side search, stable reference IDs, bounded page reads, exact selected-count projection and batched membership changes.
- No huge ID arrays, one-tag-per-selected-item UI, client-authoritative counts, or client-side expansion of descendants.
- Support nested AND / OR / NOT condition groups and all 19 condition types already defined by the Conditions requirements.
- Localization must resolve through the central Language Registry and all registered language resources; do not stop at Persian/English.
- The «شرایط دریافت» tab remains the scope. Do not expand into Benefits or change discount-engine execution semantics as part of UI completion.
- Preserve the existing branch, worktree, Host, ports and databases. Do not create another branch/worktree/port/Host/database.
- OpenCode is the final execution worker for build, automated tests and approved migrations on the two existing DEV databases, after the architect has completed source review and issued a bounded task. No build, tests, Host restart or migration was run during this recovery pass.

## 6. Next actions — ordered, no parallel redesign

1. Verify the current GitHub branch tip and inspect all existing Conditions-tab React, API, localization and test sources. Do not retry Bridge.
2. Reconcile the checked-in implementation with the previous chat activity notes and this checkpoint. Treat any missing React work as a reconstruction, not recovered uncommitted code.
3. Complete the architect-owned React ↔ Promotion API ↔ CQRS ↔ durable selection-session integration, all-language Language Registry localization, authorization/ownership, bounded page/batch behavior, concurrency and full condition coverage.
4. Commit and push each coherent implementation milestone to the same branch, then immediately append exact commit/file/status/next-step details here. No large uncommitted batch across chat limits.
5. After source completion and architect review, issue OpenCode one bounded task for build, automated/runtime tests and the approved migration on both existing DEV databases. OpenCode does not redesign or make architecture decisions. Current candidate is **not** declared build-passing, migration-applied or accepted.

## 7. Current truthful status

> **Historical checkpoint status:** the entries in this section record the earlier fa3640d recovery point. For the current audited branch state, use Section 8 and the linked 64-commit source audit.

- Branch recovery: **PASS** — implementation candidate `fa3640d` is preserved on the active branch, followed by the recovery-report commit `cb87bb7`.
- Recovered committed backend candidate: **PRESENT** — 13 commits / 33 files.
- Previous local uncommitted diff: **UNKNOWN** — not accessible; do not block on Bridge or claim recovery. Missing React work must be reconstructed and committed by the architect.
- React Conditions-tab completion: **NOT PROVEN** by the recovered 13-commit diff.
- Full Language Registry localization: **NOT PROVEN**; existing picker source still has fa/en typing.
- Build / tests / migrations / runtime acceptance: **NOT RUN**.
- Architect execution mode: **GitHub direct; no Bridge dependency**. Architect completes and commits source; OpenCode performs final build/tests/migrations only.
- Overall: **PARTIAL — continue architect implementation; DO NOT hand off to OpenCode yet**.


## 8. Superseding 64-commit source audit (2026-12-04)

**Canonical audit:** [64-COMMIT-SOURCE-AUDIT-2026-12-04.md](./64-COMMIT-SOURCE-AUDIT-2026-12-04.md)  
**Audited branch tip at the time of that audit:** ef46c2cd1b83a20dda438639767439fd4fbb8df3  
**Audited range:** 7740f3199136e01b86c8304e347b9eb70f2f01c1 → ef46c2cd1b83a20dda438639767439fd4fbb8df3  
**Verified compare:** 64 commits ahead / 0 behind; 165 files; +13,240 / -563.

This section supersedes the earlier 13-commit recovery slice as the source-of-truth description of the 64-commit audited range. The earlier 13-commit statement remains historically accurate for the candidate ending at fa3640d; it must not be used to claim that the current branch contains no React/frontend work. The later 64-commit range includes 18 Promotion preview files, 5 Design System files, feature/i18n changes, owner-reference UI and substantial Promotion backend work.

This does **not** prove that any prior local uncommitted diff was recovered. The audit proves only committed GitHub source at the audited HEAD.

**Current source findings:**
- The 19-condition owner-specific React editor, dynamic selector UI, reference picker, summary/read-only components and rule-management preview are present.
- The campaign preview remains fixture-backed and local React state; durable Promotion campaign/draft/tree persistence is not yet connected end-to-end.
- The shared AppGridSelectionDialog is reused, but the picker still stores OwnerRef[] and derives its selected count from the browser array.
- Promotion now contains campaign/rule/version/tree authoring source, CQRS, admin/seller routes, typed operands, version-owned selection sets, sparse edit sessions and bounded operations.
- Eight additive Promotion migrations are present in source only. Fifteen test/guard source files are present or changed.
- The owner editor remains fa/en-bound in places despite partial Language Registry culture/direction use. Full all-language localization is not complete.
- The generic AppConditionBuilder exists separately; its reuse/extension boundary with OwnerConditionEditor remains an explicit architect decision.
- SQL filtering and bounded reference APIs are present, but real query-plan, index, 500k-member and latency evidence is not.
- Build, tests, architecture guards, Host/Next runtime, migration application on both existing DEV databases and final acceptance remain NOT RUN / NOT PROVEN.

**Historical next-action plan at the audit baseline:** follow Section 7 of the linked audit after the current owner-approved design-only rework in Section 9. Do not recreate existing backend foundations, do not start another parallel condition builder, do not hand off architecture decisions to OpenCode, and do not issue the final OpenCode execution task until the owner has accepted the revised UX and the later React ↔ durable Promotion API ↔ selection-session path and all-language localization are complete and architect-reviewed.

**Branch/recovery constraints remain:** continue on opencode/iso-agents-002; no new branch, worktree, Host, port or database; no force-push, reset, rebase, clean or history rewrite.


## 9. Owner visual review — Offer selector and condition UX reset (2026-12-04)

**Review state:** `VISUAL_REVIEW_REJECTED — DESIGN REWORK REQUIRED`  
**Decision-record commit:** `2a3a2797b1f5b94d6a3693bb3f95e738e5e1e001`  
**Reviewed source baseline:** `8e8c6522d269c10d7b2859bab06b9cf883e17ab3`  
**Owner scope:** only the «شرایط دریافت» design preview, beginning with the Offer condition/selection experience. The owner explicitly wants to inspect and accept the design before API/durable-storage integration.  
**Build/tests/migrations:** not independently verified by this documentation update. No migration, database, Host, port or backend change is authorized by this review.

### 9.1 Owner decisions that are binding

1. **Rules are independent.** Each Rule is a separate business/evaluation unit. There is no AND / OR / NOT composition between Rule cards and no campaign-level rule group. Do not add a logical-operator selector to `PreviewRuleManagement` or connect separate Rules through a boolean group.
2. **Do not remove approved condition semantics.** The already-approved AND / OR / NOT semantics apply only to conditions inside one Rule (and to predicates that describe one Offer where applicable). Preserve the underlying typed condition-tree/domain/CQRS capabilities. Do not confuse intra-rule condition composition with inter-rule composition. The visible UI must explain intra-rule choices in business language rather than exposing raw `AND`, `OR`, `NOT`, `group`, `group 1` or tree terminology as the primary interaction.
3. **Condition creation must have an immediate, visible result.** The current sequence of choosing a condition in a combo box and then pressing a separate add button is confusing; the owner reports that it can appear as if nothing happened. Redesign the interaction so the user chooses a clearly named condition and it immediately creates an editable, visible condition card/row. No empty technical group should be required before adding the first condition. The selected condition must be obvious and editable.
4. **Offer selection must stay scalable and compact.** Never render 100 selected Offers as tags, chips, or a long inline list. The main form should show only the selected count and a single clear action to manage/review the selection; after backend integration, that count must come from the server-owned selection set, not a browser-held full ID list. Review, search, paging, multi-select and clear operations belong inside the reusable grid-selection dialog.
5. **Use the shared selection component correctly.** Source inspection at the reviewed baseline confirms both `PreviewOwnerOfferSelector` and the customer picker use the shared `AppGridSelectionDialog`. The Offer selector's separate inline `selectedRows.slice(0, 2)` preview is custom UI and is not the shared selector; remove that inline item preview in the redesign. Keep the shared dialog's selected-items view for reviewing large selections.
6. **Simplify and align Offer controls.** Remove redundant explanatory paragraphs under the direct/dynamic mode buttons. Use a compact, consistently aligned control (only retain a direct-vs-filter choice if both modes remain necessary). Keep labels, heights, spacing and primary action placement consistent. Avoid duplicate headings, badges and helper copy that restate the same information.
7. **Customer selection has the same usability problem.** Its condition-add flow must follow the same understandable interaction pattern and shared grid-selection behavior; do not create a separate one-off selector or show one tag per customer. In this design-only pass, Offer is the first review target; do not expand into a broad redesign of other campaign tabs.
8. **Keep business semantics distinct.** Direct Offer matching (for example, whether one or all selected Offers must be present) is not the same thing as combining independent Rules. Preserve only the owner-approved Offer membership behavior and express it in clear Persian/registered-locale language; do not expose it as campaign-level rule logic.

### 9.2 Source-grounded diagnosis at the reviewed baseline

- `PreviewOwnerOfferSelector` uses the shared `AppGridSelectionDialog` for the actual grid picker.
- The same shared dialog is used by `CustomerValueEditor` in `PreviewTargetCustomers`.
- The Offer selector additionally renders up to two selected rows inline and a “more” message; this duplicates the dialog's selected-items experience and is explicitly rejected by the owner.
- The Offer direct/dynamic mode buttons contain secondary explanatory text that the owner found excessive and poorly aligned.
- `OwnerDynamicSelector` exposes nested group controls with raw AND / OR / NOT labels.
- `PreviewRuleBuilder` exposes group/condition vocabulary and a condition-type selector plus a separate add action. This is the flow that must become immediate and understandable.
- `PreviewRuleManagement` renders separate Rule cards; keep that independence and do not add cross-rule boolean composition.
- The reviewed picker remains preview/fixture-oriented and stores `OwnerRef[]` in local UI state. This is not proof of the durable server-owned selection session being connected.

### 9.3 Design-only implementation boundary

For the next architect milestone:

- Work on the same branch, `opencode/iso-agents-002`, and preserve all existing source and backend commits.
- Redesign only the React design-preview UX needed for Offer selection and the shared condition-add interaction.
- Keep the preview stage local/fixture-backed where it is today; do **not** connect the Promotion API, CQRS draft/tree endpoints or durable selection edit-session endpoints yet.
- Do not change Domain, Application, Contracts, Infrastructure, API handlers, migrations, database schema, Host, edition switching or other campaign tabs.
- Do not remove typed condition-tree/domain support merely to simplify the UI.
- Keep all-language Language Registry localization as a later mandatory completion gate; do not treat the current FA/EN preview toggle as satisfying AQ-01.
- Commit the coherent design-only milestone to this same branch and return the preview URL plus exact changed files. The owner must visually approve it before the separate integration milestone is started.
- Do not issue another OpenCode build/integration task until the architect has completed the redesign and the owner has accepted the visual result.

**Next action at the time of the owner review:** architect-owned design-only revision of the Offer selector and condition-creation flow. This action was completed as a source milestone and is superseded by §10 below. Overall Promotion eligibility remains **PARTIAL**, not accepted or production-ready.


## 10. Revised Offer, Rule-condition and Customer-targeting UX — architect source milestone (2026-12-04)

**Status:** `DESIGN_SOURCE_COMMITTED — PREVIEW_BUILD_AND_OWNER_REVIEW_PENDING`  
**Branch:** `opencode/iso-agents-002`  
**Source milestone HEAD:** `a0bebc9e1a421ca48b4e99f36d6b8377614896b2`  
**Previous reviewed UI baseline:** `8e8c6522d269c10d7b2859bab06b9cf883e17ab3`  
**Scope:** React design-preview only. This does not implement durable authoring or production acceptance.

### 10.1 Implemented design decisions

1. **Rule cards remain independent.** There is no boolean composition between Rule cards. Each Rule's own condition list can be evaluated using user-facing choices equivalent to “all conditions” or “at least one”; a per-condition checkbox expresses negation without exposing a raw NOT group.
2. **Condition creation is immediate.** Choosing a condition type in the Rule editor adds its editable card immediately. The separate “choose type, then press Add” action is removed from the default path. Empty technical groups and nested group controls are not part of the default authoring experience.
3. **Offer direct selection is compact.** The main form shows the selected count and one “Manage selection” action. Selected Offer rows are not rendered inline. Search, paging, multi-select and selected-list review remain inside the shared `AppGridSelectionDialog`.
4. **Offer dynamic filters use a flat editor.** Choosing a field immediately creates its editable filter. Users see plain-language “all filters / any filter” and a per-filter inverse checkbox; no raw group/AND/OR/NOT tree is shown in the default path. Legacy nested selectors remain editable for compatibility.
5. **Customer targeting uses the three approved entry modes:** all customers, membership levels, and direct selection. Membership levels and direct selection can be combined using the localized root combinator. Exclusions are a separate, higher-priority section; the default simple flow treats any matching exclusion as excluded.
6. **Customer targeting retains React Query Builder.** The shared `AppConditionBuilder` gained optional `simpleMode` and `hideCombinator` behavior. Existing callers retain their prior default behavior. The new customer flow uses an immediate quick-add selector and the flat React Query Builder view; nested legacy customer criteria are preserved in a collapsed compatibility editor.
7. **Customer and Offer selection use the shared grid-selection dialog.** The main form shows counts and a manage action, not one tag or row per selected customer/Offer.
8. **FA/RTL and EN/LTR preview presentation is supported.** This is still the existing two-locale design preview; it is not proof of all registered Language Registry locales.

### 10.2 Source commits and files

The source milestone was committed incrementally on the same branch. Final source HEAD is `a0bebc9e1a421ca48b4e99f36d6b8377614896b2`.

Changed product files:
- `src/frontend/app/admin/promotions/design-preview/preview-owner-offer-selector.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-owner-dynamic-selector.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-rule-builder.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-target-customers.tsx`
- `src/frontend/design-system/app-condition-builder/AppConditionBuilder.tsx`

Relevant implementation commits:
- `401d8a0e23` — compact Offer selection and flat filters
- `bae9e36b3e` — immediate readable Rule-condition authoring
- `33c00c5008` — flat Offer filter semantics and per-filter negation
- `7a903e6ccd` — optional flat mode in shared React Query Builder
- `a70f38a737` — customer audience flow using flat React Query Builder
- `a0bebc9e1a` — preserve legacy customer condition semantics

### 10.3 Boundaries and honest verification status

- No Domain, Application, Contracts, Infrastructure, API endpoint, database schema, migration, Host, edition switch, port, branch or worktree was changed in this design milestone.
- Offer filter rows remain sample/fixture-backed. The customer grid uses the existing customer query and shared selection dialog. Neither picker is yet connected to the durable Promotion selection edit-session workflow.
- Counts in this preview are derived from the current preview selection state; they are **not** claimed to be server-owned selection counts for 500,000 customers.
- All-language Language Registry integration, React-to-durable Promotion draft/tree/session persistence, 500k scale measurements and production acceptance remain outstanding.
- Focused tests, typecheck, production build, Playwright visual verification and runtime preview were **NOT RUN by the architect**. No PASS is claimed.

### 10.4 Next bounded action

Use [TOOBA-PROMOTION-UX-REVIEW-PREVIEW](../TOOBA-PROMOTION-UX-REVIEW-PREVIEW/OPENCODE-TASK.md) for a preview-only pull, focused checks, one bounded build if needed, and visual review on the existing `:3000` Next preview. OpenCode must not redesign or fix source; report defects back to the architect. No Host `:5088`, migration, database, API integration, new port, branch or worktree.

After the owner visually accepts the revised design, the architect resumes the later API/CQRS/durable selection-session and all-language localization integration. Only after source review may the separate final OpenCode build/test/migration task for the two existing DEV databases be issued.


## 11. Visual query-builder redesign — architect source milestone (2026-12-04)

**Status:** DESIGN_SOURCE_COMMITTED — PREVIEW_BUILD_AND_OWNER_REVIEW_PENDING  
**Branch:** opencode/iso-agents-002  
**Previous owner-review source:** a0bebc9e1a421ca48b4e99f36d6b8377614896b2  
**Current source HEAD:** 9f318633d0449c0eabfb8ed480428e133e431d4e  
**Scope:** React design-preview for «شرایط دریافت», Offer dynamic filters and customer targeting only.

### 11.1 Design reference and semantics

The owner supplied a visual query-builder reference with clearly separated field / operator / value rows, nested condition sets, visible AND/OR connectors, colored set containers and immediate add-rule/add-group actions. The new design adapts that interaction model to Tooba's approved condition semantics.

- Rule cards are independent. No AND/OR/NOT is allowed between separate Rules.
- AND/OR/NOT remain available only inside one Rule's condition tree and inside an Offer's dynamic filter tree.
- Groups are presented as understandable condition sets, with colored borders/backgrounds and visible «و / یا» connectors. Raw Group/Predicate/Tree vocabulary is not the default UX.
- Choosing a condition type immediately creates an editable condition row. Creating a nested set is a separate explicit action.
- Offer direct selection continues to show only selected count and Manage; the shared AppGridSelectionDialog is the review surface, not an inline list.
- Customer inclusion now uses the shared React Query Builder with nested sets and plain-language combinators; exclusions remain a separate fixed-OR path with higher priority.

### 11.2 Source files committed

- src/frontend/app/admin/promotions/design-preview/preview-rule-builder.tsx
- src/frontend/app/admin/promotions/design-preview/preview-owner-dynamic-selector.tsx
- src/frontend/app/admin/promotions/design-preview/preview-target-customers.tsx
- src/frontend/design-system/app-condition-builder/AppConditionBuilder.tsx
- src/frontend/app/admin/promotions/design-preview/preview-i18n-fa.ts
- src/frontend/app/admin/promotions/design-preview/preview-i18n-en.ts

Source milestones were committed incrementally on the same branch; final source HEAD is 9f318633d0449c0eabfb8ed480428e133e431d4e. Relevant commits: d5a132b8, 5676cc25, f3c31418, 8c47d8ed, ad9e9dc8, b27416ee, 17c3782b, 137f9f84, 4f03573a, 9f318633.

### 11.3 Boundaries and truthful status

- This is a visual React preview milestone only. No API/CQRS/durable selection-session integration was added.
- No Domain, Application, Contracts, Infrastructure, endpoint, database schema, migration, Host, edition, port, branch or worktree change was made.
- Offer and customer preview selection counts are not claimed to be server-owned or proven for 500,000 records; the durable server-side selection session remains a later integration milestone.
- All-language Language Registry localization remains a mandatory later gate; the current preview toggle remains FA/EN only.
- Build, typecheck, focused tests and visual browser checks for this new source have NOT RUN by the architect. No PASS is claimed.

### 11.4 Next action

Run the updated preview-only task at [TOOBA-PROMOTION-UX-REVIEW-PREVIEW](../TOOBA-PROMOTION-UX-REVIEW-PREVIEW/OPENCODE-TASK.md). OpenCode may pull fast-forward, run focused tests/typecheck, build once if required, and prepare the existing :3000 preview. It must not edit source, redesign, integrate APIs, migrate databases, restart Host :5088 or allocate another port. Stop for owner visual review. Backend integration remains blocked on explicit owner approval.

## 12. Shared reusable condition builder — all three preview consumers migrated (2026-12-04)

**Status:** SHARED_COMPONENT_SOURCE_COMMITTED — PREVIEW_TESTS_BUILD_AND_OWNER_REVIEW_PENDING  
**Branch:** `opencode/iso-agents-002`  
**Source HEAD:** `ed8cf83ee611c2276eb0d04ef3cedaa02accd940`  
**Scope:** Design System component plus preview adapters for Rule conditions, Offer dynamic filters and Customer targeting.

### 12.1 Architecture decision

`AppConditionBuilder` is now a real reusable generic React component in `src/frontend/design-system/app-condition-builder/`. It owns the shared recursive visual tree: all/any set controls, NOT wrapping/unwrapping, visible connectors, depth-aware color treatment, immediate add-condition rows, nested-set creation, remove actions and bounded tree operations.

Feature-specific code supplies only the condition label, editor slot, add-condition selector, ID generation and adapter to/from its existing model. The component does not own Promotion domain semantics or API calls.

### 12.2 Consumers migrated

- `preview-rule-builder.tsx`: adapts `PreviewConditionNode`/`PreviewPredicate`. Rule cards remain independent; boolean composition is confined to one Rule. Nested Offer/Variant selector nodes are included in the existing depth/node budget.
- `preview-owner-dynamic-selector.tsx`: adapts `SelectorGroup`/`SelectorLeaf` for Offer and Variant filters. Reference picker, currency, numeric bounds and variant-attribute editors remain feature-owned.
- `preview-target-customers.tsx`: adapts the existing React Query Builder customer-condition model to the same shared component. Customer inclusion supports nested all/any/NOT; customer exclusions use the same component in fixed-OR mode without nested groups or group negation. Existing persisted/evaluated customer data shape is retained.

### 12.3 Design System files and tests

- `src/frontend/design-system/app-condition-builder/AppConditionBuilder.tsx` — generic shared visual component.
- `src/frontend/design-system/app-condition-builder/condition-types.ts` — generic UI tree types and retained customer query-shape aliases.
- `src/frontend/design-system/app-condition-builder/condition-tree.ts` — immutable tree operations and NOT semantics.
- `src/frontend/design-system/app-condition-builder/condition-tree.test.ts` — focused structural tests.
- `src/frontend/design-system/index.ts` — public exports.
- `src/frontend/package.json` — `test:condition-builder` script.

Source commits are on the same branch: `edec944b`, `30f5beac`, `2d75c8ec`, `6d9969f6`, `058ad37d`, `3a6ae90f`, `d2454cce`, `134abd2c`, `ed8cf83e`.

### 12.4 Semantics and boundaries

- No AND/OR/NOT controls were added between separate Rule cards.
- NOT over multiple children preserves the previous all/any inner set; toggling NOT off restores that set. Customer NOT groups retain their nested RQB structure through the UI adapter.
- The customer adapter converts only at the UI boundary; the existing customer persistence/evaluation model remains intact.
- No API/CQRS/durable selection-session integration, Domain/Application/Contracts/Infrastructure/API changes, database schema, migration, Host, edition, port, branch or worktree change was made.
- This is still a design preview. Offer/customer selection state is not claimed to be server-owned or proven at 500,000-record scale.
- Focused tests, typecheck, production build, browser checks and runtime preview for this shared-component source have **NOT RUN by the architect**. No PASS is claimed.

### 12.5 Next action

Run the updated [TOOBA-PROMOTION-UX-REVIEW-PREVIEW](../TOOBA-PROMOTION-UX-REVIEW-PREVIEW/OPENCODE-TASK.md). OpenCode may fast-forward, run `npm run test:condition-builder`, the two existing focused feature tests, `npm run typecheck`, and one build only if required; then prepare the existing `:3000` preview. OpenCode must not edit source, redesign, integrate APIs, migrate databases, restart Host `:5088` or allocate another port. Stop for owner visual review. Backend integration remains blocked on explicit owner approval.
 
## 13. OpenCode typecheck blocker correction — architect source fix (2026-12-04)

**Status:** SOURCE_FIX_COMMITTED — TYPECHECK_AND_PREVIEW_RETRY_PENDING  
**Branch:** `opencode/iso-agents-002`  
**Source commit:** `ed8cf83ee611c2276eb0d04ef3cedaa02accd940`

OpenCode's first preview attempt correctly stopped after TypeScript failed. The reported failures were traced to four small source-contract issues:

- `AppConditionBuilder.tsx` used `AppConditionTreeNode` without importing the already-defined type. The import is now present; this also restores contextual typing for recursive `children.map(child, index)`.
- `preview-target-customers.tsx` used the existing Design System `Select` without importing it. It is now imported from the Design System barrel.
- The customer adapter's all/any operator was inferred too broadly as `string`; it is now explicitly typed as `"all" | "any"`, matching `AppConditionTreeOperator`.
- `design-system/index.ts` exported `AppConditionTreeLeaf`, which does not exist in `condition-types.ts` and has no consumer. The invalid export was removed; the actual `AppConditionTreeNode` and `AppConditionTreeGroup` exports remain.

Only these three source files changed in this correction commit:
- `src/frontend/design-system/app-condition-builder/AppConditionBuilder.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-target-customers.tsx`
- `src/frontend/design-system/index.ts`

The architect verified the Git diff contains exactly those three files and re-read the committed files to confirm all four corrections are present. No local typecheck, focused test, build, browser test, or runtime preview was executed by the architect; therefore none is marked PASS.

### 13.1 Next action

OpenCode must fast-forward to the updated task base and rerun `npm run test:condition-builder`, the two focused Promotion preview tests, and `npm run typecheck`. If typecheck passes, continue with the one-build-if-needed and existing port-3000 preview checks already specified in the preview task. Do not edit source or attempt a local fix loop. If any failure remains, report exact diagnostics and stop for the architect. No API/CQRS integration, migration, database, Host, port, branch, or worktree changes are authorized.


## 14. Customer target UX redesign — shared dynamic selector and separate exclusions tab (2026-12-05)

**Status:** DESIGN_SOURCE_COMMITTED — CUSTOMER_PREVIEW_AND_OWNER_REVIEW_PENDING  
**Repository:** `mrnikiemami-code/Tooba`  
**Branch:** `opencode/iso-agents-002`  
**Source HEAD:** `5dcaba7a5f4b2e40eda35c38291d2fbc6122409d`  
**Previous source baseline:** `823804da258e15922bd6f8500f30732d9b9a0528`  
**Source commits:** `e2200db26ec1df8ac5591fff3edaec21e38b07c7`, `45db18b1953f59c9bbfc5faba0bb1a0e368ac14a`, `5dcaba7a5f4b2e40eda35c38291d2fbc6122409d`

### 14.1 Owner-approved customer targeting interaction

The old top-level separate buttons for Direct selection and Membership levels are removed. The inclusion mode now has exactly two choices:

- **All customers** — every customer is eligible except anyone matched by the separate exclusions tab.
- **Dynamic selection** — one shared condition builder lets the owner add the customer selection type from a single selector.

The dynamic selector offers three customer criteria:
1. Direct customer selection — uses the existing paged customer grid dialog.
2. Membership level — searchable multi-select.
3. Customer group — searchable multi-select.

Each selected type immediately creates an editable condition row inside the same generic Design System `AppConditionBuilder` used by Offer/Variant dynamic filters and Rule conditions. The customer feature retains its own field/value editors and its existing React Query Builder data contract.

### 14.2 Shared vertical multi-select

`src/frontend/design-system/app-multi-select/AppMultiSelect.tsx` was extended as a reusable Design System component:
- searchable checkable options;
- selected count in the control;
- selected values rendered as a compact vertical list, not comma-separated inline labels;
- maximum four visible selected labels by default, followed by a remaining-count summary;
- optional localized selected-count and overflow labels.

Customer membership and group selectors use this shared component. Direct customer selection remains in the existing `AppGridSelectionDialog`; it must not render one tag or row per customer.

### 14.3 Separate included/excluded tabs

The former vertically stacked exclusions card is now a separate accessible tab. The tab shows a count derived from selected values (and still signals an incomplete criterion), and changes to warning styling whenever any exclusion item/criterion exists. The exclusion panel remains fixed-OR, with nested groups and group NOT disabled. Exclusions continue to override inclusion, including in All customers mode.

### 14.4 Source files changed

- `src/frontend/app/admin/promotions/design-preview/preview-target-customers.tsx`
- `src/frontend/design-system/app-multi-select/AppMultiSelect.tsx`
- `src/frontend/app/admin/promotions/design-preview/preview-model-customers.test.ts`

No new parallel condition-builder was created. The existing generic `AppConditionBuilder` remains the shared recursive condition UI. The shared `AppMultiSelect` is the single multi-select implementation; feature-specific options and localized labels are supplied by the customer adapter.

### 14.5 Boundaries and verification status

- Design-preview/source only. No Promotion API/CQRS/durable selection-session integration or backend source changes.
- No Domain/Application/Contracts/Infrastructure, schema, migration, database, Host, edition, port, branch or worktree changes.
- Existing customer grid read integration and the existing preview data contract were not replaced.
- The architect committed and re-read the source via GitHub, but did **not** run tests, typecheck, build, browser checks or visual verification. No PASS is claimed.
- This design preview does not prove durable server-owned selection state or performance at 500,000 customers.

### 14.6 Next action

Execute [TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-PREVIEW](../TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-PREVIEW/OPENCODE-TASK.md). OpenCode may fast-forward, run the focused customer/model and shared condition-builder tests, run typecheck, and prepare the preview on the existing port `:3000` (build once only if required). It must not edit source, integrate Promotion APIs, migrate databases, restart Host `:5088`, or allocate a new port/branch/worktree. Stop for owner visual review before moving to the next tab.

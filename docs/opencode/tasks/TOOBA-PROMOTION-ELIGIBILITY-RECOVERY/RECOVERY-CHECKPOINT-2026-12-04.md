# TOOBA Promotion Eligibility — Recovery Checkpoint (2026-12-04)

**Status:** PARTIAL — committed backend candidate preserved; previous-session uncommitted React diff is unknown; architect continues via GitHub without Bridge  
**Repository:** `mrnikiemami-code/Tooba`  
**Branch:** `opencode/iso-agents-002`  
**Recovered implementation baseline:** `fa3640d2403d31d7eb4325e523d46e25e909db26`  
**Recovery-report commits:** `cb87bb7a767c0382d25e02e41c05a8da41a97043`, `b71e5fab8f3385709a3c92add9b50a094b9fbf07`  
**Architect workflow directive:** `docs/architecture/TOOBA-ARCHITECT-BOOTSTRAP.md` → “Owner recovery directive — Promotion eligibility conditions / no-Bridge workflow (2026-12-04)”  
**Recovery base:** `4edf107c5645638a5a1fb6fd04c215645392c5a6`  
**Scope:** Promotion campaign tab — «شرایط دریافت»; scalable reference selection and durable draft editing  
**Build / tests / migration:** NOT RUN in this recovery pass  
**Latest source audit:** [64-COMMIT-SOURCE-AUDIT-2026-12-04.md](./64-COMMIT-SOURCE-AUDIT-2026-12-04.md) — current branch tip ef46c2cd1b; 64 commits / 165 files / +13,240 / -563.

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
**Current audited branch tip:** ef46c2cd1b83a20dda438639767439fd4fbb8df3  
**Audited range:** 7740f3199136e01b86c8304e347b9eb70f2f01c1 → ef46c2cd1b83a20dda438639767439fd4fbb8df3  
**Verified compare:** 64 commits ahead / 0 behind; 165 files; +13,240 / -563.

This section supersedes the earlier 13-commit recovery slice as the source-of-truth description of the current branch. The earlier 13-commit statement remains historically accurate for the candidate ending at fa3640d; it must not be used to claim that the current branch contains no React/frontend work. The later 64-commit range includes 18 Promotion preview files, 5 Design System files, feature/i18n changes, owner-reference UI and substantial Promotion backend work.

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

**Next architect action:** follow Section 7 of the linked audit in order. Do not recreate existing backend foundations, do not start another parallel condition builder, do not hand off architecture decisions to OpenCode, and do not issue the final OpenCode execution task until the React ↔ durable Promotion API ↔ selection-session path and all-language localization are complete and architect-reviewed.

**Branch/recovery constraints remain:** continue on opencode/iso-agents-002; no new branch, worktree, Host, port or database; no force-push, reset, rebase, clean or history rewrite.

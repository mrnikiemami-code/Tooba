# TOOBA Promotion Eligibility — Recovery Checkpoint (2026-12-04)

**Status:** PARTIAL — committed backend candidate recovered; previous-session local/uncommitted UI diff not yet recoverable  
**Repository:** `mrnikiemami-code/Tooba`  
**Branch:** `opencode/iso-agents-002`  
**Implementation baseline before the recovery report:** `fa3640d2403d31d7eb4325e523d46e25e909db26`  
**Initial recovery-report commit:** `cb87bb7a767c0382d25e02e41c05a8da41a97043`  
**Recovery base:** `4edf107c5645638a5a1fb6fd04c215645392c5a6`  
**Scope:** Promotion campaign tab — «شرایط دریافت»; scalable reference selection and durable draft editing  
**Build / tests / migration:** NOT RUN in this recovery pass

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

Attempts to access the previous local OpenCode/Bridge project, session list, session status, messages, diff and VCS status returned internal tool errors. Creating a new session against the known worktree path also returned an internal error.

Consequently:

- The previous local worktree's `git status` and `git diff` have **not** been observed.
- The exact files and hunks changed but not committed in the previous chat are **unknown**.
- This report does not claim those uncommitted changes were recovered, clean, deleted, or absent.
- No reset, clean, stash, checkout, branch creation, worktree creation, or local file deletion was performed by this recovery pass.

Known worktree to inspect when the Bridge is reachable:
`D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`

**Preservation rule:** inspect and capture the complete working-tree diff before any further edit. Do not reset/clean/stash or overwrite any local files. If local changes exist, preserve them and commit them on this same branch after review. If the previous session's changes are no longer present locally, reconstruct only from the checked-in design/task artifacts and mark reconstruction as new work, not recovered work.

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

1. Restore access to the existing local worktree/Bridge and capture `git status --short`, `git diff --stat`, full tracked diff and untracked file list. Preserve every change before touching source.
2. Reconcile that local diff against HEAD `fa3640d` and this checkpoint. Identify which previous-session React, localization, API and test changes can be recovered exactly.
3. Commit recovered changes on `opencode/iso-agents-002` with a separate implementation commit; do not rewrite existing history.
4. Complete the architect audit of React ↔ Promotion API ↔ CQRS ↔ durable selection sessions, Language Registry coverage, authorization/ownership, page/batch bounds, concurrency and all condition types.
5. Only then issue OpenCode the final bounded build/test/migration task. The current candidate is **not** declared build-passing, migration-applied or accepted.

## 7. Current truthful status

- Branch recovery: **PASS** — implementation candidate `fa3640d` is preserved on the active branch, followed by the recovery-report commit `cb87bb7`.
- Recovered committed backend candidate: **PRESENT** — 13 commits / 33 files.
- Local uncommitted diff recovery: **BLOCKED / UNKNOWN** — Bridge unavailable; no local diff evidence.
- React Conditions-tab completion: **NOT PROVEN** by the recovered 13-commit diff.
- Full Language Registry localization: **NOT PROVEN**; existing picker source still has fa/en typing.
- Build / tests / migrations / runtime acceptance: **NOT RUN**.
- Overall: **PARTIAL — DO NOT HAND OFF TO OPENCode YET**.

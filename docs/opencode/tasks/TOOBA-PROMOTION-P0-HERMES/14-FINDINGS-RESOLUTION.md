# 14 — Resolution of the 14 mandatory independent-review findings

Source of the findings: `12-INDEPENDENT-REVIEW.md` (verdict NOT_READY, 5 BLOCKER / 21 MAJOR / 18 MINOR /
4 NIT). This document records, for each mandatory fix, what was changed and how it can be checked. The
review itself is preserved unedited.

Status: **all 14 resolved**. Two are resolved by reverting or withdrawing rather than by adding.

| # | Fix | Resolution | Where |
| --- | --- | --- | --- |
| 1 | Withdraw the issued matrix and task contract | `ACCEPTANCE-MATRIX.json` reissued as R2 on `P01`–`P35` with the `P0-*` scheme explicitly marked withdrawn and non-executable; `TASK.md` carries an id-status banner and no longer claims issued status for R1 | `ACCEPTANCE-MATRIX.json` (`supersedes`, `matrix_version: R2`), `TASK.md` §Status of the identifiers |
| 2 | Rebuild the kernel on the owner's 9 benefits + `TierSchedule` | `02B` rewritten: 9 benefits, `TierSchedule` with `AllUnits`/`Marginal`, `QualifyingSelector` vs `RewardSelector`; the 14-variant set deleted and the six non-benefits re-expressed as compositions. `07` carries an R2 amendment mapping each old §4 subsection to its owner benefit so the retained maths is not mistaken for contract vocabulary | `02B-DESIGN-KERNEL.md`, `07-ENGINE-SPEC.md` §R2 amendment |
| 3 | Add the campaign → rule layer | `CommercialCampaign` → `PromotionRule` → `RuleRevision` → `Coupon`/`Redemption`/`CampaignBudget` in the kernel; new `promotion.commercial_campaigns` table with owner, purpose, validity, budget and approval; nullable `campaign_id` FK on `promotion_versions`; existing `promotion.promotions` rows map to standalone draft rules unchanged | `02B`, `05A-schema-reference.sql` §8b, `05` §16 |
| 4 | Close SEC-01 in schema **and** contract | Schema: `campaign_budgets.owner_kind` + `owner_party_id` with `ck_campaign_budgets_owner_shape`; `scope_seller_party_id` on revisions; `seller_party_id` on redemptions. Contract: `PublishAsync(revisionId, ActorContext, ct)` with an ordered publish pipeline (authorisation → funding-owner check → validation → optimistic concurrency → freeze) and an explicit statement that a UI-only check is not a permission | `05A` (budget + version + redemption tables), `06-CONTRACTS.md` §C9 |
| 5 | Create a real security acceptance vehicle | The 18 findings are no longer routed to a non-existent `AC06` family: each has its own case `SEC-01-AC01 … SEC-18-AC01` with a concrete given/when/then and an independent oracle | `ACCEPTANCE-MATRIX.json`, family `security` |
| 6 | Reconcile `08` and `09` | `08` no longer claims precedence over `07`; the three real or apparent conflicts are listed and resolved individually, including `POL-T01.6` vs the `07` §5 ordering (the coupon is ordered last by priority/group placement, not by a special case). `09` un-closes row 2 and marks row 1 superseded, and §D now matches the tables | `08` §Conflicts, `09` rows 1–2 and §D |
| 7 | Fix `07` defects | `c.limit` replaced by a revision-sourced limit lookup with the counter supplying only counts; `Priority` given a total order and the explicit rule that it orders application and never picks a winner; "twelve variants" corrected to the owner's nine; the remainder lemma restated as `R ≤ |{i : rem_i > 0}|` (a zero-remainder line is never owed a spare unit) | `07` §4.0.4, §5.1b, §6 lemma, claim pseudocode |
| 8 | Define leaf evaluation scope | Every predicate declares `line / line.Any / line.All / cart / shippingGroup / giftSet`; Kleene semantics are stated under quantification; a leaf with no declared scope is not publishable | `07` §3.2, `02B` §Leaf scope |
| 9 | Fix the matrix defects | Regenerated. `P05`/`P07` boundary cases are per-mode; `P0-31-AC04` (no oracle) is gone; concurrency is asserted only for the five patterns that actually carry a limit, and the other 30 use an explicit `repeatability` family instead of a fabricated concurrency case. Oracles name an independent computation or a direct SQL read | `ACCEPTANCE-MATRIX.json` (`family_legend`, `counts`) |
| 10 | Author requirement coverage | `REQUIREMENTS.json` reissued: 35 requirements, each with an authored `proven_by` list of specific case ids. Coverage is explicitly **not** derived, because derivation only proves that ids resolve | `REQUIREMENTS.json` |
| 11 | Repair `TASK.md` | The artifact table now names the real files and states truthfully which exist; the non-existent directory and spec are gone; the scope contradiction is resolved (the OpenSpec change is in scope and was produced) | `TASK.md` |
| 12 | Revert the governance edit | Reverted during the rebase by taking the origin version of `docs/architecture/TOOBA-ARCHITECT-AGENT-ROUTING.md`. The file is now byte-identical to origin | `git diff origin/opencode/iso-agents-002 -- <file>` is empty |
| 13 | Define the undeclared contract types | Ten types declared in `06` §C10: `PromotionMoney`, `EvaluationMode`, `PromotionShippingFacts`, `GiftCandidates`/`GiftCandidate`, `AppliedBenefit`, `BenefitAllocation`, `BeneficiaryAllocation`, `GrantedGiftLine`, `RejectedRule`, `ConflictResolutionRecord`/`RankedCandidate`, `PromotionEvaluationEvidence`/`UnknownFact`, `PromotionClaim`/`PromotionClaimRequest`/`ClaimRejected`/`PromotionClaimOutcome`. One money type name only | `06-CONTRACTS.md` §C10 |
| 14 | Correct `13`'s tally | Recounted: 9 clean / 12 partial / 10 absent, and `P05`/`P18`/`P29` reclassified as expressible (catalog gaps, not kernel gaps) | `13-RECONCILIATION-WITH-OWNER-TARGET.md` |

## Verification performed for this resolution pass

| Check | Command | Result |
| --- | --- | --- |
| Preview model tests | `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-model.test.ts` | 23 pass, 0 fail |
| Frontend typecheck | `npx tsc --noEmit` | exit 0 |
| Browser verification | Playwright 1.65.1 headless Chromium against `:3010` | 23/23 checks pass, 0 console errors, 35 canonical ids found, 0 `P0-` ids present |
| OpenSpec | `openspec validate promotion-composable-engine-p0 --strict` | valid |
| Schema structure | table count, unique names, FK ordering, paren balance | 20 tables, unique, `commercial_campaigns` created before its dependants, balanced |
| Requirement coverage | every `proven_by` id resolves in the matrix | 0 missing |
| Governance revert | `git diff origin/... -- TOOBA-ARCHITECT-AGENT-ROUTING.md` | empty |

## What is still not true

- No case in the matrix has been executed. Every status remains `not-implemented`.
- The browser run proves the preview renders 35 canonical templates and reacts correctly; it does not
  prove any engine behaviour, because no engine exists yet.
- The seven owner-policy decisions in `09` are still open by design. Approval is a design decision, not
  a silent default.
- A rendering defect found this round: with `NODE_ENV=production` in the shell, `next dev` served a stale
  bundle whose template ids were the withdrawn `P0-*` form, and the middleware failed with
  `EvalError: Code generation from strings disallowed`. The verification above was re-run with
  `NODE_ENV` unset. This is an environment trap for future runs, not a product defect.

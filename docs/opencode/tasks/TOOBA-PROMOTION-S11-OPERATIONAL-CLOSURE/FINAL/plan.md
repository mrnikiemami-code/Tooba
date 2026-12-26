# S11 | Final Promotion repairs for Claude

One implementation task on opencode/iso-agents-002. Audit base 4fd24f805240e69d1c6446e3718c219685936867. Target /fa/admin/promotions/campaigns.

Finish the already assigned S11-SELLER-LETTER.md once. Integrate its actual result before final verification. Keep vendor-panel ownership with that task. Refresh the remote head, preserve concurrent commits and skip any repair below already satisfied by landed code. Follow AGENTS.md, Graphify and the fenced workflow. No parallel writer, force push, main merge, S12, publication or release. Limit edits to Promotion and its existing integration contracts.

## Validation rule for every repair

The checks below describe expected behavior. They are conditional on the actual diff, never a checklist to run in full. For each check identify the changed behavior or dependency that could change its result. If none, skip it. A new SHA, merge, handoff or shared filename alone triggers nothing. Documentation, comments and whitespace alone require no product tests or build.

Reuse prior results when relevant code, dependencies, configuration and inputs are unchanged, including the seller task. Choose the smallest existing check that can catch the specific regression. Add a case only for a changed risk without coverage. Combine overlapping checks once after the relevant code settles. Repeat only a failed check after correction or a check invalidated by a later relevant change. Do not repeat the same assertion across layers unless the second layer covers a distinct risk.

## 1. Reopen and edit large customer selections without downloading members (.01, .02, .11)

Start in src/frontend/features/admin-promotions. In operational/operational-controller.ts (193–231, 340, 402–425), readDirectCustomers opens temporary edits and readSelectedCustomerIds walks 20 members per page for up to 10,000 pages. At 500,000 members it stops at 200,000 and fails readback. operational/preview-customer-mapper.ts (285, 322–324) reconstructs direct rows from member arrays. Raising the cap still loads the entire set.

- Carry the committed reference for each include/exclude criterion through hydration, UI and save. Retain campaign and revision, actor context, side, criterion ID, selection set ID, revision and count. Distinguish unloaded from intentionally empty. Display server counts immediately. Fetch only requested pages of 20 on open/search through api/campaign-customer-selection-api.ts, its adapter and approved/preview-target-customers.tsx.
- Use the existing SaveCampaignWorkspaceCommand.cs opened-set checks and api/campaign-workspace-api.ts. Send every opened identity, preserve unchanged sets with preserve=true and empty IDs, and distinguish explicit deletion. Apply actual edits through staged changes in the same atomic workspace save. Extend that contract only if necessary. Never commit a selection early. Cancel/discard temporary state and ignore stale responses on actor, campaign or revision changes.
- In planCustomerSelections retain the query fingerprint from the user's select-all action. A fresh preview with equal count must not silently replace a changed fingerprint. Require reselection on mismatch and keep server validation at write time.
- Check a large reference on both sides, bounded open/search, unrelated save with unchanged membership, explicit edit/delete, and same-count stale rejection without partial writes. Use a controlled reference for the high count and the real changed path for persistence. Do not manufacture a large DEV population.

## 2. Keep gift supplier identity across revisions (.06–.10)

Backend anchor under src/backend/Modules/Promotion/Tooba.Promotion.Infrastructure/Directories is CampaignContractStore.cs (173–181, 262–291, 695–725, 2082–2110). Ordinary gift rows retain supplier identity. CampaignBenefitTierGift.Create lacks the equivalent binding. The tier branch of ValidateFrozenReferencesAsync checks owner for supplier funding and ValidateGiftRowAuthority treats tier preservation differently.

- Bind the resolved supplier to revision, benefit, tier and gift row for Offer and Bundle. Validate exact parent membership, target, reference Offer and supplier on preservation and confirmation, including marketplace funding. Row ID alone cannot authorize moving a gift between tiers or between ordinary and tier rows. Derive authority from server facts. Keep valid authorized edits and successor creation.
- Reuse persisted facts where available. If necessary add only a nullable Promotion field with forward migration and snapshot. Never infer historical supplier from today's catalog. Keep confirmed history and fingerprints intact. Reject unverifiable writes with an actionable reason. Check supplier change, row relocation and a valid unchanged successor.
- Resolve F04/IMPLEMENTATION-LEDGER.md §05 against any landed authority contract. approved/preview-gift-reference-authority.ts and backend currently limit seller editing to the owning seller. F05 letters at confirmation cannot grant earlier access. Platform selection requires positive platform funding on that benefit. Otherwise enforce the exact authorized supplier. If a platform-owned supplier-only draft still lacks a pre-confirmation assignment mechanism, keep denial localized and report the owner decision needed on who assigns the supplier before confirmation. Do not invent permissions or a new workflow. Continue the other fixes.

## 3. Derive participation from the validated matrix (.06, .07, .10, .11)

CampaignContractStore.cs, ResolveParticipationRecipientsAsync (732–763), takes the matrix path only with BundleRevisions. Offer-only Items can fall back to a separate listing after RequireScopedPriceMatrixAsync. Remove this divergence. Use the same validated confirmation proof for every scoped Items matrix, including Offer-only, Bundle-only and mixed. Retain exact typed target, price and ownership checks. Union distinct proven sellers with required gift suppliers. Preserve non-matrix Dynamic and Direct behavior. Check exact Offer-only recipients and stale binding rejection before writes.

## 4. Prevent silent financial changes on reopen (.08, .09, .12)

- In operational/preview-contract-reverse.ts (419–438) and preview-contract-mapper.ts (mapProfile, currencyRaw) distinguish a new draft from a missing or unrepresentable persisted default, override, currency or translation. Never replace an existing allocation with 100% platform, skip a saved override, invent IRR or assign a guessed language. Preserve canonical translations and omitted profile fields. Keep affected records readable with a localized reason and block lossy save/confirm.
- In approved/design-preview-screen.tsx and preview-basic.tsx use authoritative registry defaults or explicit selection for new drafts. Gate price queries and monetary writes until currency and precision resolve. Authoritative zero precision is valid. Preserve request cancellation and actor-scoped caches.
- In approved/preview-funding-gift-commitments.tsx and preview-funding-labels.ts giftTitle, use authorized display data or a localized unavailable label. Never display a referenceOfferId GUID as a title. Avoid per-row requests and keep frozen amounts unchanged. Check missing override, unresolved registry, valid zero precision and round-trip preservation.

## Single finish

Keep .03/.04 real Party server lookup and paging, .05 sale-gift without price, .02 atomic rollback/versioning and .12 fixture isolation intact. Preserve F01/F02 actor isolation. No unrelated guard, baseline or module cleanup.

Reuse S11-FINAL-INTEGRATED-VALIDATION.md through §11.11 for unchanged paths (f9cdf70c / 21e8b922 and dd1dbe3c / 587ef1a3). Do not replay 123 or 420 checks, the letter workload or full browser suite. Select typecheck only for affected TypeScript, relevant guards for changed boundaries or file constraints, and targeted DEV only for a changed persistence or integration risk that smaller checks cannot establish. For example, a gift label change cannot trigger supplier persistence checks, and a backend-only recipient fix cannot trigger a frontend build. Apply mandatory gates only at their defined scope. If required for changed UI, coordinate one final Fast Build across both tasks and reuse it while build inputs remain valid. When guards apply, compare entries to 23/9/15 and require zero new violations. Keep existing failures and eight default DB skips accurately classified.

The 500k letter provider pass and the 503-candidate Dynamic run are separate. Neither proves 500k Dynamic eligibility. Keep that case BLOCKED pending an authorized fixture if required for acceptance. No synthetic PASS.

Push through the fenced workflow, verify remote ancestry including seller work and report source SHA, changed outcomes and remaining blockers once in chat. No screenshots, duplicate evidence files or new task chain. Hand off the final source to the independent architect for ARCHITECT-REVIEW.md/json and architect-review-gate.cjs receipt. Only close S11 after the applicable requirements and independent gate pass. Do not self-certify.

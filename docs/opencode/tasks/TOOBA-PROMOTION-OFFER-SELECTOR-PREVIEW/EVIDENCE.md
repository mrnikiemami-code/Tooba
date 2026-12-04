# TOOBA-PROMOTION-OFFER-SELECTOR-PREVIEW — evidence

Repository: `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`; branch `opencode/iso-agents-002`.
Initial HEAD `ef46c2cd1b83a20dda438639767439fd4fbb8df3`; pull `--ff-only` → `d3b32d9ab4b3d818fb7763fa5d91e48786d042ff`; worktree clean. Base `f7ba9193…` is an ancestor.

## Commands
- Focused initial: `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-owner-conditions.test.ts` → 8/9; failure was dynamic Offer selector accepting sample source.
- Scoped source correction: `selectorValid(..., false)` for dynamic Offer so sample fixtures cannot complete authored dynamic conditions; direct Offer sample selection remains supported.
- Focused retry: **9/9 PASS**.
- Typecheck: initial TS18047 null guards in `preview-owner-reference-api.ts`; added `!result.data` guards and local `data` binding; **PASS**.
- `npm run build`: **PASS** (`build.log`; exit 0).
- Next production process on `:3000` identified as `next start -p 3000` in this worktree; rebuilt process restarted on same port. Host `:5088` untouched.

## Browser acceptance
- Route: `/fa/admin/promotions/design-preview?previewOwner=marketplace-admin`.
- Added Offer condition; picker opened with local fixture rows; selected two rows across All/Selected tabs; count retained; selected summary rendered; any/all/none toggles PASS.
- Dynamic mode: leaf/group insertion and nested group PASS; NOT controls present (2 groups), the group with >1 children is disabled (unary NOT), other NOT enabled.
- FA/RTL and EN/LTR rendered; 1440/1024/390 no horizontal overflow; no giant ID tags.
- The first automation JSON marked `not-visible=false` only because its assertion expected exactly one NOT button; diagnosed retest shows **2 NOT buttons**, one disabled for the multi-child group, one enabled, which is the intended unary behavior. `preview-check.json` is retained as raw first-attempt evidence; `not-check.log` records the diagnosis.
- Offer fixture rows/options are local-only (`previewOwnerOfferFixtures`); the selector's picker adapter uses fixture rows and does not persist. The preview route's existing currency reference read is unchanged.
- Exhaustive click-through of every dynamic field (product/seller/market/price), explicit clear-selection action, and per-request network trace were not individually exercised in this timebox; source path is local fixture/typed selector. These are residual verification gaps, not claimed PASS.

## Files changed
- `src/frontend/app/admin/promotions/design-preview/preview-owner-conditions.ts` — dynamic sample validation correction.
- `src/frontend/app/admin/promotions/design-preview/preview-owner-reference-api.ts` — nullability guards for existing reference adapters.
- No migration, DB, Host, port, API, package, or architecture change.

## Remaining
- Every dynamic field option and the selected-clear action still need explicit owner/QA click-through.
- Raw first browser assertion had a selector-count assumption; diagnosed and independently retested.

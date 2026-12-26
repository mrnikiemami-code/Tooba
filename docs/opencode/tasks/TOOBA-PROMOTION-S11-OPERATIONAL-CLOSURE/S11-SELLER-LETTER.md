# Claude — finish the seller participation letter

Branch `opencode/iso-agents-002`. Reviewed source `dab292f21f26319d050c2eb1588ac418fb23a424`. One frontend delivery under `src/frontend/app/vendor-panel/`.

**Goal** — A seller can identify the benefit each funding override covers and accept only a complete, internally consistent letter. Preserve server authority, stale-state checks, historical read-only access and the existing decline flow.

1. In `seller-participation-api.ts` (280–285, 518–519, 595), validate before filtering or numeric coercion. Empty benefits currently pass every(), malformed rows disappear and missing funding does not block Accept. Require nonempty unique benefits, one campaign default, valid overrides linked to their benefits, complete allocations and caps. Follow CampaignContractRules for shares (shared totals 10,000 bps, sole-party null share allowed), distinguish zero from unlimited. Keep the incomplete letter readable, show the existing localized unavailable message and disable acceptance.
2. In `seller-participation-bundle-terms.ts` (54, 73), the early return skips Offer-only scoped matrices. Apply the same 1–60, distinct target and Offer identities, positive safe minor amount and contract currency checks to every items-bound unit price matrix. Preserve mixed bundle revision checks and legacy unscoped reads.
3. In `participation/participation-terms-panel.tsx` (219, 593), replace the raw override benefit GUID with the same localized benefit label and ordinal shown on its benefit row. Resolve by benefit ID even if plan order differs. Use the existing unavailable label on a missing link.

**Finish once** — Keep existing positive assertions meaningful by supplying complete economics to the affected synthetic fixtures in seller-participation-api.test.ts. Cover missing economics and invalid Offer-only rows there. Run only that focused file, noEmit and the required frontend architecture guard once after edits. No DEV replay, screenshots, build or separate evidence document. Commit and push the scoped changes, then return SHA, brief result and any actual blocker in chat. No backend, baseline or unrelated edits.

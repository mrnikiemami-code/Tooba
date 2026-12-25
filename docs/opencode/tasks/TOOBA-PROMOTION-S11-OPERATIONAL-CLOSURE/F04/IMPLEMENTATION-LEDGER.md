# F04 implementation ledger

Owner authorized direct remote implementation on `opencode/iso-agents-002` beginning at 8fd0dd1edbf9fcfe3574c2e8b6a9ea306d1fb9d2. Independent residual audit recorded at 9cbb3beec5782354e3c267eda56b492645fe032b on architect branch; preserve active F06 changes and frozen F05. No owner-local access; Graphify report is ignored/unavailable remotely and Graphify/test/DEV/build runs are NOT_RUN until executor validates exact SHA. No guards, migration, Host or main changes.

## F04-01 — source correction

Catalog existing paged bundle reference handler supports server-owned seller filter plus bounded exact composite revision keys; both latest/paged and historical reads are scoped before count and page. Added same owning seller reference endpoint and exact historical batch form in admin/seller endpoints. Reference reads preserve composite identity, reject invalid/foreign/substituted replies, route by authenticated lane, never use seller request on admin endpoints. Approved shared gift reference picker, gift adapter and persisted gift readback bind exact revision and captured lane/request; latest remains available for new selection, historical data no longer replaced by latest. Existing seller test extended for owner list, historical two revisions, incorrect replacement, absent transport. No claim of runtime/SQL or guard PASS. Existing unsupported price/capability/quantity/funding issues remain F04-02–08 in audit.

## F04-02 — partial source correction

Gift candidates no longer depend on a default-context positive sale price or currency. Preserve authorized gift-capable Offer identity and leave campaign-context price approval to the authoritative Confirm path. A malformed Offer capability page fails closed instead of keeping an inconsistent count after silently dropping rows. Seller Offer transport rejects absent response identity, missing owning seller and foreign seller rather than substituting request facts. Added focused candidate and transport tests (NOT_RUN). Remaining: true product/variant/SKU search before count requires a bounded Catalog/Offer owner join or index (existing Catalog title-ID lookup returns an unbounded set, published search is not seller/capability-scoped); campaign-context reference quote/read and pending UI remain open. No unsafe client-side filtering or fake quote introduced.

## F04-03 — source correction

Promotion now resolves every gift-bundle component on owning Offer public contracts (exact identity, active and gift-capable, same Catalog supplier, unique positive complete composition), on both draft save and frozen-reference Confirm. Exact Catalog key is validated, unsupported choose-N cannot be newly admitted as a gift; historic read remains unchanged. Generic sale/set-price bundle availability is unchanged. Existing approved picker keeps Catalog pages intact, checks component capability on exact owner reads, reports unsupported/unknown components as unauthorized/pending rather than treating every bundle as authorized; no inventory prerequisite for authoring. Added save/Confirm revoked-component and supplier mismatch test and moved existing choose-N assertion to draft admission, not weakening the gate. NOT_RUN; actual owner endpoint and DB proof still required.

## F04-04 — partial source correction

Keep financial Confirm separate from award/stock; F04-03 revalidates authorized components at both save and Confirm. Publication/activation's existing gated availability validator now reads actual Offer/Inventory and exact Catalog complete-unit facts and treats missing/incorrect identity as unavailable. It expands simultaneous all-gifts, accumulates shared component demand, takes maxima after expansion of alternative tiers rather than summing tier alternatives, and requires at least one available whole candidate per choice against mandatory demand. It does not reserve stock or prove multiple choice groups can be granted simultaneously; actual fulfillment revalidation and release gates remain. Added choice available/unavailable and actual Confirm without stock test; existing bundle overlap/max-unit tests preserved. NOT_RUN. Actual DEV provider evidence and authoritative availability presentation remain open; no new confirmation stock rejection policy invented.

## F04-05 — partial source correction

Shared exact plan precedence (benefit override vs campaign default, v2/legacy) between contract mapper and approved UI; in operational gift editor, choice/quantity/remove and per-bundle reference selection are enabled only for admin with positive effective platform share or authenticated campaign-owning supplier selecting its own row. Unsettled funding or an unauthorized actor remains read-only/pending using existing localized strings. Tier supplier identity is not yet carried by the F06 mixed-row contract; supplier tier edit stays fail-closed instead of guessing. Existing server authority and F02 ownership checks remain unchanged. No platform-campaign supplier write lane is invented: it requires a narrowly scoped owner-backed consent/supply agreement authority, not broad seller ownership. Tests/DEV NOT_RUN; unsupported lane and exact agreement integration remain open.

## F04-06 — currency source correction (financial read follows)

The Confirm path reads one authoritative active currency policy from Pricing's existing ICurrencyReferenceReader, validates the exact scale, authored quote identity/market/currency/channel and converts without a hard-coded ISO list or rounding away out-of-quantum price. Missing/duplicate/invalid registry or overflowing/non-integral minor units reject Confirm; existing deterministic share allocation is retained. Added registry-backed 0/2/3-decimal and missing/sub-minor rejection cases; test fixtures now supply the registry instead of production fallback. NOT_RUN. Frozen commitment API/read UI still needs completion.

### F04-06 — frozen read contract

Existing authorized contract GET now accepts an optional exact revisionId, scoped to the already authorized campaign (foreign/missing revision rejected). Latest and transition snapshots return persisted commitment and share facts from that revision; minor units are serialized as decimal strings to avoid browser integer truncation. No mutable Pricing reread or recomputed shares. Historical test now reads the old basis after changing the price and creating a successor, and denies a foreign campaign's revision. NOT_RUN. Frontend exact parser/presentation follows.

### F04-06 — Funding presentation

The existing Funding tab's operational gift block is now read-only: it displays the exact stored quantity, reference price basis, total and persisted shares, or pending for a draft. It no longer exposes the legacy independent amount-entry control or recalculates financial allocations in the browser. Exact GET and parser reject a substituted revision, malformed money/identity and unreconciled shares; 64-bit minor amounts retain exact strings and format through currency precision. Prior confirmed records remain readable via exact GET. No schema change for historical currency scale: presentation uses active registry scale for matching currency; if currency precision can change after confirmation, a frozen scale migration/read policy is still needed. No history-navigation UI added. NOT_RUN.

## F04-07 — owner quantity facts and whole-bundle constraints (shared F06 remainder)

Offer list/detail now send actual Catalog product precision, step and an explicit metadata-available bit; missing metadata is not treated as evidence of precision zero. Admin/seller reference parsers retain the authoritative values, and operational gift candidates carry precision/step/pending through the existing selection model. Gift quantity validation checks actual step with integer-scaled arithmetic; Promotion validates direct Offer gift quantities against Catalog's exact variant/product facts on save/Confirm and enforces whole complete bundle quantities for both benefit/tier rows. Added 0.25/invalid-step and precision tests (NOT_RUN). F06 C owns shared tier mixed-row identity, mapper, six-decimal database precision and cap schema; do not regard these changes as completing the F06 persistence bridge. No migration or concurrent F06 wire rewrite added.

## F04-08 — owner reference facts for F06/F09

The approved bundle selector and persisted operational readback now derive display text from actual supplier-matched component product/variant names, with an explicit unavailable presentation on missing facts instead of a fabricated name or GUID/revision/mode concatenation. Exact historical component IDs are read through the same authenticated lane in bounded batches. F04-01/03/06/07 provide exact revision/composition, gift capability, owner currency and quantity facts. The scoped SetPrice matrix and mixed bundle trigger are F06 C-owned (still gated; no single-member price shortcut or parallel schema). Full registry localization/RTL and amount display consistency are F09-owned. NOT_RUN.

## Remaining acceptance boundaries

- F04-02: product-name/variant/SKU search before owner page/count; campaign-context pending/reference pricing surface (Confirm already uses exact context).
- F04-04: live DEV Inventory and lifecycle proof; authoritative availability shown in authoring, fulfillment revalidation and actual award remain gated.
- F04-05: narrowly authorized supplier assignment to platform-owned campaign depends on a real supply/consent authorization operation; no broad F02 access.
- F04-06: exact persisted read and Funding display in source; history navigation and frozen scale policy if registry precision changes remain open.
- F04-07/08: integrate only after F06 C and F09 owner changes reconcile, then verify exact decimal/tier/matrix and localized labels.
- All focused tests added/updated in this remote-only implementation, mandatory guards/typecheck/build/DEV and Graphify: NOT_RUN. This is not a final acceptance or successful test run. Do not merge automatically; check actual worker/architect branch diffs and execute minimal original owner proof at exact integrated SHA.

## F04-02 follow-up — draft identity versus pending economics

Gift reference selection now explicitly admits an actual active eligible member/owner before Pricing has supplied a campaign-context price; strict priced reference admission remains separate. The reference picker and legacy gift-row view no longer present store-default price/currency as campaign valuation; the approved Funding tab shows pending until the authoritative Confirm transaction freezes an actual quote. Added exact membership/supplier/no-price/wrong-default-currency tests. NOT_RUN. Search-before-count remains open; the available existing Catalog title lookup returns an unbounded ID set, and no cross-schema query, client post-filter or unbounded materialization is introduced.

## F04-02 follow-up — Catalog search before Offer count/page

Added purpose-specific Catalog-owned actual product title/variant code/attribute label search. The Offer store scopes active GiftCapable and authenticated owner first, optionally narrows the Catalog lookup by the bounded eligible variant universe, then combines actual matching variants and SellerSku in its own SQL before Count/Skip/Take. No foreign schema reads or post-page filtering. Cross-owner exchange is capped at 2,000 distinct variant IDs; if a broad query exceeds that bound, the search rejects with the existing reference-invalid error rather than returning a partial/fake total. Large broad platform searches still require a scalable owner search index or approved alternative. Added scoped title/SKU, count and page tests (NOT_RUN); actual Catalog query translation and real DEV proof remain required. No other Offer list capability altered.

## F04-04 follow-up — current authoritative availability presentation

Offer owner read models now use bounded Inventory batch facts for active gift-capable offers, distinguishing known zero from unknown (missing/unavailable source or mismatched identity). Operational gift picker shows a localized stock status; exact bundle candidate requires every actual component quantity for one complete unit, never partial components. Out-of-stock/unknown candidates retain gift eligibility and authoring selection; no reservation or execution gate is changed. Confirmation continues to freeze actual financial terms and revalidate capability, while existing gated publication/activation checks actual stock demand. DEV provider test and end-to-end award proof remain NOT_RUN.

## F04-03 follow-up — strict shared selected revision constraint

Both approved gift adapter and shared/legacy reference picker now reject unsupported incomplete, duplicate, invalid-quantity, cross-supplier and nonpublishable bundle compositions instead of silently selecting a subset of members. Exact selected Offer rehydration verifies response identity and count, and quantity metadata does not add absent keys to labelled fixture shapes. Test cases updated for valid complete membership and explicit unsupported negative lanes (NOT_RUN).

## F04-06 follow-up — freeze the currency precision and validate the actual Pricing owner

Source review found that Pricing's actual AuthoredCurrency previously accepted only 0/2-scale currencies even when mock Promotion tests supplied scale 3. The owning Pricing currency value object now supports three-decimal BHD/IQD/JOD/KWD/LYD/OMR/TND, while retaining its existing zero/two-digit rules. Actual reference and Money tests cover KWD; the currency must still be explicitly active with matching precision in trusted Pricing configuration (no activation or environment changes). Existing configured instances using one of those currency codes at the old two-digit policy must be reconciled before enabling this release. Promotion records the validated 0–4 scale in every new commitment; new forward-only migration adds a NOT VALID check enforced on inserts, leaves every historical frozen row and immutability trigger untouched, and refuses destructive down migration once new scale facts exist. Exact historical read uses the proven old 0/2 writer scale only for legacy null rows; new reads/display use the committed scale independent of current currency selection or registry activation. New migration not applied; no DB/model/guard/test run. Merge must reconcile the exact F06 model snapshot, not overwrite its changes.


## Current remote checkpoint — source delivery, not ACCEPT

Source parent at this checkpoint: `c4f8364dd9bce0a2412f91145c0b44b4b1096c20`. Worker branch changes were committed incrementally with a verified expected-head lease; architect branch still `9cbb3beec5782354e3c267eda56b492645fe032b` as rechecked. No merge, force update, F05 rewrite or production gate release.

| Item | Delivered in worker source | Outstanding acceptance/dependency |
|---|---|---|
| 01 | Seller-owned paged Catalog bundle and exact historical revision resolver, shared authenticated picker/readback | Actual authenticated endpoint, independent historical and stale request proof |
| 02 | Gift-only no-sale-price admission, owner-scoped product/variant/SKU search before real count/page, fail-closed exact response and pending confirmation valuation | Broad queries over owner exchange cap need a scalable index; actual Catalog SQL translation/DEV proof |
| 03 | All components, exact identity, same supplier, active gift capability, complete publishable supported composition on save/Confirm and UI | Actual DB, endpoint and revoked component proof |
| 04 | Owner Inventory facts, explicit zero/unknown, retained draft choices, overlap/tier/choice-aware gated transition validator | Verify real Inventory at the permitted lifecycle; no award/reservation release or unapproved confirmation policy |
| 05 | Effective benefit funding and actor-scoped read-only/edit authority on approved UI | Pre-confirm supplier-only assignment for a platform campaign: current F05 terms reader requires ConfirmedAt, and ICampaignParticipationStore issues letters during Confirm. Consent cannot authorize a write required before its own creation. Owner must define narrow pre-confirm supply/selection authority for exact campaign/revision/benefit/gift/supplier; do not grant seller access to platform campaign or alter frozen consent. |
| 06 | Authoritative Pricing precision, three-decimal price owner support, immutable exact amount/share/scale read and read-only Funding presentation, forward-only migration without touching existing frozen rows | Apply and verify new migration in DEV; reconcile any previously configured three-decimal-code currencies using former two-digit policy; history navigation policy remains separate; verify old records and actual Pricing quote |
| 07 | Trusted quantity precision and quantum; server whole bundle and direct gift unit validation | F06 C mixed tier mapper, exact stable tier row IDs, 6-digit persistence and limits; reconcile shared schema/model |
| 08 | Genuine component labels and exact reference facts | F06 scoped SetPrice bundle/mixed matrix and F09 complete registry localization/RTL; no fake component price |

Remote commit status for the source parent returned no contexts (pending), Actions runs for that SHA returned zero. Focused tests added in source, but all tests/typecheck, mandatory guards, Graphify offline, migration execution and DEV proof of these changes are **NOT_RUN**. User forbids owner-local access; no evidence of a successful execution is implied. Existing F01/F02/F05 evidence belongs to earlier SHAs. F04 remains REPAIR_REQUIRED until the owner decisions, branch reconciliation and minimal exact-SHA validation above are complete.
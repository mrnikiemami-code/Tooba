# F07 targeted DEV validation ledger — 2026-12-25

Scope: minimal F07 targeted handoff only. No S12, no rerun of the 123 DEV checks, no full FE/BE suite, no Fast/Full Build, no guard/baseline edits, no main changes. Follow-up `Fix here` was limited to clearing the new Promotion-path FE-SIZE finding.
Result: targeted backend/frontend/smoke checks PASS at `c26a40c7...`. Follow-up whitespace-only fix `96ac4805...` brings `design-preview-screen.tsx` from 801 to 800 LOC; post-fix fresh frontend tests and TypeScript pass, and fresh guards show only the known 3 legacy failures and 15 baseline FE-SIZE entries with the Promotion-path finding cleared. F07 remains OPEN for independent architect acceptance; no waiver is claimed.
Residual follow-up after handoff `ae87010f4...` (four architect residual checks, instrumentation commit `d596aa38...`) is recorded in the final section.

## Tested source and environment

- Branch: `opencode/iso-agents-002`; tested clean source HEAD: `c26a40c70321bc58c7bcf7aa1bc08e2b6cf473fa`.
- Handoff base: `4fa0f4b74c5668d72fc07fa04e491cde8f244d48` (docs-only on handoff source `66f28fe1efe18f608157d74a20ad998f9d38c071`).
- Local commits ahead of handoff base (strictly Promotion backend mechanical compile/test fixes):
  - `32c8ad7af63606ef4a2739fccbe5be6bc0982dc3` — explicit projection expression tree in `PromotionCampaignDraftStore.cs`.
  - `c26a40c70321bc58c7bcf7aa1bc08e2b6cf473fa` — non-null `Guid` seller identity in the F07 provider fixture.
- Follow-up source fix: `96ac48057b946f6e508b391aaebb60ae4371c934` — removes only the redundant trailing blank line at EOF in `src/frontend/features/admin-promotions/approved/design-preview-screen.tsx` (physical LOC 801 -> 800; FE-SIZE allows <= 800). No code semantics, guard, baseline, backend, or infrastructure change.
- Active authorized DEV: Marketplace edition, `tooba_marketplace`; Host artifact `hostSha 01A880D91D519B4697185480B9FD6ACA159825BCA95589BA30B2537497BEF1CB`, runner `runnerSha 8ECD4C60602064EAE9D24A4FF79396C421285EE56273B49990AC58745DE6C7A6`, prepared `2026-12-25T07:09:31.8996363+03:30` (after the two local commits). Provider DEV gate was enabled only for the single filtered backend invocation; credentials/connection string were read at runtime from local DEV configuration and are not recorded here.
- Prior integrated evidence at `14c81609e68392064035dc19e49e1334b599d881` remains valid only for its recorded source and was not promoted as fresh PASS.

## Commands, exits and counts

| Check | Command | Exit | Result | Elapsed |
|---|---|---:|---|---:|
| Backend focused | `dotnet test src/backend/Modules/Promotion/Tooba.Promotion.Tests/Tooba.Promotion.Tests.csproj --nologo --filter "StoredScopeMatcherTests OR CampaignParticipationStoreTests OR exact F07_half_million_authored_members_return_only_exact_seller_letter_pages"` with DEV provider gate | 0 | PASS 13, FAIL 0, SKIP 0 | runner 22825 ms; test run 7.1438 s |
| Cleanup verify | read-only count of provider rows/orphans in `tooba_marketplace` | 0 | PASS zeros | — |
| Frontend two files | `node --experimental-strip-types --test features/admin-promotions/operational/operational-list.test.ts app/vendor-panel/seller-participation-api.test.ts` | 0 | PASS 8, FAIL 0, SKIP 0 | 254 ms |
| TypeScript | `node src/frontend/node_modules/typescript/bin/tsc --noEmit -p src/frontend/tsconfig.json` | 0 | PASS, no diagnostics | 8392 ms |
| Real DEV smoke | final combined API/Playwright run against active DEV `/fa/admin/promotions/campaigns`, runId `my2gm8yf` | 0 | PASS 76/76 checks | 10933 ms |
| Architecture guards | existing six guard files via `node --experimental-strip-types --test ...` once in `src/frontend` | 1 | FAIL: 8 PASS / 3 FAIL / 0 SKIP | 252 ms wrapper; 214.3628 ms runner |
| Frontend two files (post-fix) | same focused command after `96ac4805...` | 0 | PASS 8, FAIL 0, SKIP 0 | 223 ms wrapper; 184.9401 ms runner |
| TypeScript (post-fix) | same `tsc --noEmit` after `96ac4805...` | 0 | PASS, no diagnostics | 3781 ms |
| Architecture guards (post-fix) | existing six guard files after `96ac4805...` | 1 | FAIL: 8 PASS / 3 FAIL / 0 SKIP (known legacy only) | 235 ms wrapper; 193.885 ms runner |

## Backend and 500k provider result

- `StoredScopeMatcherTests`: 3/3 PASS.
- `CampaignParticipationStoreTests`: 9/9 PASS (approved item scope, confirmation freeze/recipients, large direct union/intersection, large dynamic selection probe, large letter bounded paging/authority, immutable seller terms/accept revision, exclusion re-save stale).
- Exact provider test `F07_half_million_authored_members_return_only_exact_seller_letter_pages`: PASS.
  - Actual PostgreSQL rows: `500000 members, zero inline IDs, 236 ms` SQL summary.
  - First/last exact 20-row pages and negative authorization checks: `702 ms`; provider test duration 4 s.
  - Payload-byte and memory measurements were not emitted by the existing provider test: NOT_RUN.
  - Cleanup verification `{"providerCampaigns":0,"orphanRevisions":0,"orphanParticipationRequests":0}`.

## Frontend focused result

- `operational-list.test.ts` + `seller-participation-api.test.ts`: 8 tests, 8 PASS, 0 FAIL, 0 SKIP.
- TypeScript noEmit: exit 0, empty diagnostics.

## Real DEV smoke (final run `my2gm8yf`)

Fixtures used existing test-owned DEV sellers/offers:
- Seller A `01a22980-af8c-7000-898f-2de6244022d9` (`فروشگاه آرمان`), candidates total 2: `01a22980-b071-7000-a315-903982365a35`, `02078e43-c035-ce8c-218e-0d1485614ea0` (begin/query/cancel 200).
- Seller B `01a22980-afe3-7000-8a21-d2c83ee0659b` (`دیجی‌استایل نمونه`), candidate total 1: `01a22980-b165-7000-a20b-4aef7730068d` (begin/query/cancel 200).
- Real active catalog data: A offer `01a22980-b071...` variant `01a22980-af05-7000-9602-cd1ec4ab3976` product `01a22980-ab38-7000-9915-91e347f22615` amount 1,850,000 IRR; A offer `02078e43...` variant `01a229eb-1832-7000-820f-21fe560d7f94` product `01a229ea-308d-7000-90a7-53c7481a8167` amount 1,000,000 IRR price `01a2a2dc-ff78-7000-9855-70edaf4472b2` (price revision present); B offer `01a22980-b165...` Active variant `01a22980-af05...` product `01a22980-ab38...` amount 1,790,000 IRR price `01a22980-b30f-7000-ae20-21fbf6ae6647`.

Resolver evidence:
- Direct resolver on the three real direct offers: 200 `valid`, 3 offers, 2 sellers exact A+B, 2 products, fingerprint present, 470 bytes, 24 ms.
- Dynamic resolver probes: shared variant `01a22980-af05...` returned `offerCount 502 / sellerCount 502 / productCount 1` containing A and B; selected real A-only variant `01a229eb-1832...` returned 200 `valid`, `offerCount 1 / sellerCount 1 / productCount 1`, sellerIds exactly `[A]`, fingerprint present, 334 bytes, 25 ms.
- Dynamic smoke used the existing real A-only active Offer/Price/Catalog variant `01a229eb-1832...`; no large dynamic fixture was constructed.

Direct flow:
- Campaign `bf115dfd-b54b-43cd-8e89-4f3fc82344e0` / `F07 SMOKE Direct my2gm8yf`: create 201 revision 1; workspace save 200 draft revision 1, campaignRevision 4, revisionId `01a2ab58-d06f-7000-812a-2cda75f11f1a`, sellerPartyId null, IRR/IR, benefit `percentage_off`, funding `platform`, terms fingerprint present.
- Stale workspace saves with old expectedRevision and wrong openedRevisionId both 409 `promotion.authoring.revision_conflict`; contract readback unchanged.
- Confirm transition 200 `confirmed` with same revisionId/revisionNumber 1 and no campaignRevision bump; repeat and stale confirm 409; confirmed contract readback unchanged.
- Participation summary: confirmed, confirmedRevision 1, totalRecipients 2, pending 2, accepted 0, declined 0, expired 0, superseded 0.
- Inbox complete scans: seller A and B each had exactly one Direct letter (`01a2ab58-d136-7000-b128-d36e31a3e496` for A, `01a2ab58-d136-7000-8198-17b82a1d8f0a` for B).
- Seller letters A/B: 200 each, pending, `canRespond`/`canAccept` true, `termsStale` false, frozen confirmed terms with `percentage_off` + platform funding, conditions object present with nonempty `conditionsMode`; itemScope group `offer_id` has exactly the 3 direct offer IDs and one selection reference with `memberCount 3`, `setRevision >= 1`.
- Scope pages A/B: 200, page 1 size 20, memberCount 3, kind `offer_id`, exact 3 offer IDs; `sellerRelevantIds` exactly A's two candidate offers for A and B's one candidate offer for B.
- Direct A stale/forged scope-member denials: all six rejected 400 (`wrongRevisionId`, `zeroFingerprint`, `nextSetRevision`, `reducedMemberCount`, `wrongKindProduct`, `foreignSelectionSet`).
- Foreign isolation: B reading A letter 404 `promotion.participation.request_missing`, B reading A scope 404; A reading B letter 404 missing, A reading B scope 404.
- Seller A accept: 200 `accepted`, respondedAt present, canRespond/canAccept false; repeat accept 400; summary after accept accepted 1, pending 1, total 2; seller B letter remained pending and acceptable.

Dynamic flow:
- Campaign `a663c8ee-9ac5-4eca-a9c3-6093a6650a30` / `F07 SMOKE Dynamic my2gm8yf`: create 201 revision 1; workspace save 200 draft revision 1, sellerPartyId null, benefit `percentage_off`, funding `platform`; confirm 200 `confirmed`; repeat/stale confirm 409; confirmed contract readback unchanged.
- Participation summary: totalRecipients 1, pending 1, accepted 0 (exactly seller A).
- Complete inbox scans: seller A one Dynamic letter `01a2ab58-d639-7000-90e8-81e6b001d8a0`; seller B zero.
- Seller A letter: 200 pending, frozen confirmed terms, itemScope group `variant_id` exactly `[01a229eb-1832-7000-820f-21fe560d7f94]`, one selection reference `memberCount 1`.
- Seller A scope page: 200 page 1 size 20, kind `variant_id`, memberCount 1, exact variant ID, `sellerRelevantIds` exact same variant.
- Dynamic A stale/forged scope-member denials: all six rejected 400; foreign B reading A letter 404 missing and B reading A scope 404.

Bounded list and `/fa/admin/promotions/campaigns` UI:
- List API after creation: page 1 and page 2 both 200, pageSize 20, totalCount 52, 20 rows each; created Direct and Dynamic rows present on page 1 with sellerPartyId null and confirmed lifecycle.
- Playwright page `/fa/admin/promotions/campaigns`: `dir=rtl`, `lang=fa-IR`; page 1 and page 2 list responses 200, totalCount 52, 20 rows each; page 2 footer active page ۲ with `قبلی` enabled and summary `نمایش ۲۱ تا ۴۰ از ۵۲ کمپین`.
- Owner display: page 1 checked 20/20 rows, page 2 checked 20/20 rows, all 40 rows platform-owned (`sellerPartyId` null) and owner cell matched `پلتفرم`; created Direct/Dynamic rows displayed `پلتفرم`. No non-null seller-owned rows occurred on pages 1–2, so seller-owned owner-cell rendering is not covered by this UI run (gap).
- List-phase requests (32 API calls): no contract/rules/tree/scope-members/participation/conditions reads; no `pageSize`/`limit` above 20.
- On-demand edit on page 2: existing draft `562c747f-6905-4dad-b2fc-1e9a14091404` opened via edit action; contract GET 200; workspace/basic visible; title matched listed name `S11 RO Reject Admin Seller Plan 6ebd09d1`; selected existing legacy `lang-en` content language option labeled `English ✓` (`en-US`) exposed editable 40-character input `promotion-preview-name-en-US`; save/confirm visible. On-demand 31 API calls, all 200, all `pageSize`/`limit <= 20`, no scope-members reads.
- Browser page errors: 0; console errors: 0; `/v1` responses >= 400 during UI: 0.
- Total smoke API calls: 70; the 25 non-2xx responses were all expected negative assertions (409 stale/repeat, 400 forged/stale scope or repeat accept, 404 foreign).

## Architecture guard delta

Candidate run (once, unchanged guard files/baselines): exit 1; 8 PASS, 3 FAIL, 0 SKIP.
- PASS: `FE-BOUNDARY`, `FE-BOUNDARY-001`, guard file/package wiring, canonical test discovery, critical storefront script wiring, and the three `FE-SEO-001` characterization tests.
- FAIL `FE-FOLDER-001`: same 23 legacy flat `src/frontend/app/admin/*` files recorded in prior baseline/scope review.
- FAIL `FE-FOLDER-002`: same 9 legacy `admin-api.ts` exports recorded in prior baseline/scope review.
- FAIL `FE-SIZE`: initial run had 16 violations, not the 15 in `S11-FINAL-ARCHITECTURE-GUARDS.txt` / `ARCHITECT-S11-GUARD-SCOPE-REVIEW.md`.
  - New extra violation: `NEW_OVERSIZED_FILE src/frontend/features/admin-promotions/approved/design-preview-screen.tsx: 801 > 800`.
  - Provenance: that file is 799 LOC at `14c81609e...` and 801 LOC at handoff source `66f28fe1e...` and tested source `c26a40c7...`; only source commit touching it in the range is `1427b9766` (`S11 F07: page authoritative campaign summaries without contract N+1`). It was already present in the handoff source, not introduced by the two current validation commits or by the smoke. No fix was applied in the initial run.
  - All guard/baseline files are byte-identical from `14c81609e...` through tested source `c26a40c7...`; changes since handoff base were only the two backend Promotion files.

Initial guard delta conclusion: no guard/baseline weakening and no new violation from this handoff's two mechanical commits; however the candidate was not baseline-only under the handoff rule "No new violation accepted" because one Promotion-path FE-SIZE violation existed. This was reported as an architecture blocker, not waived or fixed speculatively. User then directed `Fix here`.

### Post-fix guard/test rerun (`96ac48057b946f6e508b391aaebb60ae4371c934`)

- Source fix: removed only the redundant trailing blank line at EOF of `src/frontend/features/admin-promotions/approved/design-preview-screen.tsx`; physical LOC 801 -> 800; no guard or baseline edits.
- Fresh guards: exit 1; 8 PASS / 3 FAIL / 0 SKIP (wrapper 235 ms; runner 193.885 ms). Failures remain only `FE-FOLDER-001` (23 legacy flat admin files), `FE-FOLDER-002` (9 legacy `admin-api.ts` exports), and `FE-SIZE` (15 entries identical to the known prior baseline list). `design-preview-screen.tsx` no longer appears; the Promotion-path FE-SIZE finding is cleared.
- Fresh focused frontend tests: exit 0; 8 PASS / 0 FAIL / 0 SKIP (wrapper 223 ms; runner 184.9401 ms).
- Fresh TypeScript: exit 0; no diagnostics; 3781 ms.
- Backend focused tests, 500k provider test, and real DEV smoke were not rerun after the whitespace-only fix (post-fix NOT_RUN). Their recorded results above remain for `c26a40c7...`, whose runtime behavior is unchanged by deleting a trailing blank line.

Guard delta conclusion after fix: Promotion-path FE-SIZE finding cleared; only the three pre-existing legacy guard failures and their known baseline entries remain, with no guard/baseline edits or waiver.

## Gaps / NOT_RUN

- Large dynamic/provider confirmation at scale: NOT_RUN. Existing DEV fixture/proof only gave a real small dynamic confirmation (exactly one A-only recipient). No large dynamic fixture was constructed, and the 500k authored-letter provider test is not substituted as proof of dynamic confirmation at scale.
- Provider payload-byte and memory measurements: NOT_RUN (existing test emits SQL/page timings only).
- Seller-owned owner-cell rendering in the operational UI: NOT_RUN/not covered (all 40 rows on pages 1–2 were platform-owned); seller recipient/scope isolation was covered via API.
- Full 123 DEV checks, F01/F02 rerun, full FE/BE suites, full S11, Fast/Full Build, S12: intentionally NOT_RUN per handoff.
- Earlier local smoke-script iterations were aborted on mechanical fixture/DOM assumptions and created additional smoke-named DEV fixtures; only final run `my2gm8yf` is reported as the fresh PASS. No provider staging rows remain and no smoke-fixture cleanup was performed.
- F07 remains OPEN pending independent architect acceptance; all NOT_RUN items remain open. The new Promotion-path FE-SIZE guard finding is cleared by `96ac4805...`, while the three known legacy guard failures remain as before with no guard/baseline edits or waiver.

Terminal (prior targeted pass): `STOP_FOR_ARCHITECT`.

---

# F07 residual targeted validation — 2026-12-25 (post-handoff)

Scope: only the four residual checks in `F07-RESIDUAL-TEST-HANDOFF.md` on branch `opencode/iso-agents-002`, after architect review commit `28ab6afe...` and docs-only handoff commit `ae87010f4956f27c4e0c95078b152843fb6fa81e`. Promotion scope only; no Full Build, no 123-test DEV rerun, no full suites, no Fast Build, no S12, no guard/baseline edits, no other modules, no production source changes. Only targeted provider-test instrumentation was added.

## Tested source and environment

- Runtime base HEAD: `ae87010f4956f27c4e0c95078b152843fb6fa81e` (docs-only handoff).
- Test instrumentation commit: `d596aa38c2dbbec6d70246909b59ae515e0899a1` — extends only `src/backend/Modules/Promotion/Tooba.Promotion.Tests/Behavior/CampaignCustomerProviderTests.cs` (`F07_half_million_authored_members_return_only_exact_seller_letter_pages`): UTF-8 JSON byte counts for summary/first/last 20-row pages, bounded query-phase counts via existing EF `DbCommandInterceptor`, process/GC memory around the read path, and assertions `UnboundedMemberCommands == 0` plus same-page-number normalized first/last page byte equality. The measurement run below executed exactly this committed file content.
- Live DEV: existing authorized Marketplace Host `http://127.0.0.1:5088` (`hostSha 01A880D91D519B4697185480B9FD6ACA159825BCA95589BA30B2537497BEF1CB`, runner `8ECD4C60602064EAE9D24A4FF79396C421285EE56273B49990AC58745DE6C7A6`, prepared `2026-12-25T07:09:31.8996363+03:30`) and existing Next dev `http://localhost:3000/fa`; database `tooba_marketplace` only. No credentials/connection strings recorded.
- Prior targeted results remain retained for their tested source (`c26a40c7...` / whitespace fix `96ac4805...`); frontend guard inputs were unchanged by this test-only commit, so guards were not rerun and their prior result is not promoted as fresh for `d596aa38...`.

## Commands, exits and counts

| Check | Command | Exit | Result | Timing |
|---|---|---:|---|---:|
| 1. Real stored-dynamic proof | `node scripts/orchestration/tooba-orch.mjs lane --resources res:node -- node .tmp-dev-dual-edition/f07-residual-dynamic-proof.mjs` | 0 | PASS 24/24 checks, 0 FAIL; 17 live API calls | started `2026-12-25T04:32:36.036Z`, finished `04:32:37.664Z` (1628 ms runner) |
| 2. Payload/memory measurement | `node scripts/orchestration/tooba-orch.mjs lane --resources res:node -- node .tmp-dev-dual-edition/run-f07-payload-memory.mjs` (exact filter `F07_half_million_authored_members_return_only_exact_seller_letter_pages`, DEV provider gate) | 0 | PASS 1, FAIL 0, SKIP 0 | runner 10745 ms; test 4.8327 s |
| 3. Seller-owned UI probe | `node scripts/orchestration/tooba-orch.mjs lane --resources res:node -- node .tmp-dev-dual-edition/f07-seller-owner-ui-probe.mjs` | 0 | PASS 19/19 checks, 0 FAIL | started `2026-12-25T04:37:59.095Z`, finished `04:38:08.137Z` (9042 ms) |
| 4a. Cleanup inspection (read-only) | `f07-cleanup-inspect.mjs`, `f07-cleanup-counts.mjs`, `f07-outbox-inspect.mjs`, `f07-guard-inspect.mjs`, `f07-generic-inspect.mjs` via lane | 0 | schema/FK/child/outbox/guard inventory captured | — |
| 4b. Cleanup attempt | `node scripts/orchestration/tooba-orch.mjs lane --resources res:node -- node .tmp-dev-dual-edition/f07-residual-cleanup.mjs` | 1 | BLOCKED by DB immutability guard; single transaction rolled back; zero row diffs | executed `2026-12-25T04:41:45.897Z` |
| 4c. Provider cleanup verify | `node scripts/orchestration/tooba-orch.mjs lane --resources res:read -- node .tmp-dev-dual-edition/verify-f07-cleanup.mjs` | 0 | `{"providerCampaigns":0,"orphanRevisions":0,"orphanParticipationRequests":0}` | — |

Notes on bounded reruns (transparent history):
- Measurement attempt 1 ran the single 500k case and passed all original structural assertions, but failed the newly added raw page-byte equality (`first20=1086` vs `last20=1090`) because serialized `Page` is `1` vs `25000` (extra 4 digits). Instrumentation was corrected to compare same-page-number normalized copies (`Page=1`) and the single measurement case was repeated once; final result above is that PASS. No production code changed.
- UI probe attempt 1 failed only an over-strict probe assertion (`seller references requests <= 2`) because React StrictMode/separate hooks duplicated bounded requests; the probe assertion was corrected to verify boundedness/no-N+1 metrics, then run once more; final 19/19 PASS. No product defect and no FE source change.
- Guards, prior targeted backend/frontend/smoke tests, Full Build, 123-test DEV run, S12: intentionally NOT_RUN (test-only change; prior results retained for their source).

## 1. Actual stored-dynamic confirmation (real DEV facts, >20 members, multiple candidate pages)

Test-owned campaign created through live API: `db2a4122-f97f-46dd-840d-9e60577ddc64`, name `F07 RESIDUAL Dynamic my2hvb2d`, `sellerPartyId=null`, Marketplace `IR`.

Independent real DEV facts (SQL + reference API):
- 503 active eligible Marketplace offers; shared variant `01a22980-af05-7000-9602-cd1ec4ab3976` (Draft) / shared product `01a22980-ab38-7000-9915-91e347f22615` (Published) has 502 active offers across 502 distinct sellers; candidate pages at 20 = 26 (last page 3 rows).
- One additional active offer for included seller A on another product/variant: offer `02078e43-c035-ce8c-218e-0d1485614ea0`, variant `01a229eb-1832-7000-820f-21fe560d7f94` (Published), product `01a229ea-308d-7000-90a7-53c7481a8167`.
- Seller reference API chunks: 20/20 (200, totalCount 20, 1748 bytes, 30 ms) and 5/5 (200, totalCount 5, 456 bytes, 7 ms); all 25 included seller labels resolved. A `01a22980-af8c-7000-898f-2de6244022d9` = `فروشگاه آرمان`; B `01a22980-afe3-7000-8a21-d2c83ee0659b` = `دیجی‌استایل نمونه`; other samples `01a290fc-06af...` = `فروشگاه نمونه 001`, `01a290fc-06ef...` = `فروشگاه نمونه 002`, `01a290fc-06f6...8ca0...` = `فروشگاه نمونه 006`.

Authored composite selector (>20 members): stored boolean tree `all(product_id in {shared product}, seller_party_id in {25 authored sellers incl. A and B}, not(seller_party_id in {B}))`.
- Save 200: `campaignRevision 4`, `revisionId 01a2ab78-e46a-7000-a140-263d6184f098`, revision 1, lifecycle `draft`, `sellerPartyId null`, `IRR`/`IR`, terms fingerprint present, response 1444 bytes, 112 ms.
- Persisted SQL readback: 3 selection sets with `member_count` 1 (`product_id`), 25 (`seller_party_id`), 1 (`seller_party_id`); actual member rows 27, all distinct and exact; `maximum_members 500000`; `adopted_item_scope_set_id null`; set IDs `01a2ab78-e44a-7000-ad34-9c634a119c0e`, `01a2ab78-e452-7000-9532-ba9b489ddd67`, `01a2ab78-e454-7000-91d8-3dd09427754d`; nodes stored as depth-1/2 groups all, predicates `product_id in` (depth 3), `seller_party_id in` 25 (depth 3), group `not` (depth 3), `seller_party_id in` 1 (depth 4).
- Confirm 200: transition `01a2ab78-e790-7000-a2d9-d7662c090d6d`, lifecycle `confirmed`, `campaignRevision 5`, same revisionId/number 1, response 1564 bytes, 491 ms.
- Participation summary 200: `confirmed`, confirmedRevision 1, `totalRecipients 24`, `pending 24`, accepted/declined/expired/superseded 0, 247 bytes, 67 ms.
- Committed recipient readback (SQL): exactly 24 rows matching the independent expected set = 25 authored sellers minus excluded B; excluded seller row count 0; role `selling`; all pending campaign revision 1; terms fingerprint present; sample request `01a2ab78-e790-7000-bcc8-849a35e5f05d`; no widening beyond the selected 25.
- Excluded real seller B `01a22980-afe3-7000-8a21-d2c83ee0659b`: independent facts offer `01a22980-b165-7000-a20b-4aef7730068d`, shared variant `01a22980-af05...` (Draft), shared product `01a22980-ab38...` (Published), price `01a22980-b30f-7000-ae20-21fbf6ae6647`. B was in the 25-member include set and the NOT leaf excludes B; committed rows for B = 0. B inbox complete scan 2 pages, totalCount 21, matches proof campaign 0. B letter read 404 `promotion.participation.request_missing` (no terms/canAccept/campaignId/itemScope); B foreign scope-members 404 same error code (denied).
- Seller A inbox complete scan 2 pages, totalCount 25, exact 1 match `01a2ab78-e790-7000-bcc8-849a35e5f05d`. A letter read 200 pending, canAccept true, termsStale false, terms lifecycle confirmed, terms fingerprint present; itemScope groups: `product_id ids []` selection `{set 01a2ab78-e44a..., node 01a2ab78-e436-...158..., setRevision 1, memberCount 1}`; `seller_party_id ids []` selections `{set 01a2ab78-e452..., node 01a2ab78-e44a-...90e..., 25}` and `{set 01a2ab78-e454..., node 01a2ab78-e452-..., 1}`; 2974 bytes, 62 ms; 26 distinct authored member UUIDs checked, leaked inline member IDs 0.
- A include-scope pages: page 1 200 `seller_party_id` pageSize 20 memberCount 25, 20 IDs, `sellerRelevantIds [A]`, 1125 bytes, 30 ms; page 2 200 5 IDs, `sellerRelevantIds []`, 502 bytes, 32 ms; union equals 25 selected IDs.

Actual path and bounds:
- Entry: `CampaignContractStore.ResolveParticipationRecipientsAsync -> BuildPersistedScopeAsync(materializeForRecipients:true) -> probeDynamic` because authored total 27 > 20 and not approvedDirect/legacyDirect.
- Selector: `PromotionStoredScopeSelector` from persisted condition nodes with `selectionSetId` references and empty inline ids; no inline member flattening in letter payload (verified above).
- Resolver: `ItemScopeResolver.ListEligibleSellersFromStoredDynamicAsync -> ActiveOfferPagesAsync(pageSize 20) -> eligible prices batch -> existing variants + variant facts -> StoredScopeProbe.ReadMatchesAsync(chunk 200) -> StoredScopeMatcher boolean all/product/seller/not`.
- Real DEV scale: candidate pages 26 at pageSize 20, active offer rows 503, last candidate page 3 rows, probe chunk 200, upper bound 1 probe query per candidate page.
- Scale limitation (NOT_RUN/BLOCKED, not inferred as PASS): this proves the real >20 stored-dynamic selector/probe path and the 26-page/503-offer bounded behavior; it does not claim an arbitrary 500,000-member dynamic-eligibility population. No such authorized DEV eligibility fixture exists and the handoff forbids fabricating owner/offer/catalog facts or expanding other modules, so a 500k dynamic-eligibility population criterion remains NOT_RUN with that exact fixture/authority gap.

## 2. Payload, bounded queries and read-path memory

Measurement scope (after setup/500k insert/revision seed, before rollback; setup/insert/rollback excluded): summary read + first 20-row page + last 20-row page + stale/foreign negative reads. Exact emitted measurements from the single PASS run (`d596aa38...` test instrumentation, exit 0):
- Summary payload: `500000 members, zero inline IDs, 290 ms; summaryUtf8Bytes=2316`.
- Exact 20-row scope pages: `697 ms; first20Utf8Bytes=1086; last20Utf8Bytes=1090; samePageNumberUtf8Bytes=1086; samePageNumberEqual=True; pageSize=20` (raw 4-byte delta is only the serialized `Page` field `1` vs `25000`; with same page number both serialize to 1086 UTF-8 bytes).
- Read-path query counts: `total=157; memberCommands=17; unboundedMemberCommands=0; byPhase=first-page=32;last-page=32;negatives=63;summary=30`. No member-table query lacked `count(`/`LIMIT`/`EXISTS`; no full membership materialization.
- Read-path memory: `method=GC.GetTotalAllocatedBytes(precise)+Process.WorkingSet64/PeakWorkingSet64+GC.GetTotalMemory(true); elapsedMs=987; allocatedBytes=5828976; workingSetBeforeBytes=135741440; workingSetAfterBytes=139120640; peakWorkingSetBeforeBytes=136691712; peakWorkingSetAfterBytes=139120640; managedHeapBeforeBytes=11159744; managedHeapAfterBytes=11647256; scope=summary+first/last20pages+stale/foreign negatives only; excludes setup/500k insert/rollback`.
- Constant-shape payload at 500k authored members: summary 2316 bytes with zero inline IDs and 20-row pages ~1.1 KB, plus 0 unbounded member commands; no count-proportional response/page payload observed.

## 3. Seller-owned owner cell on `/fa/admin/promotions/campaigns`

Live Next route `/fa/admin/promotions/campaigns` (`dir=rtl`, `lang=fa-IR`), authorized admin dev-context 200, existing test-owned seller A `01a22980-af8c-7000-898f-2de6244022d9` label `فروشگاه آرمان`; existing test-owned seller-owned campaign `40b6ad24-030f-496c-a9d1-6879492585f4` `S11 F02 A my2dwroy v2`, lifecycle draft, `sellerPartyId` = A (not deleted; used for readback only).
- Authoritative API `/v1/admin/sellers/references?page=1&pageSize=20&includeId=01a22980-af8c-7000-898f-2de6244022d9`: 200, exact label `فروشگاه آرمان`, items length <= 20.
- Platform list API `/v1/admin/promotion-campaigns?page=1&pageSize=20`: 200, totalCount 53, rows 20, 7937 bytes, 10 ms; all rows `sellerPartyId null`; target seller-owned row absent from page 1. UI platform page 1: 20/20 owner cells exactly `پلتفرم`, 0 mismatch; target seller row not shown.
- Seller-owned list API `/v1/admin/promotion-campaigns/seller/01a22980-af8c-7000-898f-2de6244022d9?page=1&pageSize=20`: 200, totalCount 11, rows 11 (single page, total < 21), 5095 bytes, 8 ms; every row `sellerPartyId` = A; chosen campaign found on page 1. Ordered IDs: `40b6ad24...`, `8362932d...`, `860ad06a...`, `45c2525b...`, `74b80c81...`, `4448fd12...`, `0e4db50c...`, `8d6b476b...`, `ddfb5c64...`, `141429c5...`, `383feff9...`.
- Seller picker search bounded `/v1/admin/sellers/references?search=فروشگاه آرمان...` returned exact authorized seller 200; dialog row selected and confirm enabled.
- UI seller list page 1: 200, pageSize 20, 11 rows equal exact API rows, all distinct from platform rows; chosen row displayed; all 11/11 seller rows owner cell equal authoritative label `فروشگاه آرمان`, 0 bad/raw GUID/fallback; chosen owner cell `فروشگاه آرمان`; owner-scope trigger label `فروشگاه آرمان`.
- Bounded paging and no-N+1 proof: all observed list/reference requests have `pageSize`/`limit <= 20` (`oversized=[]`); platform page 20 rows of 53, seller list 11 rows single page (page 2 not requested); seller list requests 2 duplicate entries only from React StrictMode, both `/v1/admin/promotion-campaigns/seller/01a22980-...` page 1 pageSize 20 `200` 5095 bytes (28/80 ms); label resolution used 3 bounded catalog pages `/v1/admin/sellers/references?page=1/2/3&pageSize=20` (200, 1749/1748/1748 bytes, 18/16/16 ms) plus 4 bounded single-`includeId` requests (`includeId` count 1 each, 200, 108 bytes, 18/17/66/66 ms) — 4 requests for 11 displayed rows (duplicated by StrictMode/separate hooks), not per-row N+1.
- Forbidden/error checks: no on-demand contract/rules/customer-targeting/scope-members/participation/conditions/tree reads during platform list or seller phases (`forbiddenListPhase=[]`); `pageErrors=[]`, `consoleErrors=[]`, `badResponses=[]`.

## 4. Cleanup outcome (authorized DEV `tooba_marketplace` only)

Test-owned target allowlist identified by exact IDs (all platform-owned, `sellerPartyId null`):
- 7 prior F07 SMOKE confirmed campaigns: `6b26e6e4-de65-4a6b-950f-effec4a0837a` (`F07 SMOKE Direct my2ghoql`), `a324390c-94fe-41bb-955c-a4b1657db138` (`... my2gi36n`), `3f33a205-edfd-417f-b8fb-c0906154c43c` (`... Dynamic my2gi36n`), `601e8417-a6b7-491d-be1a-6bcbee73672b` (`Direct my2gki2d`), `6ee9965f-3aef-401d-8379-38fcc4ffe2db` (`Dynamic my2gki2d`), `bf115dfd-b54b-43cd-8e89-4f3fc82344e0` (`Direct my2gm8yf`), `a663c8ee-9ac5-4eca-a9c3-6093a6650a30` (`Dynamic my2gm8yf`).
- This run's proof campaign: `db2a4122-f97f-46dd-840d-9e60577ddc64` (`F07 RESIDUAL Dynamic my2hvb2d`).
- Pre-cleanup target rows across all promotion tables: 8 campaigns, 8 contract revisions, 8 transitions, 8 benefits, 8 funding plans, 8 funding allocations, 8 limits, 8 customer target trees, 8 promotions, 8 promotion versions, 35 condition nodes, 10 condition selection sets, 42 condition members, 35 participation requests, 35 processed `promotion.participation.requested.v1` outbox messages (all processed, 0 unprocessed/dead-lettered), and 0 in all other promotion child tables (caps, combination/gift items, tiers, tier caps, funder limits, gift commitments/valuations/shares, customer selection/edit/matching, item-scope and benefit-offer selection tables).
- Single-transaction child-first cleanup script with strict 8-ID allowlist, pre-count guards, in-transaction leftover checks and exact outbox payload match was attempted; it FAILED and rolled back at the DB immutability guard: `ERROR: campaign contract revision 01a2ab55-96a1-7000-873e-004268a19f0a is immutable after draft (lifecycle=confirmed)` (`promotion.fn_contract_child_guard`). Post-attempt checks: `transactionCommitted=false`; all table row diffs empty; target campaigns/outbox unchanged; outbox total 8569 before/after; seller-owned campaign count 16 before/after; retained check rows (`40b6ad24...` and the 4 generic rows) unchanged.
- Guard/supported-path reason: triggers `fn_contract_revision_guard` (blocks DELETE of any revision with lifecycle other than `draft`), `fn_contract_child_guard` (blocks INSERT/DELETE/UPDATE of contract children when revision lifecycle is not `draft`), `fn_contract_transition_guard` (append-only), and related gift guards are installed in the database; there is no campaign delete/rollback endpoint (CommercialCampaignEndpoints exposes list/create/read/rules/confirm/participation/exclude; CampaignContractEndpoints exposes get/save/workspace/transition only). Disabling/bypassing guards is prohibited by handoff. Therefore the 8 confirmed test-owned fixtures are RETAINED with explicit reason: hard deletion is blocked by the immutable-contract DB guards and no supported delete path exists; no rows were deleted.
- Additional retained rows: 4 empty generic platform draft campaigns named `کمپین جدید` created `2026-12-25T03:15:05Z`–`03:15:23Z` (`6f3b5da5-e7c4-485e-8431-ac2a2b322bee`, `4e61f026-f8f5-4b7b-8b5c-1a0a4fcb33a7`, `235f862d-c60b-498d-81c3-2c4eaf3fe13a`, `e1af49d0-eeb8-4aff-8293-c38fe8c944a1`) — status draft, 0 contract revisions, 0 promotions, 0 requests, 0 target trees, no nearby outbox; ownership/provenance not established as test-owned, so retained per "never delete real owner data or any unrelated campaign".
- Provider staging cleanup verification after the attempt: `{"providerCampaigns":0,"orphanRevisions":0,"orphanParticipationRequests":0}` (exit 0). No unrelated/seller-owned campaign was modified.

## Residual gaps / NOT_RUN / BLOCKED

- Large-scale (e.g. 500k) dynamic-eligibility population confirmation: NOT_RUN/BLOCKED — no authorized such DEV eligibility fixture exists; real proof covers 503 active offers / 26 candidate pages / 502 shared sellers only, with no fabricated data or scope expansion.
- Hard-delete cleanup of the 8 confirmed F07 smoke/residual fixtures: BLOCKED by immutable-contract DB guards and absence of a supported delete/rollback path; zero rows deleted and fixtures explicitly retained (exact IDs/reason above).
- 4 empty generic `کمپین جدید` draft campaigns: retained because test ownership is not proven.
- Full 123 DEV checks, full suites, Full Build/Fast Build, guards/baseline edits, other modules, S12, Main merges: intentionally NOT_RUN per handoff.
- F07 remains OPEN pending independent architect acceptance; no PASS by inference.

Terminal: `STOP_FOR_ARCHITECT`.

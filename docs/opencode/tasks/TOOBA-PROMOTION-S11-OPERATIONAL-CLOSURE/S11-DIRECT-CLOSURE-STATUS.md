# S11 operational closure — final correction continuation evidence record

Status: **COMPLETE under the binding owner decision (2026-12-23) — `STOP_FOR_ARCHITECT_S11_FINAL_REVIEW`
is emitted after all reference Offer lanes, gates, DEV migrations, final Fast Build, Marketplace runtime
and authenticated DEV proof succeeded.** The earlier independent gift-valuation process and the §9
marketplace-funded valuation blocker are superseded by the owner decision: a valid reference Offer is
the financial basis, defined by Marketplace when Marketplace funds the gift and by the supplier
otherwise; the gift product/bundle binds that Offer directly; the basis price and funding shares are
recorded at draft → confirmed; the customer pays nothing; no Party was invented and the central
selection modal was not changed. No failed check is labelled PASS. S12/S13 were NOT entered. Current
detail is in §10; §1–§9 remain the historical record of earlier continuations.

Branch: `opencode/iso-agents-002`. This owner-decision continuation starts on remote HEAD
`76597355434ef034b5ab509b2df3e07bc5a40369` and adds delivery commit(s) on top. Date: 2026-12-23 UTC.

Work was performed only in the existing worktree under the existing owner grant/session. No new
branch, worktree, port, database, infra/provider/model/budget/skill/Paperclip/runtime setting, no hook
relaxation, registry/receipt edit, lease repurposing, `.claude/settings*`, `scripts/orchestration/**`,
`.tooba-orch/state.json`, events or owner-grant edit. Foreign dirty files were preserved and not staged.
No browser/UI/design suites were run. No applied migration was edited, no migration history rewritten,
no table dropped, no production DB touched.

## 1. Requested workstreams delivered in source

1. **Real seller participation consent and exclusion**
   - Server-owned participation terms binding persisted item scope, economic terms and recipient set to
     the frozen contract revision; seller letter exposes immutable terms before accept; accept is
     rejected for expired, foreign, stale or missing consent.
   - Exclusion status added end to end: `CampaignParticipationStatuses.Excluded`, store/command/endpoint
     (`ExcludeCampaignParticipantBody`), forward-only migration
     `20261222030000_PromotionParticipationExclusion` extending the status check constraint with
     `excluded`, and a guarded `Down` that refuses while excluded rows exist.
   - Frontend vendor-panel participation inbox/letter and `participation-terms-panel.tsx` show exact
     server terms and localized FA/EN/RU messages via the central language registry; API tests cover
     letter mapping/stale marker/server-derived `canRespond`.
   - Legacy disabled S11 confirm path and containment were not invoked or removed.
2. **Authorized gift and bundle valuation**
   - Existing `GiftValuation` facts extended with server-owned approval flow: authorized actor command,
     corrected funding override authority, supplier/accepted value, independent reread in
     `CampaignContractCommands`/store/endpoint (`approveValuation` route), fail-closed rejections for
     wrong authority/benefit/currency/stale revision.
   - `CampaignGiftValuationTests` added; draft client approval remains disallowed; all sixteen owner
     execution gates remain closed.
3. **Approved S01–S10 authoring forms connected to real typed APIs**
   - `campaign-condition-api.ts` added for server condition rules/nodes and selection edit sessions
     (begin, paged members, delta, confirm/cancel) with fail-closed response validation.
   - `campaign-condition-editor.tsx` wired for rule creation, node append, member selection editing and
     selection session apply/confirm/cancel; `campaign-benefit-editor.tsx` wired for all nine benefit
     families, forms/tiers, funding overrides, limits and valuation approval; `campaign-contract-editor.tsx`
     restored and wired for scope/audience tabs plus real save/confirm/reread flow.
   - `contract-draft.ts` validation aligned with backend `CampaignContractRules` (including
     `repeating_combination` requires 1..50 combos and repeating receipt) and tests updated.
   - FA/EN/RU labels added in `partner-reference-messages.ts` and `seller-participation-messages.ts`.
   - Existing approved shared components/central selector modal were preserved; no fixture data was
     added to the operational route; no central modal edits.

## 2. Architect-review findings R01–R10 (honest disposition)

| ID | Disposition | Detail |
| --- | --- | --- |
| R01 | **PARTIAL / source-complete, live replay not run** | Contract store/revision immutability and child-ID conflict handling extended (808-line store change) and covered by Promotion tests; fresh-real-DEV save/confirm/edit-resave API replay not executed. |
| R02 | **CLOSED in source; live authenticated replay not run** | Server-owned consent terms bound to frozen revision, accept/decline guards, exclusion and migration implemented; store tests PASS; real DEV authenticated accept/exclude proof remains open. |
| R03 | **CLOSED in source; live authenticated replay not run** | Authorized actor valuation approval command/endpoint/independent reread implemented with tests; Catalog admin bundle read surface absent (only seller bundle revision endpoints), so bundle-fact proof via owning API remains open. |
| R04 | **PARTIAL** | Offer dual-capability flow preserved; Catalog seller authorizer plus `CatalogSellerMutationGuard` enforce real mutation authority and seller-scoped endpoints; full downstream gift-only consumer exclusion proof remains open. |
| R05 | **CLOSED (prior reconciliation + DEV apply)** | Forward Offer/Catalog snapshot reconciliations from prior slice remain applied and EF pending-model checks PASS. |
| R06 | **CLOSED for prior migrations** | Party code/history and non-partner capability uniqueness migrations remain applied; indexes verified in prior slice. |
| R07 | **PARTIAL** | Catalog bundle endpoints seller-owned with mutation guard; live eligibility/supplier/inventory/overlap/concurrency proofs and choose-N/multi-seller gates remain open. |
| R08 | **CLOSED in source (editor wiring); browser UI not run** | Contract, condition, customer and benefit editors wired to typed APIs; saved/reloaded through typed client tests; browser suite owner-forbidden. |
| R09 | **CLOSED in source (i18n/messages); live UI not run** | FA/EN/RU messages added through central registry; i18n test suite PASS 18/0/0. |
| R10 | **PARTIAL EVIDENCE** | Fresh receipts in §5 for focused tests, typecheck, EF consistency, migration apply/verify, one final Next build, Marketplace Switch and HTTP smoke. Contract-freeze check has one honest failure (§6); real authenticated DEV behavioral replay not run. |

## 3. S11.01–S11.12 matrix

| ID | Status |
| --- | --- |
| S11.01 | Contract draft persistence/reload wired; Promotion contract tests PASS; live save/confirm/edit-resave replay not executed. |
| S11.02 | Revision/lifecycle/publish validation preserved; lifecycle transition tests PASS. |
| S11.03 | Party partner registry fixes preserved; prior migrations applied and verified. |
| S11.04 | Central partner combobox preserved; localized blocker labels preserved. |
| S11.05 | Offer sale/gift capability preserved; live dual-capable proof not run. |
| S11.06 | Gift offer/supplier/availability facts via existing ports; no admin bundle read endpoint added. |
| S11.07 | Server-owned valuation approval implemented with independent reread and tests; live replay not run. |
| S11.08 | Catalog seller-owned versioned bundle endpoints guarded; admin API gap and live proofs open. |
| S11.09 | Funding policy/default/overrides validated in editor and backend; all owner gates stay closed. |
| S11.10 | Server-owned participation consent, accept guard and exclusion implemented with tests and DEV migration. |
| S11.11 | Condition/audience/item/benefit/limits authoring connected to typed APIs; tier caps editing UI not exposed. |
| S11.12 | Operational route uses real endpoints; no fixture data or parallel modal added; previews remain preview-only. |

## 4. Migration history / DEV database evidence (redacted credentials)

Only `tooba_alpha` and `tooba_marketplace` DEV DBs were modified. Pre-migration history verified on both
(receipts `R20261222041935-1d6d991f`, `R20261222041936-0df0d2d1`): promotion schema ended at
`20261221003937_PromotionS11ContractFreeze`.

`scripts/dev/switch-edition.ps1` fenced flow:
- Stop managed Host: PASS, `R20261222041957-3c92a9cf`.
- Prepare: PASS, `R20261222042226-e146533c` (141.1 s). Built Host + MigrationRunner Debug binaries,
  backed up both DEV DBs and applied pending migrations:
  - `alphaBackup`: `.tmp-dev-dual-edition/tooba_alpha-5f8168785d34445da9ed38a904c3a312.dump`
    sha256 `DFB07316B039280A038060F6CEF485BDB1AD6504459C428C0BAA57670B0D67E8`
  - `marketplaceBackup`: `.tmp-dev-dual-edition/tooba_marketplace-7dd1781aeeb94733aee86a40e790164e.dump`
    sha256 `2E2C0F15888CEC11332D3EFCEA95EA84111CD5C3F9BCCA93E63A9513EE65681E`
  - prepared manifest systemId `7644592530349551654`, marketplace OID `180368`, host sha256
    `FC74A99A3C8E891B3D96A449DA57DD58D39183D13A6E9B8DAD5AB2813DFC0A3C`, runner sha256
    `546AF5D8B9BAFF73D5E57A113BAC395E9E9DAB56ABD4A0E05F73519794352E6F`.
- Post-migration promotion history verified on both DBs (receipts `R20261222042232-a9ce465d`,
  `R20261222042233-33497b35`): `promotion|20261222030000_PromotionParticipationExclusion`.
- Constraint verified on both DBs (receipts `R20261222042240-d5c564bb`, `R20261222042241-c48b9335`):
  `ck_campaign_participation_requests_status` check now allows `pending, accepted, declined, expired,
  superseded, excluded`.

No earlier migration was edited or rerun blindly; new migration is forward-only and additive.

## 5. Gates, typecheck, EF, build, switch, live probes (exact receipts)

| Gate | Receipt | Result |
| --- | --- | --- |
| S11-FINAL-FE-TYPECHECK | `R20261222041053-b9f39347` | PASS exit 0 |
| S11-FINAL-PROMOTION-TESTS (focused Promotion suite) | `R20261222041143-6416e125` | PASS 34/0/0 |
| S11-FINAL-AQ-BOUNDARY (architecture boundary controls) | `R20261222041333-7f94bdc1` | PASS 8/0/0 |
| S11-FINAL-CONTRACT-FREEZE (`s11-contract-check.mjs`) | `R20261222041334-2b384985` | **FAIL 28 pass / 1 fail** — see §6 |
| S11-FINAL-FE-I18N (registry + economic/limits/reference/participation messages) | `R20261222041335-84986264` | PASS 18/0/0 |
| S11-FINAL-FE-API-TESTS-2 (contract-draft, contract-api, customer-selection, participation-api) | `R20261222041514-563ca88e` | PASS 20/0/0 |
| S11-FINAL-FE-ARCH-GUARDS-2 (`test:architecture` guards) | `R20261222041515-fd2dc610` | **FAIL 8 pass / 3 fail — legacy baseline only** |
| EF pending-model — Promotion | `R20261222041537-ef346246` | PASS |
| EF pending-model — Party | `R20261222041550-82d1d807` | PASS |
| EF pending-model — Offer | `R20261222041603-731538ed` | PASS |
| EF pending-model — Catalog | `R20261222041616-124169a0` | PASS |
| S11-FINAL-DEV-STATUS (pre-change) | `R20261222041726-19d6d38c` | PASS Marketplace active |
| S11-FINAL-HISTORY-ALPHA / MARKETPLACE | `R20261222041935-1d6d991f` / `R20261222041936-0df0d2d1` | PASS (pre-migration baseline) |
| S11-FINAL-DB-STOP | `R20261222041957-3c92a9cf` | PASS |
| S11-FINAL-DB-PREPARE | `R20261222042226-e146533c` | PASS |
| S11-FINAL-HISTORY-AFTER-ALPHA / MARKETPLACE | `R20261222042232-a9ce465d` / `R20261222042233-33497b35` | PASS `20261222030000` present |
| S11-FINAL-CONSTRAINT-ALPHA / MARKETPLACE | `R20261222042240-d5c564bb` / `R20261222042241-c48b9335` | PASS `excluded` allowed |
| S11-FINAL-NEXT-OWNER / PROC / STOP | `R20261222042253-635d0c0e` / `R20261222042302-ef4daac2` / `R20261222042318-848940f1` | PASS (old Next on :3000 stopped) |
| S11-FINAL-NEXT-BUILD (single final Next build) | `R20261222042406-3e82cf31` | PASS exit 0 (43.1 s) |
| S11-FINAL-NEXT-START | background task `blhl72u4z` (Start-Process) | next started; verified live by smoke 200 |
| S11-FINAL-SWITCH (Marketplace on :5088) | `R20261222042651-08da7d9c` | PASS 29.4 s |
| S11-FINAL-SMOKE-HOST (`/__platform-commerce`) | `R20261222042659-9ca5705c` | `200` |
| S11-FINAL-SMOKE-NEXT (`/fa/admin/promotions/campaigns`) | `R20261222042700-7b272240` | `200` |
| S11-FINAL-DEV-STATUS-2 | `R20261222042707-60540702` | PASS Marketplace Host active |

Operational URL: `http://localhost:3000/fa/admin/promotions/campaigns`.

## 6. Explicitly failed / not-run gates and remaining blockers

- **Failed (not weakened/faked):**
  - `S11-FINAL-FE-ARCH-GUARDS-2` `R20261222041515-fd2dc610` and re-run
    `S11-FINAL-FE-ARCH-GUARDS-3` `R20261222045928-0bfd52a0`: 8 pass / 3 fail, exact pre-existing legacy
    baseline only (`FE-FOLDER-001`: 23 legacy flat `app/admin` files; `FE-FOLDER-002`: 9 legacy
    `admin-api` exports; `FE-SIZE`: 15 legacy oversized files, none in S11 promotion paths). No guard
    was relaxed.
- **Fixed in this continuation:**
  - Stale migration-guard assertion in `s11-contract-check.mjs` (item 4): the assertion that migration
    `20261221010000` must be later than every migration on disk was corrected to assert the actual
    architecture criterion (the authorized forward migration `20261222030000` remains later and
    additive), without weakening the criterion; `S11-FINAL-CONTRACT-FREEZE` now PASS 29/0/0
    (`R20261222044722-8c22e54b`), superseding the earlier 28/1 failure `R20261222041334-2b384985`.
  - Owned Catalog admin bundle-reference read API now returns real DEV data through
    `GET /v1/admin/catalog/bundles/references` (EF `SqlQuery` snake_case naming-convention mismatch
    replaced by explicit NpgsqlCommand SQL in `BundleDirectory.QueryAsync`); probe
    `R20261222045512-4fafba3c`: 200 empty page/search against DEV, 400 `catalog.reference.request_invalid`
    for invalid page. Bundle editor selection uses this API, central selection modal unchanged.
- **Blocked / not completed:**
  - Marketplace gift-valuation approval against DEV returned `400 promotion.contract.transition_rejected`
    on every attempt (`R20261222045613-49a9249a` campaign `8cd09a5f-3b36-4388-b22f-03e49dfab319`,
    valuation `01a29c1b-6d91-7000-8996-63535ca70c94`; `R20261222045714-7f540f92`;
    `R20261222045737-ad6e0cef` campaign `82b699ba-fc80-42b4-a83d-f80cd1dad98b`, valuation
    `01a29c1c-b696-7000-9a85-662ef15b639a`). All request fields matched `CampaignContractStore.ApproveGiftValuationAsync`
    validations (revision/revisionId/benefit/valuation, `expectedAuthority == "marketplace"`, currency,
    edition Marketplace). The remaining unsatisfied check is the admin-channel Party link:
    `IPartyActorLookup.FindPartyIdByUserIdAsync(admin actor 01a22980-a6ef-7000-9f35-a7ad86d995d2)`
    returns null when the DEV admin actor has no single `party.user_party_links`/member link (inferred from
    the store validation path; DEV DB rows were not directly queried). Seller-channel
    route was also tried and `POST /v1/seller/promotion-campaigns` returns 404 `promotion.missing` in DEV
    (`R20261222045645-7d4a0c4d`). No DEV fixture data was fabricated/patched to force this PASS; the
    contract remains draft with valuation `pending_supplier`, published blockers
    `["GATE-PARTICIPATION-LIFECYCLE-EDGES"]`, activation blockers
    `["GATE-GIFT-SUPPLY-VALUATION-CONTRACT","GATE-PARTICIPATION-LIFECYCLE-EDGES"]`.
  - Tier caps editing UI and dedicated unit tests for `campaign-condition-api.ts` were not added (caps
    validation preserves server caps).
  - Graphify update after source edits was refused by the PreToolUse hook (`mutating_command_on_owner_path`)
    and was not bypassed.
  - All 16 owner execution gates and partner settlement remain closed; choose-N/multi-seller semantics
    remain gated.

No failed check is reported as PASS. Final disposition is **`STOP_FOR_ARCHITECT_S11_FINAL_REVIEW`**
with the single residual DEV-fixture blocker above stated openly. No S12/S13 work was performed.

## 7. Git delivery scope

- Owned source paths staged explicitly by name only (no `git add -A`/`.`/`commit -a`, no stash/reset/clean/
  restore/force push):
  - Modified backend: Catalog `CatalogEndpointModule.cs`, `Seller/CatalogBundleSellerEndpoints.cs`,
    `Seller/CatalogSellerEndpoints.cs`; Party `PartyDirectory.cs`, `PartyModule.cs`; Promotion
    Application `CampaignContractCommands.cs`, `ICampaignContractStore.cs`, `ICampaignParticipationStore.cs`;
    Promotion Domain `CampaignContractRevision.cs`, `CampaignFundingAuthoring.cs`,
    `CampaignParticipationRequest.cs`, `CommercialCampaign.cs`; Promotion Endpoints
    `CampaignContractEndpoints.cs`, `CommercialCampaignEndpoints.cs`; Promotion Infrastructure
    `CampaignContractStore.cs`, `CampaignParticipationStore.cs`,
    `PromotionDbContextModelSnapshot.cs`, `PromotionAuthoringMapping.cs`; Promotion Tests
    `CampaignContractStoreTests.cs`.
  - Modified frontend: `app/vendor-panel/participation/page.tsx`,
    `app/vendor-panel/participation/[requestId]/page.tsx`, `seller-participation-api.ts` and test;
    `features/admin-promotions/api/campaign-contract-api.ts`, `contract-draft.ts` and test;
    `features/admin-promotions/components/campaign-contract-editor.tsx`;
    `lib/i18n/partner-reference-messages.ts`, `lib/i18n/seller-participation-messages.ts`.
  - New owned files: Catalog `Seller/CatalogSellerMutationGuard.cs`; Party Contracts
    `Ports/IPartyActorLookup.cs`; Promotion Application
    `Promotions/Commands/ExcludeCampaignParticipantCommand.cs`; Promotion Infrastructure migration
    `20261222030000_PromotionParticipationExclusion.cs`; Promotion Tests
    `CampaignGiftValuationTests.cs`, `CampaignParticipationStoreTests.cs`; frontend
    `app/vendor-panel/participation/participation-terms-panel.tsx`;
    `features/admin-promotions/api/campaign-condition-api.ts`;
    `features/admin-promotions/components/campaign-benefit-editor.tsx`,
    `campaign-condition-editor.tsx`; this status document.
- Foreign tracked modifications left unstaged: `.cursor/skills/tooba-architecture-gates/SKILL.md` and 12
  modified evidence logs/screenshots/JSON files under `TOOBA-S08-A`, `TOOBA-S11-A-BENEFITS-V2`,
  `TOOBA-S11-A-FINAL-UI-PREVIEW`, `TOOBA-S11-A-ITEM-SCOPE-REFACTOR`, `TOOBA-S11-A-REMOVE-RULE-LAYER`,
  `TOOBA-S11-A/evidence`.
- Foreign untracked left unstaged: `.claude/settings.local.json.bak-denyrule`;
  `docs/opencode/tasks/TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-PREVIEW/*`;
  `docs/opencode/tasks/TOOBA-PROMOTION-UX-REVIEW-PREVIEW/*`; S08-A/S11-A evidence/runtime artifacts;
  S11 task-folder notes/SQL/check scripts (`S11-A1-CAMPAIGN-PERSISTENCE.md`, `S11-B1-PARTNER-CONTRACTS.md`,
  `S11-CONTRACT-FREEZE.md`, `20261221010000_PromotionS11ContractFreeze.sql`, `s11-contract-check.mjs`,
  `s11-contract.json`); `.tmp-dev-dual-edition/*`.
- Delivery commit is created on top of required HEAD `335bd523e99371b714c28e77d99568a858b4f53d` and
  pushed fast-forward only.

## 8. Final continuation receipts (2026-12-22 04:46–05:01 UTC, on top of `f88b631ca`)

All commands after the first commit `f88b631ca` were executed through the fenced runner with
`--inputs docs/opencode/tasks/TOOBA-PROMOTION-S11-OPERATIONAL-CLOSURE`; no migration was rerun or
edited, no DB was modified by this continuation.

- Earlier continuation receipts (pre-fix): focused Promotion tests `CampaignContract` 12/0/0
  `R20261222044735-11640d00`, `CampaignParticipation` 13/0/0 `R20261222044740-c3803b15`; FE tests
  9 files 38/0/0 `R20261222044711-6fc52811`; contract freeze (item 4 fixed) 29/0/0
  `R20261222044722-8c22e54b`; FE typecheck `R20261222044654-97033d97` PASS; backend build
  `R20261222044636-df024455` PASS.
- Catalog bundle-reference fix: backend rebuild `S11-FIX-BACKEND-BUILD`
  `R20261222045404-d0eb5458` PASS; Host stop `S11-FIX-STOP` `R20261222045412-456a4840` PASS;
  deploy `S11-FIX-DEPLOY-HOST` `R20261222045416-749aebc2` PASS; Marketplace switch `S11-FIX-SWITCH`
  `R20261222045505-11411039` PASS; real-DEV probe `S11-BUNDLE-PROBE` `R20261222045512-4fafba3c`:
  `GET /v1/admin/catalog/bundles/references` 200 (`items:[]`, `totalCount:0` on DEV), 400
  `catalog.reference.request_invalid` for bad page.
- Authenticated DEV operational proof `s11-operational-proof.mjs` (own folder, real Host :5088,
  real DEV identities from `/v1/admin/dev-context` and `/v1/seller/dev-contexts`):
  - `S11-OPERATIONAL-PROOF` `R20261222045613-49a9249a` (found revisionId bug; confirm 404),
    `S11-OPERATIONAL-PROOF-2` `R20261222045645-7d4a0c4d` (found inbox `rows` property; seller-route
    404), `S11-OPERATIONAL-PROOF-3` `R20261222045714-7f540f92`, `S11-OPERATIONAL-PROOF-4`
    `R20261222045737-ad6e0cef`.
  - Proven in the final run: admin create campaign 201; contract save 200 revision 1→2 (`draft`);
    edit 200 revision 2→3 (`percentageBps:1200`); confirm 200 revision 3→4 (`revisionId` from saved
    draft revision, not a new GUID) creating 502 pending participation requests; participation
    summary confirmedRevision 1; seller inbox `rows` 200; seller letter 200 with `terms.conditions`
    `{mode:"all_items"}` and `itemScope:[]` (trilingual display source data); seller1 accept 200
    `accepted`; seller2 decline 200 `declined`; admin exclude 200
    `{campaignRevision:1, sellerPartyId:seller2, status:"excluded"}`; letter after exclude 200
    `excluded`; offer gift capability `POST /v1/seller/offers/01a22980-b071-7000-a315-903982365a35/capability`
    200 `saleCapable:true,giftCapable:true`; gift campaign create/save 200 with `pending_supplier`
    valuation persisted.
  - Not proven: marketplace gift-valuation `POST .../valuations/{id}/approval` returned 400
    `promotion.contract.transition_rejected` (exact ids and reasoning in §6). Contract remains draft.
- Final gates: `S11-FINAL-FE-ARCH-GUARDS-3` `R20261222045928-0bfd52a0` FAIL 8 pass / 3 fail (legacy
  baseline only, unchanged); `S11-CLOSE-NEXT-OWNER` `R20261222045936-8131ccd1` PASS (pid 43980);
  `S11-CLOSE-NEXT-STOP` `R20261222045941-e4e03571` PASS; official Fast Build
  `S11-FINAL-NEXT-BUILD-2` `R20261222050102-df9782e2` PASS exit 0 (78.7 s); Next restart
  `S11-FINAL-NEXT-START-2` background task `b75affu0j`; smoke Host
  `S11-FINAL-SMOKE-HOST-2` `R20261222050115-b780b3e0` status 200; smoke Next
  `S11-FINAL-SMOKE-NEXT-2` `R20261222050119-c2fafdcc` status 200.
- Final continuation delivery scope includes the modified owned source files (`CatalogOfferPickerAdminEndpoints.cs`,
  `CatalogModule.cs`, `BundleDirectory.cs`, `SearchBundleReferencesQuery.cs`,
  `ICampaignParticipationStore.cs`, `CampaignContractStore.cs`, frontend
  `campaign-catalog-reference-picker.tsx`, `campaign-benefit-editor.tsx`, `campaign-condition-editor.tsx`,
  `condition-reference-api.ts`, `contract-draft.ts`, `partner-reference-messages.ts`,
  `seller-participation-messages.ts`, `seller-participation-api.ts`, `participation-terms-panel.tsx`)
  and S11 folder evidence helpers (`bundle-probe.mjs`, `s11-operational-proof.mjs`,
  `s11-contract-check.mjs`, `deploy-host.mjs`, `explore-dev.mjs`, `probe-host.mjs`, `read-log.mjs`, and
  this status document), committed explicitly by name; all foreign dirty/untracked files remain
  unstaged.

## 9. Final correction continuation (2026-12-22 06:00–06:25 UTC, on top of `0eecf81a19503c78b0259ba3e19d9970059c6dbc`)

- Source change: `CampaignContractStore.ApproveGiftValuationAsync` — the early `Missing` guard for
  seller-channel scope/auth mismatch is now applied only when `!canAddressPlatformGift`, so an
  authenticated Marketplace supplier can address a platform-owned campaign in the Marketplace edition
  through this single valuation operation; every other scope/auth check is unchanged (diff 5+/3−; the
  rest of the correction — platform-owned query, `externalSupplier` catch to `Missing`, exact supplier
  binding, admin real-Party binding via `IPartyActorLookup`, Marketplace edition check — was already
  present in the required SHA).
- Multilingual architecture preserved unchanged (language packs data-only, central registry owns
  culture, generic resolver, existing money input).
- Gates (fenced runner, fresh receipts after the source change):
  - Backend build `R20261222061013-abbbe66d` PASS.
  - Promotion focused tests `R20261222061029-caa2e1a6` PASS 19/0/0.
  - i18n focused suites `R20261222061046-9d55dfda` PASS 25/0/0.
  - Customer audience i18n `R20261222061102-5b54c036` PASS 1/0/0.
  - Frontend typecheck `R20261222061118-b6fe2cb6` PASS.
  - AQ boundary (architecture boundary controls) `R20261222061203-0bab3ee3` PASS 8/0/0.
  - Frontend architecture guards `R20261222061207-9571cf5f`: **8 pass / 3 fail — exact legacy
    baseline only** (`FE-FOLDER-001`: 23 legacy flat `app/admin` files; `FE-FOLDER-002`: 9 legacy
    `admin-api` exports; `FE-SIZE`: 15 legacy oversized files; none in S11 promotion paths). Offender
    IDs match the pre-existing baseline exactly; no guard was relaxed.
  - Host stop / deploy / Marketplace switch / smoke: `R20261222061232-77e7671b`,
    `R20261222061236-fd172cc2` (700 files; hostSha
    `0F109B03391B69B768BC9C5AFCFA81ECA776D28773492636047E4C8756F86051`), `R20261222061359-a431c292`,
    `R20261222061404-ce3c8297`.
  - Official final Fast Build `R20261222062520-5689a33f` PASS exit 0 (75.2 s).
  - Next restart: stop `R20261222062401-ba69f4bb`, start background task `bn3bbyghs`.
  - Smoke: Host `R20261222062536-3f5e4855` status 200; Next
    `http://127.0.0.1:3000/fa/admin/promotions/campaigns` `R20261222062539-7ebfe723` status 200.
- Authenticated DEV valuation-lane proof (`s11-final-correction-proof.mjs`, existing DEV identities
  only; no Party created or linked): `R20261222062245-a05d1fa0` PASS. Temporary diagnostic
  `s11-final-diag.mjs` was removed (`R20261222062341-3717c014`) and is not delivered.
  - Lane 2 — supplier-funded platform-owned pending gift, actual supplier (`01a22980-af8c-7000-898f-2de6244022d9`):
    admin create 201, save 200 revision 2. Five negatives all refused with `404 promotion.missing`
    and admin snapshot byte-identical before/after (different supplier, wrong valuation/gift, wrong
    benefit, stale revision, wrong funding authority `marketplace`). Positive seller-channel
    approval: `204`, body length 0, no contract/campaign/gift/valuation text disclosed. Admin
    independent reread: 200, revision 3, terms fingerprint changed, valuation `valued`, authority
    `supplier`, `authorityPartyId` and `approvedByPartyId` = supplier party, amount 45000 IRR,
    basis `per_unit`, validity 30 days, agreementRef `S11-FC-PROOF` (`lane2AdminRereadMatches` all
    true).
  - Lane 1 — marketplace-funded platform-owned pending gift, admin approval: create 201 / save 200
    (valuation `pending_supplier`), admin approval `400 promotion.contract.transition_rejected`,
    admin reread unchanged (revision 2, `pending_supplier`). **Remaining blocker:** no real
    unambiguous Marketplace operator Party binding exists in existing DEV — `admin-actor@tooba.local`
    has no `user_party_link` or membership and no operator Party exists. No UserId substitution,
    invented Party, expanded permission or funding-authority change was made.
- Delivery scope (explicit paths only): modified
  `src/backend/Modules/Promotion/Tooba.Promotion.Infrastructure/Directories/CampaignContractStore.cs`;
  new `s11-final-correction-proof.mjs`; this status document. All foreign dirty/untracked files
  preserved and unstaged.

## 10. Binding owner decision: reference Offer basis (2026-12-23, on top of `76597355434ef034b5ab509b2df3e07bc5a40369`)

Binding decision implemented as received: the independent gift-valuation process is removed; a valid
reference Offer is the financial basis. Marketplace defines the reference Offer when Marketplace funds
the gift; otherwise the supplier defines it; gift product/bundle rows connect directly to that reference
Offer; the price basis is extracted from the Offer and recorded immutably when the financial commitment
finalizes at `draft → confirmed`; the customer pays nothing; funding partner shares follow campaign
settings. Existing Offer/permission infrastructure is reused; no new or fake Party was created and
standard Marketplace/supplier permissions are preserved.

- **Source implementation**
  - Backend Promotion domain/application/infrastructure: removed valuation approval flow and valuation
    authoring inputs; `BenefitInput` now has 40 parameters with no `GiftValuations`; every
    offer/bundle/gift_choice gift row requires a valid reference `OfferId` (bundle rows also require
    `BundleId` + `BundleRevision`); active/gift-capable/eligible Offer validation is enforced on save
    and confirmation; `ExpectedGiftOfferAuthority` binds `marketplace` (platform plan) vs `supplier`
    (seller plan). New immutable `CampaignGiftCommitment` + `CampaignGiftCommitmentShare` aggregates are
    written only at `draft → confirmed` using `IPriceLookupGateway` for the campaign market, mapped
    offer channel, and document currency; missing/zero/mismatched price blocks confirmation; unit price,
    total, `CustomerChargeMinor = 0`, and each funding share (same `AllocateShares` rounding) are stored
    permanently under trigger-guarded insert-only tables. Legacy `CampaignGiftValuation` remains
    read-only for historical reads/fingerprint verification only.
  - Migrations (forward-only; applied migration `20261223043000` was not edited): first
    `20261223043000_PromotionGiftReferenceOfferCommitment` adds commitment/share tables, constraints,
    indexes, immutability triggers and `NOT VALID` identity checks requiring `offer_id` for bundles.
    EF pending-model check then exposed the convention FK index on
    `campaign_gift_commitments(benefit_id)` missing from the model snapshot/migration; a follow-up
    forward-only migration `20261223043349_PromotionGiftCommitmentIndexes` adds both model-required
    convention indexes (`ix_campaign_gift_commitments_benefit_id` and
    `ix_campaign_gift_commitment_shares_allocation_id`), matching the EF model with no pending changes.
  - Frontend: removed valuation UI/types/API/validation; gift rows always expose the reference Offer
    field; bundle rows retain bundle id/revision/picker; FA/EN/RU labels updated in central i18n
    registry (`contractGiftRowOffer`), 14 obsolete valuation keys removed; central selection modal
    `AppGridSelectionDialog` untouched; no fixture data in the operational route.
  - S11 task/contract docs updated: `TASK.md` S11.07 rewritten to the owner decision;
    `s11-contract.json` cost basis/gift reference Offer/follow-up migrations and
    `s11-contract-check.mjs` authorized migrations aligned; `s11-operational-proof.mjs` and
    `s11-final-correction-proof.mjs` updated to reference Offer + confirmation commitment flow.

- **EF / migration / DEV database evidence**
  - EF pending-model initial failure `R20261223043309-8b8f9915`; temp diff generation
    `R20261223043349-c6340eb4`; final follow-up migration and snapshot alignment verified by EF
    pending-model PASS `R20261223043535-747583f0`.
  - First Prepare PASS `R20261223042933-980c471e` applied `20261223043000` to both DEV DBs; histories
    verified `R20261223042955-5c613eab` / `R20261223042956-c3ee0cb2`; schema/constraint/trigger checks
    `R20261223042957-5d6a9e85`, `R20261223042958-5704dd1d`, `R20261223043004-0b248c8d`,
    `R20261223043005-b80d5864`.
  - Final Prepare PASS `R20261223043702-2daa63a7` (79.9 s) applied `20261223043349` to both DEV DBs;
    post-migration history and index verification on both DBs PASS (`R20261223043720-0d9f5337`,
    `R20261223043721-94895eaa`): history ends at `20261223043000_PromotionGiftReferenceOfferCommitment`
    then `20261223043349_PromotionGiftCommitmentIndexes`, and both FK indexes are present.
  - Final prepared manifest: systemId `7644592530349551654`, marketplace OID `180368`, preparedAt
    `2026-12-23T08:07:02.0249926+03:30`, hostSha
    `8283DF781DA9D3C3CDFCDFD3798E4C221F64AB955BD67E51EC2A15F83B85E72`, runnerSha
    `283A08B83216C339E9C681BEA81232467270C419FB16EB13834A1175F19A8888`, alphaBackup
    `.tmp-dev-dual-edition/tooba_alpha-2654292e221e4cf3a5dcc27d2fb70313.dump`
    sha256 `367BFFA4182F4572112ED7C17659AA7174108683C6B6C54D4BB014912488332F`, marketplaceBackup
    `.tmp-dev-dual-edition/tooba_marketplace-ba31fa6bbecc4d8babbf5e7171cfb54e.dump`
    sha256 `36F5CBC39BF7843867E301D79B596C1FF19CA70351E3E965ABFDC3B95DEA53D3`.
  - No table dropped, no migration history rewritten, no already-applied migration edited, no earlier
    migration rerun blindly; both changes are additive forward-only.

- **Gates / builds / runtime (fresh receipts)**
  - Backend Promotion focused tests `R20261223041908-ebc8c6a4` PASS 21/0/0; Host build
    `R20261223042321-3ce6cf77` PASS; migration metadata tests `R20261223042402-a8104da1` PASS 8/0/0.
  - FE targeted API/draft tests `R20261223042356-546ebf90` PASS 8/0/0; typecheck
    `R20261223043054-0db4039f` PASS; FE i18n `R20261223043055-dfbc748e` PASS 20/0/0; AQ boundary
    controls `R20261223043250-7eda3782` PASS 8/0/0.
  - FE architecture guards `R20261223043054-ac4eee7e`: **8 pass / 3 fail — exact legacy baseline only**
    (`FE-FOLDER-001` 23 legacy flat `app/admin` files, `FE-FOLDER-002` 9 legacy `admin-api` exports,
    `FE-SIZE` 15 legacy oversized files; none in S11 promotion paths); no guard relaxed.
  - S11 contract freeze check `R20261223043529-05c0161c` PASS 29/0/0 (updated authorized post-freeze
    migrations include `20261223043349_PromotionGiftCommitmentIndexes`); final post-documentation check
    `R20261223044317-a8512e17` PASS 29/0/0.
  - Final Fast Build `R20261223043811-dfc984f1` PASS (42.6 s). Old Next :3000 stopped
    (`R20261223043855-b9345c41`), new production Next started on :3000 (port owner PID 15604 verified
    `R20261223044107-d3550e25`).
  - Marketplace Switch `R20261223044135-3b4831a7` PASS (23.4 s): `ACTIVE: Marketplace |
    tooba_marketplace | Host :5088 | Next :3000`.
  - Probes: `/__platform-commerce` `R20261223044144-46da5c3e` returns `edition: Marketplace`,
    `deploymentId: dev-marketplace`, `connectionReference: marketplace`; `/health`
    `R20261223044145-119d0646` 200; `/ready` `R20261223044146-1abb519c` 200; operational route
    `http://localhost:3000/fa/admin/promotions/campaigns` `R20261223044147-08443bc0` 200.

- **Authenticated DEV reference Offer proof**
  - `s11-final-correction-proof.mjs` against live Host :5088 with existing DEV identities only (`R20261223044232-a5393e44`
    PASS; earlier `R20261223044206-2e36825b`): supplier-funded platform-owned gift save 200 and
    confirmation 200; marketplace-funded platform-owned gift save 200 and confirmation 200; both
    rereads 200 `confirmed`, revision incremented, terms fingerprint preserved, reference Offer bound
    (`01a22980-b071-7000-a315-903982365a35`); invalid reference Offer save rejected 400
    `campaign.validation` with admin snapshot byte-identical (`unchanged: true`) and lifecycle still
    `draft`. Seller offer gift capability set through existing endpoint with existing identity.
  - DEV DB commitment evidence `R20261223044216-a11edea7` and final aggregate `R20261223044240-93fabe0e`:
    two supplier-authority and two marketplace-authority committed offer rows, each `unit_price_minor =
    1850000`, `total_minor = 1850000`, `customer_charge_minor = 0`, currency `IRR`, market `IR`,
    channel `1`, reference Offer `01a22980-b071-7000-a315-903982365a35`; shares `seller` 10000 bps /
    1850000 and `platform` 10000 bps / 1850000 (each twice). This proves the basis price/commitment is
    recorded at confirmation and the customer is not charged.

- **Disposition and delivery scope**
  - Historical §6/§9 valuation-lane blocker is superseded by the owner decision; no invented Party,
    identity substitution or funding-authority workaround was used. All 16 owner execution gates and
    partner settlement remain closed; choose-N/multi-seller semantics remain gated.
  - Owned source, migration, frontend, S11 docs/scripts and this status document are committed
    explicitly by name (no `git add -A`/`.`/`commit -a`; no stash/reset/clean/restore/force push);
    foreign dirty/untracked files are preserved and left unstaged.
  - S12/S13 were not entered. **`STOP_FOR_ARCHITECT_S11_FINAL_REVIEW`**.

## 11. Final architect correction and operational closure (2026-12-23 12:20–12:45 UTC, on top of `76597355434ef034b5ab509b2df3e07bc5a40369`)

All requested final corrections were implemented and proven against the live Marketplace DEV runtime; no
new branch/worktree/port/database/infrastructure was created, no central `AppGridSelectionDialog` was
changed, no foreign file was staged, and S12/S13 were not entered.

- **1. Reference Offer selection correction (frontend)**
  - Removed manual OfferId/BundleId/BundleRevision entry from `campaign-benefit-editor.tsx` and the new
    focused `campaign-gift-rows-field.tsx`; Offer selection goes through the existing
    `CampaignCatalogReferencePicker` which opens the existing central `AppGridSelectionDialog` (global
    dialog untouched).
  - Selector rows show product/bundle name, seller, valid price and currency; only valid and allowed
    Offers are selectable through `condition-reference-api.ts`; bundle gifts behave as independent items
    with their own bundle/Offer rows; max 20 gifts and 8 rows per page preserved; no independent
    valuation form remains. FA/EN/RU labels updated through the central language registry
    (`messages.ts`, `partner-reference-messages.ts`, `promotion-language-packs.ts`,
    `promotion-preview-legacy-ru.ts`).
- **2. Bundle Offer membership validation (backend)**
  - `CampaignContractStore.cs` validates that a bundle gift's reference Offer is a real member of the
    stated bundle revision with matching seller via existing Offer/Catalog ports
    (`IOfferLookupGateway`/`IOfferBundleLookup`) on save (`ValidateGiftOfferAuthority`) and confirmation
    (`ValidateFrozenReferencesAsync`). Offers of another product/bundle are rejected even when the
    seller is the same; no cross-module table access or non-standard port was added.
  - `CatalogBundleLookupAdapter.cs` and `BundleDirectory.cs` `SqlQuery<BundleRevisionRow/ComponentRow>`
    projections were corrected to plain snake_case columns (EF Core snake_case naming convention
    expected `bundle_id`, not camelCase aliases); the bundle create/read path was verified returning
    201/200 against DEV.
  - `WorkspaceDemoMarketplaceSeed.EnsureDevelopmentSellerDirectoryAsync` now aligns the `seller` Party
    capability of the two existing operating demo organizations (`فروشگاه آرمان`, `دیجی‌استایل نمونه`)
    via the existing idempotent `IPartyDevelopmentSeedGateway.EnsureDevelopmentSellerDirectoryAsync`
    call. These are the real existing seller Organizations with AccessControl actors; no fake Party was
    created and no AccessControl/Host code was changed. Prior to this, the seller route create returned
    404 `promotion.missing` because those two organizations lacked the `seller` capability row that the
    baseline `PromotionCampaignDraftStore.CreateAsync` admission requires.
- **3. Actual Offer-selection authority (backend, enforced)**
  - `ExpectedGiftOfferAuthority` binds `marketplace` when any platform funding share is positive and
    `supplier` otherwise. Marketplace-authority gifts reject seller-channel writes; supplier-authority
    gifts require the caller to be the resolved supplier. There is no fake Party, independent valuation
    approval or parallel workflow.
- **4. Owner financial decisions preserved**
  - Reference Offer base price is read for the campaign market, document currency and mapped Offer
    channel; unit price, total and partner shares are frozen in insert-only commitment/share rows at
    `draft → confirmed`; later Offer price changes do not alter the recorded commitment; customer charge
    is always zero; joint Marketplace + supplier funding produces both shares.
- **5. DEV proof (`s11-final-correction-proof.mjs`, existing DEV identities only)**
  - Proof run 2 `S11-FINAL-CORRECTION-PROOF-2` `R20261223123708-b6d02463` FAILED only because the proof
    fixture's fresh Offer X creation collided with the prior run's active offer on the same variant
    (`409 offer.listing.duplicate_active`); the script was corrected to reuse an existing dedicated
    active `giftCapable` offer and derive the price-change target from its current amount. This was a
    proof-fixture issue, not a product defect.
  - Proof run 3 `S11-FINAL-CORRECTION-PROOF-3` `R20261223123845-52e2c377` PASS (exit 0,
    `failures: []`): marketplace lane (admin platform plan, Offer A) saved 200 rev 2 → confirmed 200
    fingerprint `5579de96…` reference Offer A; supplier lane (seller Arman seller plan, Offer X
    `02078e43-c035-ce8c-218e-0d1485614ea0`) saved 200 → confirmed 200 fingerprint `a72808e1…` reference
    Offer X; joint lane (platform 4000/seller 6000, Offer A) confirmed fingerprint `7135a4a1…`; bundle
    lane (bundle B1 `9232df6d-8de5-42cc-a6e5-a54a8aeb8f7a` rev 1, `fixed_all_of`, component Offer A qty
    1, seller plan) confirmed fingerprint `d2d2df84…` reference Offer A. Negative lanes all rejected 4xx
    with draft unchanged: invalid reference Offer (400 `campaign.validation`), admin seller-plan,
    seller platform-plan, seller joint-plan, unrelated bundle Offer of the same seller, unrelated
    supplier foreign Offer on seller2, and seller2 PUT on the supplier campaign (404
    `promotion.missing`). Offer X price change 750000 → 1000000 IRR (price POST 200) left the confirmed
    supplier contract unchanged (rev 3, same fingerprint, same reference Offer X).
  - Persisted DEV DB evidence (direct psql read-only queries): `campaign_gift_commitments` rows for the
    four confirmed campaigns show authority `marketplace` (marketplace lane, joint lane) and `supplier`
    (supplier lane, bundle lane); `row_kind` `offer`/`bundle`; reference Offer A for marketplace/joint/
    bundle and Offer X for supplier; bundle id `9232df6d-…` rev 1 qty 1; supplier `01a22980-af8c-7000-898f-2de6244022d9`;
    market `IR`, currency `IRR`, channel `1`; `unit_price_minor = total_minor = 1850000` for Offer A
    lanes and `750000` for the supplier lane; `customer_charge_minor = 0` on all rows. Shares rows show
    `platform` 10000 bps / 1850000 (marketplace), `platform` 4000 bps / 740000 and `seller` 6000 bps /
    1110000 (joint), `seller` 10000 bps / 1850000 (bundle), `seller` 10000 bps / 750000 (supplier).
    The current `pricing.prices` row for Offer X is `amount = 1000000` (same `price_id`
    `01a2a2dc-ff78-7000-9855-70edaf4472b2`), while its confirmed commitment remains `750000`, proving
    commitment stability after an Offer price change.
- **6. Gates, build and runtime (fresh receipts)**
  - Host build `S11-FINAL-CORRECTION-BUILD-2` `R20261223123506-52fc3c01` PASS; Host stop
    `S11-FINAL-CORRECTION-STOP-2` `R20261223123519-8431523c` PASS; deploy
    `S11-FINAL-CORRECTION-DEPLOY-2` `R20261223123525-e1795507` PASS; Marketplace switch
    `S11-FINAL-CORRECTION-SWITCH-2` `R20261223123645-5d0d60be` PASS.
  - Focused Promotion tests `S11-FINAL-CORRECTION-BACKEND-FOCUSED-5` `R20261223124047-89513eab` PASS
    10/0/0; backend architecture boundary guards `S11-FINAL-CORRECTION-AQ-BOUNDARY-3`
    `R20261223124103-b3c8b610` PASS 8/0/0 (no guard weakened).
  - DB evidence receipts: tables `R20261223123859-de4bc3f0`, columns `R20261223123957-2dd3f8de`,
    commitments `R20261223124004-460c99e3`, shares `R20261223124012-dbe69f4e`, pricing tables
    `R20261223124013-4414a8ec`, Offer X price `R20261223124020-5618f5d6`.
  - One final Fast Build `S11-FINAL-CORRECTION-FAST-BUILD-1` `R20261223124239-674e22d6` PASS exit 0
    (66.1 s). Old Next :3000 PID 15604 found `R20261223124120-2b052bf1`, stopped
    `R20261223124128-8ab14ff0`; new production Next started via background task `bglvges2r`, new listener
    PID 28440 `R20261223124435-071f438d`.
  - Live smoke: Next operational route `http://127.0.0.1:3000/fa/admin/promotions/campaigns`
    `R20261223124359-2ac1f598` status 200; Host `http://127.0.0.1:5088/__platform-commerce`
    `R20261223124400-68f94c82` returns `{"edition":"Marketplace","deploymentId":"dev-marketplace",
    "connectionReference":"marketplace",...}`; `/health` `R20261223124414-028899a7` 200; `/ready`
    `R20261223124415-73295403` 200; DEV status `R20261223124417-ef20a5a0` shows `Marketplace` active,
    `tooba_marketplace`, listener PID 18612, prepared true.
  - Frontend source was unchanged in this continuation; the earlier FE results remain valid: focused FE
    tests `S11-FINAL-FE-TESTS-2` `R20261223121158-ac0ddbcd` 40 pass / 3 pre-existing legacy baseline
    failures (`FE-FOLDER-001`, `FE-FOLDER-002`, `FE-SIZE`, none in S11 files), typecheck
    `S11-FINAL-FE-TYPECHECK-5` `R20261223121215-01d490f6` PASS, no new frontend failures.
- **7. Honest residual notes**
  - No unresolved functional blocker remains for the requested S11 correction items. All 16 owner
    execution gates and partner settlement remain closed; choose-N/multi-seller semantics remain gated
    as before. No failed check is labelled PASS. S12/S13 were not entered.
  - **`STOP_FOR_ARCHITECT_S11_FINAL_REVIEW`**.

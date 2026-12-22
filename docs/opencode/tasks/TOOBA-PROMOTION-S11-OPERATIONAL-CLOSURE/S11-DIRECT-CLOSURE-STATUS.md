# S11 operational closure — last-handoff continuation evidence record (required SHA `335bd523e`)

Status: **`BLOCKED_WITH_EVIDENCE`** — the three requested source workstreams (seller participation
consent/exclusion, gift/bundle valuation authority, approved authoring forms to real APIs) were
implemented and validated at source/gate/build/DEV-migration level, but a few architect-acceptance
proofs remain genuinely open (listed in §6). S11 is NOT architect-accepted; S12/S13 were NOT entered.

Branch: `opencode/iso-agents-002`. Required HEAD: `335bd523e99371b714c28e77d99568a858b4f53d`
(preserved; this continuation starts on that commit and adds one delivery commit on top). Date:
2026-12-22 UTC.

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
  - `S11-FINAL-CONTRACT-FREEZE` `R20261222041334-2b384985`: 28 pass / 1 fail. Existing script asserts
    migration `20261221010000` must be later than every migration on disk; the authorized additive
    forward migration `20261222030000_PromotionParticipationExclusion` makes that assertion stale. Script
    was not edited or relaxed.
  - `S11-FINAL-FE-ARCH-GUARDS-2` `R20261222041515-fd2dc610`: 8 pass / 3 fail, exact pre-existing legacy
    baseline only (`FE-FOLDER-001`: 23 legacy flat `app/admin` files; `FE-FOLDER-002`: 9 legacy
    `admin-api` exports; `FE-SIZE`: 15 legacy oversized files, none in S11 promotion paths). No guard
    was relaxed.
- **Blocked / not completed:**
  - Real-DEV authenticated behavioral replay (signed-in save/confirm/edit-resave from server-returned IDs,
    seller accept/exclude, valuation approve) was not executed; only build/switch/HTTP smoke and focused
    unit/store tests ran.
  - Owned Catalog admin bundle-fact read API is absent (only seller bundle revision endpoints exist), so
    bundle references in the benefit editor still use raw `bundleId`/`bundleRevision` inputs and the
    "raw server facts through owning APIs" proof for bundles remains open.
  - Tier caps and offer picker reuse in benefit rows are not exposed in editor UI (validation preserves
    server caps); dedicated unit tests for `campaign-condition-api.ts` were not added.
  - Graphify update after source edits was refused by the PreToolUse hook (`mutating_command_on_owner_path`)
    and was not bypassed.
  - All 16 owner execution gates and partner settlement remain closed; choose-N/multi-seller semantics
    remain gated.

Because of the above, the honest final status is **`BLOCKED_WITH_EVIDENCE`**, not
`STOP_FOR_ARCHITECT_S11_FINAL_REVIEW`. No S12/S13 work was performed.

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

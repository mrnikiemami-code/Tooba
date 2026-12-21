# S11 direct closure — delivery evidence record

Status: **`STOP_FOR_ARCHITECT_S11_REVIEW`** (direct integrated delivery; S11 is NOT architect-accepted and
`S11_COMPLETED_READY_FOR_S12_S13` is NOT claimed).
Branch: `opencode/iso-agents-002`. Delivery parent HEAD: `a6c4401eda344582f8fdb6a654b5f3e9bf986480`
(local == origin before this commit). Issuance baseline `0075730699cc95409623dfc2bbad8933183a4c74`;
newer commits (`9c9cd1b4d`, `d2ce77db0`, `4fae0e45e`, `f6eac2fc3`, `a6c4401ed`) preserved untouched.
Date: 2026-12-21. Work executed under the owner grant (`.tooba-orch/owner-grant.json`, 9 resources,
`expiresAt 2026-12-21T13:51:44.951Z`), direct workflow per `DIRECT-CLOSURE.md` (not Paperclip). No hook
was loosened or bypassed, no lease repurposed, no registry/receipt edited, no orchestration/provider/model
setting changed.

## 1. S11.01–S11.12 matrix (implemented paths and status)

| ID | Scope | Implemented paths (owned modules) | Status |
| --- | --- | --- | --- |
| S11.01 | Campaign contract draft persistence / reload / edit | Backend: `Tooba.Promotion.Domain/ValueObjects/CampaignContractInputs.cs`, `Policies/CampaignContractRules.cs`, `Policies/CampaignContractFingerprint.cs`, `Aggregates/CampaignContractRevision.cs`, `Application/Promotions/{Commands/CampaignContractCommands.cs,Queries/GetCampaignContractQuery.cs,Ports/ICampaignContractStore.cs}`, `Validation/CampaignContractRequestValidators.cs`, `Infrastructure/Directories/CampaignContractStore.cs`, `Endpoints/Authoring/CampaignContractEndpoints.cs` (GET/PUT `/contract`). Frontend: `features/admin-promotions/api/{campaign-contract-api.ts,contract-draft.ts}`, `components/{campaign-contract-editor.tsx,campaign-contract-workspace.tsx,campaign-contract-admin-screen.tsx}`, `app/admin/promotions/campaigns/page.tsx`. | Implemented, backend tests 12/0/0, FE typecheck/build PASS. Round-trip save→reload→edit via real contract endpoints. |
| S11.02 | Revision / lifecycle / publish validation | `CampaignContractStore` (optimistic revision conflict, supersession on non-draft latest, lifecycle transitions), `CampaignContractRules` (publish/activation blockers; largest-remainder shares; tier bounds), `CampaignContractEndpoints` POST `/contract/transitions` on platform/admin-seller/seller routes. Tests: `CampaignContractRulesTests.cs` (8), `CampaignContractStoreTests.cs` (4). | Implemented and tested. All owner gates stay closed; unsupported execution modes fail closed. |
| S11.03 | Party partner registry (identity/code/name/status/history) | `Tooba.Party.Domain/Aggregates/{BusinessParty.cs,PartyCapability.cs}` (stable `PTR-…` code, soft-revoke `DeactivatedAt` history), `Infrastructure/Admin/PartnerRegistryStore.cs` (name-or-code search, history preserved), `Infrastructure/Persistence/{PartyDbContext.cs,Migrations/PartyDbContextModelSnapshot.cs,Migrations/20261221123000_PartnerRegistryCodeHistory.cs}`, `Contracts/Ports/PartnerRegistryContracts.cs` (`Code`), `Application/Admin/Partners/Queries/SearchAdminPartnersQuery.cs`, `Endpoints/Admin/Partners/PartyAdminPartnersEndpoints.cs`, `PartyEndpointModule.cs`. Promotion consumes `ICommercialPartnerRegistry` only (Party-authoritative facts). | Implemented; Party owns the registry. No dedicated new Party unit tests (see §6). |
| S11.04 | Central partner combobox (server search, 20 initial + scroll) | `features/admin-promotions/api/partner-reference-api.ts` (`PARTNER_REFERENCE_PAGE_SIZE = 20`, paged search), `components/partner-search-select.tsx` (server-search paged combobox, scroll load-more, no raw IDs), `lib/i18n/partner-reference-messages.ts` (FA/EN/RU), `api/partner-reference-api.test.ts`. | Implemented, FE API tests PASS, i18n gate PASS. |
| S11.05 | Same Offer identity sale/gift capability; gift-only | `Tooba.Offer.Domain/Aggregates/SellerOffer.cs` (`SaleCapable`, `GiftCapable`, `SetGiftCapability`), `Errors/OfferErrorCodes.cs` (`StatusUnsupported`), `Application/Offers/Commands/CreateOffer/{CreateOfferCommand.cs,CreationIntentFingerprint.cs}` (`GiftOnly`), `Contracts/Dtos/SellerOfferPanelDtos.cs`, `Endpoints/{Admin/OfferAdminEndpoints.cs,Seller/OfferSellerEndpoints.cs}`, `Infrastructure/Persistence/Configurations/SellerOfferConfiguration.cs`, `Migrations/20261221124500_AddOfferGiftCapability.cs`. No duplicate product/offer/stock/price ownership. | Implemented; Offer owns the capability; gift-only keeps `SaleCapable=false` and needs no sale price. |
| S11.06 | Authorized gift offers / supplier / inventory facts | `Tooba.Offer.Infrastructure/Adapters/OfferGiftEligibilityLookup.cs` implementing `IOfferGiftEligibilityLookup`, DI in `OfferModule.cs`; Promotion `CampaignContractStore` resolves gift facts exclusively through the provider port (fail-closed when not resolvable). Inventory remains the stock-fact owner; no stock ownership added to Offer/Promotion. | Implemented and wired; SQL path not exercised end-to-end (see §6). |
| S11.07 | Gift valuation authority and authorized value | `CampaignContractRules` (marketplace-vs-supplier valuation authority, authorized value rounding `AwayFromZero`, per-benefit/tier scoping in `CampaignContractFingerprint`), covered by `CampaignContractRulesTests`/`CampaignContractStoreTests`. | Rules implemented and tested; execution remains gated by `GATE-GIFT-SUPPLY-VALUATION-CONTRACT`. |
| S11.08 | Catalog-owned versioned bundle composition; `IOfferBundleLookup` | `Catalog.Application/Bundles/{Commands/CreateBundleRevisionCommand.cs,Commands/CreateBundleRevisionHandler.cs,Models/BundleCompositionModels.cs,Ports/IBundleDirectory.cs,Queries/GetBundleRevisionHandler.cs,Queries/GetBundleRevisionQuery.cs}`, `Catalog.Infrastructure/Directories/BundleDirectory.cs`, `Adapters/CatalogBundleLookupAdapter.cs` (implements Offer.Contracts `IOfferBundleLookup`), `Migrations/20261221130000_AddCatalogBundleComposition.cs`, `Catalog.Infrastructure/CatalogModule.cs` DI, `Catalog.Endpoints/Admin/Bundles/CatalogBundleAdminEndpoints.cs`, `CatalogEndpointModule.cs`; Promotion consumes `IOfferBundleLookup` only. | Implemented; Catalog owns composition/versioning. Execution gated by `GATE-CHOOSE-N` / `GATE-BUNDLE-CATALOG-CONTRACT`. |
| S11.09 | Funding policy, multi-party shares, overrides | Backend `Aggregates/CampaignFundingAuthoring.cs` + `CampaignContractRules` (platform/seller/partner/shared allocations, largest-remainder, funder limits); FE `contract-draft.ts` (`defaultContractAllocations`, plan modes, funder kinds), editor funding + limits sections using partner combobox. | Implemented; backend tested, FE typecheck/i18n PASS. |
| S11.10 | Seller participation, consent/exclusion | Prior accepted participation model preserved (`PromotionCampaignParticipation` migration/data untouched); contract `participationDeadline` persisted and edited; contract rules carry participation lifecycle blockers (`GATE-PARTICIPATION-LIFECYCLE-EDGES` stays closed). | Implemented in contract layer; prior accepted participation behavior preserved. |
| S11.11 | Conditions / benefits / limits / item / customer scope | Backend `CampaignBenefitAuthoring.cs`, `CampaignLimitsAuthoring.cs`; material scope read from existing S01–S10 selection tables and folded into `CampaignContractFingerprint`; FE editor authors single `percentage_off` / `fixed_amount_off` benefits (add/remove) plus full limits and funder limits; richer tier/gift/bundle rows from a loaded snapshot are preserved verbatim and validated by backend `CampaignContractRules` (not re-authored by the basic editor). | Implemented; basic editor coverage documented honestly, backend rules/tests authoritative for rich authoring. |
| S11.12 | Remove fixtures from operational paths | Operational route `/fa/admin/promotions/campaigns` renders `CampaignContractAdminScreen` using only real contract/partner endpoints; `benefit-offer-selection-adapter.ts` no longer imports the isolated design preview (`OwnerRef` type decoupled); design preview `/fa/admin/promotions/design-preview` remains isolated (preview only, proves no persistence) and `preview-simulator.tsx` received a 4-line type-only fix. No design change. | Implemented; operational path separated from fixtures. |

## 2. Migration history / DEV database evidence (redacted credentials)

Only the two confirmed DEV databases were touched (`tooba_alpha`, `tooba_marketplace`). No production
apply, no table drop, no migration history rewrite, no migration regeneration.

- Table naming discovered: `*. __ef_migrations_history` (snake_case), receipt `R20261221124907-c7d928b8`.
- Pre-migration history (`max(migration_id)` per module, identical on both DEV DBs), receipt
  `R20261221124914-922a939a`: promotion `20261220001752_PromotionCampaignParticipation`, party
  `20260827215300_OrganizationProfileFields`, catalog `20261103120000_AddProductPhysicalSpecification`,
  offer `20261129160000_ActivateGuardedReferenceAdmission`.
- Host stopped: `switch-edition.ps1 -Action Stop` PASS, receipt `R20261221124924-1ae0a291`.
- Prepare (build Host+MigrationRunner, back up both DBs, apply pending migrations on both DEV DBs):
  `switch-edition.ps1 -Action Prepare` PASS 86 s, receipt `R20261221125053-5aadc8f1`.
  - Backups: `tooba_alpha-cec03af9fe1e416487849b8393f2f33f.dump` sha256 `B06E7522…CDE754A`;
    `tooba_marketplace-3c8a86fafd4f43bbbedc89658d53512c.dump` sha256 `C530C63E…B1D83DF98B`.
  - Host sha256 `B1BE0D03…5F16977414`, MigrationRunner sha256 `F4398AB5…303D7FF016`, marketplace OID `180368`.
  - Post-prepare all modules reported `pendingMigrations: []`.
- Applied migrations (new max per module, verified identically on both DEV DBs): receipt
  `R20261221125113-e40637ef` (`tooba_alpha`) and `R20261221125114-31a4a954` (`tooba_marketplace`):
  - `catalog:20261221130000_AddCatalogBundleComposition`
  - `offer:20261221124500_AddOfferGiftCapability`
  - `party:20261221123000_PartnerRegistryCodeHistory`
  - `promotion:20261221003937_PromotionS11ContractFreeze`

Note (environment recovery, no data touched): Docker Desktop had stale AF_UNIX reparse-point sockets from an
unclean shutdown that could not be deleted via Win32 APIs; the containing directories were renamed aside
(`AppData\Local\Docker\run.stale-20261221`, `run.stale-20261221b`, `docker-secrets-engine.stale-20261221`)
and recreated empty, then Docker Desktop relaunched. `postgres-db` and `rabbitmq` came up cleanly.

## 3. Gates, build, typecheck (exact receipts)

| Gate | Receipt | Result |
| --- | --- | --- |
| S11-AQ-ARCH — Host `ArchitectureBoundaryTests` (8 AQ controls) | `R20261221125943-4df537b8` | PASS 8/0/0 |
| S11-PROMOTION-TESTS — `CampaignContract*` (12) + `PromotionArchitectureGuardTests` (3), fresh on final tree | `R20261221130053-29b801db` | PASS 15/0/0 |
| S11-CONTRACT-FREEZE-CHECK — `s11-contract-check.mjs` | `R20261221130100-06c9a35a` | PASS 29/0/0 |
| S11-FE-BUILD — `npm --prefix src/frontend run build` (prebuild `test:promotion-i18n` 14/0/0) | `R20261221125358-c1e7d4a7` | PASS exit 0 (111 s) |
| Final integrated Fast Build — `switch-edition.ps1 -Action Switch -Edition Marketplace -NoBrowser` (Host :5088 + Next :3000, existing ports) | `R20261221125658-a8d1e54b` | PASS 43.7 s → `ACTIVE: Marketplace \| tooba_marketplace \| Host :5088 \| Next :3000` |
| S11-FE-TYPECHECK — `tsc --noEmit -p src/frontend/tsconfig.json` (3 previous errors fixed) | `R20261221123821-d2564e16` | PASS exit 0 (229 files) |
| S11-FE-API-TESTS — `campaign-contract-api` + `contract-draft` + `partner-reference-api` node:test | `R20261221123847-6275ab57` | PASS 7/0/0 |
| S11-FE-I18N-TESTS — `test:promotion-i18n` + partner reference messages | `R20261221123851-9f1faa2b` | PASS 14/0/0 |
| S11-FE-ARCH-GUARDS — `npm run test:architecture` (baseline compare) | `R20261221123855-d08ee5da` | PASS with 3 pre-existing baseline violations: FE-FOLDER-001 (legacy `app/admin/admin-*`, 23 files), FE-FOLDER-002 (9 legacy `admin-api` exports), FE-SIZE (15 legacy oversized files). None of the new S11 files appear in any violation list; no guard rule relaxed. |
| Live probes (non-browser) — Host `/health`, `/ready`, `/__platform-commerce`; Next `/fa/admin/promotions/campaigns`, `/fa/admin/promotions/design-preview` | `R20261221130125-d1600c63`, `R20261221130130-12cb4388`, `R20261221130134-fc6ea4a4`, `R20261221130137-3ab490c0`, `R20261221130141-7f42d03d` | health 200, ready 200, provenance `{"edition":"Marketplace","deploymentId":"dev-marketplace","connectionReference":"marketplace"}`, campaigns 200, design-preview 200 |

Functional results: contract draft save→reload→edit roundtrip and lifecycle transition rules pass the 12
focused Promotion tests; architecture boundaries hold (AQ 8/8); FE production build succeeds and Next serves
the operational campaigns route and the marketing/design preview route. Actual operational authoring URL:
`http://localhost:3000/fa/admin/promotions/campaigns`; `http://localhost:3000/fa/admin/promotions/design-preview`
is the isolated preview only and does NOT prove persistence.

## 4. Remaining explicitly gated capabilities (not counted as PASS)

Owner gates stay closed (encoded in `CampaignContractRules` / `s11-contract-check.mjs`): `GATE-CHOOSE-N`,
`GATE-MARGINAL-TIER`, `GATE-COUPON-CODE-POLICY`, `GATE-COUPON-ORDERING-EXCLUSIVITY`, `GATE-COMPOSITION-CONFLICT`,
`GATE-SETPRICE-UNCONVENTIONAL-THRESHOLD`, `GATE-GIFT-SUPPLY-VALUATION-CONTRACT`, `GATE-CREDIT-REDEMPTION-RELEASE`,
`GATE-LOYALTY-PROGRAM-FUNDING`, `GATE-SHIPPING-QUOTE-SCOPE`, `GATE-BUNDLE-CATALOG-CONTRACT`,
`GATE-BUDGET-FUNDING-RESIDUAL-REFUND`, `GATE-TAX-ORDERING`, `GATE-REFUND-ALLOCATION`,
`GATE-PARTICIPATION-LIFECYCLE-EDGES`, `GATE-PARTNER-MASTER-REGISTRY`. Partner settlement remains fail-closed
(`PartnerFundingScopeGate` always denies settlement support). Product publication/economics gates unchanged.

## 5. Git integrity

- Parent HEAD == origin when this record was written: `a6c4401eda344582f8fdb6a654b5f3e9bf986480`.
- This delivery stages only the exact S11 paths: `src/backend/Modules/{Party,Offer,Catalog}` (tracked edits
  plus new Bundle/Partner adapter, directory, endpoint and migration files), `src/frontend/features/admin-promotions`
  (edited + new contract editor/API/i18n components), `src/frontend/app/admin/promotions` (`campaigns/page.tsx`
  and the type-only `preview-simulator.tsx` fix), `src/frontend/lib/i18n/partner-reference-messages.ts`, and
  this file. Validation was via fenced `integrate --dry-run` then `integrate --push` (fast-forward only).
- Foreign tracked modifications left untouched/unstaged: the 12 pre-existing modified evidence files under
  `docs/opencode/tasks/TOOBA-S08-A`, `TOOBA-S11-A*`; `docs/ai/AGENT-SKILLS.md`;
  `scripts/orchestration/tooba-orch.mjs`; `scripts/orchestration/tooba-orch.six-worker.config.json`.
- Foreign untracked files left untouched/unstaged: `.claude/settings.local.json.bak-denyrule`;
  `.cursor/skills/tooba-architecture-gates/`; `docs/opencode/tasks/TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-PREVIEW/*`;
  `docs/opencode/tasks/TOOBA-PROMOTION-UX-REVIEW-PREVIEW/*`; task-folder notes/SQL (`S11-A1-CAMPAIGN-PERSISTENCE.md`,
  `S11-B1-PARTNER-CONTRACTS.md`, `S11-CONTRACT-FREEZE.md`, `20261221010000_PromotionS11ContractFreeze.sql`,
  `s11-contract-check.mjs`, `s11-contract.json`); `docs/opencode/tasks/TOOBA-S08-A/.../exclude-content-acceptance.json`;
  `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/...` screenshots/dev-backups/runtime; `scripts/orchestration/`
  new mjs/json files (`tooba-budget.mjs`, `tooba-context.mjs`, `tooba-context.s12.json`, `tooba-cost-audit.mjs`,
  `tooba-graph-brief.mjs`, `tooba-orch.context.test.mjs`, `tooba-skills.mjs`).
- No stash, destructive clean, reset, checkout/restore of the tree, add-all, or line-ending normalization.
- Two expired active leases pre-dating this slice (`L00033`, `L00034`, workers A/B on task-doc notes) were
  left untouched and not repurposed; this slice acquired its own scoped lease for `res:git-index` plus the
  exact S11 path resources.
- Elapsed: this continuation window ran ~2026-12-21T12:44Z–13:07Z plus earlier S11 implementation windows
  under the same grant; total task elapsed across windows is not claimed as exact.
- Delivery commit and remote SHA: the commit that introduces this record (parent `a6c4401ed…`) was pushed
  fast-forward to `origin/opencode/iso-agents-002` and local HEAD verified equal to the remote SHA in the
  owner report.

## 6. Explicitly failed / not-run gates and caveats

- No new dedicated unit/integration tests were written for the Party partner-registry adapter/search, Offer
  gift-capability/lookup, or Catalog bundle directory/adapter/endpoints; behavioral proof for those ports is
  indirect (Promotion `CampaignContractStoreTests` use the real Promotion EF model with provider ports, Host
  build + DI composition verified by the passing Fast Build/Switch Assert-Ready, and DEV migrations applied).
  This is reported as not-run coverage, not as PASS.
- Browser / UI design verification was NOT run (owner-deferred; no browser design suite). The operational
  editor's golden path was not exercised in a browser this session; only compile/typecheck/build and HTTP 200
  route probes were run.
- The prior full-suite baseline (99 failed / 1368 passed from earlier accepted work) was NOT re-run this window
  and is not used as acceptance; only the focused gates above were executed.
- Catalog bundle SQL, Party code-search SQL and Offer gift lookup SQL were not exercised by an end-to-end
  HTTP authoring walkthrough against the live MySQL/Postgres data beyond migration apply + Host startup.

**Stop marker: `STOP_FOR_ARCHITECT_S11_REVIEW`** — awaiting independent architect audit. No S12/S13 work, no
Paperclip configuration change.

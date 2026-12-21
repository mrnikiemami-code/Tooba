# S11 direct closure — delivery evidence record (continuation on required SHA `e5bdd7cdc`)

Status: **`STOP_FOR_ARCHITECT_S11_FINAL_REVIEW`** (direct integrated delivery; S11 is NOT architect-accepted
and `S11_COMPLETED_READY_FOR_S12_S13` is NOT claimed).
Branch: `opencode/iso-agents-002`. Required architect SHA: `e5bdd7cdc025be32514411fa1355dd1b8336e1cc`;
delivery parent HEAD: `dc20d1d12f6e3629d082fd12efc980c4a17194b5` (merge of local `ca4972e41` with
`e5bdd7cdc`, local == origin before this commit). Prior delivery record below is superseded by this
continuation record. Date: 2026-12-21/22 UTC. Work executed directly under the renewed owner grant
(`.tooba-orch/owner-grant.json`, expires `2026-12-22T01:27:11.118Z`; token not reproduced here). No hook was
loosened or bypassed, no lease repurposed, no registry/receipt edited, no Paperclip/`.claude/settings*`/
`scripts/orchestration/**`/`.tooba-orch` state changed.

## 1. ARCHITECT-REVIEW findings R01–R10 — honest disposition

| ID | Severity | Disposition | What was done / what remains |
| --- | --- | --- | --- |
| R01 | critical | **NOT CLOSED** | Server-owned child-ID clone/remap on re-save of a loaded confirmed/published draft, immutable history preservation and stale-conflict proof were NOT implemented in this continuation. Remains an open architect finding. |
| R02 | critical | **NOT CLOSED** | Canonical consent/scope binding recomputed on transitions and full seller population/deadline/opt-out/consent lifecycle integration were NOT implemented. No silent activation was introduced; lifecycle edges stay gated. |
| R03 | critical | **NOT CLOSED** | Server-owned valuation approval authority flow (approver/time/value authority tied to gift/bundle supplier & funding) was NOT implemented. `RequireUnapprovedGiftValuations` continues to fail closed on unapproved client-supplied valued facts. |
| R04 | high | **PARTIAL** | Added `SetOfferCapability` command/validator/handler and seller endpoint wiring (`Tooba.Offer.Application/Offers/Commands/SetOfferCapability/`, `SellerOfferPanelDtos.cs`, `OfferHistorySummaries.cs`, `OfferSellerEndpoints.cs`), plus new capability handler test; Offer full suite PASS 152/0/0. Remaining: complete tracing of every downstream sale-only consumer for gift-only exclusion, and live-DB dual-capable update preserving Offer identity proof. |
| R05 | high | **PARTIAL / DOCUMENTED FAIL** | Offer snapshot now carries `SaleCapable`/`GiftCapable` (prior slice), but `dotnet ef migrations has-pending-model-changes` still FAILS for Offer (pre-existing drift: `offers.shipping_selection_mode`, `offers.xmin` rowversion, `offer_shipping_methods`) and Catalog (pre-existing drift: template/store tables and product columns), while Party and Promotion PASS. Catalog bundle composition remains raw-SQL outside the EF snapshot (`20261221130000_AddCatalogBundleComposition`). No migration was generated or rewritten to hide this drift. |
| R06 | high | **CLOSED (source + DEV apply)** | `Tooba.Party.Domain/Aggregates/PartyCapabilityHistory.cs` (append-only history entity), `PartyDbContext.cs` + model snapshot, migration `20261222000000_PartnerCodeUniquenessAndHistory` (full 32-hex PTR code suffix, partial unique index on active capability code, `party.partner_capability_history` with immutability trigger), and `PartnerRegistryStore.cs` reactivation/revocation history writes. Applied to both DEV DBs (see §2). No Party test project exists under `src/backend/Modules/Party` (see §5). |
| R07 | high | **PARTIAL** | Replaced the admin-trusted bundle route with seller-owned `CatalogBundleSellerEndpoints` on `/v1/seller/catalog/bundles/{bundleId}/revisions` (POST) and `/{bundleRevision}` (GET), where the authenticated seller Party is the only authority and any foreign submitted seller identity (top-level or component) is refused; old `Admin/Bundles/CatalogBundleAdminEndpoints.cs` deleted; `CatalogEndpointModule.cs` updated. Live route probes: new route 401 unauthenticated (mounted), old admin route 404 (removed). Remaining: live Offer eligibility/supplier verification in `CatalogBundleLookupAdapter`/Promotion store, inventory quantity for awarded bundle count, sale/gift-specific composition policy, real-provider concurrency/stock proofs; choose-N and multi-seller stay gated. |
| R08 | high | **PARTIAL** | `campaign-contract-editor.tsx` now renders localized gate-blocker labels instead of raw wire tokens. Remaining: connecting the approved S01–S10 forms/components to real APIs beyond the basic `percentage_off` / `fixed_amount_off` rows (no redesign, no central modal edits, no preview fixtures in operational path). |
| R09 | high | **PARTIAL** | `lib/i18n/partner-reference-messages.ts` adds FA/EN/RU localized labels for all 9 server GATE-* blocker codes via `contractBlockerLabel`; editor renders RTL-safe localized text and preserves the wire code in `data-blocker-code`. Remaining: approved shared numeric/percent/currency/date controls for bps/minor-unit raw inputs and helper labels. |
| R10 | evidence | **PARTIAL EVIDENCE** | Fresh executable receipts on the frozen source are recorded in §4 (contract check, AQ boundary, Promotion tests, Offer tests, FE typecheck, i18n, FE architecture baseline compare, EF pending-model, DEV migration apply, single final Next build, Marketplace Switch, live HTTP probes). Not run: real-PostgreSQL end-to-end behavioral replay and browser suites (owner forbids browser/design suites). |

## 2. S11.01–S11.12 matrix (unchanged scope + continuation deltas)

| ID | Scope | Status in this continuation |
| --- | --- | --- |
| S11.01 | Campaign contract draft persistence/reload/edit | Unchanged from prior delivery; still implemented and covered by Promotion tests (`CampaignContract*` PASS). |
| S11.02 | Revision/lifecycle/publish validation | Unchanged; optimistic conflict and transitions preserved. |
| S11.03 | Party partner registry (code/name/status/history) | Strengthened by R06 (full 32-hex code, active-code uniqueness, append-only history + trigger, migration applied on both DEV DBs). |
| S11.04 | Central partner combobox | Unchanged; i18n module updated for gate-blocker localization (R09). |
| S11.05 | Same Offer identity sale/gift capability | Strengthened by R04 `SetOfferCapability` command/endpoint; Offer tests PASS 152/0/0. |
| S11.06 | Authorized gift offers/supplier/inventory facts | Unchanged; gift facts remain provider-port owned and fail-closed. SQL path still not exercised end-to-end. |
| S11.07 | Gift valuation authority | Unchanged rules; server-owned approval flow still open (R03; gate closed). |
| S11.08 | Catalog versioned bundle composition; `IOfferBundleLookup` | Endpoint ownership corrected to authenticated seller Party (R07); composition/versioning remains Catalog-owned; execution gated. |
| S11.09 | Funding policy, multi-party shares, overrides | Unchanged; owner funding/settlement gates unchanged and fail-closed. |
| S11.10 | Seller participation, consent/exclusion | Unchanged contract layer; full consent lifecycle binding remains open (R02). |
| S11.11 | Conditions/benefits/limits/item/customer scope | Unchanged basic operational editor coverage; rich tiers/gifts/bundles validated by backend rules; approved S01–S10 form integration remains partial (R08/R09). |
| S11.12 | Remove fixtures from operational paths | Unchanged; operational `/fa/admin/promotions/campaigns` uses real endpoints; isolated design preview remains preview-only. |

## 3. Migration history / DEV database evidence (redacted credentials)

Only the two confirmed DEV databases were touched (`tooba_alpha`, `tooba_marketplace`). No production
apply, no table drop, no migration history rewrite, no migration regeneration.

- Previously applied (prior delivery, preserved): `catalog:20261221130000_AddCatalogBundleComposition`,
  `offer:20261221124500_AddOfferGiftCapability`, `party:20261221123000_PartnerRegistryCodeHistory`,
  `promotion:20261221003937_PromotionS11ContractFreeze` on both DEV DBs.
- This continuation, in order (all via fenced runner, existing script `scripts/dev/switch-edition.ps1`):
  - Stop managed Host (`-Action Stop -Edition Marketplace -NoBrowser`): PASS, receipt `R20261221234237-96244a66`.
  - Prepare (`-Action Prepare -Edition Marketplace -NoBrowser`): PASS 77.1 s, receipt `R20261221234358-69b64de1`.
    Backups written to `.tmp-dev-dual-edition/`:
    `tooba_alpha-64cf2a0ce3384b0a9c270a4cffc7c499.dump` sha256 `AD075281…8B397FDC`;
    `tooba_marketplace-19dcbb24056b4260a23b9245c50c810b.dump` sha256 `8909A7FB…506A451`.
    Built Host sha256 `5C83760D…623F253C`; MigrationRunner sha256 `D7318D1A…525039E`; marketplace OID `180368`;
    `preparedAt 2026-12-22T03:13:58+03:30` (`prepared.json`).
  - Apply/Status evidence from the Prepare log: Party module on both `tooba_alpha` (SingleStore/store-alpha)
    and `tooba_marketplace` (Marketplace) reports
    `current=20261222000000_PartnerCodeUniquenessAndHistory pendingCount=0 result=ok`; all other modules
    `pendingMigrations: []`; final line `PREPARED: build/database only; runtime acceptance still required.`
- Forward-only: the new migration was created and applied as a new migration; earlier migration files were
  not edited or re-run manually.

## 4. Gates, typecheck, build, EF checks (exact receipts)

| Gate | Receipt | Result |
| --- | --- | --- |
| S11-CONTRACT-FREEZE-CHECK — `s11-contract-check.mjs` | `R20261221233852-a0f06158` | PASS 29/0/0 |
| S11-AQ-BOUNDARY — Host `ArchitectureBoundaryTests` (8 AQ controls), fresh on final source | `R20261221234939-68410845` | PASS 8/0/0 |
| S11-PROMOTION-TESTS — `CampaignContract*` + `PromotionArchitectureGuard` | `R20261221234002-aa55293b` | PASS 15/0/0 |
| S11-OFFER-TESTS — full `Tooba.Offer.Tests` (includes new capability handler test and updated endpoint validator guard) | `R20261221234123-af25a9c8` | PASS 152/0/0 |
| S11-FE-TYPECHECK — `tsc --noEmit -p src/frontend/tsconfig.json` | `R20261221233837-d3f26dab` | PASS exit 0 |
| S11-FE-I18N-TESTS — `test:promotion-i18n` equivalent (node --test) | `R20261221233841-3a3c155c` | PASS 14/0/0 |
| S11-FE-ARCH-GUARDS — `test:architecture` equivalent (node --test) | `R20261221234003-20ba5fea` | FAIL 8 pass / 3 fail — **unchanged baseline only**: FE-FOLDER-001 (23 legacy `app/admin/admin-*` files), FE-FOLDER-002 (9 legacy `admin-api` exports), FE-SIZE (15 legacy oversized entries). None are S11 promotion files; no guard relaxed. |
| EF pending-model — Party | `R20261221234131-71865cb1` | PASS (no pending model changes) |
| EF pending-model — Promotion | `R20261221234136-363db206` | PASS (no pending model changes) |
| EF pending-model — Catalog | `R20261221234138-b0b673c0` | **FAIL** — pre-existing snapshot drift (template/store tables, product columns `quantity_decimal_places`/`quantity_step`/`unit_of_measure_id`, FK/index diffs); not reconciled (see R05). |
| EF pending-model — Offer | `R20261221234139-9f304cdb` | **FAIL** — pre-existing snapshot drift (`offers.shipping_selection_mode`, `offers.xmin` rowversion, `offer_shipping_methods`); not reconciled (see R05). |
| Catalog.Endpoints compile (after seller bundle endpoint change) | `R20261221233713-dfa2a0f3` | PASS |
| Removal of old admin bundle endpoint (`powershell Remove-Item`) | `R20261221233708-ba856417` | PASS |
| S11-DB-STOP — managed Host stopped | `R20261221234237-96244a66` | PASS |
| S11-DB-PREPARE — Host+Runner build, backups, DEV migrations | `R20261221234358-69b64de1` | PASS (new Party migration applied on both DEV DBs) |
| S11-FE-FINAL-BUILD — single final Next production build (`next build src/frontend`) | `R20261221234513-772d1534` | PASS exit 0 (47.5 s). Three non-fatal build-time prerender fetch warnings (`ECONNREFUSED 127.0.0.1:5088`) because Host was intentionally stopped during build; route table shows dynamic routes; build completed. |
| S11-MARKETPLACE-SWITCH — `switch-edition.ps1 -Action Switch -Edition Marketplace -NoBrowser` (Host :5088 + Next :3000, existing ports) | `R20261221234811-0d671e95` | PASS 32.5 s (Assert-Ready: `/health`, `/ready`, admin dev-context, languages, creation-capabilities, seller dev-contexts, ≥2 edit-authorized sellers, Marketplace warehouse, Next :3000 ready) |
| S11-HTTP-SMOKE — Host `/health` | `R20261221234824-10b6d7ad` | `200` |
| S11-HTTP-SMOKE — Next `/fa/admin/promotions/campaigns` | `R20261221234827-d67c10e4` | `200` |
| S11-HTTP-SMOKE — Host `/__platform-commerce` | `R20261221234828-6c06ebd1` | `{"edition":"Marketplace","deploymentId":"dev-marketplace","connectionReference":"marketplace",...}` |
| S11-ROUTE-PROBE — new seller bundle route (unauthenticated) | `R20261221234835-eb293afd` | `401` (mounted, auth required) |
| S11-ROUTE-PROBE — removed admin bundle route | `R20261221234835-30d33bd9` | `404` (removed) |

Functional results: contract-freeze check passes; AQ boundaries hold 8/8 on final source; Promotion and full
Offer test suites pass; FE typecheck and i18n tests pass; FE architecture guards report only the exact
unchanged legacy baseline; new Party migration applied on both DEV DBs; Marketplace Host :5088 and Next :3000
serve the operational campaigns route with Marketplace provenance. No browser suite was run (owner-forbidden).
Actual operational URL: `http://localhost:3000/fa/admin/promotions/campaigns`.

## 5. Explicitly failed / not-run gates and caveats

- **Failed**: FE architecture guards (`R20261221234003-20ba5fea`) — 3 baseline violations (exact IDs above),
  identical to pre-existing baseline; EF pending-model checks for Catalog and Offer fail on pre-existing drift
  (R05); not claimed as PASS.
- **Not run**: real PostgreSQL end-to-end behavioral replay for R01–R03/R07 REST flows; browser/UI design
  suites (owner-forbidden); prior full-suite test baseline (99 failed / 1368 passed from earlier accepted work)
  not re-run; Party has no test project under `src/backend/Modules/Party` so R06 migration/store behavior is
  verified by compile + applied migration + status only; Catalog bundle / Party code-search / Offer gift
  lookup SQL not exercised end-to-end beyond migration apply, Host readiness probes and route probes.
- **Open architect findings**: R01, R02, R03 remain NOT CLOSED; R04, R05, R07, R08, R09 remain PARTIAL as
  detailed in §1. This continuation does not claim full audit closure.

## 6. Remaining explicitly gated capabilities (unchanged, not counted as PASS)

Owner gates stay closed (encoded in `CampaignContractRules` / `s11-contract-check.mjs`): `GATE-CHOOSE-N`,
`GATE-MARGINAL-TIER`, `GATE-COUPON-CODE-POLICY`, `GATE-COUPON-ORDERING-EXCLUSIVITY`, `GATE-COMPOSITION-CONFLICT`,
`GATE-SETPRICE-UNCONVENTIONAL-THRESHOLD`, `GATE-GIFT-SUPPLY-VALUATION-CONTRACT`, `GATE-CREDIT-REDEMPTION-RELEASE`,
`GATE-LOYALTY-PROGRAM-FUNDING`, `GATE-SHIPPING-QUOTE-SCOPE`, `GATE-BUNDLE-CATALOG-CONTRACT`,
`GATE-BUDGET-FUNDING-RESIDUAL-REFUND`, `GATE-TAX-ORDERING`, `GATE-REFUND-ALLOCATION`,
`GATE-PARTICIPATION-LIFECYCLE-EDGES`, `GATE-PARTNER-MASTER-REGISTRY`. Partner settlement remains fail-closed
(`PartnerFundingScopeGate` always denies settlement support); execution/gate capabilities remain closed.

## 7. Git integrity

- Parent HEAD == origin before this commit: `dc20d1d12f6e3629d082fd12efc980c4a17194b5`; required architect SHA
  `e5bdd7cdc025be32514411fa1355dd1b8336e1cc` is contained in the merge base history.
- Exact S11 paths staged (fenced lease + `integrate --dry-run` then `integrate --push`, fast-forward only):
  - `src/backend/Modules/Catalog/Tooba.Catalog.Endpoints/CatalogEndpointModule.cs` (M)
  - `src/backend/Modules/Catalog/Tooba.Catalog.Endpoints/Admin/Bundles/CatalogBundleAdminEndpoints.cs` (D, file deleted on disk and staged as deletion)
  - `src/backend/Modules/Catalog/Tooba.Catalog.Endpoints/Seller/CatalogBundleSellerEndpoints.cs` (A)
  - `src/backend/Modules/Offer/Tooba.Offer.Application/Offers/Commands/SetOfferCapability/` (A, 2 files: command + validator)
  - `src/backend/Modules/Offer/Tooba.Offer.Application/Offers/History/OfferHistorySummaries.cs` (M)
  - `src/backend/Modules/Offer/Tooba.Offer.Application/Offers/Queries/References/OfferReferenceQueryValidators.cs` (A)
  - `src/backend/Modules/Offer/Tooba.Offer.Application/Validation/OfferValidationCodes.cs` (M)
  - `src/backend/Modules/Offer/Tooba.Offer.Contracts/Dtos/SellerOfferPanelDtos.cs` (M)
  - `src/backend/Modules/Offer/Tooba.Offer.Endpoints/Seller/OfferSellerEndpoints.cs` (M)
  - `src/backend/Modules/Offer/Tooba.Offer.Tests/Application/OfferHandlerTests.cs` (M)
  - `src/backend/Modules/Offer/Tooba.Offer.Tests/Architecture/OfferEndpointValidatorCoverageGuardTests.cs` (M)
  - `src/backend/Modules/Party/Tooba.Party.Domain/Aggregates/PartyCapabilityHistory.cs` (A)
  - `src/backend/Modules/Party/Tooba.Party.Infrastructure/Admin/PartnerRegistryStore.cs` (M)
  - `src/backend/Modules/Party/Tooba.Party.Infrastructure/Persistence/PartyDbContext.cs` (M)
  - `src/backend/Modules/Party/Tooba.Party.Infrastructure/Persistence/Migrations/PartyDbContextModelSnapshot.cs` (M)
  - `src/backend/Modules/Party/Tooba.Party.Infrastructure/Persistence/Migrations/20261222000000_PartnerCodeUniquenessAndHistory.cs` (A)
  - `src/frontend/features/admin-promotions/components/campaign-contract-editor.tsx` (M)
  - `src/frontend/lib/i18n/partner-reference-messages.ts` (M)
  - `docs/opencode/tasks/TOOBA-PROMOTION-S11-OPERATIONAL-CLOSURE/S11-DIRECT-CLOSURE-STATUS.md` (M, this file)
- Foreign tracked modifications left untouched/unstaged: `.cursor/skills/tooba-architecture-gates/SKILL.md`;
  the 12 pre-existing modified evidence logs/screenshots/walkthrough JSON under
  `docs/opencode/tasks/TOOBA-S08-A`, `TOOBA-S11-A-BENEFITS-V2`, `TOOBA-S11-A-FINAL-UI-PREVIEW`,
  `TOOBA-S11-A-ITEM-SCOPE-REFACTOR`, `TOOBA-S11-A-REMOVE-RULE-LAYER`, `TOOBA-S11-A/evidence`.
- Foreign untracked files left untouched/unstaged: `.claude/settings.local.json.bak-denyrule`;
  `docs/opencode/tasks/TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-PREVIEW/*`;
  `docs/opencode/tasks/TOOBA-PROMOTION-UX-REVIEW-PREVIEW/*`;
  `docs/opencode/tasks/TOOBA-S08-A/evidence/reference-activation/exclude-content-acceptance.json`;
  `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/evidence/*` (screenshots/dev-backups/runtime);
  S11 task-folder notes/SQL from earlier slices (`S11-A1-CAMPAIGN-PERSISTENCE.md`, `S11-B1-PARTNER-CONTRACTS.md`,
  `S11-CONTRACT-FREEZE.md`, `20261221010000_PromotionS11ContractFreeze.sql`, `s11-contract-check.mjs`,
  `s11-contract.json`); `scripts/orchestration/tooba-orch.lease.test.mjs`; `.tmp-dev-dual-edition/*`.
- No stash, destructive clean, reset, checkout/restore of unrelated tree, add-all, or line-ending normalization.
- Elapsed: this continuation ran from `2026-12-21T23:27:11Z` (grant renewal) through delivery at
  `2026-12-21T23:50Z` plus earlier continuation windows under the prior grant slice; exact aggregate across
  interrupted windows is not claimed.
- Delivery commit: the commit that introduces this record (parent `dc20d1d12…`) is pushed fast-forward to
  `origin/opencode/iso-agents-002`; final local HEAD == remote SHA is reported in the owner report.

**Stop marker: `STOP_FOR_ARCHITECT_S11_FINAL_REVIEW`** — awaiting independent architect audit. No S12/S13 work.

# S11 direct closure — checkpoint status

Status: **`BLOCKED_WITH_EVIDENCE`** (intermediate checkpoint, not S11 acceptance).
Branch: `opencode/iso-agents-002`. Baseline HEAD when this slice began: `2053923b931ea2feb83850dedbd00ae11b3aa5ba`
(issuance baseline `0075730699cc95409623dfc2bbad8933183a4c74`; newer commits preserved).
Date: 2026-12-21. All work below was performed under the active owner grant
(`.tooba-orch/owner-grant.json`, 5 resources, `expiresAt 2026-12-21T05:35:25.236Z`). No hook was
loosened or bypassed, no lease was repurposed, no registry/receipt was edited.

## 1. Why this is BLOCKED_WITH_EVIDENCE

The active owner write grant covers only:

1. `src/backend/Modules/Promotion`
2. `src/frontend/app/admin/campaigns`
3. `src/frontend/app/admin/promotions`
4. `src/frontend/features/admin-promotions`
5. `docs/opencode/tasks/TOOBA-PROMOTION-S11-OPERATIONAL-CLOSURE`

The remaining S11 lanes require writes outside that grant and the owner grant command is intentionally
unavailable inside a hooked session (it must be issued by the owner from an unhooked terminal). The
affected lanes were stopped rather than bypassed:

| Lane | Required paths outside the grant |
| --- | --- |
| S11.03 partner code/name/history registry contract | `src/backend/Modules/Party` |
| S11.05/.06 Offer gift capability, `IOfferGiftEligibilityLookup` implementation/DI | `src/backend/Modules/Offer` |
| S11.08 Catalog bundle composition, catalog→Offer bundle lookup, `IOfferBundleLookup` implementation/DI | `src/backend/Modules/Catalog`, `src/backend/Modules/Offer` |
| S11.04/.09–.12 operational authoring UI strings (FA/EN/RU registry; `test:promotion-i18n` prebuild gate) | `src/frontend/lib/i18n` |
| DEV DB backup + apply `20261221003937_PromotionS11ContractFreeze` on `tooba_alpha`/`tooba_marketplace` | owner-owned DEV DB / Host lifecycle (also blocked by shell classifier: `docker`, dotnet runner, Host stop/start are not fenced) |

Consequence: `ICampaignContractStore` is registered in `PromotionModule`, but its constructor requires
`IOfferGiftEligibilityLookup` and `IOfferBundleLookup`, which still have no provider implementation or
DI registration. Host startup remains healthy (Host does not set `ValidateOnBuild`), but invoking the new
`/contract` endpoints would fail service resolution until the Offer/Catalog lookups exist. No fail-closed
stub was registered because that would be an invented substitute inside Promotion.

## 2. Verified work completed in this grant (compiled, tested, guard-clean)

Backend (`src/backend/Modules/Promotion`):

- `Tooba.Promotion.Domain/ValueObjects/CampaignContractInputs.cs` — immutable contract document inputs.
- `Tooba.Promotion.Domain/Policies/CampaignContractRules.cs` — lifecycle matrix, largest-remainder shares,
  authorized gift value (`AwayFromZero`), marketplace-vs-supplier valuation authority, tier bounds,
  publish/activation blockers (all owner gates stay closed).
- `Tooba.Promotion.Domain/Policies/CampaignContractFingerprint.cs` — canonical SHA-256 material-terms
  digest; surrogate identities excluded, gift/valuation ordinals scoped per benefit/tier (defects fixed
  this session).
- `Tooba.Promotion.Domain/Aggregates/{CampaignBenefitAuthoring,CampaignFundingAuthoring,CampaignLimitsAuthoring,CampaignContractRevision,CommercialCampaign}.cs`.
- `Tooba.Promotion.Application/Promotions/{Commands/CampaignContractCommands,Queries/GetCampaignContractQuery,Ports/ICampaignContractStore}.cs`, `Validation/CampaignContractRequestValidators.cs`.
- `Tooba.Promotion.Infrastructure/Directories/CampaignContractStore.cs` — draft save/reload/rewrite,
  revision conflict, supersession on non-draft latest, lifecycle transitions, authoritative external
  fact resolution via `ICommercialPartnerRegistry`, `IOfferGiftEligibilityLookup`, `IOfferLookupGateway`,
  `IOfferBundleLookup`; draft rewrite delete path made provider-portable (load-and-remove instead of
  `ExecuteDeleteAsync`, which EF InMemory cannot translate).
- `Tooba.Promotion.Infrastructure/DependencyInjection/PromotionModule.cs` — DI registration.
- `Tooba.Promotion.Endpoints/Authoring/CampaignContractEndpoints.cs` + `PromotionEndpointModule.cs` +
  `PromotionErrorCatalogContributor.cs` + `PromotionErrorCodes.cs` + FA/EN resx entries — GET/PUT
  `/contract`, POST `/contract/transitions` on platform, admin-seller and seller campaign routes.
- Focused tests: `Tooba.Promotion.Tests/Behavior/CampaignContractRulesTests.cs` (8 Facts) and
  `CampaignContractStoreTests.cs` (4 Facts, real Promotion EF model on InMemory provider).

Frontend (`src/frontend/features/admin-promotions`):

- `api/campaign-contract-api.ts` — typed S11 contract client (snapshot read, explicit-shape draft save,
  frozen lifecycle transition), strict response validation, owner-scoped paths.
- `api/campaign-contract-api.test.ts` — 3 node:test cases.
- `index.ts` — public exports.

## 3. Gate receipts (this checkpoint)

| Gate | Receipt | Result |
| --- | --- | --- |
| S11-PROMOTION-CONTRACT-TESTS (`dotnet test --filter CampaignContract`) | `R20261221040315-a15d4511` | PASS 12/0/0 |
| S11-PROMOTION-ARCH-GUARD (`PromotionArchitectureGuardTests`) | `R20261221040606-52475418` | PASS 3/0/0 |
| S11-CAMPAIGN-CONTRACT-CLIENT-TESTS (`node --test campaign-contract-api.test.ts`) | `R20261221040523-49be578b` | PASS 3/0/0 |
| S11-CONTRACT-FREEZE-CHECK (`s11-contract-check.mjs`) | `R20261221040719-1d58f8f3` | PASS 29/0/0 |
| S11-FE-TYPECHECK (`tsc --noEmit -p src/frontend/tsconfig.json`) | `R20261221040544-2f7e0c02` | FAIL exit 2 — **3 pre-existing errors only** in untouched `src/frontend/app/admin/promotions/design-preview/preview-simulator.tsx` (lines 97, 117); zero errors in new files |

Earlier slice receipts (unchanged input): `R20261221035613-2a132742` (Infrastructure build PASS),
`R20261221035619-4acffbba` (Endpoints build PASS).

Explicitly NOT RUN at this checkpoint (must not be claimed green):

- Final integrated Fast Build (Host :5088 / Next :3000) — code freeze not reached.
- Host `ArchitectureBoundaryTests` — not invoked in this checkpoint.
- `npm run test:architecture` — not invoked in this checkpoint.
- DEV DB backup / migration `20261221003937_PromotionS11ContractFreeze` apply — not executed; migration
  history and DBs untouched (last verified state: both DEV DBs at `20261220001752_PromotionCampaignParticipation`,
  `20261221003937` committed but unapplied, 0 S11 objects present).
- Browser/UI verification — owner-deferred; design preview does not prove persistence.

## 4. S11.01–12 status at this checkpoint

| ID | Scope | Status |
| --- | --- | --- |
| S11.01 | Draft persistence/reload/edit | Backend contract draft save/reload/rewrite + FE client implemented and tested; operational UI wiring blocked on i18n grant. |
| S11.02 | Revision/lifecycle/publish validation | Implemented (store transitions, supersession, publish/activation blockers) and tested; operational UI blocked. |
| S11.03 | Party partner registry (identity/code/name/status/history) | Blocked — `ICommercialPartnerRegistry` exists in Party with DI, but code/history and admin read contract need Party-module writes outside grant. |
| S11.04 | Central partner combobox server search 20+scroll | Blocked — depends on S11.03 route and i18n strings. |
| S11.05 | Same Offer identity sale/gift capability, gift-only | Blocked — Offer module outside grant. |
| S11.06 | Real authorized gift offers/supplier/inventory | Blocked — Offer/Inventory outside grant; store consumes `IOfferGiftEligibilityLookup` (unimplemented). |
| S11.07 | Gift valuation authority and authorized value | Rules/store implemented and tested in Promotion; execution still gated by `GATE-GIFT-SUPPLY-VALUATION-CONTRACT`. |
| S11.08 | Catalog-owned versioned bundles | Blocked — Catalog module outside grant; store consumes `IOfferBundleLookup` (unimplemented); `GATE-CHOOSE-N`/`GATE-BUNDLE-CATALOG-CONTRACT` stay closed. |
| S11.09 | Funding policy, multi-party shares, overrides | Backend rules/store implemented and tested; UI/i18n blocked. |
| S11.10 | Seller participation, consent/exclusion | Participation model from prior accepted work preserved; contract `participationDeadline` persisted; operational coupling to new authoring blocked. |
| S11.11 | Conditions/benefits/limits/item/customer scope | Scope material read from existing S01–S10 tables and folded into the material fingerprint; backend compiled; UI wiring blocked on i18n grant. |
| S11.12 | Remove fixtures from operational paths | Not completed — depends on operational UI lane; isolated design preview remains untouched. |

Remaining explicitly gated capabilities (unchanged): product publication/economics, partner settlement
(fail-closed `PartnerFundingScopeGate`), and every owner gate encoded in `CampaignContractRules`
(`GATE-CHOOSE-N`, `GATE-PARTNER-MASTER-REGISTRY`, `GATE-COUPON-CODE-POLICY`, `GATE-GIFT-SUPPLY-VALUATION-CONTRACT`,
etc.).

## 5. Git integrity

- HEAD == origin at record time: `9c9cd1b4dc1d257ac724b608f009a35ac1bea331`.
- 12 pre-existing tracked-modified foreign files under `docs/opencode/tasks/**` left untouched.
- Pre-existing untracked evidence files/screenshots/backups, `.claude/settings.local.json.bak-denyrule`,
  and the superseded `20261221010000_PromotionS11ContractFreeze.sql` left untouched and uncommitted.
- This checkpoint commit stages only the exact S11 source/test/doc paths listed in §2 and this file.
- Elapsed time: this continuation window ran 2026-12-21T04:03Z–04:10Z (approx. 7 min of tool time);
  total task elapsed is unknown from this session and is not claimed.

## 6. Owner action to unblock

Re-issue the owner grant (from an unhooked terminal, outside this session) covering at least:
`src/backend/Modules/Party`, `src/backend/Modules/Offer`, `src/backend/Modules/Catalog`,
`src/backend/Modules/Promotion`, `src/frontend/features/admin-promotions`,
`src/frontend/app/admin/promotions`, `src/frontend/app/admin/campaigns`, `src/frontend/lib/i18n`,
`docs/opencode/tasks/TOOBA-PROMOTION-S11-OPERATIONAL-CLOSURE`, plus the owner-controlled DEV DB apply step.

**Stop marker: `BLOCKED_WITH_EVIDENCE`** — S11 is not closed and not architect-accepted. No S12/S13 work,
no Paperclip configuration change, no migration applied.

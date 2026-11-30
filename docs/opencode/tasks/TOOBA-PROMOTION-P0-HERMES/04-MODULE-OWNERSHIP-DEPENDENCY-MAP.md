# 04 — Promotion: module ownership & dependency-direction map

> Companion to `03-ARCHITECTURE-AUDIT.md`. Read-only, source-grounded (`file:line` on every edge).
> Binding inputs: `02B-DESIGN-KERNEL.md` §Ownership boundary / §Aggregates / §Contracts,
> `docs/architecture/22-promotion-discount.md` §BD (data-ownership matrix), §S, §R, §Q, §V, §AA.
> Every "SEAM/DEFERRED" row names the kernel contract that will carry it; no new module, no second
> engine, no API invention is proposed here.

---

## 1. The boundary in one sentence

`Promotion` owns **rule + version + coupon + redemption + funding + evaluation evidence**; it owns
**no** price, cart, order, payment, carrier rate, or customer history. It is consumed through
Contracts only, and every dependency it has points at another module's **Contracts** assembly, never
at that module's Domain/Application/Infrastructure (`Tooba.Promotion.Infrastructure.csproj:22-30`).

## 2. Dependency-direction diagram

```text
                       ┌───────────────────────────────┐
                       │ Authorization (SpiceDB/panel) │
                       └───────────────┬───────────────┘
                       admin/seller gate│ (Endpoints port; no per-object scope today)
                                        ▼
   ┌────────────┐  quote lines  ┌───────────────────────────────────┐  snapshot   ┌───────────┐
   │  Pricing   │──────────────▶│                                   │────────────▶│   Order   │
   │ (price     │◀──────────────│            PROMOTION              │◀────────────│ (snapshot,│
   │  formation)│  campaign     │   schema "promotion"              │  evaluate   │  checkout)│
   └────────────┘  price port   │                                   │  per line   └───────────┘
         ▲                      └───┬───────────┬───────────┬───────┘
         │ quote                  │           │           │
         │                        │ facts     │ facts     │ events
   ┌─────┴──────┐         ┌───────▼──┐  ┌─────▼─────┐ ┌───▼────────────┐
   │    Cart    │         │  Offer / │  │ Inventory │ │ Analytics /    │
   │ (coupon    │         │  Catalog │  │ (merch.   │ │ Search /       │
   │  ref only) │         │          │  │  only)    │ │ Content (proj.)│
   └────────────┘         └──────────┘  └───────────┘ └────────────────┘

   ┌────────────┐   ┌──────────────┐   ┌────────────┐   ┌───────────────┐
   │  Payment   │   │ Fulfillment  │   │Party/Ident.│   │ Merchandising │
   │  (no edge) │   │  (no edge)   │   │ (merch.    │   │ (same module, │
   └────────────┘   └──────────────┘   │  admin)    │   │  own aggregate)│
                                       └────────────┘   └───────────────┘
   Solid arrow = REAL today.  Absent box-to-box arrow = SEAM/DEFERRED (see §3).
```

Reading rule: an arrow means "the caller holds a reference to the callee's **Contracts**". Direction
is always *consumer → owner*. Promotion never points into another module's write model.

## 3. Per-edge register

| Edge | Direction | Mechanism | Sync? | Status | Evidence |
| --- | --- | --- | --- | --- | --- |
| Checkout → Promotion | Checkout consumes | Contracts interface `ICheckoutPromotionPort.EvaluateForCheckoutAsync` (v1, in-process) | Sync | **REAL** | `Contracts/Checkout/CheckoutPromotionContracts.cs:50-56`; caller `Order/…/CheckoutDirectory.Reservations.cs:225-241`; adapter `CheckoutPromotionAdapter.cs:12-45`; DI `PromotionModule.cs:45` |
| Cart → Promotion | Cart consumes (indirect) | Cart references **Pricing's** port `ICampaignCartPriceAuthority`; the implementation lives in Promotion (merchandising only). Cart never calls the evaluation port | Sync | **REAL (merchandising) / SEAM (evaluation)** | `Cart/…/CartQuoteValidator.cs:24`, `Cart/…/CartDirectory.cs:72`; impl `Promotion/…/CampaignCartPriceAuthority.cs:18`; registration `PromotionModule.cs:49` |
| Catalog (storefront) → Promotion | Catalog consumes | `ICheckoutPromotionPort` per product card + `IMerchandisingCampaignQuery` via `StoreLandingMerchandisingAdapter` | Sync | **REAL** | `Catalog/…/StorefrontComposer.cs:1071-1083`; `Catalog/…/StoreLanding/StoreLandingMerchandisingAdapter.cs:8-12` |
| Order → Promotion | Order consumes | Same v1 port; Order persists the returned snapshot on `order_lines` | Sync | **REAL** | `Order/…/OrderLine.cs:129-159, 271-277`; migration `Order/…/20260823210000_OrderPromotionSnapshots.cs` |
| Promotion → Pricing | Promotion consumes | Contracts: `IPriceLookupGateway.ResolveCampaignPricesBatchAsync` (compile ref `Pricing.Contracts`, csproj:25) | Sync | **REAL** | `CampaignCartPriceAuthority.cs:26-28, 87-95` |
| Pricing → Promotion | none (inverted) | Pricing only *defines* the port; Promotion implements and registers it. No Pricing assembly references Promotion | — | **REAL (port inversion)** | `Pricing/Tooba.Pricing.Contracts/Ports/CampaignCartPriceAuthority.cs:9-21`; `PromotionModule.cs:49` |
| Promotion → Offer | Promotion consumes | `IOfferReferenceProtection` (durable reference admission interceptor) and `IOfferLookupGateway` (lifecycle check) | Sync | **REAL** | `PromotionModule.cs:69-73`; `CampaignCartPriceAuthority.cs:29, 78-83`; guard `PromotionArchitectureGuardTests.cs:35-48` |
| Offer → Promotion | Offer consumes | `IOfferPromotionReferenceReader.HasPromotionReferenceAsync` — Offer asks Promotion before deleting an Offer | Sync | **REAL** | `Offer/…/DeleteOfferCommand.cs:34, 56`; impl `OfferPromotionReferenceReader.cs:11-19` (Promotion-owned SQL, no foreign DbContext) |
| Promotion → Inventory | Promotion consumes | `Inventory.Contracts.Availability` — merchandising admin/query only (marketable, available qty) | Sync | **REAL (merchandising only)** | csproj:26; `Merchandising/MerchandisingCampaignAdminComposer.cs:5`; `Queries/MerchandisingCampaignQuery.cs:6-10` |
| Promotion → Catalog | Promotion consumes | `Catalog.Contracts.Ports` — offer-candidate listing for merchandising admin | Sync | **REAL (merchandising only)** | csproj:27; `MerchandisingCampaignAdminComposer.cs:3-4` |
| Promotion → Party/Identity | Promotion consumes | `Party.Contracts.Ports` — seller display data for merchandising admin | Sync | **REAL (merchandising only)** | csproj:28; `MerchandisingCampaignAdminComposer.cs:8` |
| Promotion → Analytics/Search/Content | Promotion emits | Outbox integration events `PromotionCreated/Activated/Changed/Expired`; no consumer wired in this repo | Async | **REAL emission / SEAM consumer** | `Infrastructure/Events/PromotionIntegrationEvents.cs:12-72`; `PromotionOutboxRegistration.cs` |
| Promotion → Payment | — | No reference in either direction; Payment cannot apply a promotion | — | **ABSENT (by design, §AA)** | Promotion.Contracts consumers are only Catalog, Offer.Application, Order.Infrastructure (`grep Tooba.Promotion.Contracts --include=*.csproj`); Payment not present |
| Promotion → Fulfillment | — | No reference; shipping benefit/rate facts not consumed | — | **SEAM** (`IInventoryReservationFacts`, shipping facts — `02B` §Contracts) | csproj has no Fulfillment reference |
| Promotion → Order (history) | — | No reference; `ICustomerHistoryFactsReader` does not exist | — | **SEAM** (`02B` §Contracts, v1 read-only) | csproj:22-30 lists no Order reference |
| Promotion → Authorization | Promotion consumes | `IPromotionAdminAuthorizer` → `IAdminPanelAccess` (panel-level); seller path `IPromotionSellerAuthorizer` implemented by `HostPromotionSellerAuthorizer` | Sync | **REAL (panel) / SEAM (per-object SpiceDB)** | `Endpoints/Admin/IPromotionAdminAuthorizer.cs:13-20`; `Host/Tooba.Host/Program.cs:243`; no-op write guard `OpenPromotionUseCaseGuard.cs:11` |
| Merchandising ↔ Promotion (intra-module) | Sibling aggregates | Merchandising references promotion facts only through `ICampaignCartPriceAuthority`; it does not own a discount calculator | Sync | **REAL** | `CampaignCartPriceAuthority.cs:55-96` (reads campaign + membership, returns a price quote); `MerchandisingCampaign.cs:23-76` |

**Edges the target design adds (all as Contracts, none as code today):**
`IPromotionEvaluationPort` (v2, Checkout→Promotion), `IPromotionClaimPort` Reserve/Consume/Release
(Checkout/Order→Promotion), `ICustomerHistoryFactsReader` (Order/Party→Promotion),
`IInventoryReservationFacts` (Inventory→Promotion), `IPromotionAdminContract` (Endpoints→Application).
These are additive to the register above; v1 `ICheckoutPromotionPort` stays behaviourally unchanged
(`02B` §Contracts, last paragraph).

## 4. Fact-granularity data-ownership matrix

Extends §BD of `22-promotion-discount.md` with the facts this P0 introduces (`PromotionVersion`,
`Coupon`, `Redemption`, `CampaignBudget`, funding allocation, gift line).
Legend: **O** = OWNER, **S** = SOURCE, **R** = REFERENCE, **C** = CONSUMER, **P** = PROJECTION,
**N** = NOT_OWNER.

| Fact | Promotion | Pricing | Cart | Checkout | Order | Payment | Fulfillment | Inventory | Catalog/Offer | Party/Ident. | Content | Search | Analytics | Auth |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Base / contextual price | N | **O** | C | C | O (snapshot) | C | N | N | R | N | N | P | C | N |
| Promotion rule (`PromotionDefinition`) | **O** | N | R | C | R | N | N | N | R | N | R | N | N | C |
| **PromotionVersion** (new) | **O** | N | R | C | R (snapshot: id+number) | N | N | N | R | N | R | N | N | C |
| **Coupon** (new) | **O** | N | R (claim) | C | R (safe ref) | N | N | N | N | N | R (copy) | N | C (events) | C |
| **Redemption** (new) | **O** | N | N | C | R | N | N | N | N | N | N | N | C (events) | C |
| **CampaignBudget** (new) | **O** | N | N | C | N | N | N | N | N | N | N | N | C | C |
| **Funding allocation** (new) | **O** | N | N | C | O (snapshot) | N | N | N | N | N | N | N | C | C |
| **Gift line** (new) | **O** (rule + evidence) | N | R | C | O (line snapshot) | C | N | **O** (reservation) | R | N | N | N | C | N |
| Discount adjustment | **O** (evaluation) | C (compose) | P (estimate) | C | O (accepted snapshot) | C | N | N | N | N | N | P | C | N |
| Shipping rate (carrier/raw) | N | C | C | C | R | N | **O** | N | N | N | N | N | C | N |
| Shipping discount | **O** (benefit) | C (compose) | P | C | O (snapshot) | C | N | N | N | N | N | P | C | N |
| Redemption count / usage | **O** | N | N | C | R | N | N | N | N | N | N | N | N | C |
| Final payable | N | S (quote compose) | N | C | **O** | C | N | N | N | N | N | N | C | N |
| Campaign copy | N | N | N | N | N | N | N | N | N | N | **O** | P | C | C |
| Discount badge projection | S (ids/flags) | N | N | N | N | N | N | N | N | N | N | **O** (index) | C | N |
| Conversion metric | N | N | N | S (facts) | S | S | N | N | N | N | N | N | **O** | N |
| Activation permission | N | N | N | N | N | N | N | N | N | N | N | N | N | **O** |

Invariants this matrix encodes (same as §BD, restated for the new facts):
coupon on a cart is a **claim reference**, never redemption authority; `Redemption` and
`CampaignBudget` are Promotion-owned and never read from Analytics counters (§AC, §AT);
`Order` owns the accepted snapshot and no one re-evaluates it (§Z); funding is snapshotted by Order
but settled by nobody in this design (§Q).

**Code today vs the matrix:** rows 1–2, 9–13 and 15–17 are implemented consistently (one
`promotion.promotions` table, five promotion columns on `order_lines`). Rows 3–8 are new: there is no
version, coupon, redemption, budget, funding or gift-line table anywhere in
`promotion` schema (`20260823210000_InitialPromotion.cs:42-80`, `20260919134400_MerchandisingCampaignFoundation.cs`).

## 5. Prohibition list

| # | Prohibited | Why | Enforced today? |
| --- | --- | --- | --- |
| P1 | Cross-module foreign key from `promotion.*` to `offer`, `catalog`, `party`, `order` tables | §A "no cross-module DB joins"; modular monolith | **Yes, by construction**: no FK in `20260823210000_InitialPromotion.cs`; offer ids are opaque `uuid` with no constraint; referential integrity handled by `IOfferReferenceProtection` interceptor (`PromotionModule.cs:69-73`) |
| P2 | Promotion reading `OfferDbContext` / `PricingDbContext` (or any foreign DbContext) | Ownership discipline | **Yes**: `PromotionArchitectureGuardTests.cs:62-74` asserts neither name appears in production sources; the module project has no foreign Infrastructure reference (csproj:22-30) |
| P3 | Promotion inside the Pricing write model (promotion tables reachable from pricing code, discount stored as a price row) | §A, §G; promotion ≠ price book | **Yes for tables** (separate schema/context); **partially bypassed** for merchandising: campaign *price* is authored as an `AuthoredPrice` and Promotion only resolves eligibility (`CampaignCartPriceAuthority.cs:55-96`) — that is the sanctioned seam, not a violation |
| P4 | A second discount engine (merchandising computing its own discount, or a coupon service applying money) | `02B` §Ownership boundary | **Yes**: merchandising has no calculator; it reads membership and returns a price quote (`CampaignCartPriceAuthority.cs`); guard tests pin the merchandising module boundary (`Host/Tooba.Host.Tests/Architecture/HostAdminAmcW33MerchandisingGuardTests.cs`) |
| P5 | Promotion logic inside the PSP / Payment | §AA — Payment receives final payable | **Yes, by absence**: Payment references neither `Tooba.Promotion.Contracts` nor Promotion assemblies (project-reference scan) |
| P6 | Order re-evaluating current promotion rules | §Z, §I | **Yes**: Order stores the snapshot only; Promotion has no Order reference, so it cannot recompute |
| P7 | Cart treating its displayed discount as truth | §X | **Yes**: cart stores `SelectionCouponCode` only (`CartShippingDraft.cs:107,257`); storefront discount is a display estimate (`StorefrontComposer.cs:1087-1092`) |
| P8 | Analytics counters as eligibility/redemption truth | §AC, §AS, §AT | **Yes, by absence**: no Analytics reference in the module |
| P9 | Arbitrary executable rule text (script/expression) from Admin/DB | §AX, §BF.15 | **Yes, by type model**: rule fields are typed scalars; no evaluator of strings exists in the module |
| P10 | A promotion awarding money in a currency it did not declare | §AU | **Yes**: fixed amount returns 0 on currency mismatch (`PromotionDefinition.cs:487-490`) |
| P11 | Tenant/edition crossing inside one database | §BC "cross-tenant promotion leak ⇒ deny" | **Not enforced in Promotion code** — see §6.3; only the per-edition database boundary protects today |

## 6. Marketplace vs SingleStore edition isolation

### 6.1 What is shared (deliberately)

| Shared | Evidence |
| --- | --- |
| Same assembly, same aggregate, same engine — no edition branch inside Promotion | No `Edition`/`Marketplace`/`SingleStore` token appears anywhere under `src/backend/Modules/Promotion/**` (grep); the only `Marketplace` literal is a merchandising sales-channel value (`Contracts/Merchandising/MerchandisingCampaignContracts.cs:14, 117`) |
| Same schema name `promotion` and same migrations | `PromotionDbContext.cs:21` (`Schema = "promotion"`), `:73` (`HasDefaultSchema`) |
| Seller is an ordinary nullable filter: SingleStore simply leaves `SellerPartyId` implicit (§S) | `PromotionDefinition.cs:101`; `IsEligible` `:402-465` |
| Same admin/seller endpoints and the same v1 checkout port | `PromotionEndpointModule.cs:16-21`; `PromotionModule.cs:45` |

### 6.2 What differs

| Concern | Marketplace | SingleStore | Evidence |
| --- | --- | --- | --- |
| Request commerce context | `Tenant` always empty | `Tenant` = store id | `BuildingBlocks/Tooba.BuildingBlocks/CommerceContext.cs:134-144` ("در Marketplace همیشه تهی است") |
| Merchandising campaign price | Unavailable: `ResolveStoreId()` returns `null` when tenant is empty, so the authority returns `null` and the caller falls back to base price | Available when tenant maps to a store | `CampaignCartPriceAuthority.cs:99-112` (tenant → store, `store-alpha` → fixed seed id, non-guid → `null`) |
| Store scoping of campaigns | no store match ⇒ no campaign | `campaign.StoreId == expectedStoreId` checks on read and on member mutation | `MerchandisingCampaignDirectory.cs:170-175, 265, 344-350, 504`; campaign quote guard `CampaignCartPriceAuthority.cs:63-68` |
| Duplicated store resolution | — | Catalog repeats the same tenant→store mapping for landing pages | `Catalog/…/StoreLanding/StoreLandingMerchandisingAdapter.cs:15-27` |

### 6.3 Where isolation is actually enforced in code

1. **Database per edition/deployment, resolved per request** — `ToobaNpgsql.ResolveForContext`
   (`BuildingBlocks/Tooba.Persistence/ToobaNpgsql.cs:53-64`): the connection string comes from
   `ICurrentCommerceContext.Current` via `IDatabaseConnectionResolver`; an unresolved context throws
   `503 platform.edition.unconfigured` rather than silently defaulting. The Promotion context is configured
   through it (`PromotionModule.cs:57-60`).
2. **Schema ownership** — the context forces `promotion` as default schema and keeps its own migration
   history inside it (`ToobaNpgsql.cs:39-44`, `PromotionDbContext.cs:21,73`).
3. **Event payload metadata** — every outbox row carries `tenant_id`, `deployment_id`, `edition`
   (`20260823210000_InitialPromotion.cs:27-29`), so a dispatcher cannot replay an event into another
   edition without carrying its identity.
4. **Merchandising store checks** — the only in-code edition/tenant discriminator in the module
   (`CampaignCartPriceAuthority.cs:55-68`, `MerchandisingCampaignDirectory.cs:174-176`).
5. **Architecture guard test** — pins crate dependencies so isolation cannot be bypassed by adding a
   foreign reference (`PromotionArchitectureGuardTests.cs:35-48, 50-60, 62-74`).

**What is NOT enforced:** `promotion.promotions` has no tenant column, and every directory method
discards its tenant argument (`PromotionDirectory.cs:141, 157, 180, 229, 255, 270, 284, 304, 316`).
Isolation therefore rests on point 1 alone. If a future deployment ever hosts two tenants in one
database, promotion rows would be shared with no filter — a §BC "cross-tenant leak" exposure that this
audit records rather than fixes (read-only task).

## 7. Ownership summary the design must keep

- `Promotion` is the only writer of `promotion.*`; every other module reads it through Contracts
  (`ICheckoutPromotionPort`, `IOfferPromotionReferenceReader`, `IMerchandisingCampaignQuery`,
  `ICampaignCartPriceAuthority`).
- `Order` is the only owner of the accepted commercial snapshot; `Promotion` must never re-read it to
  re-decide, and `Order` must never re-run current rules.
- `Pricing` owns price formation; `Promotion` consumes price quotes and never writes a price row — the
  single exception, merchandising campaign pricing, is expressed as a Pricing-owned port implemented by
  Promotion, so the write model stays in Pricing.
- The four new aggregates (`PromotionVersion`, `Coupon`, `PromotionRedemption`, `CampaignBudget`) plus
  funding allocation as a value on `PromotionVersion` are all Promotion-owned facts; none of them creates a
  new module, a new schema, or a new dependency edge outside the register in §3.

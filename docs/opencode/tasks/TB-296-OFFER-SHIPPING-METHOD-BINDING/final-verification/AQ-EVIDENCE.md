# AQ-01..08 independent evidence — final verification (candidate 92dcbe1b)

Host DLL `628247C3441DB97CAB6B987B5AA5F2ACB8D91F05B57FE940E9A17A5743CF6A76`; Next BUILD_ID `8A752RWq3xxOoOQg1i3Gm`; DB `tooba_alpha`; migration `20261128120000_AddOfferShippingMethods`.

| AQ | Outcome | Source / runtime evidence |
|---|---|---|
| AQ-01 Central multilingual | PASS | registry locale (`registry-locale-model.ts`); `messages-shipping.ts` resources; `ShippingOfferMethodLookup.ResolveLanguageIdAsync` uses `ILanguageLookup` + captured DB translations. Chromium: `/fa/` `dir=rtl`, `/en/` `dir=ltr` `lang=en-US` + English mode copy. |
| AQ-02 Backend layering | PASS | Domain `ShippingSelectionMode`/`OfferShippingMethod`; Application command/queries; Infrastructure config/migration/`OfferStore` atomic read; thin endpoints (`OfferFulfillmentAdminEndpoints`). Result/typed `SemanticError`; validator for transport shape. |
| AQ-03 Frontend layering | PASS | Routes compose `OfferWorkspace`; `admin-offer-api.ts` transport; `shipping-tab.tsx`/`shipping-tab-connected.tsx` presentation; shared `offer-actions.ts`/`offer-create-and-apply.ts`. |
| AQ-04 CQRS | PASS | Real MediatR command/queries; command-only writes; read query no writes; revision guard + single SaveChanges; endpoint `ISender`. |
| AQ-05 Component reuse | PASS | `SearchableSelect` (viewport-constrained popup), `SectionTitle`/`Note`, shared card/field/tokens, shared Save/MessageBox. |
| AQ-06 Folder/namespace | PASS | Changes confined to `Modules/Offer`, `Modules/Shipping`, `Modules/Order`, `lib/offer-workspace`; no moves or deep cross-feature imports. |
| AQ-07 Size/cohesion | PASS (scoped) | `offer-workspace.tsx` 799, `messages.ts` 794, new shipping files small (<800). `test:architecture` remains 27 size / 23 folder / 9 flat, identical to the pre-change baseline; no shipping file is in any violation list. Mount 31/31, admin-api 7/7. |
| AQ-08 Module separation | PASS | Offer Application references `Tooba.Shipping.Contracts` only; Order uses Offer/Shipping Contracts; no foreign DbContext/project reference; no Host business code. Mechanical compile fix from prior handoff (`using Tooba.Order.Application.Storefront`) remains the only non-contract edit. |

## Guard comparison (baseline vs candidate)
- `OrderStorefrontArchitectureGuardTests.Application_storefront_uses_contracts_only_no_foreign_application`: **PASS** now (previous `DateTimeOffset.UtcNow` removed by architect repair).
- `StorefrontCapturedSelectionWriterTests.Partial_group_coverage_is_refused`: **PASS** now (architect repair).
- `StorefrontShippingPackagingChargeBoundaryTests.Packaging_is_confined_to_the_default_off_operational_shadow`: **FAIL**, pre-existing unrelated files containing “Packaging” (Models/Ports/Services/Captured…); not introduced by this goal. Full stack: `order-targeted-tests.log`.
- Relational suites (`TOOBA_TB231_ORDER_POSTGRES`, `TOOBA_TB214_POSTGRES`, `TOOBA_TB190R1_POSTGRES`) remain environment-gated; no new DB/Testcontainers authorized.

## Blocking product findings (architect-owned)
1. **SHIP-16**: service-level published capture (binding `post`, `option_code NULL`) maps to canonical code `post`, while the legacy storefront option methods are `post:standard`/`post:express`. `StorefrontOfferShippingRestrictions` therefore does not let Automatic expose option methods under a service-level capture. Evidence: admin candidates `{post, tipax:express}`, served projection `{tipax:express}`.
2. **SHIP-18**: `LoadEligibleMethodsAsync` filters the served list with `StorefrontOfferShippingEligibility.AllowsAny` (cart-wide union). For two same-seller offers with disjoint allowlists the preview shows `tipax:express`, while selection/checkout correctly reject with `shipping.method.unavailable`. Preview must be the group intersection (or unavailable), never a union.

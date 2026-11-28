# AQ-01..08 independent evidence — final verification (candidate 7f60c9d9)

| AQ | Outcome | Source / runtime evidence |
|---|---|---|
| AQ-01 Central multilingual | PASS | `src/frontend/lib/offer-workspace/messages.ts` + `messages-shipping.ts` (resource copy); `src/frontend/lib/i18n/registry-locale-model.ts` registry direction/code; `ShippingOfferMethodLookup.ResolveLanguageIdAsync` reads active language via `ILanguageLookup` and the captured DB translation. Playwright: `/fa/` root `dir=rtl`, `/en/` root `dir=ltr`, `lang=en-US`, English mode copy. No feature-local locale authority or URL override introduced. |
| AQ-02 Backend layering | PASS | Domain `ShippingSelectionMode` + `OfferShippingMethod`; Application `AssignOfferFulfillmentCommand`/`GetOfferShippingMethodsQuery`; Infrastructure config/migration/`OfferStore`; Endpoints `OfferFulfillmentAdminEndpoints` thin (authorize→read body/query→`ISender`→`ApiResponseFactory`). Result/typed `SemanticError` used; validator covers transport shape. |
| AQ-03 Frontend layering | PASS | Routes compose `OfferWorkspace`; `admin-offer-api.ts` owns transport; `shipping-tab.tsx` / `shipping-tab-connected.tsx` own presentation; no raw fetch in route/presentation. Shared create/edit orchestration (`offer-actions.ts`, `offer-create-and-apply.ts`). |
| AQ-04 CQRS | PASS | Real MediatR command/queries; command mutates, query read-only; presence-aware mode/ids; revision guard + one SaveChanges; endpoints dispatch through `ISender`. No DB write in read query. |
| AQ-05 Component reuse | PASS | `SearchableSelect` (popup constrained in `540425c64`), `SectionTitle`/`Note`, existing card/field/token CSS, shared workspace Save/MessageBox. No duplicate notification/grid/localization system. |
| AQ-06 Folder/namespace ownership | PASS | Changed paths stay under `Modules/Offer`, `Modules/Shipping`, `Modules/Order`, and `lib/offer-workspace`; no moves or deep cross-feature imports. |
| AQ-07 Size/cohesion | PASS (scoped) | New/changed FE files under 800: `offer-workspace.tsx` 799, `messages.ts` 794, new `messages-shipping.ts`/`shipping-tab-connected.tsx`/`use-offer-shipping-methods.ts`/`shipping-tab.module.css`/`empty-draft.ts` small. Offer mount 31/31 pass. `test:architecture` still reports 27 size / 23 folder / 9 flat-folder violations that are pre-existing unrelated files (none of the new shipping files). |
| AQ-08 Module separation / clean Host | PASS | Offer Application references `Tooba.Shipping.Contracts` (Contracts only); Order uses `Tooba.Offer.Contracts`/`Tooba.Shipping.Contracts`; no foreign DbContext/project reference. Host has no new business code. Mechanical compile fix: added `using Tooba.Order.Application.Storefront;` to `CheckoutDirectory.CapturedAcceptance.cs` (own module). |

## Known failing guards (reported, not repaired)
- `OrderStorefrontArchitectureGuardTests.Application_storefront_uses_contracts_only_no_foreign_application` fails on a pre-existing `DateTimeOffset.UtcNow` in `StorefrontCapturedPreviewPlanner.cs` (not introduced by this goal).
- `StorefrontShippingPackagingChargeBoundaryTests.Packaging_is_confined_to_the_default_off_operational_shadow` fails on pre-existing files containing “Packaging”.
- `StorefrontCapturedSelectionWriterTests.Partial_group_coverage_is_refused` returns `slot_unavailable` instead of `intent_invalid`; flagged for architect (possible ordering regression).
- Order/Shipping relational suites require unprovisioned disposable DBs (`TOOBA_TB231_ORDER_POSTGRES`, `TOOBA_TB214_POSTGRES`, `TOOBA_TB190R1_POSTGRES`) — not authorized by DEV policy.

# AQ-01..08 independent evidence — final verification (candidate 5f96c5b2)

Host DLL `F6E45B1E4C7D8CDE0AA0C52ABD5E806FF1C1A5CD5EBC67D9A290C7B4A3DF0E3F`; Next BUILD_ID `XzsnPYzKMQrgeTKzSwIt7`; DB `tooba_alpha`; migration `20261128120000_AddOfferShippingMethods`.

| AQ | Outcome | Source / runtime evidence |
|---|---|---|
| AQ-01 Central multilingual | PASS | registry locale; `messages-shipping.ts`; `ShippingOfferMethodLookup.ResolveLanguageIdAsync` uses `ILanguageLookup` + captured DB translations. Chromium: FA RTL, EN LTR/lang=en-US + English copy. |
| AQ-02 Backend layering | PASS | Domain `ShippingSelectionMode`/`OfferShippingMethod`; Application command/queries; Infrastructure config/migration/atomic `OfferStore`; thin endpoints. Result/typed `SemanticError`; validator for shape. |
| AQ-03 Frontend layering | PASS | Routes compose `OfferWorkspace`; `admin-offer-api.ts` transport; `shipping-tab*` presentation; shared create/edit orchestration. |
| AQ-04 CQRS | PASS | Real MediatR command/queries; command-only writes; read query no writes; revision guard + one SaveChanges; `ISender` dispatcher. |
| AQ-05 Component reuse | PASS | `SearchableSelect` (viewport-constrained), `SectionTitle`/`Note`, shared card/field/tokens, shared Save/MessageBox. |
| AQ-06 Folder/namespace | PASS | Changes confined to `Modules/Offer`, `Modules/Shipping`, `Modules/Order`, `lib/offer-workspace`; no moves/deep imports. |
| AQ-07 Size/cohesion | PASS (scoped) | `offer-workspace.tsx` 799, `messages.ts` 794, new shipping files small. `test:architecture` 27/23/9 identical to pre-change baseline; `storefront-shipping*.tsx` pre-existing and shrank (868<870, 1435<1436); no new shipping violation. Mount 31/31, admin-api 7/7. |
| AQ-08 Module separation | PASS | Offer Application uses `Tooba.Shipping.Contracts` only; Order uses Offer/Shipping Contracts; no foreign DbContext/project reference; no Host business code. |

## Guard comparison (baseline vs candidate)
- `OrderStorefrontArchitectureGuardTests.Application_storefront_uses_contracts_only_no_foreign_application`: **PASS**.
- `StorefrontCapturedSelectionWriterTests.Partial_group_coverage_is_refused`: **PASS**.
- `StorefrontOfferShippingEligibilityTests`: **PASS** (4 tests incl. service-level identity and seller-group intersection).
- Full `Storefront` filter: 37 failures = 36 disposable-DB-gated (`TOOBA_TB231/TB214/TB190R1`) + 1 pre-existing `Packaging_is_confined…` source-scan guard; **zero shipping-restriction failures**.
- Relational suites remain environment-gated; no new DB/Testcontainers authorized.

## Resolved architect findings
- **SHIP-16**: service-level `post` now appears as its own exact served binding; Automatic projection equals `{post, tipax:express}` and heavy type equals `{post:standard}`. Future-publication subcase remains NOT_RUN (needs a new Shipping publication; no unpublished standard option snapshot).
- **SHIP-18**: served preview now uses `AllowsAnyGroup` over complete seller groups; disjoint same-seller group yields an empty preview and selection rejects with `shipping.method.unavailable`.
- **SHIP-19**: saved draft revalidated at `/shipping/commit` against the current allowlist (400 `shipping.method.unavailable`, zero order lines).

# TB-296 final verification — status (candidate 92dcbe1b)

## Environment
- Host 5088: `.tmp-shipping-host/Tooba.Host.exe`, DLL SHA256 `628247C3441DB97CAB6B987B5AA5F2ACB8D91F05B57FE940E9A17A5743CF6A76`, `/health` 200.
- Next 3000: BUILD_ID `8A752RWq3xxOoOQg1i3Gm`; `/fa/admin/offers/{id}?tab=shipping` and `/en/...` 200.
- DB `tooba_alpha`; migration `20261128120000_AddOfferShippingMethods` applied; backup `tooba_alpha_final_pre.dump` SHA256 `BD2FB4F8EDE3E7DDFF4F13B0CA8724F27B07B74FCE3C445D5F50C08F8542E728`.

## Results
PASS: SHIP-01,02,03,04,05,06,07,08,09,10,11,12,13,14,15,17,19,20,21,22,23,24,25,26.
FAIL: SHIP-16, SHIP-18 (product defects; architect-owned).
NOT_RUN: none of the 26; relational-only suites remain environment-gated separately.

## Blocking findings (root cause)
1. **SHIP-16 — service-level capture/option-method mapping.**
   `shipping.authoring_drafts` has a service-level capture (`service_code=post`, `option_code=NULL`) published as method identity `01a16eeb-…`. `StorefrontOfferShippingRestrictions` maps it to code `post`; the served legacy methods are `post:standard`/`post:express`. Result: Automatic (and any Specific set containing it) cannot expose the `post:<option>` methods. Observed: `projectionMethods=["tipax:express"]` while admin candidates are `[01a16eeb (post), 01a1cd43 (tipax:express)]`.
2. **SHIP-18 — preview union instead of group intersection.**
   `StorefrontShippingService.LoadEligibleMethodsAsync` filters with `StorefrontOfferShippingEligibility.AllowsAny` (cart-wide union). Two same-seller offers with allowlists `[tipax:express]` and `[post]` produce a preview containing `tipax:express`; the real selection correctly rejects with `shipping.method.unavailable`. The preview must be the group intersection (or unavailable), never a union.

## Evidence
- `SHIP-LEDGER.json` (all 26 IDs), `shipping-ledger-api.json`, `shipping-ledger-storefront.json`, `shipping-ledger-extra.json`, `shipping-ledger-rate.json`, `shipping-ledger-ui.json`.
- Scripts/logs: `verify-api.cjs`, `verify-storefront.cjs`, `verify-extra.cjs`, `verify-rate.cjs`, `verify-ui.cjs` + `.log`.
- Guards: `order-targeted-tests.log` (Packaging pre-existing failure; corrected writer/architecture pass), `architecture-v3.log` (27/23/9 identical to pre-change baseline; no shipping file), `openspec-strict-v3.log` (valid).
- No product code changed in this verification turn. Fixtures/carts/users/orders cleaned (0|0|0) and demo offers restored (mode NULL, 0 links, 0 recent history).

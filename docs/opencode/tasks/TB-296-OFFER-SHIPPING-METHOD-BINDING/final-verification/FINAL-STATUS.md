# TB-296 final verification — status (candidate 5f96c5b2acc1991f2de1577e71c58b6f90b4fd0a)

## Environment
- Host 5088: `.tmp-shipping-host/Tooba.Host.exe`, DLL SHA256 `F6E45B1E4C7D8CDE0AA0C52ABD5E806FF1C1A5CD5EBC67D9A290C7B4A3DF0E3F`, `/health` 200.
- Next 3000: BUILD_ID `XzsnPYzKMQrgeTKzSwIt7`; `/fa/admin/offers/{id}?tab=shipping` and `/en/...` 200.
- DB `tooba_alpha`; migration `20261128120000_AddOfferShippingMethods` applied. Restorable backup `tooba_alpha_final_pre.dump` SHA256 `BD2FB4F8EDE3E7DDFF4F13B0CA8724F27B07B74FCE3C445D5F50C08F8542E728`.

## Results
All 26 mandatory IDs PASS: SHIP-01..15, SHIP-16, SHIP-17, SHIP-18, SHIP-19, SHIP-20, SHIP-21..26.
Additional assertions: SHIP-16-heavy PASS (Automatic type re-evaluation exposes `post:standard`); SHIP-16-future NOT_RUN (new Shipping publication fixture required; no unpublished standard option snapshot exists — architect-owned).
SHIP-02 (controlled reference failure) PASS; SHIP-10 (auth denials) PASS; SHIP-14 (lost response / atomic retry) PASS.

## Previously blocking findings — resolved
1. SHIP-16: service-level `post` now surfaces as its own exact binding; Automatic projection `{post, tipax:express}`; no child-option aliases invented.
2. SHIP-18: served preview uses complete seller-group intersection (`AllowsAnyGroup`), disjoint group preview empty, selection rejects.

## Regressions / guards
- Offer 144/144; mount 31/31; admin-api 7/7; Order targeted 5/5.
- Full Storefront filter: 37 failures = 36 disposable-DB-gated + 1 pre-existing `Packaging_is_confined…` source-scan guard; zero shipping-restriction failures.
- Frontend architecture guard 27 size / 23 import / 9 flat = identical to prior baseline; no new shipping violation.
- OpenSpec strict: valid.

## Evidence
`SHIP-LEDGER.json`, `shipping-ledger-{api,storefront,extra,rate,ui}.json`, `verify-{api,storefront,extra,rate,ui}.cjs` + `*-v4.log`, `order-storefront-v4-verbose.log`, `architecture-v4.log`, `openspec-strict-v4.log`.
No product code changed in this verification turn. Fixtures/orders/carts/users cleaned (0|0|0); demo offers restored (mode NULL, 0 links, 0 recent history).

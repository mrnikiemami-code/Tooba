# TB-296 remaining-only report (R2)

Candidate `2ee402e0` (unchanged), worker HEAD `7a4a6ede`; deployed Host DLL `A6583BF3…`, Next `raG94w1…`, `tooba_alpha`, health/routes 200.

## Remaining results
- **C01 PASS** — real Chromium Draft and Active creation using the preverified free seller/product/variant; Draft readback (seller/variant/SKU, Created history); Active readback with price 100000, onHand 5 and `status=Active` history.
- **C02 PASS** — real Chromium edit Draft→Active after price/inventory writes (readback + status history); external revision advance then save leaves status Draft and zero activation history.
- **C03 PARTIAL** — admin policy/bounds already PASS (R1); authorized seller read `/v1/seller/offers/return-policy` 200; seller create 403 `seller.authorization.denied` (existing grant is read-only; no grant created), so positive seller create/bounds NOT_RUN.
- **C04 PARTIAL** — page/pageSize/search/off-page selected hydration/malformed-page PASS (R1); 101+ scale NOT_RUN (only 2 published methods; no authorized 101+ fixture).
- **C05 PASS_SCOPED** — real isolated two-line same-seller cart with `post` + `tipax:express`: draft persisted 2 distinct groups and exact line membership; checkout 200 persisted 2 distinct order groups/lines; rejected replacement left complete `to_jsonb` root/groups/lines identical; concurrent replacement one 200 / one `storefront.captured_selection.stale`. First-flush rollback regression NOT_RUN: `TOOBA_TB231_ORDER_POSTGRES` and 127.0.0.1:15433 absent; never pointed at shared DEV.
- **C06 PARTIAL** — SingleStore capability false and Platform allocation 403/no rows/unchanged quantity; Marketplace positive NOT_RUN (no edition toggle).
- **C07 PARTIAL** — seller own shipping read exact own id 200 and cross-owner 404; dirty create locale switch/reload preserved SKU/variant with LTR/en-US; FA RTL/keyboard/Escape/390×844 from R1. Future publication, withdrawal checkout, paid history and post-mutation rollback NOT_RUN (no owned fixture/target).
- **C08 PASS_SCOPED** — product unchanged, so R1 receipts remain (SHIP-01..26, Offer 144, affected Order 16, mount 31, contract 24, admin-api 7, OpenSpec strict, FE architecture 27/23/9 baseline); full Storefront 72 = 71 disposable-DB-gated + 1 pre-existing Packaging guard. New transaction regression counted NOT_RUN.

## Cleanup
All R2 offers/carts/users/history removed (0); pre-existing UAT offer `8eac3445` untouched. No new DB/host, no edition toggle, no permission grant, no screenshots, no Discount.

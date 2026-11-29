# TB-296 Offer row actions / guarded deletion — final acceptance

Candidate HEAD `0501a5ebc62cef1b9895d5be7a14e9fc2626aeec` + this implementation.
Host 5088 DLL `BC8466194D2F6EEA22FCD90B08886316E824505B824C6E39F10A290EB75E34DD`; Next 3000 BUILD_ID `SUtUcakVA3hjChOwmixwD`; DB `tooba_alpha`.
Applied migrations: `20261129120000_RecordOfferUsageFacts` (Cart), `20261129130000_OfferDeletionReferenceFence`, `20261129140000_ActivateNewOfferDeletionCoverage`.

## Implemented
- Forward-only coverage activation for NEW Offers (`coverage_epoch=1` at creation); existing rows stay 0/unknown.
- Cart admission through `IOfferReferenceProtection` before a line is persisted; refusal aborts the cart write.
- Owning-module reference readers: Order, Pricing, Inventory, Promotion, plus existing Cart positive evidence.
- Physical delete kernel: owner + exact revision CAS + fence lock + receipt + identity resurrection guard.
- Authenticated single and bulk delete endpoints for admin (`product.edit`) and seller (own edit authority); per-item bulk results, dedup, ≤100.
- Admin/Seller grids: View/Eye (`?view=1`), Edit/Pencil, red Trash; 64px row; independent Variant column; toolbar-only bulk Delete; MessageBox confirmation; success/error feedback; refresh token.

## D01–D14
| ID | Result | Evidence |
|---|---|---|
| D01 | PASS | Bare Draft physical delete, receipt, history preserved, no shared data change (`verify-deletion.log`). |
| D02 | PASS | Bare Active physical delete. |
| D03 | PASS | Current cart line: Cart admission sets `protected_at`, delete 409 `offer.delete.protected`, Offer exists. |
| D04 | PASS | Line removed; `cart.offer_usage_facts` remains; delete still refused. |
| D05 | PASS | Existing durable order line: delete refused 409; order lines/history unchanged. |
| D06 | PASS | Price fact: delete refused 409; Offer/price retained. |
| D07 | PASS | Concurrent add-to-cart vs delete: add won, delete refused, one line, no dangling reference. |
| D08 | PASS | Stale revision 409, correct delete 200, exact replay 200 `replayed`, unauthenticated 401, cross-seller 404 and Offer retained. |
| D09 | PASS | Mixed bulk 200 with not_found/failed-protected/deleted; duplicate deduped to 3 rows; 101 items → 400. |
| D10 | PASS | 3 circular actions on every row; View read-only (no save/submit, 7 tabs, read-only fields); Edit has save; UI single delete via MessageBox → green success + physical absence. |
| D11 | PARTIAL | Toolbar-only bulk Delete button (1, no footer duplicate) and MessageBox confirmation exercised/cancelled; execution semantics validated through D09 HTTP, not a full mixed UI bulk run. |
| D12 | PASS | 64px row, independent `تنوع` header, FA RTL, EN LTR, 390×844 grid fits. |
| D13 | NOT_RUN | Offer pending-save green Toast not executed in this run. |
| D14 | PARTIAL | Backend build, frontend typecheck/build, Offer 144/144, Cart 29/29, OpenSpec strict PASS; FE architecture guard reports 31 size vs 27 baseline (new `admin-offer-api.ts` 811, `seller-api.ts` growth, plus pre-existing mount/authoring files) — not weakened. |

## Cleanup
All `TB296-…DEL…` Offers, carts and users removed (0/0). No new DB/host, no grants, no edition toggle, no screenshots, no Discount.

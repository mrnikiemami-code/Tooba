# TB-296 final closure — candidate da27ff713

Required HEAD `da27ff7133c20ad3731aad5f9fbb7f60b5b19669`; no product-code changes by worker.
Host 5088 DLL `68752E5A1EDA943854A2D74261B6363D1A7AAABF935327ACA23B1C657AAE2493`; Next `ac-CMfMY4dM1yA5SO-8ar`; DB `tooba_alpha`.
Backup `/tmp/tb296final4/pre.dump` SHA256 `441d4c9262ad7199c7d7ee817927547ef29b0fce13b93fafcff77ae1b796d550`.
Migrations 150000/160000 already applied; schema preflight previously PASS and unaffected (contract-folder-only change).

## Build
Backend Rebuild PASS; frontend typecheck + build PASS; test-only `fixture-cli` built once. Host/Next healthy 200.

## Scoped remaining results (fresh on this commit)
| ID | Result | Evidence |
|---|---|---|
| D05 | PASS | `verify-final-order.log`: real tax fixture; checkout PendingPayment, Paid (fake gateway), Cancelled; durable order facts; delete denied 409 `offer.delete.protected` with no mutation. |
| D06 | PASS (positive allocation NOT_RUN) | `verify-final-owner-references.log`: tax-only, promotion-only, membership, reservation/consumption PASS; SingleStore allocation denial PASS (403 `inventory.location.not_eligible`); Marketplace-positive NOT_RUN (SingleStore; no edition spoof). |
| D07 supplemental | PASS | `verify-final-order.log`: real Cart add/delete and Checkout commit/delete races on an already-protected sellable Offer (protected invariant, not isolated fence race). Prior isolated price/delete race PASS preserved. |
| D10 admin | PASS | `verify-final-ui.log`: seven tabs, zero write controls, no writes, Edit works. |
| D10 seller | **FAIL** | `verify-final-seller.log`: seller read-only view (`?view=1`) exposes 5 `offer-save` controls (line 39 assertion `actual 5, expected 0`); seller view contract is not read-only. No grants; seller edit not reached. |
| D11 | PASS | `verify-final-ui.log`: strengthened mixed bulk 2 rows (deleted + protected), one toolbar request, cancel/reopen, failed row retained with per-row reason, success deselected, Toast + MessageBox. Previous FAIL superseded by architect fix. |
| D12 | PASS | `verify-final-ui.log`: 390 mobile document width 390; prior 64px/variant/FA-EN/saved-view-export PASS preserved. |
| D13 | PASS | `verify-final-ui.log`: real SKU PATCH, PG readback, one green localized Toast, repeat, no-op no Toast/no write. |
| D14 | PASS (affected) | Offer 147/147, Cart 29/29, Inventory 53/53, Promotion 44/44 (contract-layout guards now pass), frontend deletion/mount/grid 41/41, typecheck/build, OpenSpec strict. FE architecture guard still 26/23/9 size/import/folder failures, all pre-existing unrelated files; no task-introduced guard failure and no baseline change. |

Preserved prior PASS (not rerun per scoped instruction): D01, D02, D03, D04, D08, D09.
Only test-harness edit: `verify-final-seller.cjs` made seller Edit optional after an existing permission boundary; the read-only assertion was not weakened and fails independently.

## Cleanup
0 `TB296-FINAL-*` Offers, 0 recent carts, 0 recent history. No screenshots, no new DB/host, no grants, no edition toggle, no architecture change.

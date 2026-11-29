# TB-296 final candidate c5415424a — build & acceptance run

Candidate `c5415424a2b87be3d4f2fa8a3b1e453659bbd081`.
Host 5088 DLL `F03515153451D5733CC6EFDD9EA58CBAA94F010F51BD576CD2DDE75E54352E08`; Next BUILD_ID `sNYwkhYS-P3a_hoiMC-Tl`; DB `tooba_alpha`.
Pre-migration backup `/tmp/tb296final3/pre.dump` SHA256 `260e281625ff5be7ecd697e87b99bb54fa9ac7f7aa7b265e13d861f8b2693d95`.
Migrations applied: `20261129150000_QuarantineUncertifiedDeletionCoverage`, `20261129160000_ActivateGuardedReferenceAdmission`.
Preflight `reference-schema-preflight-final.log` PASS: no unexpected `offer_id` field; coverage only epoch 0 (3327) and 1 (2); new Offers use epoch 2.

## Build
- Backend `-t:Rebuild`: PASS after **mechanical XML-doc-only** additions (`/// <inheritdoc />`) on the two new migration `Up`/`Down` overrides (CS1591); no behavior change.
- Frontend `npm ci`, `npm run typecheck`, `npm run build`: PASS (BUILD_ID above).

## D01–D14
| ID | Result | Evidence |
|---|---|---|
| D01 | PASS | New epoch-2 Draft physically deleted; history/receipt retained; no price. |
| D02 | PASS | New epoch-2 Active + one Offer-owned shipping link; delete 200, link cascaded, history retained (revision refreshed after link write). |
| D03 | PASS | Cart current line protects; `offer.delete.protected`; offer remains. |
| D04 | PASS | Line removed; `cart.offer_usage_facts` remains; delete still protected. |
| D05 | NOT_RUN | Real order blocked by missing synthetic tax classification: commit 409 `checkout.tax.unavailable`, 0 order lines. Durable Order admission covered by `DurableReferenceAdmissionTests` (Offer 147). |
| D06 | PARTIAL | HTTP isolated price-only and position-only both protect; allocation/reservation/promotion/tax admission covered by the six-boundary `DurableReferenceAdmissionTests`, not each as isolated HTTP. |
| D07 | PASS | `verify-final-race.cjs`: price-first refuses delete; delete-first/replay; late price refused; concurrent one winner. |
| D08 | PASS | Stale 409, delete 200, replay 200, unauth 401, cross-seller 404, view-only 403, offer retained. |
| D09 | PASS | Bulk 3 rows: replayed, protected failure, deleted; duplicate deduped; exact cleanup. |
| D10 | PARTIAL | Admin 7 tabs read-only/no writes, dirty edit preserved, Edit save PASS (prepared UI reached D13); seller traversal NOT_RUN (no seller-session UI fixture in prepared scripts). |
| D11 | **FAIL** | Prepared UI mixed bulk HTTP 2 rows correct (deleted/protected, feedback reasons); assertion `failed selection was lost` — protected row remains in grid but `aria-selected=true` is not retained. Architect-owned UI defect. |
| D12 | PASS | `verify-final-d12.log`: 64px, separate `تنوع`, FA RTL, EN LTR, saved view/export present, 390 mobile document width 390. |
| D13 | PASS | `verify-final-ui.log`: real PATCH, one green localized Toast, persisted SKU, repeat, no-op no Toast/no write. |
| D14 | PARTIAL | Offer 147/147, Cart 29/29, Pricing 20/20, Tax 11/11; Inventory 52/53 and Promotion 43/44 fail **task-introduced physical-layout guards** (new reader files under `Inventory.Infrastructure/Directories` and `Promotion.Infrastructure/Adapters` not in the guards' allowed folders); FE architecture 26 size/import/folder failures all pre-existing unrelated files; OpenSpec strict valid. No guard/baseline weakened. |

## Cleanup
`CLEANUP PASS` (0 residual final fixtures; carts 0). Historical positive `cart.offer_usage_facts` retained. No screenshots, no new DB/host, no grant/edition toggle.

# TB-296 closure verification report

Candidate: `e2c21dee4da3615acd8f328cc95197e329c9bfae`
Host 5088 `.tmp-shipping-host/Tooba.Host.exe` DLL SHA256 `8FDB567D38E431101D83E488B8E40FBDAE4B5EDE692F0EAF4C1895B7602F238E`; `/health` 200.
Next 3000 BUILD_ID `FVimMvB66-ZZ0khAhfEI2`; `/fa` and admin routes 200.
DB `tooba_alpha` (existing only); migration `20261128120000_AddOfferShippingMethods` already applied.

## Build
- Backend rebuild succeeded after one **mechanical XML-comment** compile fix in
  `OfferShippingMethodQueriesValidators.cs` (CS1591 only; no semantic change).
- Frontend typecheck and production build succeeded.

## C01–C08
| ID | Result | Evidence / cause |
|---|---|---|
| C01 | NOT_RUN | Real browser create Active/Draft flow not automated this turn; Offer mount suite 31/31 covers staged save/activate/readback. Exact cause: no completed real-UI create receipt. |
| C02 | NOT_RUN | Real failed-owner-write activation deferral not automated this turn; mount suite covers partial-create/recovery and draft retained. |
| C03 | PARTIAL | Admin policy 200 `{default 7, override true, 1..30, nonreturnable true}`; invalid Custom 9999 → 400 `offer.return_policy.custom_window_out_of_range` with 0 offers written; valid Custom 5 → 201 and readback 5. Seller policy read 403 `seller.authorization.denied` — **no seller user linked to any seller party**; creating a grant is prohibited. |
| C04 | PASS | pageSize=1 returns 1 of totalCount 2; page 2 returns the other; search=tipax returns 1; create-surface `includeId=post` hydrates `selectedMethods` outside the search page; malformed pageSize 101 → 400; FA labels (`پیشتاز`, type `عادی`). **100+ scale NOT_RUN**: only 2 published standard methods exist. |
| C05 | NOT_RUN | Explicit same-seller distinct groups could not be completed: only one usable priced option-level method (`tipax:express`); service-level `post` selection returns 400 `shipping.rejected`. **Finding:** that rejected request still persisted one draft group (`tipax:express`) before failing — selection is not atomic on this path. Reference `shipping-ledger-storefront.json` C05. |
| C06 | PASS (scoped) | `creation-capabilities.canStagePlatformOfferedQuantity=false` (SingleStore); Platform allocation → 403 `inventory.location.not_eligible`, 0 allocation rows, offered quantity unchanged. Positive Marketplace case **NOT_RUN** (DEV is SingleStore). |
| C07 | PARTIAL | FA RTL / EN LTR `lang=en-US` / picker keyboard/Escape / 390×844 popup within viewport all PASS (SHIP-21/22/23); seller read-only own selection NOT_RUN (same no-seller-actor cause); future publication, withdrawal-fails-checkout, paid-history, and post-mutation transaction rollback NOT_RUN (no eligible fixture/publication and no fault-injection seam; SHIP-14 lost response is not rollback evidence). |
| C08 | PARTIAL | SHIP-01..26 PASS on this candidate (SHIP-08 uses a pre/post baseline because offer `8eac3445` is legitimately Specific). Offer 144/144; Order targeted 5/5; mount 31/31; admin-api 7/7; new contract tests 24/24. Full Storefront filter 37 fails = 36 disposable-DB gated + 1 pre-existing Packaging source guard (identical prior receipt). FE architecture 27/23/9 = prior baseline. OpenSpec strict valid for both changes. Immutable matrices historically PASS; no new environment/waiver. Formal architect gate remains architect-owned. |

## Cleanup / residual
- All closure fixtures removed: `TB296-CL-*` offers 0; recent carts 0; recent users 0; no recent history on demo offers.
- Pre-existing UAT offer `8eac3445` (SKU 1214) remains Specific with 2 links and 3 history rows — **not ours**; unchanged.
- No new DB, no screenshots, no permission grant, no Discount work.

## Blocking gaps for a full PASS
1. No seller user linked to a seller party → C03 seller policy and C07 seller own read cannot be exercised without a prohibited grant.
2. DEV has only one usable priced option-level method for a type → C04 100+ scale and C05 same-seller distinct groups cannot be formed; C05 also exposes a non-atomic partial group write on rejection.
3. C01/C02 real-UI create/failure receipts and C07 future-publication/withdrawal/paid-history/rollback fixtures remain unexecuted.

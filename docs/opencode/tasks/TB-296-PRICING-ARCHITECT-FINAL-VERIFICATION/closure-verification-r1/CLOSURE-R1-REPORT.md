# TB-296 closure R1 report

Candidate: `2ee402e0a5ce963503d3929dee1412bdbab9024d` (contains `9f9b18f3e36db48aae9148470b4649892b99566b`).
Host 5088: `.tmp-shipping-host/Tooba.Host.exe`, DLL SHA256 `A6583BF363355D33BEB9983D717ADD3E50FBB62FB0AA4080CDFE6195DBA1276A`, `/health` 200.
Next 3000: BUILD_ID `raG94w1kxO9Amwy8yKukH`; `/fa` and admin routes 200.
DB: existing `tooba_alpha` only; migration `20261128120000_AddOfferShippingMethods` applied.

## Build
- Backend `-t:Rebuild`: 0 errors. Frontend `tsc --noEmit` + `next build`: success.
- No product edits this turn. Previous `088a7b91` evidence retained; new receipts are in this directory only.

## C01–C08
| ID | Result | Evidence |
|---|---|---|
| C01 | NOT_RUN | Real Chromium create reached seller/product/variant selection and Draft form, but the selected existing variant opened the existing-offer dialog and blocked Save; no controlled free variant/fixture. Raw: `verify-c01-ui.log`, `c01-ui-ledger.json`. Mount suite remains historical only. |
| C02 | NOT_RUN | Same real-UI fixture limitation; no completed owner-write rejection before activation receipt. |
| C03 | PARTIAL | Admin policy 200 (default 7 / override true / 1..30 / nonreturnable true); invalid Custom 9999 → 400 `offer.return_policy.custom_window_out_of_range` with 0 offers; valid Custom 5 → 201 readback. Seller policy 403 `seller.authorization.denied` — no seller user linked to a seller party; grant prohibited. |
| C04 | PASS | pageSize=1 → 1 of totalCount 2; page 2 other id; search tipax → 1; create-surface `includeId=post` hydrates off-page selected id; pageSize 101 → 400; FA labels + type label. **101+ scale NOT_RUN** (2 published methods). |
| C05 | PASS (scoped) | Real isolated two-line same-seller cart with two distinct priced methods: selection 200, draft 2 distinct groups (`post`, `tipax:express`), checkout 200, order 2 distinct groups; exact line IDs `lineA`/`lineB` recorded. Rejected replacement 400 `shipping.method.unavailable` left root/groups/lines/revision identical (`C05-reject-atomic`). Concurrent replacement: one 200, one `storefront.captured_selection.stale`, one group (`C05-stale-concurrent`). **Rollback-after-first-flush NOT_RUN**: `Legacy_replacement_rolls_back_after_the_first_flush` requires `TOOBA_TB231_ORDER_POSTGRES` (127.0.0.1:15433/order_tb231), absent; never pointed at DEV. Historical C05 raw FAIL in the old directory untouched. |
| C06 | PASS (scoped) | SingleStore `canStagePlatformOfferedQuantity=false`; Platform allocation 403 `inventory.location.not_eligible`, 0 allocation rows, quantity unchanged. **Positive Marketplace NOT_RUN** (DEV is SingleStore; no edition bypass). |
| C07 | PARTIAL | FA RTL / EN LTR `lang=en-US` / keyboard+Escape / 390×844 popup within viewport PASS (SHIP-21/22/23, SHIP-02). Seller own read/cross-owner NOT_RUN (403, no seller user); future publication, withdrawal, paid history, post-mutation rollback NOT_RUN (no owned publication/paid fixture; relational target absent). |
| C08 | PASS (scoped) | SHIP-01..26 PASS on this candidate. Offer 144/144; Order affected 16/16 (continuity + eligibility + writer coverage + architecture); mount 31/31; contract 24/24; admin-api 7/7; TypeScript/build; OpenSpec strict both changes. Full Storefront filter 72 fails = 71 disposable-DB-gated + 1 pre-existing Packaging source guard (prior 37 = 36 + 1; +36 are the newly added relational tests, no product failure). FE architecture 27/23/9 = prior baseline. |

## Cleanup audit
- R1 offers/carts/users = 0; `C01-cleanup`, `C05-cleanup`, `SHIP-25-*`, `CLEANUP` all PASS.
- Pre-existing UAT offer `8eac3445` (SKU 1214, Specific, 2 links, 3 history rows) remains untouched.

## Outcome
Not all mandatory C01/C02/C07 positive cases are evidenced, so the task is **BLOCKED**, not PASS. C05 is positively proven for the two-line/two-method/checkout and rejected/stale atomicity; only the first-flush rollback regression is NOT_RUN due to the absent authorized relational target. No architecture acceptance is claimed.

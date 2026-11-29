# TB-296 consolidated architect closure register
Base: 2fe8fb869ecd97d4000bb59d59a8261b91ef1cac. Scope: Offer closure only, no Discount implementation, no unrelated refactor. Each row distinguishes source correction from runtime acceptance. Preserve prior evidence and immutable matrices.

| ID | Finding | Source state | Connected proof |
|---|---|---|---|
| C01 | First save Active/Draft | corrected 5dd0b3c | pending |
| C02 | Edit activation before owner writes | corrected in this commit: activation deferred until other intended writes and independent readback; use current revision, not a fresh conflicting one | pending |
| C03 | Return policy precreate authority | corrected: authenticated CQRS reference, shared strict parser/hook; new form no invented policy; fail-closed save; focused tests added | pending |
| C04 | Shipping options scale/paging | corrected bounded API page/search and selected-ID hydration, server-authoritative picker with more/retry; owner publication capture lookup now batches exact owner/binding reads with one joined query per owner; no per-binding DB round-trip | pending |
| C05 | Actual group semantics | corrected per existing SHIPPING-METHOD-GROUPING-UI-CONTRACT: shorthand retains group intersection; additive authoritative line choices for explicit separate seller+method groups, exact membership at selection/checkout; captured unchanged | pending |
| C06 | Offered allocation initial save | corrected: trusted Marketplace+Platform capability, no seller authority expansion, stage separate allocation after physical stock and verify before activation; focused test added | pending |
| C07 | Seller/locale/history/rollback/future publication evidence | seller scoped read-only selection and registry-backed labels corrected; other connected scenarios still pending | pending |
| C08 | Formal architecture and immutable gates | endpoint request manifest now includes all new queries including qualified names, input-bearing shipping queries have transport validators; focused selection conflict test added; formal execution pending | pending |

No claim of runtime PASS. Previous DEV 5088/3000/tooba_alpha only. No screenshots, no new DB, no weakened gates. No worker dispatched during source closure.

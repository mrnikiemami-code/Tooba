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

## Durable source checkpoints (do not repeat already committed repairs)
- C01: 5dd0b3c — initial Active/Draft intent and final activation/readback.
- C02: aceaaf4 — edit activation after owner writes; 84e6498 — additional baseline commercial facts and shipping selection conflict checks.
- C03: 6a8a13d — real return-policy CQRS reference and validation.
- C04: 37d863d — bounded options API and UI pagination; 11d17c6 — batch selected publication reads; 84e6498 — keyboard scroll and validators; this commit — registry type labels and malformed/paging parser tests.
- C05: c493746 — explicit same-seller distinct method groups, authoritative line membership and checkout revalidation; 84e6498 — extract parser from oversized API.
- C06: e652b4f — authorized initial offered allocation and independent readback.
- C07: 67efc9e — seller read-only exact-own selection; active registry method labels; this commit — active registry type translation and failed type-read distinction. Dirty-language recovery, positive seller create, future publication, atomic fault and historic paid-order evidence remain connected obligations, not certified.
- C08: 84e6498 — strengthened endpoint request manifest (21 real request names statically enumerated, including qualified names), shipping query validators and conflict regression. Formal execution remains pending.

Source inspection and successful remote commits only; no local build, provider execution, OpenSpec strict run, formal ledger/gate or owner UAT performed by architect in this session. New API paging is bounded but still enumerates selected publications for the owner before slicing; real large-list performance must be measured, not claimed as SQL-level paging. Existing unverified/failed cases remain open. No new seller mutation permission. Next action is the single consolidated build/verification in CLOSURE-VERIFICATION.md; no unrelated repair loop and no Discount implementation.

## Architect follow-up to 088a7b91
- C05 raw ledger is FAIL; summary NOT_RUN conflates positive-path lack of fixtures with a failed attempted scenario. Existing runner does not snapshot the draft before rejection and reuses an authenticated customer, so the observed group is not proof that the failed request wrote it. Preserve the raw result; do not label this causal claim certified.
- Independent source defect confirmed: legacy existing-draft selection performs two separate SaveChanges. This follow-up routes replacement through Order's existing transactional CAS/rollback boundary, with detached intent and no captured-evidence downgrade. Added relational failure-after-first-flush regression and updated continuity fake. Source-only; runtime proof pending.
- C04 and C06 are PARTIAL at full acceptance scope (100+ and positive Marketplace case absent). C01/C02 remain NOT_RUN; C03/C07/C08 remain partial. No blanket PASS.

## Architect review of R1 (b39515da; built product candidate 2ee402e0)
- Build and reported SHIP-01..26, Offer 144, affected Order 16, mount 31, contract 24, admin-api 7, and strict OpenSpec receipts reviewed; retain as scoped evidence, not blanket acceptance.
- C05 positive two-method same-seller selection/checkout and stale concurrent rejection observed. Rejected selection snapshot covers selected root fields and group/line identities, not all persisted fields; positive ledger records input line IDs and output method codes but not independent persisted per-group membership. Do not overclaim full-graph or exact membership evidence. Failure-after-first-flush test target missing; no provider rollback PASS.
- C01 raw UI FAIL (existing-offer dialog); runner selected first seller/product/variant, not a preverified unused combination. No demonstrated product defect; fix fixture choice, not uniqueness guard. C02 remains NOT_RUN.
- C03 seller, C04 101+ scale, C06 authorized Marketplace positive, C07 seller/publication/withdrawal/paid history/actual rollback still open. No unauthorized grants or global edition change. The prior 72 Storefront failures are reported as 71 environment-gated and one historical guard; do not classify as green.
- Decision: BLOCKED for full closure; no new product defect proven by R1. Do not rebuild unchanged product or rerun passing suites just to compensate for fixture absence. Next step is a bounded fixture/preflight and remaining-only verification, or explicit owner decision on limitations. Discount remains outside the closure scope. No new product edit in this review.

## Remaining-only preparation after R1
Added closure-remaining/remaining-preflight.cjs (read-only) and RUN-REMAINING.md. Both local bridge routes unavailable; no actual DEV preparation or run claimed. No product source changes or rebuild requested. Readiness distinguishes candidate discovery from acceptance; do not waive unresolved cases.

# S06 deterministic seller fixture — blocked preflight and exact plan

HEAD: `4f0ef4bace3a143377528399010a98437a1d6cfc`; branch `opencode/iso-agents-002`.
Status: **BLOCKED_EVIDENCE before any shared customer/order/authority write.**

## What exists and what is missing
- Existing real seller actors from `GET /v1/seller/dev-contexts` were tested with both required headers.
- Seller-panel identity/membership passes for an absent campaign (`404 promotion.missing`), but the paired actor's durable effective `promotion.view/manage` and `order.view` grants are absent (seller endpoint on an existing seller-owned fixture returns `403 seller.authorization.denied`).
- Existing seller pairs have zero seller-owned customer population.
- No already-authorized **isolated writable** integration environment was found. `Tooba.Host.Tests` uses the existing DEV PostgreSQL/authorization target; there is no disposable database/schema/role set available under the current constraints, and creating two users/sellers/customers and grants in shared DEV is prohibited without explicit owner approval.
- Reusing the synthetic provider directory or mocking authorization/candidates would violate the task and architect decision, so no deterministic test was fabricated.

## Exact fixture scope requested for owner approval
One of the following safe environments must be authorized:
1. A dedicated disposable test database/schema (preferred), or
2. Owner-approved unique shared-Marketplace fixture rows with no effect on existing accounts.

Fixture contents:
- Two seller parties `S-A`, `S-B` with two real test actors/memberships (or an approved isolated test identity provider).
- Owner-scoped granted tuples for each actor: `party#view`, `promotion.view`, `promotion.manage`, `order.view`; no ceiling deny.
- Two seller-owned `CommercialCampaign` rows (one per seller), unique campaign IDs.
- Two disjoint customer groups: `C-A` only in seller A/trusted market M1 checkout+SellerOrder; `C-B` only seller B/M1; `C-A2` in a different market M2 to prove market restriction. No existing real customer ID is reused as a synthetic record; if real IDs are mandatory, owner must explicitly authorize that read scope.
- Disposable test-only objects only; no existing account, customer or permission mutation.

## Test matrix to run after approval
- Seller A GET tree on own campaign: 200; Seller B on A campaign/session: 403/404.
- Candidates exactly C-A (and none C-B/C-A2); page-20 and 200 delta bounds.
- Tree/session/delta/confirm/independent reread/cancel; exact persisted membership; no cross-owner.
- Market-filtered population excludes C-A2.
- Admin-Seller route independent read of A's committed set with admin authority.
- Missing-grant actor: 403.
- Cleanup in finally by unique IDs; independent SQL count 0; no fixture rows/grants/campaigns.

## Cleanup contract
- Delete only rows whose campaign IDs, seller IDs, customer/order IDs, assignment/role IDs carry the unique fixture prefix/IDs.
- Verify all fixture-owned campaign/tree/set/session/member/customer/order/grant/assignment rows absent by independent SQL.
- Restore prior SingleStore edition/ports; no general bootstrap, migration, seed or frontend build.

## Current accepted evidence preserved
- Isolated full-Host authorization 2/2 PASS (403 denied/503 unavailable) both editions.
- 58/58 platform lifecycle, 6/6 access tests, 15k/500k provider 4/4, prior build. Not repeated.

No source, migration, port, Host, database, branch or worktree was changed; no shared DEV customer/order/authority writes occurred.

STOP_FOR_ARCHITECT_REVIEW.

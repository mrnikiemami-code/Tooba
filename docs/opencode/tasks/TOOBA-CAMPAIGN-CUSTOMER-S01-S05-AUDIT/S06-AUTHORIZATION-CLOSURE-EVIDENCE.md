# S06 isolated authorization closure — evidence

Candidate/HEAD: `f3013799cd563de4c9e57c128d461a4d2b8f52b1`; branch `opencode/iso-agents-002`.
No product source change, migration, frontend build, general seed, permission change, new port/Host/DB/worktree/branch.

## Full Host TestServer authorization test
`dotnet test src/backend/Host/Tooba.Host.Tests/Tooba.Host.Tests.csproj --filter FullyQualifiedName~CampaignCustomerAuthorizationHttpTests`:
- **Passed 2 / Failed 0 / Skipped 0 / Total 2**, duration 3 s, exit 0.
- Uses full Host routing/middleware/real effective-access reader/CQRS/error presentation in a private TestServer, with a private InMemory adapter and the real FailClosedAuthorizationAdapter.
- Verified per edition: authorized random campaign **404 `promotion.missing`**; private promotion.view delete → **403 `admin.authorization.denied`**; restore → **404**; fault switch → **503 `admin.authorization.unavailable`**; recovery → **404**.
- Durable access-control assignments/permissions were not modified; no custom authorization or production switch.
- This is full Host HTTP via TestServer with controlled dependency unavailability, not a physical SpiceDB outage nor real Kestrel `:5088` socket outage.

## Seller coverage — Marketplace
Actor/Seller pairs obtained from the real `GET /v1/seller/dev-contexts`:
- pair A: actor `01a03628-3f68-7000-844d-99f1cadb54b0` / seller `01a030d1-40cb-7000-8abe-6d31739956c5`
- pair B: actor `01a03628-3ff0-7000-a04e-6420c2e76f72` / seller `01a030d1-40db-7000-b90c-a0705133f0eb`

Both pairs were used with **both** required headers (`X-Tooba-Dev-Actor-User-Id` and `X-Tooba-Seller-Party-Id`). Seller preflight:
- valid headers on absent campaign: **404 `promotion.missing`** (auth/membership passed);
- seller-owned disposable fixture with pair A: seller tree route **403 `seller.authorization.denied`** — seller-panel identity is valid, but durable effective promotion.view/manage/order.view grants are absent for this actor; no assignments were found in read-only AccessControl inspection;
- Admin-Seller route on the seller-owned fixture: **200** (admin authority) and tree/save/session contract works;
- seller-owned authorized candidate population for these real pairs: **0**; positive seller membership remains NOT_RUN.
- No user, permission or customer was created; SingleStore seller routes are intentionally unavailable.
- Fixtures and owned sessions/sets/trees cleaned; independent counts: campaign/trees/sets/sessions = 0/0/0/0.

Missing exact prerequisite: a durable seller-owner effective grant (`promotion.view`, `promotion.manage`, `order.view`) for a dev seller pair, plus a seller-owned customer population; neither exists for the supplied pairs, and creating them is prohibited.

## Closed / not repeated
- Lifecycle 58/58 (29/29 each), CampaignCustomerAccess 6/6, PostgreSQL 15k/500k 4/4, revision/idempotency/confirm/cancel/page-20/delta-200, and prior backend build were accepted and not repeated.
- 503 live external SpiceDB outage is not applicable to InMemory DEV; isolated full-host equivalent now passes, but it is not relabeled physical outage.

## Disposition
- Authorization revocation/outage closure: **PASS** for both editions via the architect-provided isolated full Host test.
- Positive seller selection: **NOT_RUN** — valid seller identity/membership, but no durable effective promotion/order grants for the existing seller pairs and zero seller-owned authorized customer population.
- Status: **BLOCKED_EVIDENCE** for S06 seller coverage; not READY_FOR_S07. S07 not started.

Environment: SingleStore restored; Host `:5088` and Next `:3000` healthy; test project built once for the single test process. Raw: `s06-auth-http-final.trx/.txt`, `s06-auth-http.txt`, `s06-auth-http-marketplace.txt`, `s06-seller-lifecycle.txt`, `s06-seller-final.txt`, `s06-seller-final.json`, `s06-seller-http.txt`.

STOP_FOR_ARCHITECT.


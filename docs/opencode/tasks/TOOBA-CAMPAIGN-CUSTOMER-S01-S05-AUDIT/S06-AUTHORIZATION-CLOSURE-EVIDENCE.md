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
Seller-owned disposable CommercialCampaign with real existing seller `01a078a4-ceeb-7000-a1e4-1e3b02b1c24f`.
- Admin-seller route `GET .../seller/{seller}/customer-targeting/tree`: **200**.
- Admin-seller tree PUT/session begin/candidates: tree+sessions worked; actual marketplace seller candidates **0**, so positive persisted selection could not be executed without creating customer data.
- Direct seller route with the existing seller actor: **400 `seller.identity.missing`**; other seller also 400. Missing prerequisite is a real Seller-panel identity/grant; no identity/grant/customer was created to force PASS.
- SingleStore seller routes intentionally unavailable; not tested as failure.
- Fixture and all owned sessions/sets/trees cleaned; independent count 0.

## Closed / not repeated
- Lifecycle 58/58 (29/29 each), CampaignCustomerAccess 6/6, PostgreSQL 15k/500k 4/4, revision/idempotency/confirm/cancel/page-20/delta-200, and prior backend build were accepted and not repeated.
- 503 live external SpiceDB outage is not applicable to InMemory DEV; isolated full-host equivalent now passes, but it is not relabeled physical outage.

## Disposition
- Authorization revocation/outage closure: **PASS** for both editions via the architect-provided isolated full Host test.
- Positive seller selection: **NOT_RUN** due missing real seller-panel identity/grant and zero seller-owned authorized customers in Marketplace.
- Status: **BLOCKED_EVIDENCE** for S06 seller coverage; not READY_FOR_S07. S07 not started.

Environment: SingleStore restored; Host `:5088` and Next `:3000` healthy; test project built once for the single test process. Raw: `s06-auth-http-final.trx/.txt`, `s06-auth-http.txt`, `s06-auth-http-marketplace.txt`, `s06-seller-lifecycle.txt`.

STOP_FOR_ARCHITECT.

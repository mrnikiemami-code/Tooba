# S06 deterministic seller fixture — final evidence

Task: `TOOBA-S06-EXECUTE-FINAL-SELLER-FIXTURE`
Architect source: `98fc5123256751997ede5c3309a113a60c4781a3`
Owner approval: temporary fixture create/cleanup in existing DEV, confirmed for this execution.

## Environment
- Existing PostgreSQL container: `postgres-db`, `tooba_marketplace`, port `5432`.
- Verified database: `tooba_marketplace`; PostgreSQL system ID `7644592530349551654`.
- Existing Host `:5088` PID `15948` (SingleStore) and Next `:3000` PID `33036` preserved.
- No new branch, database, port, Host, migration, frontend build or general seed.
- Test-only opt-in: `CONFIRMED_SHARED_DEV_FIXTURE`; runtime guard `CONFIRMED_SINGLESTORE_ONLY`.
- Recovery journal was created before writes at a unique path outside the repo and was absent after verified cleanup.

## Test-only environment correction
The first execution failed at `seller-A-own-200: 503 admin.authorization.unavailable` because the private Marketplace test Host had no effective deployment `StoreCommerce:Market`; the seller market gate correctly failed closed. One mechanical test-only correction bound the already-authorized fixture market to the private Host configuration:
- `Tooba:StoreCommerce:Market` = `TOOBA_S06_SELLER_MARKET`
- `Tooba:StoreCommerce:AllowedMarkets:0` = `TOOBA_S06_SELLER_MARKET`
- `Tooba:StoreCommerce:DefaultCurrency` = `IRR`
- `Tooba:StoreCommerce:SalesChannel` = `Marketplace`

No production code, authorization decision, expected status, claim or test value was changed.

## Command
```powershell
dotnet test src/backend/Host/Tooba.Host.Tests/Tooba.Host.Tests.csproj --no-restore --filter "FullyQualifiedName~CampaignCustomerSellerFixtureHttpTests" --logger "trx;LogFileName=s06-seller-fixture.trx"
```

Result: **1/1 PASS, 0 failed, 0 skipped, 0 errors, duration 6 s**.
- TRX: `docs/opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-S01-S05-AUDIT/s06-seller-fixture.trx`
- HTTP/stdout evidence: `docs/opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-S01-S05-AUDIT/s06-seller-fixture-http.txt`

## Actual HTTP and lifecycle evidence
```text
admin-preflight: 404 promotion.missing
seller-A-own-200: 200
seller-B-own-200: 200
member-without-grants-403: 403 seller.authorization.denied
seller-header-spoof-403: 403 seller.authorization.denied
foreign-owner-tree-404: 404 promotion.missing
save-tree: 200
begin-session: 200
candidates/query: 200
foreign-campaign-session-404: 404 promotion.missing
foreign-session-own-campaign-404: 404 promotion.missing
foreign-customer-404: 404 promotion.missing
foreign-market-404: 404 promotion.missing
seller-A-delta-200: 200
selected/query: 200
seller-A-confirm-200: 200
committed-reread: 200
admin-independent-cancel: 200
clear-staged: 200
seller-cancel: 200
seller-B-matching-preview: 200
seller-B-select-all: 200
seller-B-confirm: 200
```

## Exact membership assertions
- Candidate membership is exact per owner: A candidates only `[A.Customer]`, B candidates only `[B.Customer]` (`CampaignCustomerSellerFixtureHttpTests.cs:126-127`).
- Delta stages exactly A.Customer; committed set remains empty before confirm (`:144-145`).
- Confirm persists exactly `[A.Customer]` for campaign A, revision `3`, set revision `2` (`:149-151`).
- Reread of committed membership through seller and independent Admin-Seller returns the same exact set (`:154-160`).
- Candidate clearance followed by cancel preserves the original committed `[A.Customer]` (`:165-171`).
- Select-all adds exactly B.Customer, then confirm persists exactly `[B.Customer]` for B and `[A.Customer]` remains unchanged for A (`:179-187`).
- Foreign customer, foreign market, foreign owner campaign/session and spoofed seller header are rejected; no committed foreign membership is introduced.

## Independent cleanup
Test cleanup runs in `finally`, attempts AccessControl, Promotion and Order cleanup independently, then asserts absence with fresh contexts. Test output:
```text
Independent fixture cleanup verified: all owned rows absent.
```
Post-run independent SQL over `tooba_marketplace`:
```text
campaigns|roles|role_permissions
0|0|0
```
No recovery journal remains under the unique temp path. Existing ports remain `5088`/`3000`.

## Scope
- This is deterministic synthetic-identity integration coverage against the existing DEV Marketplace database and actual Host routes/DI/CQRS/Order population/effective access. It is not live registered seller login or production SpiceDB proof.
- No S07 work started.

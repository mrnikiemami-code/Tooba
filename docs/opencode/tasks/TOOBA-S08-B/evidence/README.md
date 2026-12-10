# TOOBA-S08-B evidence index

- Implementation source SHA: `8beb3c729f324f4b2f727b8adaa5bdd41d45de2b` (branch `opencode/iso-agents-002`)
- Final evidence commit: this commit (evidence-only; remote SHA recorded in the handover report)
- Preview URL (real Host :5088 + real PostgreSQL, SingleStore dev deployment):
  `http://localhost:3000/fa/admin/promotions/design-preview?s08Audience=1`
  (`en`/`ru` locales; optional `&s08Seller=<guid>` for the admin-seller scope)

## What changed in S08-B

- New bounded owner reads for the assignment candidate directory (`/assignment-candidates/query`, `/assignment-candidates/hydrate`) on the three canonical owner groups; the canonical inventory is now 45 routes (3 owners × 15 operations). PEM order 39→45 approved by the architect.
- Scoped management + assignment UI: references list/create/rename/retire/reactivate and the reference-centric member panel with the shared `AppGridSelectionDialog` over Order's candidate population; explicit revision-checked page edits and prepared bulk operations for "select all matching".
- No bulk engine, Order filtering, Promotion authoring, economic guard or migration change. Schema-1 economic execution remains outside S08-B.

## Evidence map

| Path | Contents |
|---|---|
| `ACCEPTANCE-MATRIX.md` | B01–B10 verdicts with assertions and commands |
| `B01-preflight/` | clean status, source SHA, real DEV identities, service health before work |
| `B09-cleanup/cleanup-journal.json` | browser references retired by exact id + automated fixture cleanup statements |
| `runtime/*.trx`/`*.log` | raw test/build/queue evidence for every gate. The continuously-appended live `host-5088-s08b.log` (~56 MB of structured JSON) is excluded via `runtime/.gitignore`; `runtime/host-5088-s08b.tail.log` retains the final 3000 lines (the real browser/API acceptance calls) unmodified. |
| `browser/*.png`, `browser/visual-check-s08b.json` | fa/en/ru × 1440/768/480/360 overflow checks, members panel, assignment dialog, denied error state |
| `browser/capture-s08b.cjs` | the exact Playwright run (existing repo browser workflow; no new dependency) |

## How to reproduce (abridged)

```bash
dotnet build src/backend/Host/Tooba.Host.Tests/Tooba.Host.Tests.csproj -p:UseSharedCompilation=false
# connection strings and opt-ins come from the verified local DEV configuration (never committed)
dotnet test src/backend/Host/Tooba.Host.Tests/Tooba.Host.Tests.csproj \
  --filter "FullyQualifiedName~CustomerAudiencePrivateHttpTests|FullyQualifiedName~CampaignCustomerEligibilityPostgresTests" \
  --logger "trx;LogFileName=run.trx"
```

## Environment contract used

- `TOOBA_S08_HTTP_OPT_IN=CONFIRMED_DEV`, `TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP=1`, `TOOBA_S08_HTTP_MARKET=IR`
- `TOOBA_S06_AUTH_{ALPHA,MARKETPLACE}_CONNECTION`, `TOOBA_S06_AUTH_PG_PORT`, `TOOBA_S06_AUTH_PG_SYSTEM_ID`
- `TOOBA_S06_SELLER_OPT_IN=CONFIRMED_SHARED_DEV_FIXTURE`, `TOOBA_S06_SELLER_RUNTIME_GUARD=CONFIRMED_SINGLESTORE_ONLY`, `TOOBA_S06_SELLER_MARKET=IR`, `TOOBA_S06_SELLER_FIXTURE_JOURNAL`
- `TOOBA_CUSTOMER_PROVIDER_OPT_IN=CONFIRMED_DEV`, `TOOBA_CUSTOMER_PROVIDER_CONNECTION/DB/HOST/PORT`, `TOOBA_S08_PG_SYSTEM_ID`

## Residual limitations

1. Browser acceptance ran on the existing SingleStore dev Host deployment; Marketplace has no permitted browser host in this package, so marketplace behavior is proven through the dual-edition TestHost/TestServer suites against `tooba_marketplace`.
2. The 500K scale case remains the existing synthetic provider run (real CustomerAudience PostgreSQL + controlled Order stream), re-executed in both editions after a dependency comparison; it is not live HTTP at 500K.
3. 94 Host architecture guards, 3 FE architecture guards and `ProductVariantMatrixTests` are pre-existing failures at the reviewed source head; this package produced zero new failures and did not waive them.
4. Owner visual acceptance is still pending owner confirmation (B08 automated checks all pass).
5. Schema-1 economic execution is intentionally outside S08-B; typed eligibility was verified through the independent CustomerUserId contract.

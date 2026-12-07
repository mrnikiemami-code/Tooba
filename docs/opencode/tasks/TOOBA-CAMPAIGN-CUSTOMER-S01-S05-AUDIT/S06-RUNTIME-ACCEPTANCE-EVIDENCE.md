# S06 runtime acceptance — exact candidate b64a802

Candidate/HEAD: `b64a802b14aa21c0ac913831f2d8d096839d41c5`; branch `opencode/iso-agents-002`.
Backend was built once and the existing Host `:5088` restarted; no frontend build, migration, general seed or new infrastructure. SingleStore restored; Next `:3000` untouched.

## Fixture — authorized disposable CommercialCampaign
Pattern follows `CampaignCustomerProviderTests.Fixture.CreateAsync` semantics: unique campaign ID in the existing verified DEV DB, real existing platform admin actor, no authoring draft substitution, no user/seller/permission creation.

- alpha fixture `01a25000-0000-7000-8000-000000000001`: inserted, HTTP tested, deleted.
- marketplace fixture `01a25000-0000-7000-8000-000000000002`: inserted, HTTP tested, deleted.
- Independent post-cleanup reads: `count(*) = 0` in both `promotion.commercial_campaigns`; no fixture-owned rows remained.

## Actual Kestrel HTTP
Both editions:
- `GET /v1/admin/promotion-campaigns/{fixture}/customer-targeting/tree` with existing admin actor: **200**, `{"campaignRevision":1}`.
- Same without actor: **401**.
- Same with existing seller actor: **403**.
- Without a CommercialCampaign: **404 `promotion.missing`**.
- Invalid authoring body: **400 `campaign.validation`** (not customer API).
- `POST authoring-drafts`: 201 only records why authoring identity is not customer-targeting identity.

## Remaining S06 HTTP evidence
- Customer-targeting 400 malformed body with valid campaign: **NOT_RUN**.
- Persisted save/read, edit-session begin/select/delta/confirm/cancel, independent reread: **NOT_RUN**.
- 409 stale revision and replay/idempotency: **NOT_RUN**.
- Live page-20 / delta-200 / no bulk-ID HTTP proof: **NOT_RUN** (route-contract tests cover limits).
- Safe authorization-service outage 503: **NOT_RUN** — no isolated approved outage mechanism was used; shared service/permissions were not changed.
- Exact cause: no existing customer-targeting lifecycle data or non-persistent authorized harness was available; fixture-only tree allows 200/401/403/404 but cannot cover lifecycle without additional fixture writes beyond this pass.

## PostgreSQL — affected committed inspection path only
Candidate changed `InspectCommittedSelectionAsync`; affected 15k/500k cases rerun, both editions, 2/2 each, 0 skipped:
- alpha 15k: stage 304ms, page 35ms, confirm 135ms, count 2ms
- alpha 500k: stage 6,725ms, page 445ms, confirm 3,221ms, count 21ms
- marketplace 15k: stage 318ms, page 46ms, confirm 134ms, count 2ms
- marketplace 500k: stage 7,018ms, page 484ms, confirm 3,494ms, count 19ms
- Each: effective SQL readers **1**, admission streams **1**, explicit admission batches **0**.
- Denied final/removed identity rollback evidence remains from the prior accepted provider cases; not repeated here.
- Synthetic Promotion provider evidence is kept distinct from real HTTP and real Order provider evidence.

## Disposition
- S06 route/CQRS/DI/validator registration: PASS (6/6 tests; 42 routes, 14 operations per owner).
- S06 live HTTP skeleton: partial PASS (200/401/403/404 both editions).
- S06 lifecycle/idempotency/409/503 and full page/200 HTTP: **NOT_RUN** => **BLOCKED_EVIDENCE**, not READY_FOR_S07.
- No S07 started. No migration, frontend build, new port/Host/DB/branch/worktree.

Raw: `s06-live-fixture-alpha.txt`, `s06-live-fixture-marketplace.txt`, `s06-access-tests-final.txt`, `s06-access.trx`, `committed-inspect-alpha.txt/.trx`, `committed-inspect-marketplace.txt/.trx`, `s06-live-http-alpha.txt`, `s06-live-http-marketplace.txt`.

STATUS: BLOCKED_EVIDENCE
STOP_FOR_ARCHITECT.

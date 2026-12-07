# S06 live HTTP validation — exact candidate def067123

Candidate: `def06712311f76ed9ed8cc09905a131a3d5cc3a9`; branch `opencode/iso-agents-002`.
Backend built once and the existing Host `:5088` restarted; no frontend build, migration, seed, new port/Host/DB/worktree.
Host edition SingleStore restored after Marketplace HTTP run.

## Route/CQRS evidence
- `CampaignCustomerAccessTests`: **6/6 PASS**, 0 skipped (`s06-access-tests-final.txt`, `s06-access.trx`).
- Registration: **42 routes**, **14 operations per owner** (platform/admin, seller, admin-seller).
- Production route delegates use real MediatR handlers/validators and fresh authority.
- Read/edit permission separation, seller owner/market binding, admin seller-resource non-authority, missing/wrong-edition/scoped/ceiling fail-closed, revocation/outage/missing actor no cached authority: PASS at route-delegate level.
- Page limit 20 and delta limit 200 validation; only server-side IDs (no bulk IDs in response): PASS at route-contract level.

## Actual Kestrel HTTP
- Admin POST `/v1/admin/promotions/authoring-drafts`: **201 Created** (alpha), campaign/draft ID returned.
- Customer GET tree on the created authoring draft: **404 promotion.missing** — authoring draft is not a `CommercialCampaign`; the customer target routes correctly return not found.
- No actor: **401**.
- Seller actor on admin route: **403**.
- Random campaign: **404**.
- Invalid authoring body: **400 `campaign.validation`**.
- Marketplace edition: admin on random campaign **404**, anonymous **401**, seller **403**.
- 200 persistence/reread/cancel/revision/idempotency through live HTTP: **NOT_RUN** — no authorized existing `CommercialCampaign` is present and seeding/creating one outside the S06 HTTP contract is prohibited in this validation. No 200 route path was fabricated.
- 409 conflict and 503 authorization outage over live Kestrel: **NOT_RUN** for the same missing campaign/outage precondition; 409 is PASS only in the route/MediatR conflict test.
- Real 15k/500k through live HTTP: **NOT_RUN**; verified store-path evidence retained and not repeated.

## Architecture / status
- No Host product source change, no migration, no frontend build, no new infrastructure.
- Route boundaries are Promotion-owned, MediatR ISender, typed errors/resources; no cross-module DbContext.
- S06 mandatory live 200/409/503 coverage remains incomplete => **BLOCKED_EVIDENCE**, not READY_FOR_S07.
- S07–S10 obligations are not S06 failures.

## Evidence
`s06-live-http-alpha.txt`, `s06-live-http-marketplace.txt`, `s06-access-tests-final.txt`, `s06-access.trx`, `s06-live-prepare.log` (raw local).
Recovery: S06 code/route candidate is present; live acceptance requires an existing authorized CommercialCampaign or an architect-authorized non-seed fixture path.

STATUS: BLOCKED_EVIDENCE
STOP_FOR_ARCHITECT.

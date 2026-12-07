# S06 HTTP lifecycle final evidence

Candidate/HEAD: `430976791e511ff7f8f61755ff3931c1f6ecf37c`; branch `opencode/iso-agents-002`.
Existing Host was already built for S06 and was used on existing `:5088`; no new backend build, frontend build, migration, general seed, port, Host, DB, branch or worktree.

## Fixture
Disposable unique `CommercialCampaign` created per edition using real existing platform admin identity and existing DEV database. Tree, sessions and members were created only through public HTTP APIs; no direct tree/session/member inserts. Cleanup in finally deleted sessions, sets, trees and campaign; independent SQL counts after cleanup:

| Edition | campaign | trees | sets | sessions |
|---|---:|---:|---:|---:|
| tooba_alpha | 0 | 0 | 0 | 0 |
| tooba_marketplace | 0 | 0 | 0 | 0 |

## Lifecycle — 29/29 checks PASS each edition
Both alpha and marketplace executed the same lifecycle:
- Authenticated tree PUT: malformed definition 400; valid tree 200; campaignRevision 2; independent GET exact definition.
- Begin edit-session 200 revision 1; identical replay returns same session/revision.
- Candidates/query real authorized rows; pageSize 21 rejected 400; 201-ID delta rejected 400.
- Valid delta 200; alpha member/count = 2 (all available candidates at that page), marketplace = 1; replay same operationId identical receipt/count; stale operation/revision 409.
- Selected/query and probe at revision 2; only bounded page rows, no mass ID payload.
- Committed before confirm memberCount 0.
- Confirm 200: alpha committed campaignRevision 3/setRevision 2/count 2; marketplace count 1.
- Reopen session 200: memberCount preserved, revision 1.
- Explicit remove 200; add-back 200.
- Matching preview actual fingerprint/count; select-all 200; alpha matching 8 (6 added to existing 2), marketplace matching 1 (0 added).
- Clear 200: staged count 0 while committed count unchanged.
- Cancel 200 (`cancelled`); independent committed reread remains campaignRevision 3/setRevision 2 with original member count.
- No duplicate replay persistence.

Raw: `s06-lifecycle-tooba_alpha.json`, `s06-lifecycle-marketplace.json`, corresponding `.log`/`.txt`.

## Authorization outage / revocation
- Live revoke and HTTP 503: **NOT_RUN**. No approved isolated authorization-service outage mechanism exists in this DEV runtime. Shared authorization was not disrupted and no permission was granted/removed to manufacture statuses. Route-level simulated 503 remains prior PASS; it is not reported as live HTTP.
- All other HTTP statuses observed live: 200, 400, 401, 403, 404, 409.

## Disposition
- S06 route/CQRS/DI/validator/lifecycle/idempotency/revision/limits/no-bulk-ID evidence: PASS for both editions.
- Remaining mandatory live evidence: real revocation and 503 via safe approved mechanism.
- Status: **BLOCKED_EVIDENCE**, not READY_FOR_S07. S07 not started.
- Existing previous successful tests (access 6/6, scale, Order provider) were not repeated. Recovery: candidate and fixture cleanup recorded here; environment restored to SingleStore.

Evidence: `S06-LIFECYCLE-FINAL-EVIDENCE.md`, `s06-lifecycle-tooba_alpha.json`, `s06-lifecycle-tooba_marketplace.json`, `s06-lifecycle-alpha.txt`, `s06-lifecycle-marketplace.txt`, prior `s06-access-tests-final.txt`/`s06-access.trx`.

STOP_FOR_ARCHITECT.

# S10 final validation — architect corrections AQ-04 and AQ-07

- Validated source SHA: `b3f242c0b2803e02fbb858180362236c78121a8a` (fast-forward only; correction commit touches exactly seven files)
- Correction base: `4272129d872981cb65e39456065711a9847ed65c`
- Existing environment only: Host :5088 (restarted from the corrected build), Next :3000 (rebuilt once), PostgreSQL `tooba_alpha` / `tooba_marketplace`
- No guard, baseline, timeout, route-contract, bulk-persistence or economic-guard change exists in the correction (`git diff --name-only 4272129d8..HEAD -- src/` lists only the two candidate-query files and the two shared-component files plus their tests).

## AQ-04 — CQRS validation

Source inspection of the seven-file correction:

- Endpoints inject `ISender` and dispatch: `AudienceCandidateEndpoints.cs` now calls `sender.Send(new ReadAudienceCandidatePageQuery(...))` and `sender.Send(new HydrateAudienceCandidatesQuery(...))`; the `IAudienceCandidateDirectory` parameter is gone from the endpoint signatures.
- Registered handlers: `ReadAudienceCandidatePageQueryHandler` and `HydrateAudienceCandidatesQueryHandler` in `Tooba.CustomerAudience.Application/Assignments/Queries/AudienceCandidateQueries.cs`, both `IRequestHandler<..., Result<...>>` through MediatR.
- Result semantics: handlers return `Result<T>` and run the directory call under `AudienceOperation.ExecuteAsync`; invalid input and Order `ArgumentException` map to the existing `customer-audience.invalid`.
- Scope preserved: handlers rebuild `AdminCustomerSelectionScope` from the authorized `grant.Scope` (seller + market), exactly as before; no request-body owner input.
- Cardinality: page `PageSize 1..20` (and page overflow guard), hydrate `Count 1..20`, distinct, never empty — enforced in the handlers themselves.
- Response/error compatibility: the existing HTTP acceptance suite passes unchanged in both editions (6/6), including the 400 `customer-audience.invalid` cases for pageSize 0/21, 21 identities, duplicates and `Guid.Empty`, plus authorization denials and the 20-row page/hydrate contract.
- No direct directory injection remains (guarded by the new presentation regression).
- No Host production change (correction diff).

Executed:

| Check | Command (abridged) | Result |
|---|---|---|
| Affected backend build | `dotnet build .../Tooba.CustomerAudience.Tests` and `.../Tooba.Host.Tests` | 0 errors (`backend-build-ca.log`, `backend-build-host-tests.log`) |
| New query tests + presentation regression | `dotnet test ... --filter "AudienceCandidateQueryTests|AudiencePresentationTests"` | **4/4 passed** (`audience-cqrs-presentation.trx`) |
| Affected candidate HTTP acceptance, both editions | `CustomerAudiencePrivateHttpTests` | **6/6 passed** (`candidate-http-s10.trx`) |

## AQ-07 — shared component validation

- `ServerAllMatchingPanels.tsx` extracted as presentation-only; the dialog keeps all state/actions/locks/selection operations; test IDs and labels preserved (rendered `server-all-matching-*` sections verified in the browser run).
- Actual size compliance: guard-counted dialog **795** (was 840) and new component **95**; physical `wc -l` 794 / 94. The guard's violation list no longer contains `AppGridSelectionDialog.tsx`.
- `npm run test:architecture`: 8 passed / 3 failed — same names as before (`FE-FOLDER-001`, `FE-FOLDER-002`, `FE-SIZE`), but FE-SIZE's remaining violations are exactly the pre-existing unrelated files (admin-api growth, shipping/returns/story screens, delivery panels). No guard or baseline file changed (`git diff --stat 4272129d8..HEAD -- src/frontend/lib/architecture docs/evidence/TB-TMAR-FE-BASELINE src/frontend/package.json` is empty).
- `npm run typecheck`: exit 0. `npm run test:grid`: 101/101. `npm run test:customer-targeting`: 40/40 + 6/6 + 14/14.
- One frontend build succeeded (17.0 s) and Next was refreshed once.

Focused browser verification (real Host + Next + PostgreSQL, fa locale; exact disposable fixtures `S10V…`):

| Check | Result |
|---|---|
| Candidate search shows the disposable population (rows 3 ≤ 21) | PASS (B1) |
| Explicit selection commits one identity with the exact POST body and owner reread | PASS (B2) |
| All-matching confirmation panel and selection count (`۲ انتخاب شد`) render from the extracted component | PASS (B3) |
| Clear resets the prepared selection with no write | PASS (B4) |
| Cancel after prepare performs no write | PASS (B5) |
| Bulk commit persists the remaining identity; receipt `matchedCount 2 / changedCount 1`, operation id captured | PASS (B6) |
| Independent reopen after commit shows `۲ عضو جاری` | PASS (B7) |
| RTL fa / LTR en presentation | PASS (B8) |
| Candidate traffic bounded (hydrate 1, queries page 1 × pageSize 20) | PASS (B9) |

Evidence: `browser-verify-s10.json`, `browser-commit-fa-1440.png`, `browser-ltr-en-1440.png`.

## Performance protection

The correction does not touch Order, Promotion, the bulk engine, membership/history persistence, ownership isolation or the shared batch primitive (`git diff 4272129d8..HEAD` shows zero changes in those paths). Caps remain: page/probe 20, admission/derive 200, delta 200, worker cleanup 200/2000, shared batch 200. Accepted 15K/500K evidence is reused unchanged; no scale test was repeated.

## Baseline comparison (actual violations, not names)

- FE: the S08-attributable dialog violation is now removed from the size guard output; the remaining size violations and the two folder-guard sets are unchanged pre-existing unrelated paths. Smoke checks (grid/targeting/typecheck) pass.
- Host architecture: 94 failures remain the same strict subset of the 97-name baseline; no affected Host source changed in this correction, so the accepted baseline evidence is reused without rerun.

## Cleanup

Disposable fixtures deleted by exact ids: 2 checkouts, 2 customer states, 2 membership periods; the disposable group was retired (revision 1→2). Postcheck: `0|0|0`. No other data touched.

## Remaining boundaries

- Marketplace seller browser acceptance: NOT_RUN (SingleStore deployment; no authorized Marketplace browser context).
- Owner visual acceptance: PENDING_OWNER.
- Pre-existing unrelated architecture debt: the two folder guards and other oversized files, plus the 94 Host guards, remain recorded and uncertified.

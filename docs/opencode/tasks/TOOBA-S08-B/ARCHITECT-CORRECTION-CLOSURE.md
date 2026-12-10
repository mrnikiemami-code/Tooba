# S08-B architect source correction — targeted closure only

Reviewed evidence: ae2c3c327ec3a60f0071fca7a800f8d717d44763. Architect review: ca2310671ee8b18e8d33af0f7e2b92a1ad6494c1.

Source corrections: 67d9b058beef1aa1f8d0f459aca2f8e15cec8a45, 56979f8869e83a1ea50e60daec127fa434c97081, b633a6a07acff71bb2b027fe962437efea705ebd. All changes are frontend-only; no CustomerAudience bulk engine, Order provider, Promotion policy, schema, migration, Host route, economic guard, or previous evidence was changed. GitHub-only source work; build/browser/tests NOT_RUN by architect. Final acceptance remains pending.

## Corrected design
- Candidate query remains one owner-scoped page. Pending explicit action targets start empty, independent of reference membership. Only chosen IDs are hydrated in batches <=20 and classification revision is read using existing exact GET assignments/{customerUserId}, page 1. At most 200 explicit pending targets; no full membership enumeration or display-name identity matching. Bounded explicit selection is local until a single atomic owner POST /assignments at confirmation. Unchecking/cancel does not mutate; unknown explicit response is not silently rebased. Existing API has no durable explicit-operation identity, so ambiguous explicit failure is shown and requires reread; do not claim durable explicit replay.
- Bulk preview freezes filter/fingerprints, prepare retains one UUID across lost responses, prepared snapshot is immutable (grid is hidden, no unsupported sparse edit), final confirm commits and displays authoritative changed count, matched count and operation ID. Cancel is awaited and failures not swallowed. ClearLevel is the existing any-current-level action; label explicitly states its scope. No new business semantics.
- Real admin and vendor routes are linked from the existing navigation under customeraudience.view. Admin-seller route accepts explicit sellerPartyId query validated by Host owner authority. Seller clients use seller actor/header, not admin identity. View/manage/read/assign capabilities use existing global-owner helper; Host remains authority.
- Feature resource map has fa/en/ru with culture-language lookup and fallback; languages/label IDs/direction come from the active registry. Shared shell/grid generic chrome may still use existing legacy resource fallback, not a claim that entire platform is translated. Late response generation guards and the member-parent reload loop corrected.

## Execute once, affected frontend only
Use current remote tip (this note), existing branch/worktree, existing Host 5088 and Next 3000, no new infrastructure. Capture source SHA, clean product diff and existing fixture/DB context. Keep prior accepted 45-route/6 HTTP, 21x2 CA provider, 6x2 Promotion provider, 500K and typed eligibility evidence; backend unchanged, no repeat of those runs solely for this patch. No Schema-1 activation, no S09.
From src/frontend:
```
npm run typecheck
node --experimental-strip-types --test features/admin-customer-audience/api/audience-assignment-adapter.test.ts features/admin-customer-audience/api/audience-request-headers.test.ts lib/i18n/customer-audience-messages.test.ts app/admin/admin-nav-integrity.test.ts app/vendor-panel/panel-nav-integrity.test.ts
npm run test:grid
npm run test:customer-targeting
npm run test:customer-selection-s07
npm run test:architecture
```
Use one existing frontend build/refresh on :3000. No speculative repair, no broad retry loop. Report exact failures rather than claim PASS.

Actual authorized DEV browser/API acceptance: use only identifiable disposable test references and admitted disposable customers (do not mutate unrelated customer memberships). Test actual admin /fa/admin/customer-audience, admin-seller path where supported, seller /vendor-panel/customer-audience in authorized Marketplace context (if the existing deployment is SingleStore, seller live UI is NOT_RUN with reason; do not create another Host); confirm navigation permission and correct headers without committing secrets. In a group with a known new nonmember, select from candidate grid and cancel; independent GET owner membership/assignment must show no change. Select, unselect, select again, confirm once; capture POST body exact ID + observed revision, independent reread/history and actual receipt. Repeat remove, level set/replace/clear only on exact disposable customers. Exercise duplicate-name identities and stale revisions. For bulk use a nonempty fixture-only predicate: preview, prepare, cancel and verify no mutation, then new prepare and commit with actual receipt and owner reread; assert no large arrays or whole-group page iteration in network log. Lost response/retry tests authored; verify exact stable UUID and no extra business mutation. Cap 200 and bounded page/probe are asserted by focused tests; do not create a real 500K browser fixture.

Retain B06 mixed HTTP and B07 typed eligibility PASS evidence; complete missing actual browser mixed include+exclude and narrowed group search request/response with exact persisted IDs and independent reopen. Verify fa/en/ru feature strings, actual registry direction and viewport checks; owner visual review remains pending. Capture exact cleanup by fixture IDs, no destructive broad cleanup, preserve all earlier evidence. Commit/push raw affected evidence and final matrix. Stop for architect review. No application code change by executor unless architect explicitly authorizes a new proven defect.

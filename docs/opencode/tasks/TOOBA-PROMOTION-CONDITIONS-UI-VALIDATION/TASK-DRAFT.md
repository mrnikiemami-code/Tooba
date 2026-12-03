# TOOBA-PROMOTION-CONDITIONS-UI-VALIDATION — validation draft (NOT DISPATCHED)
Task-ID: TOOBA-PROMOTION-CONDITIONS-UI-VALIDATION
Parent-Task: TOOBA-PROMOTION-P0-ECC-CLOSURE
Repository: mrnikiemami-code/Tooba
Branch: opencode/iso-agents-002
Expected-Base-SHA: 71249dcb02f887d50d52c203a5c07a976622f5e7
Channel: existing owner OpenCode local session; connectivity not verified
Worker-Id: existing coordinator, actual identity to be verified
Agent-Type: opencode
Model: existing configured model; verify actual, do not change
Protocol: TOOBA-OPENCODE-DELIVERY-V1@1.5.3
automaticNextImplementationTask: NONE

## Purpose and hard boundary
Validation only, P0 React Conditions tab design-preview. Candidate is the exact code SHA above; this draft adds documentation only. Read AGENTS.md and all required task-type packs, DEV policy, current delivery method, AQ gate, canonical §12, OWNER-TAB-DESIGN, OpenSpec design and CONDITIONS-UI-IMPLEMENTATION. Existing original 119-case matrix remains immutable. Do not enter benefits, modify Domain, DB, Host, production pricing, shipping/payment economic execution or OpenCode rules. Do not create branch/worktree/port/Host/DB. Existing :5088 Host/:3000 Next only; no backend build or migration is needed for this frontend-only change. Read-only reference APIs must remain owner-authorized. No persistent campaign/Offer writes; preview draft memory only. No product semantic fixes delegated; v1.5.3 only permits local mechanical/presentation corrections within its strict boundaries and separate commit/evidence.

## Pre-issue status
DRAFT / BLOCKED_PREFLIGHT. Both local bridge and Wake project listing returned internal errors; local create_session also failed. Exact local checkout, dirty work, running candidate, configured worker/model, environment identity and executable harness not verified. Do not represent this document as formally issued/accepted. Owner can initiate existing local session and validate pre-issue feasibility. Known implementation gaps below preclude final Conditions acceptance even if compilation succeeds.

## Known open source findings (architect-owned)
- Market reference: no verified configured list endpoint; sample-only P0.
- Brand/category endpoints search but lack server pagination contract; selected membership/hydration and canonical AppDataGrid for large direct sets not implemented. Offer/product/variant/seller existing paged APIs connected; not measured at scale. Shipping canonical one-level catalog is a reference list; actual checkout method identity/seller scope mapping remains separate and unverified.
- Variant attribute references use existing product editor for axis browsing, no independent paged global axis endpoint verified. Preview locales/edition are fixtures, not central production authority. Read-only and shared-component fidelity not browser-verified.
- Do not waive any open requirement or invent API/schema. Test independent working parts even if known limitations prevent closure. Final result cannot be READY until gaps are resolved and verified by architect. No new task loop, no automatic dependent goal.

## Requirements
- REQ-C01: Offer — Positive: direct any/all/none with real paged OfferId selection; dynamic same-Offer typed product/variant/brand/category/seller/price/market/currency, no ID expansion. Negative: empty direct selection, unresolved reference or incomplete nested condition invalid. Boundary: single selection, multiple pages, same-line and nested depth constraints.
- REQ-C02: Variant — Positive: direct VariantId or dynamic product/attribute with real definition/option IDs. Negative: incomplete axis or missing option invalid, no hidden product predicate. Boundary: single/multi operator cardinality and changing source product.
- REQ-C03: Brand — Positive: search existing authorized Catalog brand endpoint and select readable stable ID. Negative: empty selection/error/refine-search state, no fake live fallback. Boundary: one or many according to operator, oversized search response not passed off as paginated.
- REQ-C04: Category — Positive: search category by name and select with descendant flag. Negative: empty selection invalid, no automatic ID expansion. Boundary: ancestor and descendant option retained on save/reopen.
- REQ-C05: Seller — Positive: authorized seller reference query, single or multiple according to operator. Negative: denied/failed response is not a successful empty list. Boundary: page boundary 20, cross-page selections retained.
- REQ-C06: Market — Positive: select configured market reference when contract exists; otherwise explicit sample label in P0. Negative: sample never represented as real reference or runtime authority. Boundary: one/many and no free-form code, report real market contract gap.
- REQ-C07: Currency — Positive: select currency from existing Pricing reference. Negative: failed reference or missing currency value is invalid. Boundary: single/multi and decimal precision authority not inferred from locale.
- REQ-C08: First purchase — Positive: store/platform or one seller in Marketplace preview. Negative: no multiple seller, no seller scope in SingleStore UI, no negative standalone operator. Boundary: switch scope and preserve independent rules.
- REQ-C09: Past order count — Positive: all/last N days/from-to, numeric comparison, store or one seller. Negative: negative/fractional counts, missing/invalid date or reversed date rejected. Boundary: seven operators, date boundaries and Persian calendar.
- REQ-C10: Past purchase amount — Positive: same historical scope/window plus explicit comparison currency. Negative: missing currency, invalid/reversed numeric range rejected. Boundary: exact decimal string and history window boundaries; FX runtime NOT_RUN.
- REQ-C11: Cart amount — Positive: scope and exact decimal amount with explicit currency and seven operators. Negative: empty currency/value or invalid amount rejected. Boundary: between and zero; pre-discount runtime basis NOT_RUN.
- REQ-C12: Cart lines — Positive: scope and integer number of cart lines. Negative: fractional or negative count rejected. Boundary: zero and between.
- REQ-C13: Cart total quantity — Positive: scope and numeric total quantity. Negative: negative and incomplete range rejected. Boundary: quantity distinct from line count, compatible units runtime NOT_RUN.
- REQ-C14: Cart weight — Positive: scope, numeric weight and gram/kilogram selection. Negative: invalid numeric/range rejected. Boundary: zero and unit switch.
- REQ-C15: Shipping — Positive: store or one seller scope, four operators, existing canonical method catalog. Negative: missing selection, failure/gate denied not fake successful empty; no Offer eligibility endpoint without inputs. Boundary: scope change clears shipping choices; real checkout identity and set semantics runtime NOT_RUN.
- REQ-C16: Payment — Positive: store/platform only, four operators and actual active Payment reference. Negative: no seller scope, empty/multiple equality selection invalid. Boundary: switch operator, stable ID and no economic execution.
- REQ-C17: Weekday — Positive: seven days, localized order and four operators. Negative: no date/seller fields, empty selection invalid. Boundary: Saturday/Sunday/Friday locale ordering and single vs multi.
- REQ-C18: Clock — Positive: time-only start/end and overnight range. Negative: missing or malformed time invalid, no calendar date. Boundary: 22:00–02:00 and same-time boundary remains runtime decision.
- REQ-C19: Qualifying quantity — Positive: one or more Product OR Variant refs, seven operators and exact quantity. Negative: empty target, negative or incomplete range invalid. Boundary: changing target kind clears references; repeated benefit not part of tab.
- REQ-C20: Rule ownership — Positive: independent rule cards, name/status/count, only Conditions authors rules. Negative: any incomplete rule blocks creation/duplicate, referenced deletion blocked; no edits in View/other tabs. Boundary: draft save incomplete, stable IDs and legacy preservation.
- REQ-C21: Boolean tree — Positive: AND/OR/NOT nesting, targeted edit and delete, typed selector, bounded node count/depth. Negative: NOT arity >1 impossible; no root replacement when editing subgroup; new preview authoring fails closed in old simulator. Boundary: 8 levels/256 total nodes including dynamic selector; clone independence.
- REQ-C22: Picker scale — Positive: real bounded pages <=20 where available, debounce 300ms, selected count and management, loading/error/retry. Negative: no raw GUID tags/full catalog preload/late stale response; unresolved server membership/hydration or paging explicitly FAIL/NOT_RUN. Boundary: multiple pages, 1000 sellers/500000 products target, keyboard/390px; no measured scale claim without real evidence.
- REQ-C23: Read-only and responsive — Positive: view grouped summaries without mutable controls; FA/EN, RTL/LTR, 390px/1024px. Negative: no horizontal overflow, no raw IDs, no changes in benefits UI. Boundary: all 19 across view/editor, focus/dialog escape.
- REQ-C24: Build and architecture — Positive: exact code candidate, existing focused model and architecture guards, one Next production build and same-port browser verification. Negative: no new DB/Host/branch/worktree, no backend build/migration, no guard/baseline weakening or fabricated PASS. Boundary: all 8 AQ evidence, existing 119-case matrix immutable, independent architect review still required.

Exact coverage draft in ACCEPTANCE-MATRIX.json (72 candidate cases) and REQUIREMENTS.json. For each test record observed/expected facts, exact proof grade, PASS/FAIL/NOT_RUN, artifact and evidence hash. This is a proposed addendum, not a rewrite of original cases and not a certified pre-issue coverage receipt.

## Execution plan
1. One preflight (target 5 minutes, not a forced cutoff): verify git status, actual path, existing branch and candidate ancestry, fetch origin; fast-forward only when safe, never reset, clean or overwrite user work. Record current process IDs, :3000/:5088 identity, DB edition and no write plan. Read route and existing Playwright harness before running. If existing compatible build is already served, record evidence rather than restart automatically.
2. Focused frontend checks from src/frontend: `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-model-*.test.ts app/admin/promotions/design-preview/preview-owner-conditions.test.ts` (enumerate exact paths on Windows if shell glob does not expand), `npm run test:architecture`, `npm run typecheck`. Use existing installed dependencies, no config/guard changes. Record all commands and elapsed times; baseline failures separate from candidate regressions; no acceptance from a partial test run.
3. One `npm run build` from src/frontend for final candidate, then controlled frontend-only restart of the existing authorized :3000 process if needed. Verify served artifact/source identity. No backend/DB changes. One consolidated v1.5.3 mechanical correction pass and affected rerun only; no semantic repair by worker. Target phase elapsed evidence; no timeout imposed on safe running build.
4. Real Chromium via existing Playwright infrastructure, route /admin/promotions/design-preview. Record FA/EN, 390/1024, read-only, rule guards, all 19 forms, real reference HTTP and error paths, screenshot and selected paging. Do not invent fixtures in database; use existing authorized reference data and explicitly marked in-memory preview inputs. Test new cases and applicable mandatory original cases; record every not-run and why.
5. Verify 8 AQ individually against actual source/guard output. AQ-01/03/05/06/07 remain partial at source review; AQ-02/04/08 unchanged backend boundary but not runtime certification. Do not claim full eight PASS before evidence. Existing acceptance checker/negative self-tests and independent architect review receipt are required for acceptance, not replaced by this draft. Evidence under this task folder only, no tracked generated logs outside authorized evidence.

## Terminal
Report actual SHA, focused tests/guards/build/restart and Playwright counts, durations, AQ-01..08, remaining blockers, original/addendum test coverage, safe DEV state, evidence paths. No ACCEPT/P1/benefits. STOP_FOR_ARCHITECT.

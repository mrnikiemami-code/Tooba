# Tooba — Architecture Findings & Risk Register

Status: ACTIVE | Authority: durable inventory of **deferred** defects, architectural debt, harmful constraints, and audit discoveries.
Not a bug tracker replacement, task authorization, acceptance, or permission to change locked surfaces.
Owner: Architect review. All changes are versioned on main; keep findings after repair with status/resolution evidence.

## Operating contract

- Record an audit finding when it is important but **not** within the current task's authorized repair scope. Record serious regressions/risks even when the triggering change is ACCEPTED.
- Keep each finding uniquely numbered; update it rather than duplicating it. Record exact surface/paths, symptom, potential harm, evidence commit, confidence (**CODE_VERIFIED**, **WORKER_REPORTED**, or **NEEDS_REPRODUCTION**), severity, status, owner, next safe bounded action, dependencies/tests, and closure evidence.
- Statuses: `OPEN_DEFERRED`, `READY_FOR_APPROVED_TASK`, `IN_PROGRESS`, `RESOLVED_VERIFIED`, `ACCEPTED_RISK`, `DISPROVEN`. New tasks require separate Architect authorization; registry items never auto-trigger execution or AMSC.
- Distinguish verified facts from Worker-only test/runtime counts. Never silently reset baselines or weaken existing architecture, localization, identity, or visual guards to close an item.
- Before touching an audited screen, check relevant items here; include affected IDs in task/report. Fix the requested issue first, then address approved debt only within scope.
- Plans below are **proposed**, not scheduled or authorized. Closure requires a real code diff, focused evidence, and Architect acceptance. If an issue is known but not reproduced, mark uncertainty, not PASS.

## Deferred findings

### TF-001 — Admin order detail: oversized mixed-responsibility screen
- **Status / priority:** OPEN_DEFERRED / P2 (maintainability).
- **Surface:** `src/frontend/app/admin/admin-order-detail-screen.tsx`, route `/admin/orders/{checkoutId}`.
- **Evidence:** `5aba09f810c5b0d8222f95943685b14df8533b40` (CODE_VERIFIED: 1,093 lines; supply/history/reservation and other presentation/logic co-located). Worker describes broader header/finance/notes organization; those detailed responsibility labels have not all been independently certified.
- **Harm:** hard-to-reason-about changes, wider regression surface, pressure from size guard.
- **Proposed bounded plan:** inventory component/data dependencies and behavior first; extract one cohesive self-contained section at a time using existing admin patterns; keep route/orchestration and public props stable. Do not split by line count alone. Prove actions, countdown, refresh, responsive layout and typecheck for touched paths after each approved slice.
- **Acceptance:** reduced coupling with same rendered behavior and no new cross-feature imports; relevant focused/visual checks. No task currently authorized.

### TF-002 — Admin order detail: fixed two-language and DOM-derived locale
- **Status / priority:** OPEN_DEFERRED / P1 (multilingual correctness).
- **Surface:** same screen; `reservationLocale()`, operational history labels, `OrderSupplyCard`.
- **Evidence:** `5aba09f8` (CODE_VERIFIED: `reservationLocale()` consumers; `reservationLocale() === "en" ? actorDisplayEn : actorDisplayFa`; `adminSupplyMessageFa`; `toLocaleString("fa-IR")`). The October 12 card-reorder commit **did not create** this debt.
- **Harm:** locale context may diverge from DOM/path and other configured locales may receive the wrong text, number formatting or direction.
- **Proposed bounded plan:** trace central locale context, server/API multilingual contract and fallback first; remove component-local DOM parsing and hard-coded language branches using **existing** i18n mechanisms. Do not invent translations or assume the supported locale list. Separate frontend-presentation changes from any needed server contract work; escalate before contract changes.
- **Acceptance:** focused tests for at least default/alternate configured locale plus fallback and direction/formatting; preserve functionality, countdown and layout. No blanket claim all languages are verified.

### TF-003 — FE-SIZE shrink-only line budget pressures unreadable JSX
- **Status / priority:** OPEN_DEFERRED / P2 (developer tooling quality).
- **Surface:** frontend source-size architecture guard and `admin-order-detail-screen.tsx`.
- **Evidence:** `5aba09f8` (CODE_VERIFIED: component moved as one physical line and file fell from 1,096 to 1,093 lines). **WORKER_REPORTED**: multiline placement failed `OVERSIZED_GROWTH` due to shrink-only baseline. Exact guard implementation and baseline criteria have not been independently reproduced for this entry.
- **Harm:** code formatting becomes a workaround for an architectural metric; poor readability and meaningless churn.
- **Proposed bounded plan:** reproduce guard on clean HEAD; inspect baseline logic; design a narrowly scoped rule that prevents new responsibilities while allowing formatting-only edits. Preserve meaningful size/cohesion protection; do not globally relax caps or regenerate baselines.
- **Acceptance:** positive multiline-formatting proof and negative genuine-growth proof against the changed guard; focused existing architecture checks.

### TF-004 — Admin grid/type contract drift
- **Status / priority:** OPEN_DEFERRED / P1 (type safety and feature reliability).
- **Surface:** `src/frontend/app/admin/admin-order-detail-screen.tsx`, `GridColumnDef.maxWidth`, affected order-grid tests.
- **Evidence:** **WORKER_REPORTED**, `5aba09f8` task: nine `maxWidth` TypeScript errors in changed screen, 155 repo-wide pre-existing errors; two order-related tests reportedly fail over `/maxWidth:/` and non-link reference in `admin-order-operations.test.ts`. The full set and baseline sameness were not independently rerun here.
- **Harm:** type errors obscure new regressions and divergent grid API assumptions weaken design-system boundaries.
- **Proposed bounded plan:** inspect canonical grid column type and actual call sites, determine whether consumer or design-system contract is wrong; repair the owner and focused tests without applying `any` or bypassing typecheck. Separate unrelated repo-wide TS failures into independent issues only with evidence.
- **Acceptance:** touched area clean under `tsc` and focused grid/order tests; capture baseline difference accurately.

### TF-005 — Legacy Admin Host path referenced by obsolete test
- **Status / priority:** OPEN_DEFERRED / P2 (test reliability).
- **Surface:** `src/frontend/app/admin/admin-t007-history.test.ts` (reported); historical `src/backend/Host/Tooba.Host/Admin/AdminPanelComposer.cs`.
- **Evidence:** **WORKER_REPORTED** `ENOENT` after Host evacuation, reported during `5aba09f8` review. Exact current test path and new canonical owner still require verification.
- **Harm:** false-negative test suite and unreliable architecture feedback.
- **Proposed bounded plan:** locate new owning module/file via git history, update test assertions to canonical boundary (not merely an old path replacement); retain negative proof for prohibited Host ownership. Do not recreate legacy Host code to satisfy stale tests.
- **Acceptance:** test passes with both required positive and negative ownership assertions.

### TF-006 — Multiple tooltip owners in admin order grid
- **Status / priority:** OPEN_DEFERRED / P2 (predictability and UX).
- **Surface:** `app-grid-row-actions.tsx` title, `AdminOrderOperationsMenu` CSS tooltip, and `AppDataGrid` `tooltipValueGetter`/`tooltipShowMode="whenTruncated"`.
- **Evidence:** WORKER_REPORTED during October 12 order-grid tooltip repair; consumer ownership has not been independently audited.
- **Harm:** duplicate/overlapping tooltips, mouse-position-dependent behavior.
- **Proposed bounded plan:** inventory all three paths and consumers; select the canonical owner per semantic trigger and retire redundant rendering without changing accessible names. Test hover, focus, RTL/LTR and truncation.
- **Acceptance:** one clear tooltip source per trigger; focused grid/design-system regression and browser proof. Not authorized for immediate repair.

### TF-007 — Shared portal tooltip accessibility and dialog/top-layer boundary
- **Status / priority:** OPEN_DEFERRED / P2 (accessibility and future component integration).
- **Surface:** `src/frontend/design-system/primitives/overlays.tsx`.
- **Evidence:** WORKER_REPORTED, uncommitted +88/−5 tooltip portal change: tooltip not associated with trigger by `aria-describedby`; default `document.body` portal may appear beneath native `<dialog>` top layer.
- **Harm:** inaccessible descriptions for assistive technology; future dialog usage may hide tooltip.
- **Proposed bounded plan:** review established overlay primitives and real consumers; add accessible relation and only necessary configurable portal host if an authorized use case requires it, avoiding a parallel overlay system. Check focus, hover, scroll, resize, unmount and stacking boundaries.
- **Acceptance:** accessible trigger/tooltip relationship and tested dialog case where applicable; regression on current admin grid and showcase.

### TF-008 — Residual admin-grid TypeScript and header ownership defects
- **Status / priority:** OPEN_DEFERRED / P2 (type/build and UI ownership).
- **Surface:** `admin-screens.tsx` (reported missing `ReactNode` import at ~line 237); actions/checkbox grid columns reportedly lack app-owned header.
- **Evidence:** WORKER_REPORTED from October 12 tooltip audit; no independent TypeScript run or contract inspection for this entry.
- **Harm:** persistent TS2304 noise and incomplete header contract usage.
- **Proposed bounded plan:** reproduce on current HEAD, inspect canonical column/header interfaces, repair owning consumers with focused tests; do not weaken type checks or modify unrelated columns.
- **Acceptance:** affected TS errors and headers fixed, no new architecture or grid regression.

### TF-009 — Storefront locale inventory is hard-coded to two languages
- **Status / priority:** OPEN_DEFERRED / P1 (multilingual architecture).
- **Surface:** `src/frontend/lib/i18n/locale.ts`; storefront locale routing, UI formatting and fallback.
- **Evidence:** CODE_VERIFIED against `e8abc83787b7f16bed9e3c89d741346b4374f84e`: `LOCALES = ["fa", "en"] as const`, `isLocale`, `parseLocale`, `langForLocale`, `dirForLocale`, and `acceptLanguageForLocale` encode FA/EN only. This predates the shipping language fix. Related to TF-002 (admin) but different owner/surface; do not duplicate an admin issue.
- **Harm:** centrally configured additional languages cannot flow end-to-end through storefront; URL, headers, direction, fallback and formatting may disagree.
- **Proposed plan (NOT authorized):** first map Backend language registry and frontend route/locale ownership, enabled locales and fallback; design one canonical locale resolution contract; migrate existing frontend consumers in small bounded batches while preserving `/fa` and `/en`, SEO, RTL/LTR and Shopeiva locks. No invented language list or broad rewrite.
- **Acceptance:** configured-language and fallback integration tests, correct Accept-Language/URL/formatting/direction, no regression to existing locales. Requires explicit task authorization.

### TF-010 — Server error display inferred from script instead of localized error contract
- **Status / priority:** OPEN_DEFERRED / P1 (user-facing error correctness).
- **Surface:** `src/frontend/lib/i18n/displayable-server-detail.ts` and storefront error adapters.
- **Evidence:** CODE_VERIFIED against `e8abc8378`: `isDisplayableServerDetail` tests Persian vs Latin Unicode script and rejects broad technical-keyword patterns. Worker reports other cart/PDP/product-card error mappers default to Persian (not independently traced here).
- **Harm:** Latin-script non-English locales and mixed-script/technical-safe messages may be misclassified; user may see wrong language or generic fallback despite valid server localization.
- **Proposed plan (NOT authorized):** inspect canonical error code/catalog, locale resolution and fallback; select display messages by stable error code and centralized localization with server authority; retain safe sanitization independent of script; add tests for all configured locales, neutral/mixed scripts and unknown codes. Do not bypass security sanitization.
- **Acceptance:** localized errors chosen by contract, not Unicode script guess; focused negative/fallback tests and preserved HTTP error handling.

### TF-011 — Shipping payload fixes language to fa
- **Status / priority:** OPEN_DEFERRED / P1 (shipping multilingual correctness).
- **Surface:** `src/frontend/app/storefront/storefront-shipping-api.ts`.
- **Evidence:** CODE_VERIFIED at `e8abc8378`: request body uses `language: "fa"` despite new Accept-Language propagation.
- **Harm:** active locale and submitted shipping language can differ, even with correct header.
- **Proposed plan (NOT authorized):** verify backend DTO language semantics (language vs locale, required support), use canonical current locale in payload through existing adapter and test request under multiple configured locales; avoid hardcoding any two-language assumption.
- **Acceptance:** body/header carry consistent language per contract and tests cover fallback.

### TF-012 — Customer-facing shared storefront footer exposes internal implementation jargon
- **Status / priority:** OPEN_DEFERRED / P2 (product copy / visual lock).
- **Surface:** shared Shopeiva footer, exact owner to locate during an authorized task.
- **Evidence:** WORKER_REPORTED during `e8abc8378`: footer displays `ویترین Tooba روی قالب خریداری‌شدهٔ Shopeiva · دادهٔ زنده Catalog/Offer`. Not independently reproduced. Shared storefront and visual lock require caution.
- **Harm:** confusing internal jargon visible to customers and possible visual regression if corrected without review.
- **Proposed plan (NOT authorized):** locate shared footer owner, verify live copy and approved visual baseline, replace only copy with product-facing localized resources under existing design tokens, run mandatory critical storefront/visual tests.
- **Acceptance:** customer copy without internal technology names and unchanged accepted Home/PDP visuals.

### TF-013 — Existing frontend architecture guard debt (isolated from Payment)
- **Status / priority:** OPEN_DEFERRED / P1 (architecture gate integrity). Owner: Architect; separate approved repair scope required. Owner approved deferral 2026-12-02, not a guard waiver or architecture acceptance.
- **Surface:** Order/Fulfillment/Returns/Catalog/Storefront/Stories, admin shared clients, shipping authoring and composition. Exact file/export identities: [original raw log](../opencode/tasks/TOOBA-PAYMENT-METHOD-MASTER-CRUD/frontend-architecture-final-closure.log). FE-FOLDER-001: 23 paths; FE-FOLDER-002: 9 exports; FE-SIZE: 26 files (overlap possible; not 58 distinct defects).
- **Evidence:** WORKER_REPORTED runtime guard failures at `31a5595226e28140dbe93ac1cd5d022e6ed8e662`, raw log and source reviewed. No exclusive Payment feature identity in that log. CODE_VERIFIED scope restoration `1f3c780fb43621101305af6c7de0d676cfe3f047`: all 34 unrelated frontend refactor paths restored/removed to pre-refactor blobs; experimental repair history preserved through `476fba055f35b72a98768b762b5968347177bb32`. Subsequent explicit owner decision: preserve the completed refactors and defer only remaining debt. Commit `a2cb7a5ab14e8cd0573280917adc6f85c8be39de` restored all 34 paths byte-for-byte (Git blob identity verified against `476fba05`), without touching the Payment changes. Earlier counts are the historical baseline; the estimated reduction of 13 size identities is source-level only, not a fresh guard result. Combined candidate validation must include affected capability regressions and locked storefront visual checks. No fresh guard run.
- **Harm:** mixed responsibility, large regression surface and persistent global architecture gate failures.
- **Next bounded action:** separate owner-authorized task, exact guard reproduction and path/export ownership map, then cohesive extractions/moves and caller migrations with focused tests and mandatory visual checks for affected storefronts. No changes to guard definitions, baseline thresholds, exclusions, or immutable prior evidence. Related TF-001 and TF-003 remain open.
- **Closure:** actual global frontend architecture command exit 0, no new violations, full affected build/typecheck and regression evidence, independent architect receipt. Remaining debt has not been scheduled. Completed refactors are awaiting combined validation.

### TF-014 — Foreign Offer contract dependency in Cart/Order Domain
- **Status / priority:** OPEN_DEFERRED / P1. Owner: Architect.
- **Evidence:** CODE_VERIFIED at `6c4796618f4b95ac2c39b329245b7b000a5e9629`: `src/backend/Modules/Cart/Tooba.Cart.Domain/Tooba.Cart.Domain.csproj` and `src/backend/Modules/Order/Tooba.Order.Domain/Tooba.Order.Domain.csproj` directly reference Offer.Contracts; `Tooba.Cart.Tests/Architecture/CartArchitectureGuardTests.cs` checks Domain against Application/Infrastructure/Host but does not prohibit foreign Contracts in that check. Audit-reported type usage/counts still need full inventory.
- **Harm:** external DTO evolution can force domain changes and blur ownership.
- **Next bounded action:** inventory persisted value types, snapshots and invariants; map foreign data at Application boundary into owner-local value objects/IDs. Preserve legitimate own Contracts/shared BuildingBlocks per explicit policy; avoid copying foreign DTOs wholesale, schema churn or parallel contracts. Add cross-module Domain dependency guard (direct/transitive and type-use where feasible), with explicit reviewed exceptions only.
- **Closure:** zero unauthorized Domain dependencies; guard positive/negative fixtures; exact cart/order/checkout, money, snapshots, serialization and persistence regressions, both editions where affected.

### TF-015 — Admin cookie-to-bearer mutation CSRF boundary
- **Status / priority:** OPEN_DEFERRED / P0 investigation, before any affected production activation. Owner: Architect/security.
- **Evidence:** CODE_VERIFIED at same SHA: `src/frontend/middleware.ts` converts session cookie into Authorization for /v1 when no header exists; `src/frontend/lib/auth/csrf.ts` uses simple equality. Audit reports admin direct Host calls and no CSRF validation on that route; end-to-end enforcement, exploitability, cookie/CORS/origin and proxy behavior NEEDS_REPRODUCTION. SameSite and CSP are separate controls; CSP report-only does not establish a CSRF bypass.
- **Next bounded action:** inventory all cookie-authenticated mutations (including alternate verbs/content types and same-site origins), trace trust boundary and existing controls. Choose one canonical enforcement boundary (BFF or Host with trustworthy auth provenance); do not impose browser CSRF on genuinely independent bearer clients or trust spoofable client headers. Review session-bound signed double-submit as appropriate, token issuance and safe fixed-length timing-safe comparison (malformed lengths rejected). Do not weaken auth or introduce parallel route ownership.
- **Closure:** browser/private HTTP negative/positive matrix for missing/mismatched tokens, foreign origins, same-site cross-origin, valid admin and direct bearer clients, no mutation on denial, no token logging; verify issuance and refresh. If confirmed exploitable, escalate to release blocker immediately.

### TF-016 — Mandatory CI and architecture ratchet effectiveness
- **Status / priority:** OPEN_DEFERRED / P1. Owner: Architect/delivery. Related TF-003, TF-013 (do not duplicate or reset those baselines).
- **Evidence:** CODE_VERIFIED at same SHA: GitHub `.github/workflows` directory lists only tailscale-test.yml; existing Cart guard is real. Absence of other external CI is unverified; audit-reported pre-CI gaps require checking.
- **Next bounded action:** establish branch-aware mandatory build/test/architecture/typecheck CI with deterministic pinned tools, no DEV/production credentials or DB mutation, separate opt-in provider/runtime jobs. Check branch protections and required checks (permissions may limit verification). Preserve two-key acceptance and explicit baseline debt; ratchet should prevent real new violations and retire approved debt via bounded plans, not penalize formatting.
- **Closure:** reproducible green required checks on exact SHA, deliberate negative guard/typecheck fixture proves gate blocks, no silent skips or baseline relaxation; existing failures remain visible and separately scheduled.

### TF-017 — Composition root and authorizer registration consistency
- **Status / priority:** OPEN_DEFERRED / P2. Owner: Architect.
- **Evidence:** CODE_VERIFIED: `src/backend/Host/Tooba.Host/Tooba.Host.csproj` has 87 ProjectReference elements at same SHA (audit estimate 94 is not current exact count). Audit-reported Program.cs registration counts and authorizer location differences require inventory. A composition root referencing implementations is not inherently a layering violation.
- **Next bounded action:** review against TMAR/Host evacuation and existing explicit module composition; consolidate coherent registration/ownership without reflection discovery, service locator, new Host business logic or duplicated auth policy.
- **Closure:** exact route/DI/MediatR/authorization inventory parity, both editions, no new Host authority or widened grants.

### TF-018 — Dev-Actor trust seam duplication
- **Status / priority:** OPEN_DEFERRED / P1 security hardening; elevate if non-DEV acceptance reproduced. Owner: Architect/security.
- **Evidence:** WORKER_REPORTED (external Claude audit supplied by owner): `X-Tooba-Dev-Actor-User-Id` in AdminPanelAccess, SellerPanelAccess, HostOrderStorefrontActor, AdminDevActorBootstrap; each environment gate needs source trace.
- **Next bounded action:** inventory all callsites and use one canonical environment/identity seam at appropriate Host/auth boundary (not automatically BuildingBlocks if this adds ASP.NET dependencies). Explicit fail-closed behavior; no grant bypass.
- **Closure:** Development/Testing positive and Staging/Production negative tests, spoofing and conflicting auth precedence, no real identity/grant changes.

### TF-019 — Infrastructure security, migration and readiness hardening
- **Status / priority:** OPEN_DEFERRED / P2 umbrella; security/migration exposure escalated if proven. Owner: Architect/infrastructure.
- **Evidence:** CODE_VERIFIED: `src/backend/Host/Tooba.Host/Security/SecurityHeadersMiddleware.cs` has optional report-only CSP and HSTS conditional on Production plus EnableHsts; actual deployment config not verified. `Health/HostReadinessEvaluator.cs` checks configured DB connection references, real authorization probe and optional bus health, but does not prove DB reachability; it is not merely an empty health response. WORKER_REPORTED: GeographyModule migrator/implicit DDL exception, unauthenticated CSRF issuance and lack of integration tests (link TF-015).
- **Next bounded action:** separate subcases: verify Geography owner schema and explicit migration runner, no startup DDL; assess actual edge TLS/HSTS and staged enforceable CSP (including existing storefront assets); define liveness vs readiness and bounded dependency probes with no sensitive output or tenant fan-out per request. Public health semantics must remain intentional.
- **Closure:** real unavailable/healthy dependency tests, migration parity and explicit runner proof, security-header deployment and browser regression, no cross-tenant access or production DB writes. CSRF issuance closed under TF-015, not twice.

### TF-020 — Agent instructions and recovery documentation drift
- **Status / priority:** OPEN_DEFERRED / P2. Owner: Architect/delivery.
- **Evidence:** CODE_VERIFIED: root AGENTS.md uses docs/opencode/iso-rules and V1@1.5.3; .opencode/AGENTS.md uses .opencode/iso-rules and V1@1.3.0; .opencode directory has AGENTS.md, instructions, opencode.json but no iso-rules. Audit-reported PROJECT-STATE length/repeated ledger and docs markdown count not independently enumerated.
- **Next bounded action:** one canonical versioned policy and explicit thin loaders per execution environment, validate link/path/version on branch and recovery; concise current state pointing to immutable history/evidence. Preserve main/Cursor policy, historical task hashes and audit trail. No mass deletion or symlink assumptions on Windows.
- **Closure:** recovery from fresh checkout, automated reference/version validation, no contradictory active instructions or historical evidence loss.

### TF-021 — Bridge delivery complexity and failure recovery
- **Status / priority:** OPEN_DEFERRED / P2. Owner: Architect/delivery.
- **Evidence:** WORKER_REPORTED (external audit): multi-hop user/architect/bridge/watchdog/wake/worker flow; operational failure frequency and benefit not yet measured.
- **Next bounded action:** map actual dependencies, latency/failure/retry metrics, evaluate simpler GitHub issue/task queue or owner handoff in parallel on paper. Retain independent Architect acceptance, exact SHA/evidence, immutable matrix, idempotency, recovery, no automatic next step. Do not remove existing bridge before explicit owner decision and measured equivalent safeguards.
- **Closure:** failure/retry/recovery simulation with no duplicate execution or false acceptance, measured reduction in overhead, approved reversible migration.

### TF-022 — SaaS Control Plane provisioning and tenant scale
- **Status / priority:** OPEN_DEFERRED / P3 (strategic; revisit before SaaS onboarding scale). Owner: Architect/platform.
- **Evidence:** WORKER_REPORTED: config/env-based registry, development-only marketplace tenant root, redeploy for provisioning; verify actual production topology and product scope before change.
- **Next bounded action:** quantify tenant onboarding/SLO requirements; design durable control-plane provisioning only when justified, with tenant isolation, idempotent migrations, secret references, rollback, audit and edition separation. No speculative database/host changes.
- **Closure:** approved provisioning lifecycle and measured tenant-scale isolation/recovery proof; existing edition contracts preserved.

### TF-023 — Execution model/provider provenance mismatch
- **Status / priority:** OPEN_DEFERRED / P3 (delivery evidence integrity). Owner: Architect/delivery.
- **Evidence:** WORKER_REPORTED: Claude audit claims actual Sonnet 5 vs Metis DeepSeek Flash environment label; actual provider/model not independently verified; no assertion of identity based on self-report.
- **Next bounded action:** record configured alias and provider-returned resolved model/worker session separately when available; redact credentials, mark unverifiable provenance UNKNOWN. Do not claim models are interchangeable or treat model label as proof of quality.
- **Closure:** reproducible provenance record and mismatch detection; exact source/evidence and independent quality gate still authoritative.

**2026-12-08 disposition:** External Claude audit supplied by owner; all nine risk groups retained as TF-014..023 (CI/ratchet and infrastructure/security tracked explicitly), with TF-003/013 cross-links. Priority is Architect triage, not authorization or runtime finding. No local access, tests, product changes, baseline changes, migration, route activation or automatic execution. S08.2/3 integrated verification remains in-flight against frozen task `6c4796618f4b95ac2c39b329245b7b000a5e9629`; this register-only descendant does not change its candidate, task inputs or acceptance matrix. Keep verification on exact issued source; reconcile docs-only ancestry at final review without force-push or altering evidence.

## Related observations (not separate authorized tasks)

- **Admin order operations:** earlier assessment noted that pending-payment plus expired reservation may expose only cancel on the admin operations menu. Customer-facing checkout-scoped retry was subsequently fixed and live-accepted (`1ae919f2`, `c1dab07c`), but this **does not** establish that an admin operation should exist or is authorized. Treat as `NEEDS_REPRODUCTION` before filing an implementation task.
- **Frontend system-wide multilingual debt:** the cart and order surfaces contain older `fa/en` branches. This register tracks the verified order-detail example; broader scan needs a separate authorized read-only audit.
- **Global test baseline:** test-suite failure counts are Worker reports until independently reproduced; no global regeneration or self-authorized cleanup.

## Review log

- 2026-12-08 — Owner-requested external Claude audit triaged into TF-014..023; source-verified facts distinguished from reported hypotheses. Deferred, no implementation authorization; S08.2/3 acceptance unchanged.

- 2026-10-12 — Explicit user-requested registration of storefront i18n and customer-copy findings TF-009..012 after shipping bugfix `e8abc8378`; no production repair authorized.

- 2026-10-12 — Recorded tooltip ownership, accessibility/top-layer and admin-grid type/header risks (TF-006..008) from Cursor's still-uncommitted tooltip report; status WORKER_REPORTED pending code review.

- 2026-10-12 — Created from audit findings surfaced during `5aba09f8` (reservation-cycle card moved to page bottom; movement itself accepted). Initial findings deferred; no repairs authorized or run.

<!-- ARCHITECT-AGENT-ROUTING-2026-11-24 -->
**Mandatory architect recovery first step (owner decision 2026-11-24):** read [TOOBA-ARCHITECT-AGENT-ROUTING](TOOBA-ARCHITECT-AGENT-ROUTING.md) and select the actual worker branch before applying any instructions below. OpenCode isolated tasks use their own v1.3.0 governance, not the Cursor structural checker; the Cursor instructions below remain binding for Cursor. Shared product architecture is unchanged.

**OpenCode task-issuance owner directive (2026-12-03):** before issuing or continuing any OpenCode task, read and apply [ARCHITECT-DELIVERY-METHOD §3B](../opencode/ARCHITECT-DELIVERY-METHOD.md#3b-owner-directive-2026-12-03--bounded-fast-development-and-visible-build-progress-binding). Plan focused checks, reusable evidence, same-port HMR when appropriate, one final candidate build, bounded retries and visible command progress. No automatic repair loop, no skipped mandatory evidence or weakened AQ gates. OpenCode-only; Cursor/main unaffected.

## Owner recovery directive — Promotion eligibility conditions / no-Bridge workflow (2026-12-04)

**Owner decision (2026-12-04):** The ChatGPT architect does **not** have a usable OpenCode Bridge in this environment. Do not make Bridge access a prerequisite, do not keep retrying Bridge, and do not claim access to the prior local working tree or its uncommitted diff. GitHub repository access is available and is the source of truth for the work the architect can inspect and preserve.

**Historical preview checkpoint (2026-12-05; superseded for large-selection implementation by the final section):** the owner requested a design-only redesign of Promotion customer targeting. Source is committed on the existing branch at `5dcaba7a5f4b2e40eda35c38291d2fbc6122409d`: two inclusion modes (All customers / Dynamic selection), one dynamic selector for Direct customer / Membership level / Customer group, shared `AppConditionBuilder`, shared searchable vertical-summary `AppMultiSelect`, and a separate counted/warning-styled Excluded customers tab. The next step is the bounded preview-only task `TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-PREVIEW` to pull, run focused checks and show this design on the existing `:3000` preview. OpenCode must not edit source or integrate APIs. Stop for owner visual review before moving to the next tab. **Later stage:** only after owner visual approval does the architect continue Promotion API/CQRS/durable selection-session integration, all-language localization and source review; only then issue the separate final OpenCode build/test/migration task for the two existing DEV databases.

**Recovery truth:** The prior chat activity log records that the architect inspected branches and Promotion sources, designed remote selection, repaired selection architecture, advanced the redesign, implemented validation coverage and worked on the conditions authoring path. These activity records establish the workstream and intent, but do not contain a recoverable source diff. The recovered backend chain is preserved through `fa3640d`; recovery/checkpoint commits are `cb87bb7` and `b71e5fa`. The 13-commit implementation chain changes 33 files (+2,491/-259) but has no changed `src/frontend/**` paths. Therefore the exact final React changes from the previous chat remain **unverified / not recovered**. Never claim they were recovered or silently discard the gap. Reconstruct missing UI work from the existing source, requirements and previous activity descriptions as new, reviewed commits.

**Superseding 64-commit source audit (2026-12-04):** the audited branch tip at the time of that audit was ef46c2cd1b83a20dda438639767439fd4fbb8df3. The range 7740f3199136e01b86c8304e347b9eb70f2f01c1 → ef46c2cd1b83a20dda438639767439fd4fbb8df3 contains 64 commits, 165 files and +13,240 / -563 lines. Read [the complete source audit](../opencode/tasks/TOOBA-PROMOTION-ELIGIBILITY-RECOVERY/64-COMMIT-SOURCE-AUDIT-2026-12-04.md) and Section 8 of the recovery checkpoint before continuing. The older 13-commit / no-frontend statement above describes only the earlier fa3640d recovery slice; it is not the current branch scope. The audited branch already contained React preview/editor work as well as the expanded Promotion backend foundation. Do not recreate existing work. The immediate owner override is the design-only UX rework below; the later critical gap remains end-to-end React integration with durable Promotion draft/tree/selection-session APIs, plus all-language localization and unexecuted validation. The prior local uncommitted diff remains unverified; only committed GitHub source is audited.



## Latest owner override — Promotion «شرایط دریافت» visual review (2026-12-04)

**Authority:** [Recovery Checkpoint §9](../opencode/tasks/TOOBA-PROMOTION-ELIGIBILITY-RECOVERY/RECOVERY-CHECKPOINT-2026-12-04.md#9-owner-visual-review--offer-selector-and-condition-ux-reset-2026-12-04)  
**Reviewed source baseline:** `8e8c6522d269c10d7b2859bab06b9cf883e17ab3` on `opencode/iso-agents-002`.  
**Decision-record commit:** `2a3a2797b1f5b94d6a3693bb3f95e738e5e1e001`.  
**Status:** design-only rework committed at `a0bebc9e1a421ca48b4e99f36d6b8377614896b2`; preview-only verification and owner visual approval pending. OpenCode may build/serve this preview only; no redesign, API integration or migration before owner approval.

Binding interpretation:
- Rule cards are independent. There is no AND/OR/NOT between separate Rules and no campaign-level rule group.
- Preserve approved AND/OR/NOT condition semantics **inside one Rule**; simplify the UX and use business wording. Do not delete condition-tree/domain capability or conflate it with rule composition.
- The condition-add interaction must immediately create a visible editable condition; no confusing combo-plus-separate-add/no-op flow and no requirement to create an empty technical group first.
- Offer selection must not render selected items as inline tags or rows. The shared `AppGridSelectionDialog` is already used by both Offer and Customer pickers; remove the Offer-specific inline two-row preview and show only the selected count plus a clear manage/review action.
- Remove redundant Offer mode-button helper text and align controls. Customer selection has the same UX concern and must follow the same reusable interaction pattern, but Offer remains the first visual-review target.
- Current preview uses local UI state/sample references; **do not connect API/CQRS/durable selection sessions yet**. No migrations, database, Host, port, branch or worktree changes. Owner approval is required before integration.
- The prior `TOOBA-PROMOTION-OFFER-SELECTOR-PREVIEW` OpenCode task is superseded for visual acceptance. Its requirements to verify visible selected-row summaries and raw nested logical controls are historical, not current UX acceptance criteria. See its status banner and Recovery Checkpoint §9.

**Next action:** execute [TOOBA-PROMOTION-UX-REVIEW-PREVIEW](../opencode/tasks/TOOBA-PROMOTION-UX-REVIEW-PREVIEW/OPENCODE-TASK.md) as a preview-only verification task, then return the same preview route for owner review. Overall feature remains PARTIAL. Do not infer build/test/migration success from the committed source or a screenshot.

---

**Mandatory continuity protocol (prevents loss at chat/session limits):**
1. Work only from the actual GitHub branch tip; verify branch and HEAD before each implementation batch. Keep `opencode/iso-agents-002`; no new branch, worktree, Host, port or database.
2. Inspect source and architecture before editing. Preserve all existing commits; no force-push, reset, rebase, clean, or history rewrite.
3. Commit and push each coherent implementation milestone directly to the same branch. Do not leave a large uncommitted batch or wait until the end of a chat.
4. After each milestone, update the durable recovery checkpoint with commit SHA, exact files/scope, decisions, remaining work, and truthful test/build/migration status; commit that checkpoint too.
5. At the end of every chat/session, leave a concise handoff in the repository identifying exact HEAD, last completed milestone, next concrete action, constraints and unresolved evidence. A new chat must read this bootstrap pointer and checkpoint before continuing.
6. Do not run build, test suites, restart Host, or apply migrations as the architect's substitute for OpenCode. Finish source work and issue one bounded OpenCode task with exact base, commands, evidence requirements, and migration order for both existing DEV databases.
7. OpenCode must not change architecture, redesign the feature, create branches/worktrees/ports/Hosts/databases, or broaden scope. It executes the issued build/tests/migrations, records actual results, commits/pushes execution artifacts, and stops for architect review.

**Implementation completion gates:** Promotion owns selection-set behavior and persistence; preserve CQRS, Contracts, module ownership and current folder structure. The UI must use the durable selection-session APIs (not mock-only state), server-side search, stable IDs, server-derived counts, bounded pages (20) and bounded batches (up to 200). Never transfer hundreds of thousands of IDs to the browser or render one tag per selected item. Support the full required condition set and nested AND/OR/NOT. Localization must use the central Language Registry and all registered language resources, not a hard-coded Persian/English union. Preserve existing product semantics and the owner's «شرایط دریافت» scope; do not drift into Benefits or redesign the discount execution engine.

**Current branch baseline at directive creation:** `b71e5fab8f3385709a3c92add9b50a094b9fbf07`. The implementation candidate `fa3640d` and recovery documentation are preserved. Overall feature status remains PARTIAL until React integration/localization/source review is complete and OpenCode supplies build, test and both-database migration evidence.

---

## Current OpenCode feature recovery — TB-296 (2026-11-28)
For the OpenCode feature lane `opencode/iso-agents-002` (not historical TMAR/Cursor), resume from [OWNER-UAT-RECOVERY-SOT](../opencode/tasks/TB-296-PRICING-ARCHITECT-FINAL-VERIFICATION/OWNER-UAT-RECOVERY-SOT.md). Current work: owner-approved [TB-296-OFFER-SHIPPING-METHOD-BINDING-IMPLEMENTATION](../opencode/tasks/TB-296-OFFER-SHIPPING-METHOD-BINDING/TASK.md), one full implementation goal, [immutable 26-ID matrix](../opencode/tasks/TB-296-OFFER-SHIPPING-METHOD-BINDING/ACCEPTANCE-MATRIX.json), exact remote branch HEAD before edits. Approved TSX design and verified preview evidence locked; current operational implementation NOT_STARTED at issuance. Prior Offer pricing formal acceptance remains separate. Preserve verified prior evidence, no correction loops; do not start Discount automatically. Independent architect AQ01–08 review and formal gate required. This pointer does not supersede historical TMAR architecture locks or current-state JSON.

# Mandatory delivery governance — TOOBA-DELIVERY-001 — 2026-11-21

Before issuing, implementing or reviewing a task, read [TOOBA-DELIVERY-ASSURANCE](TOOBA-DELIVERY-ASSURANCE.md) (root-relative path: `docs/architecture/TOOBA-DELIVERY-ASSURANCE.md`). Large tasks require a source-grounded architecture/scenario plan BEFORE production edits and ordered small connected waves INSIDE the same authorized task. Exact issued requirements cannot be dropped. Save must be proved through the real form/owning command and independent reread; modal-open/helper-only/HTTP200/chunk strings do not establish delivery. Run the plan and review structural gates in `docs/ai/delivery/check-readiness.mjs`; independently review the evidence because this checker cannot establish its truth. Missing mandatory proof is PARTIAL/BLOCKED. Worker PASS is never Architect ACCEPT or owner acceptance. Preserve the BRIDGE-WAKE-V1 envelope and task naming; no new queue/polling/agent or automatic task. This governance update does not accept or complete historical Story claims below.

---

Tooba Architect Bootstrap

Canonical bootstrap for recovering the Tooba architecture context after chat/session loss.

## Current Order Recovery (authoritative)

- Locks: ARCH-COMPLETE-002, HOST-MODULE-ENDPOINT-001, ARCH-CQRS-001/002
- Golden wave = COMPLETE + USER_ACCEPTED; backend-only; frontendFrozen = true
- Complete modules: Cart, Settlement, Fulfillment, Returns, Notification, Support, Wallet, Payment, Promotion, Offer, Order, Inventory
- Eleven HTTP-owning modules use MODULE_ENDPOINTS + MEDIATR_12_5.
- Inventory = INTERNAL_ONLY / NOT_APPLICABLE / INTERNAL_USE_CASE_BOUNDARIES
- reopenedModules = empty; internalApplicabilityReviewModules = empty; activeModuleRecovery = empty
- Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT
- Order = COMPLETE_REFERENCE_PATTERN after TB-TMAR-ORDER-GOLDEN-001-FINAL-CLOSURE (prior: TB-TMAR-ORDER-GOLDEN-001-R11-R1, TB-TMAR-ORDER-GOLDEN-001-R11, TB-TMAR-ORDER-GOLDEN-001-R10, TB-TMAR-ORDER-GOLDEN-001-R9, TB-TMAR-ORDER-GOLDEN-001-R8, TB-TMAR-ORDER-GOLDEN-001-R7, TB-TMAR-ORDER-GOLDEN-001-R6, TB-TMAR-ORDER-GOLDEN-001-R3, TB-TMAR-ORDER-GOLDEN-001-R3B, TB-TMAR-ORDER-GOLDEN-001-R4, TB-TMAR-ORDER-GOLDEN-001-R4-R1, TB-TMAR-ORDER-GOLDEN-001-R5, TB-TMAR-ORDER-GOLDEN-001-R5-R1)
- Post-closure quality: TB-TMAR-ORDER-POSTCLOSURE-QUALITY-001-R1 (complete transport FluentValidation coverage; Order remains COMPLETE_REFERENCE_PATTERN)
- Post-closure structure: TB-TMAR-ORDER-POSTCLOSURE-STRUCTURE-001 (Order.Endpoints capability foldering); TB-TMAR-ORDER-POSTCLOSURE-STRUCTURE-002 (Order.Infrastructure capability + integration foldering); TB-TMAR-ORDER-POSTCLOSURE-STRUCTURE-LOCK-001 (ARCH-COMPLETE-002 structure lock; Order STRUCTURE_CERTIFIED); TB-TMAR-CART-ARCH-COMPLETE-002-REVERIFY-001 (Cart STRUCTURE_CERTIFIED under ARCH-COMPLETE-002 + complete endpoint-reachable validator coverage); TB-TMAR-CART-ARCH-COMPLETE-002-REVERIFY-001-R1 (Cart ARCH-COMPLETE-002 SoT consistency repair + durable coherence guard)
- Cart Host residual: TB-TMAR-CART-HOST-RESIDUAL-REVERIFY-001 (HOST_CART_ILLEGAL_AUTHORITY = 0; Cart expiry + persistence policy Cart-owned; Host worker shell only; no broad Cart global usings)
- Cart post-certification semantic/ownership repair: TB-TMAR-CART-POSTCERT-SEMANTIC-HOST-CLOSURE-001 (Host owns zero Cart implementation classes; Cart expiry worker/options + persistence adapter Cart-owned; persistence-hours fully async; CreateGuestCart uses canonical commerce context; no hardcoded Persian presentation fallbacks)
- Cart commerce-authority repair: TB-TMAR-CART-POSTCERT-SEMANTIC-HOST-CLOSURE-001-R1 (Cart owns no commerce policy default; platform-owned StoreCommerceContext is the effective storefront commerce authority consumed by Cart; fail-closed cart.commerce.* codes; Cart remains COMPLETE_REFERENCE_PATTERN + STRUCTURE_CERTIFIED)
- Cart store-commerce fail-fast: TB-TMAR-CART-STORE-COMMERCE-FAILFAST-001 (Production startup fails fast on incomplete/invalid StoreCommerce; Marketplace validates deployment Market/Currency/SalesChannel; SingleStore validates every ACTIVE tenant (Disabled/Suspended skipped); SalesChannel validated against canonical Tooba.Offer.Contracts.Dtos.SalesChannel; Cart code untouched; Cart remains COMPLETE_REFERENCE_PATTERN + STRUCTURE_CERTIFIED)
- StoreContext foundation extraction: TB-TMAR-STORECONTEXT-FOUNDATION-001 (effective store commerce context extracted from Tooba.BuildingBlocks to Tooba.StoreContext.Contracts + Tooba.StoreContext.Infrastructure; request and worker paths assign StoreContext separately from technical CommerceContext; Cart consumes only StoreContext.Contracts with zero Host dependency; parent fail-fast preserved; no new default; no Shared-DB claim; StoreContext = FOUNDATION_EXTRACTED_NOT_YET_STRUCTURE_CERTIFIED)
- StoreContext golden hardening: TB-TMAR-STORECONTEXT-GOLDEN-001 (StoreCommerceContext.Currency -> DefaultCurrency: default storefront selection input only, never a single-currency transaction/line/order/payment invariant; canonical key StoreCommerce:DefaultCurrency, no silent Currency alias; Cart adapter wording only; StoreContext = PLATFORM_CONTEXT_REFERENCE_PATTERN / INTERNAL_ONLY / NOT_APPLICABLE endpoints / NOT_APPLICABLE_NO_APPLICATION_USE_CASE, ARCH-COMPLETE-002 STRUCTURE_CERTIFIED, no ceremonial Application/Endpoints/MediatR; Cart single pricing-currency residual debt explicitly NOT repaired; Cart/Order certifications preserved)
- StoreContext golden ACCEPTED: TB-TMAR-STORECONTEXT-GOLDEN-001 (Architect-ACCEPTED at f2667a249d43fb542903a08b429cd1ea8e219704; DefaultCurrency default-selection semantics; StoreContext = PLATFORM_CONTEXT_REFERENCE_PATTERN / INTERNAL_ONLY / ARCH-COMPLETE-002 STRUCTURE_CERTIFIED)
- Cart multi-currency bounded audit: TB-TMAR-CART-MULTICURRENCY-AUDIT-001 (AUDIT-ONLY; zero production code change; deterministic next-implementation map; Order/Checkout/Payment deferred)
- Cart multi-currency line slice: TB-TMAR-CART-MULTICURRENCY-LINES-001 (ShoppingCart.Currency -> DefaultCurrency selection metadata only; physical DB column currency unchanged, no migration; optional requested currency on add-line; existing line requotes in its own sticky QuotedCurrency; merge never falls back to cart default; line currency truth fails closed with cart.line.currency_missing; CartPage exposes TotalsByCurrency and no cross-currency scalar; Pricing contracts unchanged and remain quote authority; Order/Checkout/Payment multi-currency explicitly deferred)
- Cart multi-currency Order compatibility repair: TB-TMAR-CART-MULTICURRENCY-LINES-001-R1 (Order shipping no longer sums per-currency Cart totals; StorefrontCartCurrencyCompatibility requires exactly one distinct non-empty line currency and never uses Cart.DefaultCurrency as Order transaction authority; mixed/missing line currency fails closed with checkout.multicurrency.not_supported before shipping arithmetic, repricing, reservation or Order persistence; CheckoutDirectory/CheckoutSubmitHost take CheckoutGroup + SellerOrder currency, MoneyPlaces and Pricing selector from the sole line currency; Cart code, Pricing contracts, Payment and frontend untouched; Cart = ACCEPTED_WITH_ORDER_SINGLE_CURRENCY_COMPATIBILITY_GUARD; Order boundary = SINGLE_CURRENCY_ONLY_FAIL_CLOSED_UNTIL_DEDICATED_WAVE; Order multi-currency = DEFERRED; Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT)
- Fulfillment structure certification: TB-TMAR-FULFILLMENT-ARCH-COMPLETE-002-STRUCTURE-001 (Fulfillment is ARCH-COMPLETE-002 STRUCTURE_CERTIFIED after Host evacuation: Application/Endpoints/Contracts/Domain/Infrastructure capability and integration foldering verified live, exact path-derived namespace equality enforced in FulfillmentArchitectureGuardTests replacing the old loose StartsWith acceptance, explicit root allowlists enforced (Application/Domain/Contracts/Infrastructure root empty, Endpoints root = FulfillmentEndpointModule.cs only) with flattened-file absence checks, NO_NAMESPACE_ALIAS_WORKAROUND enforced against TypeForwardedTo and foreign-module Application/Infrastructure/Domain aliases, validator coverage unchanged at 15 endpoint requests = 10 VALIDATOR_REQUIRED present + 5 NO_VALIDATOR_REQUIRED with MediatR 12.5.0 and ISender-only endpoints, Host Fulfillment-specific files/types = ZERO and Fulfillment -> Host = ZERO, AccessControl behind the neutral IPlatformEffectiveAccessReader seam and Order.Contracts-only ordering, manifest certifies Fulfillment and drops it from uncertifiedHttpOwningModules while structureLock.certifiedModules = Order, Cart, StoreContext, Offer, Payment, Settlement, Fulfillment; Checkout remains PAUSED_AT_SAFE_W5_CHECKPOINT and frontendFrozen = true; workflow = HOST_FIRST_FOLDER_BY_FOLDER with next Host folder = AccessControl; evidence docs/evidence/TB-TMAR-FULFILLMENT-ARCH-COMPLETE-002-STRUCTURE-001/fulfillment-structure-certification.md)
- Current next task (CURRENT — reconciled by TB-TMAR-HOST-ROOT-FINAL-CERT-001): USER_REVIEW_HOST_ROOT_FINAL_CERT_001
- Latest accepted task (FINAL HOST ROOT CERT): `TB-TMAR-HOST-ROOT-FINAL-CERT-001` = `HOST_ROOT_FINAL_CERTIFIED` / `HOST_PROGRAM_COMPOSITION_ROOT_CERTIFIED` / `HOST_TMAR_EVACUATION_FINAL_CLOSURE_CERTIFIED`; Program.cs sole root .cs; bounded hygiene only; Behavior-Change = NONE.
- Preceding accepted certify (HISTORICAL for current pointer): `TB-TMAR-HOST-CONFIGURATION-AMC-001-W2-CERT` = `HOST_CONFIGURATION_AMC_CERTIFIED` / `HOST_CONFIGURATION_PLATFORM_BOUNDARY_CERTIFIED`; 9 files / 9 types; EXACT `Tooba.Host.Configuration`; production ZERO; impl SHA remains W1 `32719977bc6408490fe5945d75dedaa5c2f7af4c`.
- Preceding accepted implementation wave (HISTORICAL for current pointer): `TB-TMAR-HOST-CONFIGURATION-AMC-001-W1` = 9 files / 9 types; EXACT `Tooba.Host.Configuration`; TrustedProxies/PrimaryDomain fail-fast; legacy ConnectionString removed.
- Preceding accepted analyze (HISTORICAL for current pointer): `TB-TMAR-HOST-CONFIGURATION-AMC-001` = ANALYSIS_ONLY; 1 file / 9 types; path↔namespace VIOLATION; MUST_SPLIT; KEEP platform dispositions; Offer.Contracts SalesChannel enum coupling accepted with debt.
- Preceding accepted certify (HISTORICAL for current pointer): `TB-TMAR-HOST-PERSISTENCE-AMC-001-W2-CERT` = `HOST_PERSISTENCE_AMC_CERTIFIED` / `HOST_PERSISTENCE_PLATFORM_BOUNDARY_CERTIFIED`; 1 file / 1 type; EXACT `Tooba.Host.Persistence`; production change ZERO.
- Preceding accepted analyze (HISTORICAL): `TB-TMAR-HOST-PERSISTENCE-AMC-001` = ANALYSIS_ONLY; KEEP_AS_GLOBAL_HOST_PERSISTENCE_PLATFORM; recommended DIRECT W2-CERT.
- Preceding accepted certify (HISTORICAL for current pointer): `TB-TMAR-HOST-OUTBOX-AMC-001-W2-CERT` = `HOST_OUTBOX_AMC_CERTIFIED` / `HOST_OUTBOX_PLATFORM_BOUNDARY_CERTIFIED`; production change ZERO; impl SHA remains W1 `382ef10a...`.
- Preceding accepted implementation wave: `TB-TMAR-HOST-OUTBOX-AMC-001-W1` = MIGRATE; 7 files / 7 types; EXACT `Tooba.Host.Outbox`.
- Preceding accepted analyze (HISTORICAL): `TB-TMAR-HOST-OUTBOX-AMC-001` = ANALYSIS_ONLY; 3 files / 6 types; path↔namespace VIOLATION; MUST_SPLIT; OCE/options debts.
- Preceding accepted certify (HISTORICAL): `TB-TMAR-HOST-OBSERVABILITY-AMC-001-W2-CERT` = `HOST_OBSERVABILITY_AMC_CERTIFIED` / `HOST_OBSERVABILITY_PLATFORM_BOUNDARY_CERTIFIED`.
- Preceding accepted implementation wave (HISTORICAL Observability): `TB-TMAR-HOST-OBSERVABILITY-AMC-001-W1` = EXACT namespace `Tooba.Host.Observability`; ClientIp omitted; impl SHA `f1425fed...`.
- Preceding accepted analyze (HISTORICAL Observability): `TB-TMAR-HOST-OBSERVABILITY-AMC-001`.
- Latest accepted certification (HISTORICAL Messaging): `TB-TMAR-HOST-MESSAGING-AMC-001-W2-CERT` = `HOST_MESSAGING_AMC_CERTIFIED` / `HOST_MESSAGING_PLATFORM_BOUNDARY_CERTIFIED`.
- Preceding accepted implementation wave (HISTORICAL Messaging): `TB-TMAR-HOST-MESSAGING-AMC-001-W1` = EXACT namespace `Tooba.Host.Messaging`; 7 files / 7 types; impl SHA `f29a8813...`.
- Current Host checkpoint = `HOST_ROOT_FINAL_CERTIFIED`; automatic next implementation = NONE; next Host folder = null; stale pointer = ZERO.
- Gate (CURRENT): USER_DECISION_REQUIRED_NO_AUTOMATIC_NEXT_IMPLEMENTATION_TASK
- Preceding accepted certify (HISTORICAL for current pointer): `TB-TMAR-HOST-HEALTH-AMC-001-W2-CERT` = `HOST_HEALTH_AMC_CERTIFIED` / `HOST_HEALTH_PLATFORM_BOUNDARY_CERTIFIED`.
- Preceding accepted migrate (HISTORICAL for current pointer): `TB-TMAR-HOST-HEALTH-AMC-001-W1`.
- Preceding accepted analyze (HISTORICAL for current pointer): `TB-TMAR-HOST-HEALTH-AMC-001` = ANALYSIS_ONLY; path↔namespace VIOLATION; IServiceProvider bus locator debt; disclosure debt.
- Preceding accepted certify (HISTORICAL for current pointer): `TB-TMAR-HOST-MULTITENANCY-AMC-001-W2-CERT` = `HOST_MULTITENANCY_AMC_CERTIFIED`.
- Preceding accepted migrate (HISTORICAL for current pointer): `TB-TMAR-HOST-MULTITENANCY-AMC-001-W1`.
- Preceding accepted analyze (HISTORICAL for current pointer): `TB-TMAR-HOST-MULTITENANCY-AMC-001` = ANALYSIS_ONLY; path↔namespace VIOLATION; MUST_SPLIT.
- Preceding accepted recovery repair (HISTORICAL for current pointer): `TB-TMAR-HOST-ERRORS-AMC-001-W2-CERT-R1`; Security stamp `73a80ee...`; Errors cert stamp `8d5e6a2...`.
- Preceding accepted certify (HISTORICAL for review gate): `TB-TMAR-HOST-ERRORS-AMC-001-W2-CERT` = `HOST_ERRORS_AMC_CERTIFIED`.
- Preceding accepted migrate (HISTORICAL for current pointer): `TB-TMAR-HOST-ERRORS-AMC-001-W1`.
- Preceding accepted analyze (HISTORICAL for current pointer): `TB-TMAR-HOST-ERRORS-AMC-001` = ANALYSIS_ONLY; mapper was ACTIVE_LEGACY; path↔namespace VIOLATION.
- Preceding accepted certification (HISTORICAL for current pointer): `TB-TMAR-HOST-SECURITY-AMC-001-W3-CERT` = HOST_SECURITY_AMC_CERTIFIED; KEEP_THIN_PLATFORM_SECURITY_BOUNDARY_CERTIFIED_CURRENT_19.
- Preceding accepted structure reconciliation (HISTORICAL): `TB-TMAR-HOST-SECURITY-AMC-001-W2`.
- Preceding accepted recovery stamp (HISTORICAL): `TB-TMAR-HOST-SECURITY-AMC-001-W1-R1`.
- Preceding accepted certification (HISTORICAL; Host/Admin CERT preserved): `TB-TMAR-HOST-ADMIN-ACCESS-AMC-001-W3-CERT` = HOST_ADMIN_ACCESS_AMC_CERTIFIED + HOST_ADMIN_FULLY_CERTIFIED; Host/Admin=17 Grid HOST_ZERO; Panel CERT preserved; historical stop `USER_REVIEW_HOST_ADMIN_ACCESS_AMC_001_W3_CERT`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-JOBS-DEAD-REGISTRY-CLEANUP-001-R1`; Host/Jobs ABSENT / HOST_ZERO_DEAD_INFRA_REMOVED; historical stop `USER_REVIEW_HOST_JOBS_DEAD_REGISTRY_CLEANUP_001_R1`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-COMPOSITION-AMC-001-R1`; Host/Composition PRESENT / KEEP; exact path↔namespace `Tooba.Host.Composition`; historical stop `USER_REVIEW_HOST_COMPOSITION_AMC_001_R1_KEEP_GENERIC_HOST_COMPOSITION_ROOT`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-COMPOSITION-AMC-001`; Host/Composition KEEP; historical stop `USER_REVIEW_HOST_COMPOSITION_AMC_001_KEEP_GENERIC_HOST_COMPOSITION_ROOT`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-LOCALIZATION-AMC-001-R1`; Host/Localization ABSENT / CLOSED_HOST_ZERO preserved; historical stop `USER_REVIEW_HOST_LOCALIZATION_AMC_001_R1_CLOSED_HOST_ZERO`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-LOCALIZATION-AMC-001`; Host/Localization ABSENT / CLOSED_HOST_ZERO; historical stop `USER_REVIEW_HOST_LOCALIZATION_AMC_001_CLOSED_HOST_ZERO`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-CATALOGADAPTERS-AMC-001`; Host/CatalogAdapters ABSENT / CLOSED_HOST_ZERO; historical stop `USER_REVIEW_HOST_CATALOGADAPTERS_AMC_001_CLOSED_HOST_ZERO`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-ORDER-AMC-001-R1`; Host/Order KEEP Contracts-only; Application leakage CLOSED; historical stop `USER_REVIEW_HOST_ORDER_AMC_001_R1_KEEP_THIN_HOST_ADAPTER`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-ORDER-AMC-001`; Host/Order PRESENT / KEEP; historical stop `USER_REVIEW_HOST_ORDER_AMC_001_KEEP_THIN_HOST_ADAPTER`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-SETTINGS-AMC-001`; Host/Settings ABSENT / CLOSED_HOST_ZERO; historical stop `USER_REVIEW_HOST_SETTINGS_AMC_001_CLOSED_HOST_ZERO`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-CACHING-AMC-001-R1`; Host/Caching KEEP; retirement race CLOSED; historical stop `USER_REVIEW_HOST_CACHING_AMC_001_R1_KEEP_GENERIC_HOST_INFRASTRUCTURE`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-CACHING-AMC-001`; Host/Caching PRESENT / KEEP_AS_GENERIC_HOST_CACHE_INFRASTRUCTURE; EXACT `Tooba.Host.Caching`; historical stop `USER_REVIEW_HOST_CACHING_AMC_001_KEEP_GENERIC_HOST_INFRASTRUCTURE`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-OPERATORPROFILE-AMC-001-R1`; Host/OperatorProfile ABSENT / CLOSED_HOST_ZERO preserved; Domain SemanticException ProfileRejected; Directory broad InvalidOperationException remap ZERO; historical stop `USER_REVIEW_HOST_OPERATORPROFILE_AMC_001_R1_CLOSED_HOST_ZERO`.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-OPERATORPROFILE-AMC-001`; Host/OperatorProfile ABSENT / CLOSED_HOST_ZERO preserved.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-SUPPORT-AMC-001-R1`; Host/Support ABSENT / CLOSED_HOST_ZERO; AccessControl.Contracts.Development prelude preserved.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-TRANSPORT-AMC-001`; Host/Transport PRESENT / KEEP_AS_GENERIC_HOST_TRANSPORT_INFRASTRUCTURE preserved.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-SUPPORT-AMC-001`; Host/Support ABSENT / CLOSED_HOST_ZERO preserved.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-WALLET-AMC-001`; Host/Wallet ABSENT / CLOSED_HOST_ZERO preserved.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-PRODUCTQNA-AMC-001`; Host/ProductQnA ABSENT / CLOSED_HOST_ZERO preserved.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-PREFERENCES-AMC-001`; Host/Preferences ABSENT / CLOSED_HOST_ZERO preserved.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-REVIEWS-AMC-001-R1`; Host/Reviews ABSENT / CLOSED_HOST_ZERO; message-text classification ZERO.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-PERSISTENCE-AMC-001` prior CERT claim; current pointer is the re-Analyze KEEP_AS_GLOBAL_HOST_PERSISTENCE_PLATFORM pending W2-CERT.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-REVIEWS-AMC-001`; Host/Reviews ABSENT / CLOSED_HOST_ZERO preserved.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-PAGECOMPOSITION-AMC-001`; Host/PageComposition ABSENT / CLOSED_HOST_ZERO preserved.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-SECURITY-AMC-001-R1`; Host/Security KEEP_THIN_PLATFORM certified (Payment.Contracts checkout actor port; ICurrentEdition seller edition; SemanticException checkout.authentication_required). Parent Security AMC remains accepted lineage.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-STORY-AMC-001-R1`; Host/Story ABSENT / CLOSED_HOST_ZERO preserved.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-STORY-AMC-001` — Host/Story evacuated to module Endpoints CQRS; HOST_ZERO.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-WISHLIST-AMC-001` at `cb573a8d8bf47c430483d4fd5ff604e3404bc60a`; Host/Wishlist ABSENT / CLOSED_HOST_ZERO.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-GRID-AMC-001-R5-R1` — Reviews→Catalog.Application/Domain ZERO; Host/Grid ABSENT / CLOSED_HOST_ZERO; Contracts-only title enrich + review product lookup. Storefront R4 and Seller R5 remain accepted historical lineage.
- Historical Grid work checkpoint: TB-TMAR-HOST-GRID-AMC-001-R5-R1 — Host/Grid HOST_ZERO preserved; Reviews Catalog boundary Contracts-only.
- Gate (HISTORICAL Grid stop superseded): USER_REVIEW_HOST_GRID_AMC_001_R5_R1_CLOSED_HOST_ZERO
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-STOREFRONT-AMC-001-R4` — `ACCEPTED` at `d2235ecebb6d2e8af4626c50927acf79ab50dc0d`; Host/Storefront is ABSENT / CLOSED_HOST_ZERO after R1–R4 evacuation to owning modules.
- Preceding accepted implementation wave (HISTORICAL lineage): `TB-TMAR-HOST-SELLER-AMC-001-R5` — state `ACCEPTED` (implementation commit `c08c4afaf194c3dbcf414275484622378150fbb5`; the final Host-owned seller surface — the Development route `GET /v1/seller/dev-contexts` and its seller demo-actor/authorization bootstrap — was evacuated from `Host/Seller` into the AccessControl development capability: `Tooba.AccessControl.Endpoints/Seller/Development/SellerDevContextEndpoints.cs` -> `Tooba.AccessControl.Application/Development/Seller/GetSellerDevContextsQuery`/Handler over an AccessControl-owned `ISellerDevContextStore` port -> `Tooba.AccessControl.Infrastructure/Development/Seller/SellerDevContextBootstrap.cs`; cross-module access is Contracts-only (`Party.Contracts` `IPartyDevelopmentSeedGateway`, `Identity.Contracts` `IIdentityAuthenticationService`, neutral `BuildingBlocks` `IAuthorizationTupleWriter`) with ZERO foreign DbContext/Application/Domain/Infrastructure/Persistence; Host/Seller production files 2 -> 0; Host-owned seller routes 1 -> 0; `Host/Seller` directory ABSENT; Host/Development sink regression = ZERO; duplicate route ownership = ZERO; `Host/Security/Seller` remains the canonical R1A thin security-adapter boundary; development behavior preserved exactly; full Host/Seller folder certification = PASS / `CLOSED_HOST_ZERO`; no R6 created). Historical Host checkpoint = `Seller` (CLOSED).
- Preceding accepted implementation wave in this family (ACCEPTED lineage): `TB-TMAR-HOST-SELLER-AMC-001-R4` — state `ACCEPTED` (implementation commit `a5f353c02329a1667b74a09e7ba4bf6eb1a12b38`; the Host-owned seller dashboard route `GET /v1/seller/dashboard`, its `SellerDashboardSummary` view and the Host `SellerPanelComposer` display-name composition were evacuated from `Host/Seller` into Order: `Tooba.Order.Endpoints/Seller/SellerDashboardEndpoints.cs` -> `Tooba.Order.Application/Seller/Queries/GetSellerOrderDashboardSummary/*` returning the Order-owned `SellerDashboardView` enriched from `Tooba.Party.Contracts/IPartyLookup` only (`ActiveOffers` fixed 0); `ISender`/MediatR 12.5 + canonical Result/SemanticError + `ApiResponseFactory`; the existing `IOrderSellerAuthorizer` port is reused, no second seller-auth mechanism; the zero-consumer `Host/Seller/SellerPanelComposer.cs` and `Host/Seller/SellerPanelModels.cs` residue was DELETED, not relocated; Host-owned seller routes 2 -> 1 (dev-contexts only); Host/Seller files 4 -> 2; Host/Seller dashboard layer leakage = ZERO; Host Order.Application = ZERO; Host Party.Application = ZERO).
- Preceding accepted implementation wave in this family (ACCEPTED lineage): `TB-TMAR-HOST-SELLER-AMC-001-R3` — state `ACCEPTED` (the two Host-owned seller settings routes — `GET /v1/seller/settings`, `PUT /v1/seller/settings` — and the seller settings capability checks (`seller.settings.view`/`seller.settings.manage`, the duplicated Host `EnsureSellerCapabilityAsync` helper and the `OrganizationProfileWriteRequest` transport record) were evacuated from `Host/Seller/SellerSettingsEndpoints.cs` into Party: `Tooba.Party.Endpoints/Seller/PartySellerSettingsEndpoints.cs` + `IPartySellerAuthorizer` -> `Tooba.Party.Application/Seller/*` (GetSellerSettingsQuery/Handler, UpdateSellerSettingsCommand/Handler, UpdateSellerSettingsCommandValidator, PartySellerSettingsView) -> `Tooba.Party.Contracts/IPartySellerSettings` -> `Tooba.Party.Infrastructure/Seller/PartySellerSettingsAdapter` over `IPartyDirectory`; `ISender`/MediatR 12.5 + canonical Result/SemanticError + `ApiResponseFactory`; the thin `Tooba.Host.Security.Seller.HostPartySellerAuthorizer` adapter keeps the R1A `Host/Security/Seller` boundary canonical and unchanged; Host-owned seller routes 4 -> 2 (dashboard, dev-contexts); Host/Seller files 5 -> 4; `SellerSettingsEndpoints.cs` ABSENT; duplicate route ownership = ZERO; Host/Seller settings layer leakage = ZERO; implementation commit `5ab8bdc7f5e75c599313d8b444d18a4f6c80ffdf`).
- Preceding accepted implementation wave in this family (ACCEPTED lineage): `TB-TMAR-HOST-SELLER-AMC-001-R2` — state `ACCEPTED` (the three Host-owned seller Catalog routes — `GET /v1/seller/catalog-variants`, `PUT /v1/seller/products/{productId:guid}/attributes/{definitionId:guid}`, `PUT /v1/seller/products/{productId:guid}/variant-axes` — and the Catalog-owned portion of `Host/Seller/SellerPanelComposer.cs` were evacuated into Catalog: `Tooba.Catalog.Endpoints/Seller/CatalogSellerEndpoints.cs` + `ICatalogSellerAuthorizer` -> `Tooba.Catalog.Application/Seller/*` (ListSellerCatalogVariantsQuery/Handler, SellerCatalogVariantOption, ISellerCatalogVariantDirectory) reusing the module `SetProductAttributeCommand`/`SetProductVariantAxesCommand` -> `Tooba.Catalog.Infrastructure/Seller/SellerCatalogVariantDirectory.cs`; `ISender`/MediatR 12.5 + canonical Result/SemanticError + `ApiResponseFactory`; the thin `Tooba.Host.Security.Seller.HostCatalogSellerAuthorizer` adapter keeps the R1A `Host/Security/Seller` boundary canonical and unchanged; Host-owned seller routes 7 -> 4 (dashboard, dev-contexts, settings GET/PUT); duplicate route ownership = ZERO; Host/Seller CatalogDbContext + Catalog Application/Domain/Infrastructure/Persistence leakage = ZERO).
- Preceding accepted implementation wave in this family (ACCEPTED lineage): `TB-TMAR-HOST-SELLER-AMC-001-R1A` — state `ACCEPTED` (Host/Security/Seller is the canonical Host seller security platform boundary with ZERO foreign Application/Domain/Infrastructure/Persistence and no service locator; the Order Application port `ISellerOrderViewAccessReader` is Order-Infrastructure-owned in `Modules/Order/Tooba.Order.Infrastructure/Seller/SellerOrderViewAccessReader.cs` registered by `OrderModule`; the Host Order/Seller and Support seller authorizers no longer reference foreign Application error-code types; the stable seller security codes live in the Host-boundary-owned `Security/Seller/SellerSecurityErrorCodes.cs` with unchanged values; the neutral `Tooba.BuildingBlocks.Security.IPlatformEffectiveAccessReader` seam is preserved). Its recovery-pointer repair `TB-TMAR-HOST-SELLER-AMC-001-R1B` (`c9c02913`) is a docs-only stamp.
- Preceding accepted implementation wave in this family (HISTORICAL, superseded as current pointer): `TB-TMAR-HOST-DEVELOPMENT-PRODUCTWORKSPACE-MIGRATION-SEAM-001` — state `ACCEPTED` (Host foreign-DbContext migration orchestration replaced by the neutral `IModuleSchemaMigrator` seam in `BuildingBlocks/Tooba.Persistence`; `Host/Development/ProductWorkspaceDevelopmentBootstrap.cs` DELETED and replaced by the thin `Host/Development/DevelopmentSchemaMigrator.cs`; all 28 modules register their own migrator from their own Infrastructure composition root; the five accepted special migrators `IOffer/IPricing/IInventory/ITax/IPromotionSchemaMigrator` preserved unchanged; migration order parity 28 of 28; Host/Development remains exactly 5 production files; Host/Development foreign DbContext/persistence = ZERO; no schema/route/frontend change).
- Preceding accepted implementation wave in this family (HISTORICAL, superseded as current pointer): TB-TMAR-HOST-DEVELOPMENT-PRODUCTWORKSPACE-CATALOG-SEED-REHOME-001 (Wave 1, ACCEPTED; Catalog Development demo seed rehomed into `Catalog.Infrastructure/Development`; commit `e16781dc1899456aec20824afc01e19f53c9a70b`), whose parent analyze was TB-TMAR-HOST-DEVELOPMENT-PRODUCTWORKSPACE-ANALYZE-001. Wave 1 Catalog business seed is PRESERVED by Wave 2.
- Prior accepted implementation wave (HISTORICAL, superseded as current pointer): TB-TMAR-HOST-DEVELOPMENT-ENRICHER-CLOSURE-001 (ACCEPTED); `CatalogAttributeSchemaSellableEnricher.cs` evacuated from `Tooba.Host/Development/` into `Tooba.Catalog.Infrastructure/Development/` with Contracts-only foreign access (Party/Pricing/Inventory/Tax/Offer development-seed ports) and its `Program.cs` registration removed; Host/Development 6 -> 5 production files. Its open bounded debt `ProductWorkspaceDevelopmentBootstrap.cs` is now CLOSED by Migration Seam 001. Implementation commit `44e6dde059a85d749846a403a40d33f87e07ac6e`; docs-only checkpoint/SoT stamp commit `9e27fe75198e02dc0bf9e63966a90b744577104f`.
- Prior accepted implementation wave (HISTORICAL, superseded as current pointer): TB-TMAR-HOST-DEVELOPMENT-AMC-002 (ACCEPTED); implementation commit `ba6cf54c738d443dcb61efc4264aedc8608f2b63`; docs-only SoT stamp commit `5919039b2313ddc8d02864e47e9f636328990cfe`; Host/Development 12 -> 6 production files; two explicit unresolved bounded debts (`CatalogAttributeSchemaSellableEnricher.cs`, `ProductWorkspaceDevelopmentBootstrap.cs`) — both now CLOSED.
- Prior accepted TMAR task (HISTORICAL, superseded as current pointer): TB-TMAR-AUTHORIZATION-POSTCERT-CLEANUP-001 (CERTIFIED); implementation commit `498c46bd36c1d72934e97b137625cb07de84272a`; docs-only SoT stamp commit `736f23d34acb4f3989144f27675d1768fc7a65a9`; Root Global Boundaries R3 preserved (implementation `c63f6ebb818e7e35a548c5b3e20eb18a25a244c8`, SoT stamp `7d8ea21155109def56866eee2acdab2067fb457b`).
- AddressBook structure certification: TB-TMAR-ADDRESSBOOK-ARCH-COMPLETE-002-STRUCTURE-001 (AddressBook = COMPLETE_REFERENCE_PATTERN + ARCH-COMPLETE-002 STRUCTURE_CERTIFIED after the pre-cert repair closed the five audit blockers; exact path-derived namespaces, explicit root allowlists with legacy root artifacts evacuated, Host AddressBook folder absent with Host-owned routes 0 and 6 module-owned routes via MediatR 12.5 ISender, validator coverage 5/5 required present + 1 NO_VALIDATOR_REQUIRED (ListCustomerAddressesQuery) enforced by AddressBookValidatorCoverageGuardTests, cross-module boundary Order.Contracts-only, NO_SCHEMA_CHANGE, manifest promotes AddressBook into the certified modules with exactly one entry, structureLock.certifiedModules = Order, Cart, StoreContext, Offer, Payment, Settlement, Fulfillment, AccessControl, AddressBook; workflow stops at USER_REVIEW_ADDRESSBOOK_CHECKPOINT with Authentication NOT started; evidence docs/evidence/TB-TMAR-ADDRESSBOOK-ARCH-COMPLETE-002-STRUCTURE-001/addressbook-structure-certification.md)
- AccessControl final closure (authoritative): TB-TMAR-ACCESSCONTROL-FINAL-CERTIFICATION-AND-SOT-CLOSURE-001 (AccessControl Host folder ZERO, module-owned endpoints with MediatR 12.5 ISender, path↔namespace EXACT, 19 endpoint-reachable requests = 6/6 validators present + 13 NO_VALIDATOR_REQUIRED, Contracts-only boundaries; AccessControl = COMPLETE_REFERENCE_PATTERN + ARCH-COMPLETE-002 STRUCTURE_CERTIFIED; certifiedModules = Order, Cart, StoreContext, Offer, Payment, Settlement, Fulfillment, AccessControl; next Host folder = AddressBook; frontend frozen; Checkout PAUSED_AT_SAFE_W5_CHECKPOINT)
- Fulfillment pre-cert repair: TB-TMAR-FULFILLMENT-ARCH-COMPLETE-002-PRECERT-REPAIR-001 (exactly ten Fulfillment transport validators added under Tooba.Fulfillment.Application/Validators/{Seller,Customer,Admin,Shipping}: SellerMutateFulfillmentCommandValidator (FulfillmentId != Guid.Empty, Permission not null shape invariant, supplied ShipmentId != Guid.Empty, supplied optional strings not whitespace-only, supplied ShipmentLines free of null items with OrderLineId != Guid.Empty and Quantity > 0 — ActorUserId/SellerPartyId/ownership/existence/mutation-kind/shipping-method/tracking-provider semantics NEVER validated), GetSellerFulfillmentQueryValidator (FulfillmentId != Guid.Empty only), ListCustomerCheckoutFulfillmentsQueryValidator (CheckoutId != Guid.Empty only), GetAdminFulfillmentQueryValidator (FulfillmentId != Guid.Empty only), ExecuteAdminFulfillmentBulkCommandValidator (Request not null only — action allowlist/empty-bulk/cross-seller/row-identity/action-compatibility/shipment-resolution stay Application-owned), QueryAdminFulfillmentWorkQueueQueryValidator (Request not null only — grid policy stays AdminFulfillmentGridQueryPolicy-owned), CreateShippingServiceCommandValidator (Model not null only), UpdateShippingServiceCommandValidator (ServiceId != Guid.Empty + Model not null), DeactivateShippingServiceCommandValidator (ServiceId != Guid.Empty), GetShippingServiceQueryValidator (ServiceId != Guid.Empty); transport codes fulfillment.validation.* kept separate from business FulfillmentErrorCodes; the five NO_VALIDATOR_REQUIRED requests stay unvalidated (2 NO_INPUT: ListAdminFulfillmentsQuery, EnsureShippingCatalogSeedCommand; 1 AUTH_SCOPED_QUERY: ListSellerFulfillmentsQuery; 2 OPTIONAL_PRESENTATION_LOCALE: ListShippingServicesQuery, ListEnabledShippingMethodsTreeQuery); discovery unchanged (AddToobaCqrsFoundation/AddValidatorsFromAssembly, MediatR 12.5.0, no manual invocation); dead Host alias residue src/backend/Host/Tooba.Host/FulfillmentReturnsGridAliases.cs deleted after re-proving zero production consumers with no compatibility alias replacement, and only its two Host guard allowlist entries plus an explicit absence guard were touched; new exhaustive FulfillmentValidatorCoverageGuardTests proves 15 endpoint-reachable requests = 10 required present + 5 no-validator-required, ISender-only endpoints, exact folder layout, dead alias absent, Fulfillment still NOT structure-certified; focused in-memory FulfillmentValidatorBehaviorTests added; Fulfillment -> Host ZERO and exactly three thin Host security adapters remain; Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT; frontendFrozen = true; next task = TB-TMAR-FULFILLMENT-ARCH-COMPLETE-002-STRUCTURE-001)
- Fulfillment ARCH-COMPLETE-002 bounded audit (+R1 classification repair): TB-TMAR-FULFILLMENT-ARCH-COMPLETE-002-AUDIT-001 then TB-TMAR-FULFILLMENT-ARCH-COMPLETE-002-AUDIT-001-R1 (AUDIT-ONLY, zero production change, no guard strengthened; Fulfillment = COMPLETE_REFERENCE_PATTERN / HTTP_OWNING / MODULE_ENDPOINTS / MEDIATR_12_5 and NOT yet ARCH-COMPLETE-002 certified; 15 endpoint-reachable MediatR requests = full IRequest set with real handlers, thin ISender-only endpoints, zero worker-only requests; corrected classification after R1 = 10 VALIDATOR_REQUIRED with 0 present / 10 missing (SellerMutateFulfillmentCommand, CreateShippingServiceCommand, UpdateShippingServiceCommand, DeactivateShippingServiceCommand, GetShippingServiceQuery, GetAdminFulfillmentQuery, GetSellerFulfillmentQuery, ExecuteAdminFulfillmentBulkCommand, QueryAdminFulfillmentWorkQueueQuery, ListCustomerCheckoutFulfillmentsQuery) and 5 NO_VALIDATOR_REQUIRED (2 NO_INPUT + 1 AUTH_SCOPED_QUERY + 2 OPTIONAL_PRESENTATION_LOCALE) — ListCustomerCheckoutFulfillmentsQuery is VALIDATOR_REQUIRED because CheckoutId is untrusted route input and the customer authorizer does not turn it into an authorization-derived identity, so its only transport rule is CheckoutId != Guid.Empty; the two Language-taking shipping queries are OPTIONAL_PRESENTATION_LOCALE (no Fulfillment-owned transport-shape constraint, locale semantics stay on the localization path); no ceremonial validators, trusted authorizer values never a validator reason, grid policy stays owned by AdminFulfillmentGridQueryPolicy; no Validators folder and no FluentValidation reference today; physical structure is capability-grouped with the only root .cs = FulfillmentEndpointModule.cs and no GlobalUsings anywhere; exact path-derived namespace scan = EXACT with zero mismatch but the existing guard is only a loose StartsWith prefix; Host-only FulfillmentReturnsGridAliases.cs holds 7 dead grid aliases with no consumer (REMOVE_DEAD_RESIDUE, not repaired); Host residue = exactly three thin security adapters (admin/seller/customer) plus named non-authority composition/dev files, no Host endpoints/grid/panel/business owner; Fulfillment -> Host = ZERO; foreign boundaries are Contracts-only (Order/Party/Inventory/Payment/Localization) with Party/Localization not yet explicitly guarded; guard gaps = exact namespace, root allowlists, alias rejection, exhaustive inventory, validator coverage, MediatR 12.5.0/ISender-only, Host residue manifest, cross-module assertions; decision NEEDS_PRECERT_REPAIR_THEN_STRUCTURE with repair scope = ADD_10_TRANSPORT_VALIDATORS_AND_REMOVE_DEAD_HOST_FULFILLMENT_RETURNS_GRID_ALIASES_THEN_STRUCTURE; focused FulfillmentArchitectureGuardTests + FulfillmentEndpointOwnershipTests PASS 4/4 and Tooba.Fulfillment.Tests builds; Checkout PAUSED_AT_SAFE_W5_CHECKPOINT, frontendFrozen = true; evidence docs/evidence/TB-TMAR-FULFILLMENT-ARCH-COMPLETE-002-AUDIT-001/fulfillment-arch-complete-002-audit.md)
- Settlement ARCH-COMPLETE-002 structure certification: TB-TMAR-SETTLEMENT-ARCH-COMPLETE-002-STRUCTURE-001 (Settlement is now ARCH-COMPLETE-002 STRUCTURE_CERTIFIED: live structure satisfies APPLICATION_CAPABILITY_FOLDERS (Commands/Queries/Errors/Models/Ports/Validators; root = GlobalUsings.Domain.cs + GlobalUsings.Layout.cs), ENDPOINTS_CAPABILITY_FOLDERS (Admin/Seller; root = SettlementEndpointModule.cs) and INFRASTRUCTURE_CAPABILITY_INTEGRATION_FOLDERS (Adapters/Bridges/DependencyInjection/Directories/Errors/Gateways/Handlers/Messaging/Observability/Persistence/Queries; root = GlobalUsings.Domain.cs + GlobalUsings.Layout.cs); SettlementArchitectureGuardTests now enforces EXACT path-derived namespace equality for every Settlement production .cs file across Domain/Contracts/Application/Infrastructure/Endpoints (project-root non-GlobalUsing files use the exact project-root namespace; EF Persistence/Migrations + model snapshot exempt) instead of the old loose StartsWith prefix; explicit root allowlists and forbidden flattened root files are enforced for Application/Endpoints/Infrastructure; GlobalUsings are pinned to the approved Settlement project-wide imports and alias assignments, foreign-module global aliases, flattened-namespace shims and TypeForwardedTo are rejected (NO_NAMESPACE_ALIAS_WORKAROUND); validator coverage preserved exactly (10 endpoint-reachable, 4 VALIDATOR_REQUIRED present via AddToobaCqrsFoundation/AddValidatorsFromAssembly, 6 NO_VALIDATOR_REQUIRED unvalidated, MediatR 12.5.0, ISender-only); Host ownership lock strengthened (residue = exactly Admin/HostSettlementAdminAuthorizer.cs + Seller/HostSettlementSellerAuthorizer.cs, no Host Settlement endpoints/grid/panel/business runtime owner, SettlementDbContext only in the accepted Program/ToobaModuleComposition/ModuleMigrationRegistry/MarketplaceDevelopmentBootstrap allowlist, Settlement -> Host = ZERO); cross-module boundaries remain Contracts-only where approved; manifest certifies Settlement (structureCertified=true, lockVersion=ARCH-COMPLETE-002) and Settlement is removed from uncertifiedHttpOwningModules; certified set = Order, Cart, StoreContext, Offer, Payment, Settlement; Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT and frontendFrozen = true with zero frontend change; focused SettlementArchitectureGuardTests + SettlementValidatorCoverageGuardTests + TmarCompleteReferenceStructureGateTests + TmarDurableGuardTests pass and both focused test projects build; no broad suite run; evidence docs/evidence/TB-TMAR-SETTLEMENT-ARCH-COMPLETE-002-STRUCTURE-001/settlement-structure-certification.md)
- Settlement pre-cert validation: TB-TMAR-SETTLEMENT-ARCH-COMPLETE-002-PRECERT-REPAIR-001 (added exactly four Settlement transport validators in the new Tooba.Settlement.Application/Validators/{Seller,Admin} folders — RequestSellerPayoutCommandValidator (Amount > 0, IdempotencyKey non-blank; SellerPartyId/ActorUserId are trusted-authorizer values and never validated), ProcessAdminPayoutCommandValidator and RetryAdminPayoutCommandValidator (PayoutRequestId != Guid.Empty; ActorUserId never validated), QueryAdminPayoutGridQueryValidator (Request not null only; grid policy stays owned by AdminPayoutGridQueryPolicy) — with settlement.validation.* transport codes separate from business SettlementErrorCodes; the six NO_VALIDATOR_REQUIRED requests remain unvalidated (4 seller AUTH_SCOPED_QUERY, 2 admin NO_INPUT); discovery unchanged (AddToobaCqrsFoundation/AddValidatorsFromAssembly, MediatR 12.5.0, no manual invocation); new exhaustive SettlementValidatorCoverageGuardTests proves 10 endpoint-reachable requests = 4 required present + 6 no-validator-required, ISender-only endpoints, exact Seller/Admin folder layout and Settlement still NOT structure-certified; Settlement → Host ZERO; next task = TB-TMAR-SETTLEMENT-ARCH-COMPLETE-002-STRUCTURE-001; Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT; frontendFrozen = true)
- Settlement ARCH-COMPLETE-002 bounded audit (+R1 classification repair): TB-TMAR-SETTLEMENT-ARCH-COMPLETE-002-AUDIT-001 then TB-TMAR-SETTLEMENT-ARCH-COMPLETE-002-AUDIT-001-R1 (AUDIT-ONLY, zero production change; Settlement = COMPLETE_REFERENCE_PATTERN / HTTP_OWNING / MODULE_ENDPOINTS / MEDIATR_12_5 and NOT yet ARCH-COMPLETE-002 certified; 10 endpoint-reachable MediatR requests all with real handlers and ISender-only thin endpoints, zero worker-only requests; correct validator classification = 4 VALIDATOR_REQUIRED (RequestSellerPayoutCommand untrusted body, ProcessAdminPayoutCommand and RetryAdminPayoutCommand untrusted route id, QueryAdminPayoutGridQuery untrusted grid envelope) with 0 present and 4 missing, and 6 NO_VALIDATOR_REQUIRED (4 seller queries AUTH_SCOPED_QUERY because SellerPartyId comes only from ISettlementSellerAuthorizer, 2 admin parameterless queries NO_INPUT; no ceremonial empty validators) per the accepted Offer auth-scoped precedent; Settlement has no Validators folder and no FluentValidation reference at all so discovery is not exercised; physical structure already capability-grouped and exact path→namespace across all five production projects with no mismatch, no alias/type-forwarding/foreign global alias; Host Settlement residue = two thin security adapters only and Settlement → Host ZERO; existing guards use a loose StartsWith namespace prefix and a folder-name dumping-ground check but lack exact namespace, root allowlist, alias rejection, exhaustive endpoint inventory and validator coverage proof; decision = NEEDS_PRECERT_REPAIR_THEN_STRUCTURE; next task = bounded Settlement validator wave TB-TMAR-SETTLEMENT-ARCH-COMPLETE-002-PRECERT-REPAIR-001 with exactly four validators followed by the Settlement structure-certification task; Settlement NOT certified and no repair executed here)
- Payment Host-residue repair: TB-TMAR-PAYMENT-HOST-RESIDUE-REPAIR-001 then TB-TMAR-PAYMENT-HOST-RESIDUE-REPAIR-001-R1 (Payment owns its reconciliation worker + options (Tooba.Payment.Infrastructure/Workers/PaymentReconciliationWorker.cs + PaymentReconciliationOptions.cs, section Tooba:PaymentReconciliation, effective min poll interval 15s preserving pre-move Host cadence, PendingAge min 1 minute, non-positive BatchSize -> 20) registered by PaymentModule, and the admin payments grid whitelist/normalizer (Tooba.Payment.Endpoints/Admin/PaymentAdminGridQueryNormalizer.cs with a single GridQueryValidationException -> SemanticException boundary so grid.filter.*/grid.advancedFilter.* codes map centrally to HTTP 400) registered by PaymentEndpointModule; Host PaymentReconciliationHostedService.cs, PaymentReconciliationHostOptions.cs, HostPaymentAdminGridQueryNormalizer.cs, Grid/AdminListGridPolicies.Payments and the dead AdminReceiptListItem row model removed; only HostPaymentAdminAuthorizer + HostPaymentStorefrontAuthorizer remain as thin Host security adapters; generic worker seams stay Host process adapters with zero Payment → Host dependency; runtime behavior parity restored and proven; Payment = COMPLETE_REFERENCE_PATTERN and NOT yet ARCH-COMPLETE-002 certified; Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT; frontendFrozen = true; parent repair = ACCEPTED_AFTER_R1_BEHAVIOR_PARITY_REPAIR)
- Payment pre-cert directory split: TB-TMAR-PAYMENT-PRECERT-DIRECTORY-SPLIT-001 (behavior-preserving decomposition of the PaymentDirectory god-file before Payment ARCH-COMPLETE-002 certification: four focused classes each implement exactly ONE port under Tooba.Payment.Infrastructure/Directories — PaymentDirectory : IPaymentDirectory (only InitiateAsync, VerifyAsync, GetAsync, GetLatestForCheckoutAsync, HasSucceededPaymentForCheckoutAsync, RegisterProofAssetAsync, SubmitManualEvidenceAsync, RetryManualAfterRejectionAsync; 476 LOC, guard <700), PaymentReconciliationDirectory : IPaymentReconciliationDirectory (ReconcileStalePendingAsync only, stale reads via PaymentDbContext + canonical IPaymentDirectory.VerifyAsync with unchanged cutoff/order/batch/processed semantics), PaymentAdminDirectory : IPaymentAdminDirectory (operational reads, ReconcileAsync delegating to canonical VerifyAsync, manual confirm/reject/restore/unconfirm and cancel-refund flow, typed ContractOperationException by ex.Code, RefundPending preserved for payment.refund.gateway.unconfigured), PaymentExpiryDirectory : IPaymentExpiryDirectory (ExpireDueUnpaidAsync with unchanged transaction + FOR UPDATE SKIP LOCKED + status/timeout/batch semantics, ReopenExpiredForRetryAsync with unchanged actor access/gateway/attempt/timeout behavior); exactly two narrow internal collaborators under Directories/Shared (PaymentActorAccess, PaymentUnpaidTimeoutAssigner) with no Common/Helpers/Utils/Manager dumping ground; no facade implements multiple ports, no compat wrapper/type forwarding; PaymentModule registers the four focused implementations directly and removes all (PaymentDirectory)sp.GetRequiredService<IPaymentDirectory>() down-casts with a deferred Func<IPaymentAdminDirectory> breaking the core↔admin construction cycle; no schema/migration change; behavior parity preserved; Payment -> Host dependency still ZERO; Host Payment residue stays security-adapters-only; PaymentContractBridge intact; no Message classification reintroduced; Payment still NOT structure-certified; source-size baseline shrunk for PaymentDirectory.cs; Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT; frontendFrozen = true; evidence docs/evidence/TB-TMAR-PAYMENT-PRECERT-DIRECTORY-SPLIT-001/payment-directory-split.md)
- Payment pre-cert storefront validation: TB-TMAR-PAYMENT-PRECERT-VALIDATION-001 (first Payment validator wave, storefront slice only: exactly nine FluentValidation transport validators added under Tooba.Payment.Application/Validators/Storefront (namespace Tooba.Payment.Application.Validators.Storefront) — InitiateStorefrontPaymentCommandValidator, GetStorefrontWalletQuoteQueryValidator, GetStorefrontPaymentQueryValidator, GetStorefrontPaymentSandboxContextQueryValidator, CompleteSandboxPaymentCommandValidator, SubmitManualPaymentEvidenceCommandValidator, RetryManualPaymentCommandValidator, RetryUnpaidPaymentCommandValidator, UploadManualPaymentProofCommandValidator — while ListStorefrontPaymentMethodsQuery is explicitly NO_VALIDATOR_REQUIRED_NO_INPUT with no validator; validation is primitive/transport shape only (required Guid != Guid.Empty, nullable Guid != Guid.Empty only when supplied, required strings reject null/empty/whitespace, optional strings accept null but reject supplied whitespace, upload content null-checked without reading/seeking the Stream, no provider/outcome allowlist invented) leaving ownership/authorization/DB existence/gateway availability/payment state/eligibility/payable amount to Application/Domain; reusable PaymentValidationCodes + PaymentFluentRules carry stable payment.validation.* codes; discovery stays the existing AddValidatorsFromAssembly via AddToobaCqrsFoundation with MediatR 12.5.0 and no direct endpoint/handler validator invocation; PaymentArchitectureGuardTests allows the Validators application folder and the storefront slice added a storefront-only coverage guard that was superseded by the complete PaymentValidatorCoverageGuardTests in TB-TMAR-PAYMENT-PRECERT-VALIDATION-002; Admin + Webhook validator coverage was closed by VALIDATION-002; Payment -> Host ZERO; Host Payment residue unchanged (HostPaymentAdminAuthorizer + HostPaymentStorefrontAuthorizer only); PaymentContractBridge intact; Payment still NOT structure-certified; Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT; frontendFrozen = true; evidence docs/evidence/TB-TMAR-PAYMENT-PRECERT-VALIDATION-001/storefront-validation.md)
- Payment pre-cert Admin/Webhook validation: TB-TMAR-PAYMENT-PRECERT-VALIDATION-002 (final Payment validator wave: exactly five Admin validators under Tooba.Payment.Application/Validators/Admin (GetAdminPaymentQueryValidator, ReconcileAdminPaymentCommandValidator, ConfirmAdminDepositCommandValidator, RejectAdminDepositCommandValidator, QueryAdminPaymentsGridQueryValidator) and exactly one Webhook validator under Tooba.Payment.Application/Validators/Webhooks (ProcessPaymentWebhookCommandValidator); the four PaymentId-only Admin requests validate PaymentId != Guid.Empty only while admin authorization stays in the authorizer; QueryAdminPaymentsGridQueryValidator shapes only the primitive grid envelope (Input not null, Input.Filters not null, SortField/SortDirection non-blank, Page >= 1, PageSize >= 1) and does NOT duplicate grid-normalizer policy (no field/operator/connector/sort whitelist, no search/supply/reservation semantics — PaymentAdminGridQueryNormalizer and its stable semantic grid codes keep that ownership); ProcessPaymentWebhookCommandValidator shapes only the transport envelope (ProviderCode non-blank, RawBody not null and length > 0, BodyText non-blank, SignatureHeader nullable but never whitespace-only) and does NOT parse JSON, validate payload fields, verify signatures, call IPaymentWebhookSignatureVerifier or invent provider/signature rules — those stay in the existing handler/verifier boundary; PaymentValidatorCoverageGuardTests proves the COMPLETE endpoint inventory of exactly 16 requests (Storefront 10 = 9 required + ListStorefrontPaymentMethodsQuery NO_VALIDATOR_REQUIRED_NO_INPUT, Admin 5 required, Webhook 1 required), 15/15 validators resolve to their exact concrete validator via foundation DI, all 16 are real MediatR requests, endpoints stay ISender-based and no endpoint/handler invokes validators directly; worker-only ReconcileStalePaymentsCommand stays excluded and NO_VALIDATOR_REQUIRED_INTERNAL_WORKER; discovery still AddValidatorsFromAssembly via AddToobaCqrsFoundation with MediatR 12.5.0; focused in-memory tests PASS; Payment test project builds; Payment -> Host ZERO; Host Payment residue unchanged; Payment still NOT structure-certified; Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT; frontendFrozen = true; evidence docs/evidence/TB-TMAR-PAYMENT-PRECERT-VALIDATION-002/admin-webhook-validation.md)
- Payment pre-cert directory split R1 (runtime DI proof repair): TB-TMAR-PAYMENT-PRECERT-DIRECTORY-SPLIT-001-R1 (parent production decomposition ACCEPTED_AFTER_R1_RUNTIME_DI_RESOLUTION_PROOF; the parent focused test inspected IServiceCollection descriptors only, so it was strengthened in place with NO Payment production change: real ServiceProvider over the Payment module registration with ValidateOnBuild + ValidateScopes, real IServiceScope, actual resolution of IPaymentDirectory / IPaymentReconciliationDirectory / IPaymentAdminDirectory / IPaymentExpiryDirectory, exact concrete runtime types PaymentDirectory / PaymentReconciliationDirectory / PaymentAdminDirectory / PaymentExpiryDirectory, four distinct instances and types, scoped caching + fresh second-scope proof, admin resolved first so a broken core<->admin cycle would fail for real; single-port reflection assertion preserved; focused runtime DI test PASS; Tooba.Payment.Tests project build 0 errors; production DI unchanged; construction cycle NONE; Payment -> Host ZERO; Payment still NOT structure-certified; evidence docs/evidence/TB-TMAR-PAYMENT-PRECERT-DIRECTORY-SPLIT-001-R1/runtime-di-resolution-proof.md)
- Payment pre-cert hygiene: TB-TMAR-PAYMENT-PRECERT-HYGIENE-001 (bounded pre-cert extraction/semantic hygiene before Payment structure certification: dead zero-consumer Payment Application ports removed (StorefrontCheckoutPaymentAccessDto, IStorefrontCheckoutPaymentAccessPort, IPaymentProofMediaPort, IPaymentUnpaidRetrySupplyPort, IPaymentAdminOrderEnrichmentPort, AdminPaymentOrderEnrichmentDto) while live ICheckoutActorPolicyPort / IPaymentGatewayCatalogPort / IPaymentWebhookSignatureVerifier stay; legacy internal PaymentHostContractBridge.cs -> PaymentContractBridge.cs renamed with the class (namespace Tooba.Payment.Infrastructure.Adapters unchanged) still implementing IPaymentAdminGateway + IPaymentCustomerGateway + IPaymentHoldSettingsGateway and registered by PaymentModule, no compat shim; expected refund faults are typed (FailClosedPaymentRefundGateway throws ContractOperationException("payment.refund.gateway.unconfigured"); PaymentDirectory catches ContractOperationException by ex.Code only and preserves RefundPending for admin action); the Payment↔Wallet order-payment boundary is typed (WalletDirectory.SpendForOrderPaymentAsync throws ContractOperationException(stableCode), WalletPaymentGateway catches ContractOperationException -> WALLET_SPEND_REJECTED, unknown faults propagate); the localized Persian admin-grid fallback and "—" reservation defaults in Payment Application become locale-neutral string.Empty; PaymentDirectory.cs line count recorded at the accepted baseline without expansion; Payment -> Host dependency remains ZERO; Payment Host residue stays security-adapters-only; Payment stays NOT structure-certified; Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT; frontendFrozen = true; Architect-ACCEPTED at 22849a17e31aa3357277c3979ac351a3f3f9f8e5)
- Payment ARCH-COMPLETE-002 bounded audit: TB-TMAR-PAYMENT-ARCH-COMPLETE-002-AUDIT-001 (AUDIT-ONLY; zero Payment/Host production code change; Payment stays COMPLETE_REFERENCE_PATTERN / HTTP_OWNING / MODULE_ENDPOINTS / MEDIATR_12_5 and NOT yet ARCH-COMPLETE-002 certified; Host residue settled as 2 thin security adapters kept (HostPaymentAdminAuthorizer, HostPaymentStorefrontAuthorizer) and 3 moved to Payment (PaymentReconciliationHostedService, PaymentReconciliationHostOptions, HostPaymentAdminGridQueryNormalizer); reconciliation worker+options become Payment-owned like CartExpiryWorker/CartModule while the generic platform seams (IOutboxPollTargetSource, IWorkerCommerceContextFactory) stay Host process adapters; IBackgroundWorkerRegistry later removed as dead write-only infra by TB-TMAR-HOST-JOBS-DEAD-REGISTRY-CLEANUP-001; admin payments grid whitelist becomes Payment-owned like Settlement/Returns/Fulfillment; 16 endpoint-reachable requests + 1 worker-only request, 15 validators required and all missing, 1 zero-input request; path-namespace already exact with empty root dumps; PaymentDirectory.cs god-file and four obsolete ports flagged; split into TB-TMAR-PAYMENT-HOST-RESIDUE-REPAIR-001 then TB-TMAR-PAYMENT-ARCH-COMPLETE-002-STRUCTURE-001; evidence docs/evidence/TB-TMAR-PAYMENT-ARCH-COMPLETE-002-AUDIT-001/payment-arch-complete-002-audit.md)
- Offer ARCH-COMPLETE-002 structure certification: TB-TMAR-OFFER-ARCH-COMPLETE-002-STRUCTURE-001 (Offer = COMPLETE_REFERENCE_PATTERN / HTTP_OWNING / MODULE_ENDPOINTS / MEDIATR_12_5 and now ARCH-COMPLETE-002 STRUCTURE_CERTIFIED: Contracts/Errors namespace exact as Tooba.Offer.Contracts.Errors with qualified consumers and no global alias; Application/Validators hosts the five transport validators while ListSellerOffersQuery stays NO_VALIDATOR_REQUIRED_AUTH_SCOPED_QUERY; Application/Mappings and Infrastructure/Adapters/Tracing namespaces aligned exactly to path; physical structure guard enforces exact path-derived namespace equality plus alias-workaround rejection; OfferEndpointValidatorCoverageGuardTests inventories exactly six endpoint-reachable requests, five validators present and ISender-only endpoints; manifest certifies Offer and drops it from uncertifiedHttpOwningModules; structureLock.certifiedModules = Order, Cart, StoreContext, Offer; Host residue stays BUSINESS_RESIDUE_REMOVED_THIN_SECURITY_ADAPTER_ONLY; Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT; frontendFrozen = true)
- Offer Host residue repair: TB-TMAR-OFFER-HOST-RESIDUE-REPAIR-001 (Offer business selection policy left Host: Host/Tooba.Host/Storefront/StorefrontPrimaryOfferResolver.cs deleted and replaced by Offer-owned Tooba.Offer.Contracts/Dtos/OfferSelectionCandidate.cs + Tooba.Offer.Contracts/Ports/IPrimaryOfferSelectionPolicy.cs with Tooba.Offer.Application/Policies/PrimaryOfferSelectionPolicy.cs registered as Singleton; StorefrontComposer consumes the Contracts port only at the 3 audited call sites and keeps StorefrontOfferCandidate as Host presentation; OfferGlobalUsings.cs deleted with the exact 9 explicit consumers; Host .tmp-t014-test-out residue deleted; HostOfferSellerAuthorizer stays a thin Host security adapter; Host residue = BUSINESS_RESIDUE_REMOVED_THIN_SECURITY_ADAPTER_ONLY; structure certification = PENDING_TB_TMAR_OFFER_ARCH_COMPLETE_002_STRUCTURE_001; Checkout = PAUSED_AT_SAFE_W5_CHECKPOINT; frontendFrozen = true)
- Accepted parent: TB-TMAR-CART-MULTICURRENCY-LINES-001-R1 at 1aa6ab8b99a689319f25e8c31f55c332bc3f3ab4 (Cart multi-currency ACCEPTED_WITH_ORDER_SINGLE_CURRENCY_COMPATIBILITY_GUARD)
- Offer ARCH-COMPLETE-002 bounded audit: TB-TMAR-OFFER-ARCH-COMPLETE-002-AUDIT-001 (AUDIT-ONLY; no production code changed; Offer = COMPLETE_REFERENCE_PATTERN / HTTP_OWNING / MODULE_ENDPOINTS / MEDIATR_12_5 but NOT yet ARCH-COMPLETE-002 structure-certified; HostOfferSellerAuthorizer = KEEP_AS_EXPLICIT_THIN_HOST_SECURITY_ADAPTER; StorefrontPrimaryOfferResolver = REMOVE_TO_OFFER_MODULE (buy-box policy, 3 StorefrontComposer call sites); OfferGlobalUsings = RENAME_OR_REMOVE_GLOBAL_ALIAS (9 unqualified consumers); .tmp-t014-test-out = REMOVE_DEAD_RESIDUE; 6 endpoint-reachable requests all handled via ISender; 5 VALIDATOR_REQUIRED with zero validators today; Tooba.Offer.Contracts/Errors/OfferErrorCodes.cs namespace/path defect; certification split into TB-TMAR-OFFER-HOST-RESIDUE-REPAIR-001 then TB-TMAR-OFFER-ARCH-COMPLETE-002-STRUCTURE-001; evidence docs/evidence/TB-TMAR-OFFER-ARCH-COMPLETE-002-AUDIT-001/offer-arch-complete-002-audit.md)
- Gate: USER_REVIEW_REQUIRED_BEFORE_NEXT_TMAR_WAVE
- Closed by: TB-TMAR-GOLDEN-WAVE-FINAL-CLOSURE-001
- Order closed by: TB-TMAR-ORDER-GOLDEN-001-FINAL-CLOSURE

1. Primary Goal

The highest architectural goal of Tooba is:

Keep Tooba as a strict Modular Monolith today while making future migration to Microservices low-friction, incremental, and without painful rewrites.

Every architecture decision must be evaluated against this goal.

2. Current Architecture Recovery Program

Program:
TMAR — Tooba Microservice-Ready Architecture Recovery

TMAR-Execution-Mode: BACKEND_ONLY_UNTIL_EXPLICIT_RELEASE
Frontend remains frozen until explicit Architect/User release.
Do not modify production frontend code.

Last accepted Product task:
TB-P10-T022-R21

Last accepted TMAR task:
TB-TMAR-OFFER-HOST-RESIDUE-REPAIR-001

Accepted architecture baseline:
TB-TMAR-ARCH-BASELINE

Current next task (CURRENT — reconciled by TB-TMAR-HOST-SELLER-AMC-001-R5; earlier wording on this line is HISTORICAL/NON-AUTHORITATIVE):
USER_REVIEW_HOST_SELLER_AMC_001_R5_FINAL_CLOSURE

Current gate (CURRENT):
USER_DECISION_REQUIRED_NO_AUTOMATIC_NEXT_IMPLEMENTATION_TASK

Latest accepted implementation wave:
TB-TMAR-HOST-SELLER-AMC-001-R5

Prior accepted TMAR tasks (ACCEPTED lineage, superseded as current pointer):
TB-TMAR-HOST-SELLER-AMC-001-R4 (its stop USER_REVIEW_HOST_SELLER_AMC_001_R4 is preserved lineage) and TB-TMAR-HOST-SELLER-AMC-001-R3 (its stop USER_REVIEW_HOST_SELLER_AMC_001_R3 is preserved lineage)

Current recovery summary (consistent with the authoritative closure above):
COMPLETE HTTP-owning: Cart, Settlement, Fulfillment, Returns, Notification, Support, Wallet, Payment, Promotion, Offer, Order.
Inventory COMPLETE_REFERENCE_PATTERN as INTERNAL_ONLY / NOT_APPLICABLE / INTERNAL_USE_CASE_BOUNDARIES.
Checkout PAUSED_AT_SAFE_W5_CHECKPOINT. Tax/Pricing UNTOUCHED in this wave. Frontend BACKEND_ONLY_UNTIL_EXPLICIT_RELEASE.
Machine-readable: docs/architecture/tmar-current-state.json
Current gate (CURRENT): USER_DECISION_REQUIRED_NO_AUTOMATIC_NEXT_IMPLEMENTATION_TASK (no automatic next implementation task; workflowStop = USER_REVIEW_HOST_GRID_AMC_001_R5_R1_CLOSED_HOST_ZERO).
Current Grid work checkpoint (CURRENT): TB-TMAR-HOST-GRID-AMC-001-R5-R1 — Host/Grid ABSENT / CLOSED_HOST_ZERO; Reviews Catalog.Application/Domain = ZERO; Contracts-only title enrich + review product lookup; automaticNext = NONE.
Current Seller work checkpoint (HISTORICAL): TB-TMAR-HOST-SELLER-AMC-001-R5 — the final Host-owned seller surface (the Development route GET /v1/seller/dev-contexts and its seller demo-actor/authorization bootstrap) was evacuated from Host/Seller into the AccessControl development capability (AccessControl.Endpoints/Seller/Development/SellerDevContextEndpoints.cs -> AccessControl.Application/Development/Seller GetSellerDevContextsQuery/Handler over an AccessControl-owned ISellerDevContextStore port -> AccessControl.Infrastructure/Development/Seller/SellerDevContextBootstrap.cs). Cross-module access is Contracts-only (Party.Contracts IPartyDevelopmentSeedGateway, Identity.Contracts IIdentityAuthenticationService, neutral BuildingBlocks IAuthorizationTupleWriter) with ZERO foreign DbContext/Application/Domain/Infrastructure/Persistence. Host/Seller production files went 2 -> 0; Host-owned seller routes went 1 -> 0; Host/Seller directory = ABSENT; Host/Development sink regression = ZERO; duplicate route ownership = ZERO; Host/Security/Seller remains the canonical R1A thin security-adapter boundary. Development behavior preserved exactly (path/verb, 404 seller.dev.unavailable, 503 seller.dev.not-ready, actors[] fields, context kinds seller-owner/seller-owner-alt/scoped-employee, demo identity, membership/member-tuple and scoped-employee semantics, fail-closed). Full Host/Seller folder certification = PASS (CLOSED_HOST_ZERO) proven in this same task; no R6 created. Historical Host checkpoint = Seller (CLOSED); USER_REVIEW_HOST_SELLER_AMC_001_R5_FINAL_CLOSURE remains historical stop; the preceding Seller R4 dashboard evacuation (implementation a5f353c0), the Seller R3 settings wave (implementation 5ab8bdc7), the Seller R2 Catalog evacuation (implementation bc7f43cf), the Seller R1A boundary repair (implementation 520c9918) and the Development closure (implementation ec906591) are preserved as accepted lineage (Development HISTORICAL).
ARCH-COMPLETE-002 structure-certified set (authoritative): Order, Cart, StoreContext, Offer, Payment, Settlement, Fulfillment, AccessControl, AddressBook, Content.
All module structure certifications through Payment/Settlement/Fulfillment/AccessControl/AddressBook/Content, Root Global Boundaries R3, Host Authorization evacuation, and the Authorization post-cert cleanup are COMPLETE. Fulfillment is certified (the older "NOT certified, pre-cert validator repair required next" wording on this line is HISTORICAL).

HISTORICAL / SUPERSEDED next-task wording (do not use as current):
TB-TMAR-PROMOTION-GOLDEN-001 after premature Payment COMPLETE; TB-TMAR-NEXT-MODULE-BATCH-002 after TB-TMAR-NEXT-MODULE-BATCH-001. Inventory/Promotion COMPLETE_REFERENCE_PATTERN. Module-Recovery-State NEXT_REFERENCE_BATCH_COMPLETE.

Product development rule:
Foundation (TB-TMAR-FND-001) is ACCEPTED.
Host Wave 1 Slice 1 accepted after TB-TMAR-HOST-W1 + TB-TMAR-HOST-W1-R1.
Host Wave 2 (TB-TMAR-HOST-W2) PASS.
Boundary verification (TB-TMAR-BOUNDARY-V1) PASS — cross-module leaks confirmed and frozen.
Boundary repair (TB-TMAR-BOUNDARY-V1-R1) PASS — god-file growth frozen; Infra→foreign Application growth frozen.
Contracts Wave 1 (TB-TMAR-CONTRACTS-W1) PASS — Offer/Wallet Contracts; Domain→Offer Domain and Payment→Wallet.Domain removed.
Contracts Wave 2 (TB-TMAR-CONTRACTS-W2) PASS — Wallet payment port; Offer lookup Contracts; ARCH-TX-001.
Contracts Wave 3 (TB-TMAR-CONTRACTS-W3) PASS — Returns→Wallet.Contracts refund port; Order.App→Offer.Contracts SalesChannel.
Contracts Wave 4 (TB-TMAR-CONTRACTS-W4) PASS — Cart→Offer.Contracts; Tax.Contracts calculator; Order.App→Tax.Contracts.
Contracts Wave 5 (TB-TMAR-CONTRACTS-W5) PASS — Inventory→Offer.Contracts; Pricing.Contracts lookup; Order.App→Pricing.Contracts.
Contracts Wave 6 (TB-TMAR-CONTRACTS-W6) PASS — Promotion→Offer.Contracts; Cart→Pricing.Contracts; FE READY.
Frontend Baseline (TB-TMAR-FE-BASELINE) PASS — inventory/ownership/target arch; FE-SIZE/SEO/BOUNDARY locks+guards; root `src/frontend`; no broad refactor.
Frontend F1 (TB-TMAR-FE-F1) PASS — FE-FOLDER freezes; canonical test discovery; admin-languages migrated to features/.
Frontend ADMIN-W1 (TB-TMAR-FE-ADMIN-W1) PASS — admin-promotions migrated; admin-api/screens shrink.
Frontend ADMIN-W2 (TB-TMAR-FE-ADMIN-W2) PASS — admin-reviews migrated; admin-api/screens shrink; Admin-Migration-Pattern PROVEN.
Frontend ADMIN-W3 (TB-TMAR-FE-ADMIN-W3) PASS — admin-sellers migrated; admin-api/screens shrink; Flat CONTINUE_FEATURE_MIGRATION.
Frontend ADMIN-W4 (TB-TMAR-FE-ADMIN-W4) PASS — admin-customers migrated; admin-api/screens shrink; Flat CONTINUE_FEATURE_MIGRATION.
Frontend ADMIN-W5 (TB-TMAR-FE-ADMIN-W5) PASS — admin-receipts migrated; admin-screens 1036→894; Flat exit NOT_READY; Architecture-Priority FE_ADMIN.
Frontend ADMIN-W6 (TB-TMAR-FE-ADMIN-W6) PASS — admin-dashboard migrated; admin-api 1022→1002; exports 38→35; admin-screens 894→810; Flat exit READY_TO_PIVOT; Architecture-Priority HOST.
Host W3 (TB-TMAR-HOST-W3) PASS — StoreAppearanceSettings write → Catalog CQRS Directory; Host-write baseline shrink; CONTINUE_HOST; next HOST-W4.
Host W4 (TB-TMAR-HOST-W4) PASS — QuantitySettings write → Catalog CQRS Directory; Host-write baseline shrink; CONTINUE_HOST; next HOST-W5.
Host W5 (TB-TMAR-HOST-W5) PASS — UnitOfMeasure writes → Catalog CQRS Directory; Host-Exit-State NOT_READY; CONTINUE_HOST; next HOST-W6.
Host W6 (TB-TMAR-HOST-W6) PASS — ShippingService Create/Update/Deactivate/EnsureSeed → Fulfillment CQRS Directory; Host-Exit-State READY_TO_PIVOT; Architecture-Priority CHECKOUT_DESIGN; next CHECKOUT-CONSISTENCY-DESIGN.
Checkout Consistency Design (TB-TMAR-CHECKOUT-CONSISTENCY-DESIGN) PASS — design+locks only; Process Manager owned by Order; PONR MULTI_STAGE; READY_FOR_IMPLEMENTATION_W1; Architecture-Priority CHECKOUT_IMPLEMENTATION; next CHECKOUT-IMPL-W1.
Checkout Implementation W1 (TB-TMAR-CHECKOUT-IMPL-W1) PASS — durable process state + idempotency foundation; TransactionScope preserved; no Saga runtime; W2 READY; Orders FE STILL_WAITING_FOR_BACKEND_W2; Architecture-Priority CHECKOUT_IMPLEMENTATION; next CHECKOUT-IMPL-W2.
Checkout Implementation W2 (TB-TMAR-CHECKOUT-IMPL-W2) PASS — Process Manager + Inventory.Contracts; TX preserved; W3 READY; next CHECKOUT-IMPL-W3.
Checkout Implementation W3 (TB-TMAR-CHECKOUT-IMPL-W3) PASS — Cart.Contracts ICartConversionPort; Order.Application↛Cart.Application; TX preserved; W4 READY; next CHECKOUT-IMPL-W4.
Host Structure W1 (TB-TMAR-HOST-STRUCTURE-W1) PASS — Host folder reorganization; HOST-FOLDER-001; READY_TO_PAUSE; next CHECKOUT-IMPL-W4.
Checkout Implementation W4 (TB-TMAR-CHECKOUT-IMPL-W4) PASS — IOrderInventoryLifecyclePort; Order.Infrastructure↛Inventory.Application; TX preserved; W5 READY; next CHECKOUT-IMPL-W5.
Checkout Implementation W5 (TB-TMAR-CHECKOUT-IMPL-W5) PASS — ICheckoutPromotionPort; Order.Application↛Promotion.Application; TX preserved; W6 READY; next CHECKOUT-IMPL-W6.
Offer Reference Module W1 (TB-TMAR-OFFER-REFERENCE-W1) PASS then REOPENED — physical structure mismatch found by user visual inspection.
Offer Reference Module Repair R1 (TB-TMAR-OFFER-REFERENCE-W1-R1) PASS — Physical-Structure-State VERIFIED_ON_DISK; ARCH-MODULE-PHYSICAL-001; COMPLETE_REFERENCE_PATTERN revalidated; Checkout paused at W5. The R1-era Pricing gate is closed by TB-TMAR-REFBATCH-TP-001.
Offer Reference Repair R3 (TB-TMAR-OFFER-REFERENCE-W1-R3) — Module-Recovery-State IN_PROGRESS_REFERENCE_REPAIR; CQRS and contract-boundary repair; Checkout paused; next TB-TMAR-OFFER-REFERENCE-W1-R4.
Offer Reference Repair R4 (TB-TMAR-OFFER-REFERENCE-W1-R4) — Module-Recovery-State READY_FOR_FINAL_VERIFICATION; real CQRS reads, Host BFF removal, and Pricing/Inventory owner gates; next TB-TMAR-OFFER-REFERENCE-W1-R5.
Offer Reference Final Verification R5 (TB-TMAR-OFFER-REFERENCE-W1-R5) — Module-Recovery-State INCOMPLETE; magic exception seam repaired; Host OfferDbContext residual remains; next TB-TMAR-OFFER-REFERENCE-W1-R6.
Offer Reference Host Persistence Closure R6 (TB-TMAR-OFFER-REFERENCE-W1-R6) — historically COMPLETE_REFERENCE_PATTERN; REOPENED_WAITING_CENTRAL_FOUNDATION after user review found cross-cutting observability/error presentation gap.
Foundation Observability/Error Presentation R1 (TB-TMAR-FND-OBSERR-001-R1) — FOUNDATION_PHASE1_COMPLETE; central Correlation/SafeErrorMapper/ApiResponseFactory/locale/ProblemDetails.
Foundation Observability/Error Presentation R2 (TB-TMAR-FND-OBSERR-001-R2) — FOUNDATION_RUNTIME_TRACING_COMPLETE; runtime correlation/log-scope/MediatR/module topology/messaging; next TB-TMAR-FND-OBSERR-001-R3.
Foundation Observability/Error Presentation R3 (TB-TMAR-FND-OBSERR-001-R3) — FOUNDATION_ERROR_LOCALIZATION_COMPLETE; ErrorDescriptor catalog + .resx localization + exception presentation; Offer READY_FOR_FINAL_REFERENCE_REVERIFY; next TB-TMAR-FND-OBSERR-001-R4.
Tax Reference Module W1 (TB-TMAR-TAX-REFERENCE-W1) PASS — COMPLETE_REFERENCE_PATTERN revalidated by TB-TMAR-REFBATCH-TP-001.
Pricing Reference Module W1 (TB-TMAR-PRICING-REFERENCE-W1) PASS — COMPLETE_REFERENCE_PATTERN revalidated by TB-TMAR-REFBATCH-TP-001. The stale wait for USER_REVIEW_OFFER is removed.
Product-Resume-Safety = SAFE_WITH_TMAR_PARALLEL (Order hub still frozen; do not expand App→App / Infra→App; no NEW cross-context ACID).
Last Product Task = TB-P10-T022-R21.
Architecture Baseline = TB-TMAR-ARCH-BASELINE.
Primary goal = painless future Microservice migration.
After Foundation PASS, product development may continue in parallel with gradual TMAR refactoring, but all new code must follow the new architecture locks.

3. Worker Protocol

Architect:
ChatGPT

Execution Worker:
Cursor only — tooba-worker-01

Channel:
tooba-main

Protocol:
BRIDGE-WAKE-V1

Rules:

Worker executes only when user explicitly sends a task.

Worker claims exact Task-ID.

Worker executes only that task.

Worker sends canonical Result through Bridge.

Worker then STOPS completely.

No polling.

No fetching the next task automatically.

Never write Worker IDLE.

4. Task File Rule

For every Tooba task file:

filename MUST exactly match Task-ID.

Example:
TB-TMAR-FND-001.task.md

Inside the file:
Task-ID: TB-TMAR-FND-001

Before handing a task to the user, verify filename ↔ Task-ID equality.

5. Git / User-Work Safety

Repository:
D:\Users\User\source\repos\SarvNewVer

Protected user-work ancestor:
18ca10c9

Never use destructive recovery over user work:

no git reset

no git clean

no unsafe checkout --

no unsafe restore

no unsafe rebase

no blind stash manipulation

no broad git add .

If pre-existing user work conflicts with a task:
return RECOVERY_CONFLICT.

6. Target Module Architecture

Each business module should converge toward:

src/Modules/<Module>/
  Tooba.<Module>.Domain/
  Tooba.<Module>.Application/
  Tooba.<Module>.Contracts/
  Tooba.<Module>.Infrastructure/

Physical folder moves are NOT the first step.
Ownership and dependency boundaries must be corrected first.

7. Bounded-Context Ownership Rule

A Domain type belongs to the bounded context that owns its:

business invariant

lifecycle

business responsibility

It must NOT be placed in a module merely because:

persistence was convenient there

that module already had a DbContext

UI happened to consume it there

a historical implementation started there

Known suspicious names such as:
StoreAppearance*, StoreLandingPage*, StoreMenu*, StoreCheckout*
are EXAMPLES ONLY.

Ownership audit is repository-wide across ALL *.Domain projects.

8. Persistence Boundaries

Required:

one schema per module

one DbContext per module

migrations owned by the module

no global business DbContext

no cross-schema FK

no cross-module SQL JOIN

no foreign-module DbContext in business write paths

9. Cross-Module Contracts

Target:
Tooba.<Module>.Contracts

Cross-module dependencies should use Contracts/Gates/Events.

Forbidden target state:

Module A.Application → Module B.Application

Module A → Module B.Infrastructure

foreign Domain entities crossing module boundaries

Existing Application→Application debt is legacy and should shrink during TMAR.

10. CQRS + MediatR

All NEW application use-cases must converge to:

HTTP Endpoint
  → ISender
  → Command / Query
  → Handler
  → Domain + Repository/Gates/Contracts

Approved MediatR version:
12.5.0

Validation:
FluentValidation through MediatR pipeline.

Migration strategy:

first wrap existing Directory/Application Services behind handlers

then gradually move orchestration into handlers

narrow/remove Directories only when safe

No Big Bang rewrite.

11. Host Rule

SUPERSEDES_OLD_HOST_THIN_TRANSPORT:
Older Host "HTTP transport / endpoint mapping" ownership for module business routes is superseded by module-owned Endpoints (`HOST-MODULE-ENDPOINT-001`, `ARCH-COMPLETE-001`).

Host must converge to:

process startup / DI / composition root

middleware

global authentication/session/tenant/correlation

platform-level endpoints (health/readiness)

tiny security adapters for module Endpoints

explicit Development bootstrap allowlists

Module owns module HTTP routes, wire DTOs, presentation composition, and ISender dispatch to Application MediatR handlers.

Host must NOT gain new:

module-owned business routes

business writes

SaveChanges

transactions

pricing decisions

inventory decisions

seller/buy-box decisions

campaign eligibility decisions

domain ownership

Legacy Host debt is migrated in waves.

12. Read-Side Microservice Readiness

Cross-module reads should converge to contracts/gateways:

Query Handler / Composer
  → ICatalogReadGateway
  → IPricingReadGateway
  → IInventoryReadGateway
  → ...

Today:
in-process implementations are allowed.

Future:
same contracts may be backed by HTTP/gRPC/read services.

Host/composers must compose authoritative projections, not calculate business truth.

13. Clock and ID

Time:
use canonical IClock at Application/Infrastructure orchestration boundaries.

Pure Domain methods may receive now explicitly.

ID:
use canonical IIdGenerator / UUID abstraction.
UUIDv7 implementation may live behind the abstraction.

Do not inject IClock into every Domain entity.
Do not add interfaces around pure deterministic helpers merely for style.

14. Errors + Localization

Domain/Application errors must be semantic and stable.

Target:
catalog.category.invalid_slug

NOT:
hardcoded Persian/English user-facing Domain messages.

HTTP boundary maps semantic errors to localized ProblemDetails.detail.

Locale design must support unlimited locales, not only fa/en.

Locale normalization/fallback must be centralized, not duplicated across features.

15. Cache

Canonical abstractions:

ICache

ICacheKeyBuilder

ICacheInvalidator

No new direct IMemoryCache bypass.

Redis is a future provider, not a module dependency.

Redis work must also cover:

distributed invalidation

stampede protection

jittered TTL

tenant/store/locale-aware keys

metrics

16. Architecture Enforcement

Architecture rules must be enforced through tests/CI, not only documentation.

Important guards include:

Domain ↛ Infrastructure/Host

Application ↛ foreign Infrastructure

Infra A ↛ Infra B

no new App→App edges

no new Host business writes

no new direct system clock in protected layers

no new direct UUID implementation calls in protected layers

no new localized Domain exception text

no new direct IMemoryCache bypass

no cross-schema FK/JOIN

Legacy debt should be explicitly baselined and the baseline should only shrink.

17. Migration Strategy

Never Big Bang.

Order:

Architecture Foundation

Host dangerous-write removal

CQRS adoption

Contracts extraction

Domain ownership corrections

Read-gateway migration

Error/locale standardization

Cache adoption cleanup

Physical folder reorganization

Microservice-readiness verification

New code follows target architecture immediately after Foundation PASS.
Old code migrates when touched, high-risk, or extraction-critical.

18. Recovery Trigger

If a chat/session is lost, user can say:

برگردیم به TMAR

or:

Bootstrap Tooba from TOOBA-ARCHITECT-BOOTSTRAP.md

Then restore:

program = TMAR

last product task = TB-P10-T022-R21

baseline = TB-TMAR-ARCH-BASELINE

foundation = TB-TMAR-FND-001 ACCEPTED

host-wave-1-slice-1 = TB-TMAR-HOST-W1 + TB-TMAR-HOST-W1-R1 PASS (handlers in Application)

host-wave-2 = TB-TMAR-HOST-W2 PASS (Store Menu CQRS)

boundary-v1 = TB-TMAR-BOUNDARY-V1 PASS (claims verified; foreign Domain edges frozen)

boundary-v1-r1 = TB-TMAR-BOUNDARY-V1-R1 PASS (source-size + Infra→foreign Application frozen)

contracts-w1 = TB-TMAR-CONTRACTS-W1 PASS (Offer.Contracts + Wallet.Contracts; Domain/Infra foreign Domain baselines empty)

contracts-w2 = TB-TMAR-CONTRACTS-W2 PASS (Wallet payment port + Offer lookup; ARCH-TX-001)

contracts-w3 = TB-TMAR-CONTRACTS-W3 PASS (Returns Wallet refund port + Order→Offer.Contracts)

contracts-w4 = TB-TMAR-CONTRACTS-W4 PASS (Cart→Offer.Contracts + Tax.Contracts calculator)

contracts-w5 = TB-TMAR-CONTRACTS-W5 PASS (Inventory→Offer.Contracts + Pricing.Contracts lookup)

contracts-w6 = TB-TMAR-CONTRACTS-W6 PASS (Promotion→Offer.Contracts + Cart→Pricing.Contracts; FE READY)
fe-baseline = TB-TMAR-FE-BASELINE PASS (FE architecture baseline + guards; locks FE-ARCH/SIZE/SEO/BOUNDARY)
fe-f1 = TB-TMAR-FE-F1 PASS (flat freezes + discovery + admin-languages feature slice)
fe-admin-w1 = TB-TMAR-FE-ADMIN-W1 PASS (admin-promotions feature; admin-api shrink)
fe-admin-w2 = TB-TMAR-FE-ADMIN-W2 PASS (admin-reviews feature; admin-api shrink; pattern PROVEN)
fe-admin-w3 = TB-TMAR-FE-ADMIN-W3 PASS (admin-sellers feature; admin-api shrink; Flat CONTINUE)
fe-admin-w4 = TB-TMAR-FE-ADMIN-W4 PASS (admin-customers feature; admin-api shrink; Flat CONTINUE)
fe-admin-w5 = TB-TMAR-FE-ADMIN-W5 PASS (admin-receipts feature; screens→894; Flat exit NOT_READY; Priority FE_ADMIN)
fe-admin-w6 = TB-TMAR-FE-ADMIN-W6 PASS (admin-dashboard feature; screens→810; Flat exit READY_TO_PIVOT; Priority HOST)
host-w3 = TB-TMAR-HOST-W3 PASS (StoreAppearanceSettings CQRS; Host-write baseline shrink; CONTINUE_HOST)
host-w4 = TB-TMAR-HOST-W4 PASS (QuantitySettings CQRS; Host-write baseline shrink; CONTINUE_HOST)
host-w5 = TB-TMAR-HOST-W5 PASS (UnitOfMeasure CQRS; Host exit NOT_READY; CONTINUE_HOST)
host-w6 = TB-TMAR-HOST-W6 PASS (ShippingService CQRS; Host exit READY_TO_PIVOT; Priority CHECKOUT_DESIGN)
checkout-consistency-design = TB-TMAR-CHECKOUT-CONSISTENCY-DESIGN PASS (design+locks; READY_FOR_IMPLEMENTATION_W1; Priority CHECKOUT_IMPLEMENTATION)
checkout-impl-w1 = TB-TMAR-CHECKOUT-IMPL-W1 PASS (process state + idempotency; TX preserved; W2 READY; Priority CHECKOUT_IMPLEMENTATION)
checkout-impl-w2 = TB-TMAR-CHECKOUT-IMPL-W2 PASS (PM + Inventory.Contracts; TX preserved; W3 READY)
checkout-impl-w3 = TB-TMAR-CHECKOUT-IMPL-W3 PASS (Cart.Contracts conversion; TX preserved; W4 READY)
host-structure-w1 = TB-TMAR-HOST-STRUCTURE-W1 PASS (folder map + guards; READY_TO_PAUSE; next CHECKOUT-IMPL-W4)
host-structure-w1-r1 = TB-TMAR-HOST-STRUCTURE-W1-R1 PASS (durable locks + FE freeze; BACKEND_ONLY; next CHECKOUT-IMPL-W4)
checkout-impl-w4 = TB-TMAR-CHECKOUT-IMPL-W4 PASS (Order.Infra Inventory lifecycle Contracts; Infra→Inventory.Application removed; W5 READY)
checkout-impl-w5 = TB-TMAR-CHECKOUT-IMPL-W5 PASS (Promotion checkout Contracts; Order.App→Promotion.Application removed; W6 READY)
offer-reference-w1 = TB-TMAR-OFFER-REFERENCE-W1 PASS then REOPENED (physical mismatch)
offer-reference-w1-r1 = TB-TMAR-OFFER-REFERENCE-W1-R1 PASS (Physical VERIFIED_ON_DISK; ARCH-MODULE-PHYSICAL-001; COMPLETE_REFERENCE_PATTERN revalidated; Checkout paused at W5; R1-era Pricing gate closed by TB-TMAR-REFBATCH-TP-001)
offer-reference-w1-r2 = TB-TMAR-OFFER-REFERENCE-W1-R2 PASS (semantic/determinism residual repair; COMPLETE_REFERENCE_PATTERN)
offer-reference-w1-r6 = TB-TMAR-OFFER-REFERENCE-W1-R6 historically COMPLETE then REOPENED_WAITING_CENTRAL_FOUNDATION
fnd-obserr-001-r1 = TB-TMAR-FND-OBSERR-001-R1 FOUNDATION_PHASE1_COMPLETE (Correlation/SafeErrorMapper/ApiResponseFactory/locale)
fnd-obserr-001-r2 = TB-TMAR-FND-OBSERR-001-R2 FOUNDATION_RUNTIME_TRACING_COMPLETE (runtime tracing/messaging; next R3)
fnd-obserr-001-r3 = TB-TMAR-FND-OBSERR-001-R3 FOUNDATION_ERROR_LOCALIZATION_COMPLETE (catalog/localization/presentation; next R4)
fnd-obserr-001-r4 = TB-TMAR-FND-OBSERR-001-R4 FOUNDATION_COMPLETE (integrated verification + Offer Golden reverify)
tax-reference-w1 = TB-TMAR-TAX-REFERENCE-W1 PASS, revalidated COMPLETE_REFERENCE_PATTERN by TB-TMAR-REFBATCH-TP-001
pricing-reference-w1 = TB-TMAR-PRICING-REFERENCE-W1 PASS, revalidated COMPLETE_REFERENCE_PATTERN by TB-TMAR-REFBATCH-TP-001 (USER_REVIEW_OFFER gate removed)
refbatch-tp-001 = TB-TMAR-REFBATCH-TP-001 REFERENCE_BATCH_COMPLETE (architecture cleanup)
fnd-result-001-r1 = TB-TMAR-FND-RESULT-001-R1 RESULT_PATTERN_FOUNDATION_COMPLETE; Offer COMPLETE_REFERENCE_PATTERN with Result/ApiResponseFactory
refbatch-tp-result-001 = TB-TMAR-REFBATCH-TP-RESULT-001 REFERENCE_RESULT_DELTA_COMPLETE; Tax/Pricing COMPLETE_REFERENCE_PATTERN vs Result Golden
next-module-batch-001 = TB-TMAR-NEXT-MODULE-BATCH-001 NEXT_REFERENCE_BATCH_COMPLETE; Inventory/Promotion historically COMPLETE — SUPERSEDED by ARCH-COMPLETE-001 reopen statuses (HISTORICAL)
next task = TB-TMAR-GOLDEN-WAVE-FINAL-CLOSURE-001; Inventory COMPLETE_REFERENCE_PATTERN as INTERNAL_ONLY / NOT_APPLICABLE / INTERNAL_USE_CASE_BOUNDARIES by TB-TMAR-INVENTORY-APPLICABILITY-REVERIFY-001; Offer remains COMPLETE_REFERENCE_PATTERN at implementation 813184b90906489b5654694b60afc96c4803cd3d; Checkout remains PAUSED_AT_SAFE_W5_CHECKPOINT; Frontend frozen
recovery-lock-harden-001 = TB-TMAR-RECOVERY-LOCK-HARDEN-001 ARCH-COMPLETE-001 + durable multi-module Host endpoint guard + tmar-current-state.json

primary goal = painless future Microservice migration

Always prefer current repository Recovery SoT over stale chat memory.

19. Canonical Recovery Files

The repository should maintain:

docs/architecture/TOOBA-ARCHITECT-BOOTSTRAP.md

docs/architecture/TOOBA-CAPABILITY-MAP.md

docs/architecture/TOOBA-DOMAIN-OWNERSHIP.yaml (after TMAR ownership task)

docs/architecture/TMAR-architecture-locks.md

per-task docs/evidence/<Task-ID>/recovery-sot.md

These files are the durable source of truth; chat memory is secondary.

## TMAR HOST EVACUATION — CANONICAL RECOVERY OVERRIDE

Marker: `TMAR-HOST-EVACUATION-V1`

Canonical protocol:
`docs/architecture/TMAR-HOST-EVACUATION-PROTOCOL.md`

Current method:
- Finish active Fulfillment Host evacuation before Fulfillment structure certification.
- Then traverse `src/backend/Host/Tooba.Host` folder-by-folder/file-by-file in repository order.
- Read every Host production file completely and create a member-level Content Disposition Map.
- A file may split across multiple module owners.
- Never delete a Host production file before every live responsibility is rehomed and parity is proven.
- If a destination module lacks proper Endpoints/CQRS/MediatR/validation/foldering/contracts boundaries, repair that destination before completing the Host-file evacuation.
- Tests/guards are focused proof after ownership repair; they are not the navigation strategy.
- Final target: Host = thin platform/composition shell only.

Recent accepted recovery facts:
- Settlement ARCH-COMPLETE-002 STRUCTURE_CERTIFIED at `54b1c8ff1f6e9214a5b5c16b6103f0285bd2a37e`; SoT stamp `01d15f3cb1ad38f0e91ed65e990e32c4f9d19876`.
- Fulfillment audit R1 corrected inventory to 15 endpoint requests = 10 validator-required + 5 no-validator-required.
- Fulfillment pre-cert repair accepted at `16062d45bde71476da35f9e20622f1b6b5637fa8`; ten transport validators are present.
- `FulfillmentReturnsGridAliases.cs` was syntax-only alias residue with zero production consumers; its underlying canonical types were not deleted.
- Fulfillment Host evacuation COMPLETE at task `TB-TMAR-FULFILLMENT-HOST-EVACUATION-001`: all three Host-specific authorizers rehomed to `Tooba.Fulfillment.Endpoints` after a full Content Disposition Map; `HOST_FULFILLMENT_SPECIFIC_FILES = ZERO`; generic Host seams `HostAdminPanelAccess`/`HostSellerPanelAccess`/`HostPlatformEffectiveAccessReader`; evidence `docs/evidence/TB-TMAR-FULFILLMENT-HOST-EVACUATION-001/fulfillment-host-evacuation.md`.
- Intended next task: `TB-TMAR-FULFILLMENT-ARCH-COMPLETE-002-STRUCTURE-001`.

After Fulfillment, do NOT automatically continue by uncertified-module list. Start Host traversal with AccessControl, then AddressBook, then subsequent Host folders in repository order.

The Host traversal described above is HISTORICAL: AccessControl/AddressBook were closed and later Host-folder work (Authentication bounded split/canonicalization, Admin canonicalization, Content R4, etc.) also completed. This historical paragraph is NON-AUTHORITATIVE for resume. Current task/checkpoint authority is the `Current next task (CURRENT ...)` block near the top of this file plus `docs/architecture/tmar-current-state.json`.


## Latest owner override — shared condition builder typecheck correction (2026-12-04)

**Authority:** Recovery Checkpoint §13 and the updated task `docs/opencode/tasks/TOOBA-PROMOTION-UX-REVIEW-PREVIEW/OPENCODE-TASK.md`.  
**Current source HEAD:** `ed8cf83ee611c2276eb0d04ef3cedaa02accd940` on `opencode/iso-agents-002`.  
**Status:** architect source corrections committed; focused tests, typecheck, build and preview verification must be rerun by OpenCode.

OpenCode's first attempt pulled the shared builder source and correctly stopped when typecheck failed. The architect fixed the exact reported source issues in `ed8cf83e`: missing `AppConditionTreeNode` import in the shared component, missing `Select` import and widened all/any operator in the customer adapter, and a stale export of nonexistent `AppConditionTreeLeaf` in the Design System barrel. Only those three files changed.

OpenCode's next action is to fast-forward to this source HEAD and rerun `npm run test:condition-builder`, the two focused Offer/Customer tests and `npm run typecheck`. If typecheck passes, it may continue with one build only if required and prepare the existing port `:3000` preview. No source edits, API/CQRS/durable selection integration, migration, database changes, Host restart, new port, branch or worktree are allowed. If any error remains, report exact diagnostics and stop for the architect. Owner visual approval is still pending.

## Latest owner override — customer targeting UX design-only preview (2026-12-05)

**Authority:** Recovery Checkpoint §14 and `docs/opencode/tasks/TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-PREVIEW/OPENCODE-TASK.md`.  
**Current source HEAD:** `5dcaba7a5f4b2e40eda35c38291d2fbc6122409d` on `opencode/iso-agents-002`.  
**Status:** source committed; customer preview tests, typecheck, build/runtime verification and owner visual review pending.

The owner approved a unified dynamic-selection approach. Customer inclusion now exposes only All customers / Dynamic selection. Dynamic selection adds Direct customer, Membership level or Customer group through the shared condition builder. Membership/group values use the shared searchable `AppMultiSelect`, which shows selected labels vertically and caps the visible summary. Excluded customers is a separate tab with a selected-item count and warning styling when populated. Exclusion semantics remain fixed-OR and higher priority.

OpenCode's next task is strictly preview-only: fast-forward to the source HEAD, run `npm run test:condition-builder`, `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-model-customers.test.ts`, and `npm run typecheck`. If all pass, prepare the existing port `:3000` preview; build once only if needed. Do not change source, add a parallel component, integrate Promotion API/CQRS/durable selections, apply migrations, change databases, restart Host `:5088`, or create a branch/worktree/port. Preserve any pre-existing untracked evidence. Stop for owner visual review; do not continue to the next tab without approval.


## Latest owner override — customer-targeting visual correction (2026-12-05)

**Authority:** `docs/opencode/tasks/TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-REVISION/OPENCODE-TASK.md`.  
**Expected base:** `56f936ed81121f49045ca91e097dc4696eacad77` on `opencode/iso-agents-002`.  
**Status:** owner reviewed the first customer-targeting preview and requested a UX revision; implementation and visual verification are pending.

Owner screenshots revealed that the existing shared `AppMultiSelect` renders its option checkboxes inline because the shared Checkbox primitive is inline-flex. The component must be corrected in place in the Design System: searchable, one full-width option per vertical row, bounded scroll, vertically bounded selected summary (maximum four labels plus remaining count), locale-neutral props, reusable by all features. Do not create a second multi-select. Membership level and Customer group must both use this one component. Large/direct customer selection remains on the existing paginated `AppGridSelectionDialog`.

The owner also requested one peer navigation row containing exactly **All customers**, **Dynamic selection**, and **Excluded customers**. Remove the existing two-layer navigation. Switching to Excluded customers must not alter the stored inclusion mode or either condition tree. Exclusion semantics remain fixed-OR, without nested groups or group NOT, and exclusions override both All customers and Dynamic selection. An incomplete exclusion criterion must visibly warn but must not inflate the actual selected-value count.

The supplied direct-customer picker screenshot shows `Cannot read properties of undefined (reading 'id')`. OpenCode must reproduce and trace the actual root cause through CustomerPicker, customer query mapping, AppGridSelectionDialog and AppDataGrid row identity. Fix the root cause, preserve stable non-empty row IDs, and distinguish empty, denied and failed results; do not fabricate rows or mask errors.

OpenCode must execute the revision task on the same existing branch/worktree, commit and push validated source changes, run focused tests/typecheck, and prepare the preview on the existing `:3000` only. No new branch/worktree/port/package; no Promotion API/CQRS/durable selection integration; no migration/database/Host changes. Capture FA/RTL and EN/LTR screenshots at desktop and mobile widths and stop at `STOP_FOR_OWNER_VISUAL_REVIEW`. Do not proceed to the next campaign tab until the owner approves.


## Latest owner override — advanced search and all-matching customer selection (2026-12-05)

**Authority:** `docs/opencode/tasks/TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-REVISION/OPENCODE-TASK.md`.  
**Expected base:** `6ca76a836f5613ed5c365d80b4ca9326346d5cad` on `opencode/iso-agents-002`.  
**Status:** requirements recorded; source implementation and verification pending.

The owner requires the customer picker modal to reuse the full existing AppDataGrid search contract, including global search, column/header filters and the existing AdvancedFilterDrawer/AdvancedFilterBuilder. Repository inspection found that `AppGridSelectionDialog` currently sets `pickerCapabilities.advancedFilter = false`, even though `GridServerQuery` and `toHostGridQuery` already support the advanced-filter expression. Enable and wire the existing feature; do not implement a second search language.

The owner also requires an explicit **“انتخاب همه نتایج مطابق فیلتر”** action. Keep the grid header checkbox strictly page-only; all-matching is a separate action that selects across every server page after showing the exact match count and explicit confirmation.

A result set of 15,000+ customers must never be transferred as 15,000 IDs or row objects to the browser. The browser sends the normalized search/filter snapshot plus a server-side selection-session reference. The server validates the filter and authorization scope, resolves a stable snapshot of IDs through the owning customer-data module's Contracts/read gateway, and persists the IDs in bounded batches (maximum 200 IDs per request/batch unless an existing measured contract authorizes another bound). Do not use foreign DbContexts, foreign Application/Infrastructure references, or cross-schema joins. The server returns only operation/session reference, exact counts and progress state.

Selection must be staged in a temporary server-side session: explicit page selections and all-matching results form a deduplicated union; filter changes do not retroactively alter prior selection snapshots; deselection and selected-items paging are server-backed; Cancel discards staged work and Confirm attaches the resulting selection reference to the campaign version. The current `AppGridSelectionDialog` client `Map<string,T>` and `onConfirm(rows)` contract must not be used for unbounded selection.

Use an immutable source query snapshot/cursor so records changing during resolution do not create an ambiguous result. Use existing background execution infrastructure only if available; do not add a new queue/worker without architect approval. Operations must be idempotent and safely retryable; partial work must not be reported as completed. Required acceptance cases are specified in the authoritative task, including 15,000 rows across 750 pages of 20, no IDs array in browser requests, page-only checkbox semantics, filter snapshot stability, cancel, deduplication, failure/retry and authorization scope.


### Preview-first execution boundary for the customer-selection revision

The full advanced-search and all-matching selection architecture above is approved as the target contract. The current `TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-REVISION` remains **design/preview only**. OpenCode may implement the shared frontend component, enable the existing advanced filter in the picker, add the all-matching action and its preview-only adapter/states, and fix a frontend-only picker runtime bug. It must not implement Promotion/Party API/CQRS, durable selection sessions, background workers, SQL, migrations or database changes in this task. The preview fixture must return only an operation/session reference and counts; it must not fabricate or move 15,000 IDs.

After owner visual approval, issue a separate backend implementation task for immutable query snapshots, module-owned Contracts/read gateway, bounded ID streaming/persistence, deduplication, idempotency, progress, cancel and commit. Report the preview as `PREVIEW_VERIFIED` and backend as `BACKEND_NOT_IMPLEMENTED_BY_DESIGN`; stop at `STOP_FOR_OWNER_VISUAL_REVIEW`.


## Latest owner override — shared large selection, implementation stage (2026-12-05)

Owner requests actual server-backed selection implementation (supersedes the preview-only restriction for this workstream) and incremental verified commit/push receipts in chat. Existing branch: `opencode/iso-agents-002`. Base `89c61bab66fad30ee025513b86c5fd0838d9b716` contains the generic AppGridSelectionDialog server-session contract; Promotion already has version-owned selection sets and edit overlays, but the all-matching operation and customer reference admission are missing.

Current checkpoint: AppMultiSelect now exposes an opt-in server mode using the same shared grid selection dialog. Its public value is only { selectionId, selectedCount }; no option list, ID array or row-returning confirmation in this mode. Page size is fixed at 20. The existing local dropdown remains for small membership/group reference lists. Caller-provided labels/culture/direction retain localization authority. Added a 15,000-count rendering regression; runtime/TypeScript/architecture checks are NOT_RUN in this source-only checkpoint.

Next architect work (not OpenCode implementation): complete owner-scoped customer identity/query contract, stable server-side snapshot and bulk edit persistence/idempotency, selected-page read/search and group removal, real API adapter, wiring direct customer include/exclude to server mode, and complete lifecycle/regression tests. The existing preview-only fake marker is not durable evidence. Existing customer grid is Order-owned known buyers (actor-user identity), not a Party ID directory; do not conflate these or silently change customer eligibility scope. No new branch/port/host/database. After source completion, OpenCode validates and builds against exact pushed HEAD; migrations on both existing DEV databases if needed. Do not claim end-to-end completion before evidence.

---

## 2026-12-05 — large customer selection recovery checkpoint

**Branch:** `opencode/iso-agents-002`  
**Source checkpoint:** `a14ab34bd8dfa647abff5a2851e97d48e78db09d`  
**Latest pushed checkpoint:** `f8a5abc91ad874a033237195f035b2198566f241`

### Completed in this checkpoint

- `AppMultiSelect` now exposes an opt-in `mode="server"` presentation that accepts only a durable selection reference and count; the local mode remains unchanged for small lists. Its implementation was pushed in `a14ab34bd8dfa647abff5a2851e97d48e78db09d`.
- Order now exposes `IAdminCustomerSelectionSource` from its Contracts boundary.
- `ReadMatchingCustomerUserIdsAsync` streams stable customer User IDs in ascending order under a repeatable-read source transaction. Search, basic filters and advanced-filter set composition remain queryable in the database; the reader no longer materializes unbounded matching-ID HashSets.
- `ReadByUserIdsAsync` hydrates only a selected page and rejects more than 20 IDs.
- The Order module registers the same scoped reader instance for the grid and the selection-source contract.
- A source-level architecture guard protects the streaming and bounded-hydration contract.
- The Order source seam was pushed in `f8a5abc91ad874a033237195f035b2198566f241`.

### Important ownership boundary

The current Admin customer directory is an Order-owned **known-buyer** directory derived from Checkout and keyed by `PlacedByUserId` (customer User ID). It is not a Party directory and those IDs must not be mislabeled as Party IDs.

The existing `PromotionConditionSelectionSet` and `PromotionSelectionEditSession` belong to a PromotionVersion condition node. The Campaign-level Customers tab belongs to `CommercialCampaign`; do not attach campaign include/exclude customer sets to a rule node merely to reuse the existing tables. The campaign-level target persistence needs its own Promotion-owned relation and edit-session scope.

### Remaining work — continue from this exact HEAD

1. Add Promotion-owned campaign customer include/exclude selection sets and sparse edit sessions, scoped to `CommercialCampaign`, with revision/concurrency, expiry and idempotency.
2. Implement `selectAllMatching` by consuming `IAdminCustomerSelectionSource.ReadMatchingCustomerUserIdsAsync` in bounded batches and persisting IDs server-side; do not return full IDs to the browser.
3. Implement bounded page read/hydration, probe (max 20), delta add/remove (max 200), clear, confirm and cancel through Promotion CQRS and authorized endpoints.
4. Add the frontend adapter/API and connect the customer direct-picker to `AppMultiSelect` server mode. Keep membership-tier and customer-group selectors in local mode when their option sets are small.
5. Verify 15,000 and 500,000 selection cases, stable snapshots, retry/idempotency, concurrent edits, include/exclude isolation, and unaffected existing selectors.
6. Update the Promotion migration and model snapshot; OpenCode must build and apply the migration to the two existing DEV databases, then run tests and owner preview.

**Evidence status:** GitHub branch ref verified at `f8a5abc91ad874a033237195f035b2198566f241`. Build, test execution and migrations are **NOT_RUN** in this source-only phase. GitHub status currently has no check runs for this commit; do not describe it as CI/build PASS.


---

## Latest owner execution plan — campaign customer large selection (2026-12-05)

**Plan ID:** TOOBA-CAMPAIGN-CUSTOMER-SELECTION-10  
**Branch:** `opencode/iso-agents-002` (existing isolated worktree only)  
**Verified remote baseline:** `ca4823caa1fb9e7929f55e14466b183bb533f76d`  
**Status:** PLAN_RECORDED; all ten slices below are pending execution/verification under this plan. Prior implementation is not discarded.  
**Owner decision:** split the remaining work into ten bounded slices with four incremental reviewable deliveries; architect owns source implementation, architectural decisions and commits, OpenCode runs bounded build/migration/runtime verification. Report each pushed SHA in chat and preserve recovery notes. This is the current execution pointer for this workstream, not a global TMAR state rewrite, not an OpenCode task dispatch and not an acceptance receipt.

### Binding invariants for every slice
- Read this latest section, actual remote HEAD, previous large-selection checkpoint and applicable architecture/agent delivery rules first. The previous chat cited `c1c0bda119a4b7657499abb60657f5c566896369`; actual branch was inspected at the verified baseline above. Audit differences in S01 before further source changes; do not reset or recreate prior work.
- Respect all eight existing AQ standards, existing folder/feature conventions, CQRS, module-owned Contracts, authorization, market/tenant scope, and existing shared Design System. Order owns the known-buyer User ID directory, not Party IDs. Promotion owns campaign-level customer include/exclude selections scoped to CommercialCampaign; no condition-node reuse solely to avoid proper ownership, no foreign DbContext or cross-schema join.
- **Multilingual from S01 onward:** DB-backed central Language Registry and existing localization/resource/fallback authority; never hard-code FA/EN language lists, component texts, locale switches, date/number formatting or direction. Shared component receives locale-neutral data and localized labels through the established design-system/feature boundary. Localize all visible labels, search/filter states, validation, empty/loading/error/progress/confirmation messages and accessible names via resource keys; resolve RTL/LTR and number formatting from active culture/direction. Keep translations consistent for enabled languages through the existing resource process; verify another registered locale or an authorized registry-driven test fixture beyond FA/EN without modifying the component. Do not add a parallel translation system or invent production language data.
- Large selection value at UI boundary is selection reference + count; no full-ID arrays, massive tags, full-list browser or server materialization. Page reads/probes <=20; explicit mutation requests and streamed persistence batches <=200. All-matching uses a stable normalized authorized filter snapshot, deduplicated union, count and explicit confirmation. Existing grid header checkbox is page-only. Preserve exclusion precedence and existing include-mode/tree semantics; do not introduce a second selector or search language.
- Same existing branch/worktree, Next :3000, Host :5088, existing DEV SingleStore/Marketplace databases only (`tooba_alpha`, `tooba_marketplace` under the applicable DEV policy). No new port, host, DB, queue, worker, branch or worktree; no new dependency absent architect justification. Follow bounded execution §3B, preserve existing user changes and no automatic repair loop. Existing migrations and backup/safe fixture policies apply.
- Commit/push coherent source slices and update this recovery ledger with actual SHA, files, evidence, status (PASS/FAIL/NOT_RUN as applicable) and exact next action. A docs/source commit does not prove a test ran. On genuine blocker record exact cause and continue independent safe work. No transition to next campaign tab without owner review.

### Ten incremental slices
| ID | Work owned by architect unless noted | Acceptance/output |
| --- | --- | --- |
| S01 | Audit current branch, Order source seam, existing Promotion persistence/CQRS, AppMultiSelect/AppGridSelectionDialog and language/resource authority; compare against prior checkpoint. | Exact source inventory, reusable pieces, unresolved gaps, stable IDs and proposed impacted files; no duplicate implementation. Establish acceptance/scale baselines and identify preview route. |
| S02 | Model campaign-scoped include/exclude sets and storage under Promotion, with unique identity, campaign/scope isolation, revision and indexed membership; preserve existing rule-node selection models. Prepare EF mapping and migration/model snapshot as appropriate. | Reviewable schema/ownership diff, uniqueness and include/exclude isolation tests; no cross-module schema access. |
| S03 | Implement sparse durable edit-session lifecycle: open/resume, expiry, revision, authorization ownership, confirm/cancel, atomic attach to campaign, retry/idempotency and concurrency behavior. | Lifecycle/state diagram and source tests for cancel, reopen, stale revision and independent reread; no unconfirmed data leakage. CHECKPOINT A. |
| S04 | Implement all-matching selection using Order Contracts stable ID stream, repeatable-read snapshot, server-side bounded persistence and exact counts/progress, deduplication and retry/failure safety. Reuse existing operation execution infrastructure if needed/available; do not invent queue. | Source/tests for 15,000 matching users, stable filters, changed filter, overlapping selection and interrupted operation; no partial success or unbounded materialization. |
| S05 | Implement bounded candidate/selected-page read/search, selection membership probe, explicit add/remove (<=200), clear and exact count through Promotion CQRS. Use Order bounded hydration (<=20) and reuse grid filter language. | Paging/count contracts and boundary tests (20/21, 200/201), removal and empty/denied/failure semantics; no full-ID response. |
| S06 | Complete authorized Promotion endpoints/adapters, scope validation, optimistic concurrency, idempotency, typed error/resource keys and integration tests; finish required migration artifacts. | API contract examples and source/test inventory for 15,000 selection; real HTTP/SQL/runtime proof only if executed, otherwise NOT_RUN. CHECKPOINT B. |
| S07 | Complete shared AppMultiSelect server-mode integration using existing AppGridSelectionDialog and real caller adapter; keep small-list mode unchanged; retain full existing grid search/advanced filters, selected count and bounded selected-items modal. | Component and adapter tests, loading/progress/retry/cancel, page-only checkbox vs all-results action, no massive tags or IDs, locale-neutral props and accessible responsive behavior. |
| S08 | Wire actual Promotion customer targeting inclusion/exclusion to shared component and durable lifecycle, preserving All customers/Dynamic selection, small membership/group selectors and separate counted warning-styled exclusions. | Connected preview on existing :3000 after authorized bounded OpenCode verification/build/migration if needed, screenshot and actual route, 15,000 count and selected-page operations. Verify confirm/reopen/cancel with independent reread. CHECKPOINT C; STOP_FOR_OWNER_VISUAL_REVIEW. |
| S09 | Audit/fix applicable AQ-01..AQ-08, localization from registry, frontend/backend folder boundaries, security, SQL/index/query behavior and unaffected local/shared selectors; exercise 15,000 and 500,000 selection scale cases with approved safe fixtures and measured resource/network/query evidence, no invented performance claims. | Source review, test matrix, registry-driven additional-locale check, RTL/LTR desktop/mobile, scale and regression evidence or explicit NOT_RUN/FAIL. Do not change approved visual design without owner decision. |
| S10 | Architect issues bounded final OpenCode verification using exact pushed candidate and applicable current delivery artifacts/quality gate; focused checks, final build only if changed/required, migrate both authorized DEV databases if needed (reuse valid prior migration receipts), verify served identity, connected runtime and independent reread. | Raw test/build/migration/preview evidence, all eight AQ dispositions and architect review gate receipt; owner visual evidence, final SHA, explicit outstanding failures. CHECKPOINT D; STOP_FOR_ARCHITECT / owner acceptance. |

### Reviewable checkpoints / execution ledger
- A (S01–S03): schema, ownership and lifecycle report; source/test status; no pretend UI or runtime proof.
- B (S04–S06): complete backend selection path, API contract and 15,000-case verification status. Supply real evidence where executed; distinguish source-only from runtime.
- C (S07–S08): first connected visual delivery on existing port, owner review before dependent final closure. Prepare exact OpenCode task artifacts only at dispatch, with current governance and bounded scope; run only needed build/migrations and avoid duplicate work.
- D (S09–S10): final scale/localization/architecture/runtime verification and acceptance review. Reuse still-valid checkpoint C evidence and do not reapply already-applied migrations or rebuild unchanged artifacts merely to report progress.

All ten slices initially PENDING; current next action S01. No code implementation, Build, Migration or test execution is claimed by this planning commit. The four grouping decisions are architect-proposed per the owner's requested ten-task plan; checkpoint C is the first connected UI delivery, A/B are technical deliverables. Any changes to those gates or scope must be recorded here with rationale and actual commit evidence.


### S01 — source audit receipt (2026-12-05)

**Plan:** TOOBA-CAMPAIGN-CUSTOMER-SELECTION-10 / S01  
**Audited source:** `0af16d4ae7c2b2561d46f0a3ce28b0906bad38b8` (remote branch verified).  
**Result:** SOURCE_AUDIT_COMPLETE; implementation, build, migrations, tests, SQL/provider runtime and owner visual evidence NOT_RUN. **Next: S02** (campaign-scoped model/mapping). S01 is a documentation/source-inspection slice, not AQ acceptance or runtime certification.

#### Recovery reconciliation
GitHub compare c1c0bda119a4b7657499abb60657f5c566896369...0af16d4ae7c2b2561d46f0a3ce28b0906bad38b8 reports 3 ahead, 0 behind. Net changed files: this bootstrap, preview-target-customers.tsx, design-system/primitives/core.tsx. Preserve all newer changes. Prior Order seam and shared server-mode selector are present at the audited HEAD; do not recreate them. GitHub default-branch code search returned no relevant hits, so inventory below is bounded to directly fetched branch files and compare results; it is not a whole-repository absence proof.

#### Directly inspected source inventory and gap ledger
Paths below are relative to repository root; P = src/backend/Modules/Promotion/Tooba.Promotion.; O = src/backend/Modules/Order/Tooba.Order.; F = src/frontend/.

| ID | Source observed at baseline | Decision / remaining gap |
| --- | --- | --- |
| S01-A01 | O Contracts/Admin/IAdminCustomerSelectionSource.cs; Infrastructure/Admin/Customers/AdminCustomersGridReader.cs (81–200) | Reuse stream ReadMatchingCustomerUserIdsAsync: normalizes query, repeatable-read transaction, ordered UserId, AsAsyncEnumerable, SQL IQueryable search/intersect/union; bounded ReadByUserIdsAsync (1–20 unique IDs). Source contract accepts GridQueryRequest but no explicit authorized seller/market scope; base query groups all Checkouts by PlacedByUserId. Before S04/S06, establish actual authenticated directory policy and pass/enforce authorized scope on **both** stream and hydration (and explicit-ID admission). Never assume campaign authorization automatically grants unrestricted customer directory access. SQL translation, streaming memory, snapshot and connection/transaction behavior require measured provider evidence. |
| S01-A02 | P Domain/Aggregates/CommercialCampaign.cs; Infrastructure/Directories/PromotionCampaignDraftStore.cs; Infrastructure/Persistence/PromotionAuthoringMapping.cs (11–23) | CommercialCampaign has CampaignId, nullable SellerPartyId, validity, Revision concurrency token, owner index. Campaign owns selection, not PromotionVersion. Existing campaign store validates caller/campaign ownership; reuse patterns, not its unrelated rule append logic. No customer relation in inspected aggregate/mapping. |
| S01-A03 | P Domain/Aggregates/PromotionConditionSelectionSet.cs; PromotionSelectionEditSession.cs; PromotionSelectionEditMember.cs; Application/Promotions/Ports/IPromotionConditionMembershipStore.cs; Infrastructure/Directories/PromotionConditionMembershipStore.cs; Infrastructure/Persistence/PromotionAuthoringMapping.cs (85–149) | Existing rule-node membership cap 500,000, unique node set, composite membership PK, revision, sparse overlays, expiry, optimistic confirm and keyset/probe patterns. These are bound to PromotionVersion/NodeId/PromotionId and not campaign scope. Preserve schema, tests and APIs. Reuse engineering patterns only; introduce separate campaign-owned types/store. Existing BeginPromotionSelectionEditCommand/ConfirmPromotionSelectionEditCommand are version-scoped CQRS. No all-matching in inspected membership port. |
| S01-A04 | F design-system/app-multi-select/AppMultiSelect.tsx; AppMultiSelectServer.tsx; app-grid-selection/server-selection.ts; AppGridSelectionDialog.tsx | Existing local mode and server mode; server value only selectionId + selectedCount, page 20, adapter begin/readSelectedPage/probe/delta/selectAllMatching/clear/commit/cancel. Keep existing component; wire real adapter. Shared dialog still has optional locale fa/en and default derived culture/direction; labels/defaults must be registry-derived or provided, not language switch authority. Validate operation key/fingerprint server-side, avoid hash collision/replay ambiguity, progress/async only if existing infrastructure permits. |
| S01-A05 | F app/admin/promotions/design-preview/preview-target-customers.tsx (37–226, 333–355); preview-model-customers.ts | CustomerPicker still calls legacy AppGridSelectionDialog, returns local row arrays and synthetic serverSelectionPreview marker with Date.now reference/count, no durable write. Preview model uses customerPartyId for direct condition while selected row includes actorUserId. Preview matcher ignores synthetic marker as actual membership; count is not eligibility proof. Replace direct identity with canonical CustomerUserId in connected model; no implicit Party↔User conversion. Preserve small membership/group local mode, independent include/exclude trees, all/dynamic mode, fixed-OR exclusions overriding inclusion. Distinct direct criteria can appear within each tree: S02 must scope selections by campaign + include/exclude + stable criterion identity (not one shared set per side that silently merges different predicates); preserve operators and tree structure. |
| S01-A06 | F lib/i18n/locale-context.tsx (39–106); registry-locale-model.ts (3–67); app/admin/admin-shell.tsx (48–50,192–194,248); lib/i18n/grid-messages.ts (225–245); messages.ts (211–262) | Actual central hook useRegistryLocale(), loads /v1/languages, active registry entries carry culture, direction, calendar, languageId, urlPrefix. Registry provider distinguishes legacy useLocale() resource fallback from active language. Reuse culture-keyed grid/promotion reference resource lookup with English fallback; fallback must never change culture/direction or enabled languages. |
| S01-A07 | F app/admin/promotions/design-preview/design-preview-screen.tsx (83–98,286–291); preview-model-language.ts (13–62); preview-i18n.ts (127–181); preview-target-customers.tsx (41–46,130–164,352–355) | Preview has private state default fa, two fixture languages and fixed interface buttons, binary text/format branches. Not acceptable as connected localization authority. S07–S08 inject central registry metadata/resource keys; isolate legacy fixture-only behavior, do not expand parallel language registry. All new UI/error/accessibility copy through existing resources; runtime locale beyond FA/EN, no hardcoded culture selection; test registry unavailable without pretending fallback is an active language. |
| S01-A08 | F app/admin/promotions/design-preview/page.tsx | Existing authenticated preview route /admin/promotions/design-preview (localized panel prefix resolved by registry). Current page is fixture design, not actual persistence. S08 must explicitly establish connected campaign draft/test identity and real route using existing :3000, not claim existing fixture preview is connected. |

#### S02 implementation target (architect proposal; no source written in S01)
Add Promotion-owned campaign customer selection set/member aggregates, with campaign/side/criterion immutable identity, composite uniqueness, indexed member identity and count/revision invariants. Scope to existing CommercialCampaign owner and revision; retain separate stable criteria for direct predicates, no new rule-node linkage. Follow PromotionAuthoringMapping.Map and existing migration/model snapshot conventions (latest observed selection session migration 20261204127000). Proposed new names: CampaignCustomerSelectionSet, CampaignCustomerSelectionMember; final naming follows existing conventions. S03 separately introduces campaign-owned sparse session/operation receipt lifecycle. S02 source tests cover uniqueness, count/limit (500,000 planning test target), empty sets, invalid scope and revision, mapping/migration consistency. Do not introduce destructive data migration, merge distinct criteria or alter old rule selection tables. Check actual existing types before creation. Explicitly distinguish campaign authoring from eventual runtime promotion eligibility; no claim checkout integration is implemented.

#### Acceptance baseline / future proof IDs
- CS-01 ownership/identity: UserId only, campaign-side-criterion isolation, no foreign DbContext/SQL join; CS-02 authorization: admin/seller/market policy, denied cross-scope stream/hydration/probe/explicit mutations and unknown/foreign IDs; fail closed where scope cannot be resolved.
- CS-03 lifecycle: independent reread, revision conflict, cancel/expiry/reopen, actor-bound session and idempotent retry/atomic confirm; CS-04 all-matching: normalized full filter snapshot, ordered streaming, exact distinct union/count, cancel/failure without visible partial commit, stale count/filter changes and retry semantics.
- CS-05 limits: 20/21 for page/probe, 200/201 for aggregate delta, bounded batches including final remainder; selected search must filter entire effective selection BEFORE paging and count, not post-filter current page; design Order-owned scoped search/membership contract if needed, no cross-module join or unbounded list.
- CS-06 scale: 15,000 = 750 pages of 20; 500,000 = 25,000 pages of 20 (not a requirement to render all pages); assert no full IDs/rows on wire or application buffering, measure actual query/plan/memory/latency under safe fixtures. No invented timings/production capacity. 
- CS-07 UX: page-only checkbox vs confirmed all-matching, exact server count, selected modal, retry/progress/error, keyboard/focus and mobile; CS-08 localization: central active language, fallback independent of culture/direction, third registry locale fixture, RTL/LTR, no new hard-coded binary language selection; CS-09 regression: existing small list and Offer/Product/Variant/Brand/Category/Seller selectors, existing condition session/migrations; CS-10 runtime: both authorized DEV editions, actual commit/artifact, real persistence reread, mandatory eight AQ dispositions and architect review gate. Exact commands/evidence artifacts at scoped OpenCode dispatch, not fabricated in audit.

#### Execution status
S01 SOURCE_AUDIT_COMPLETE; S02–S10 PENDING. No code/build/migration/test was run. No new branch/port/host/database. Remaining risks explicitly tracked: customer directory authorization semantics, UserId naming, selected-search before paging, multi-criterion ownership, provider-scale and registry-driven UI. A/B/C/D gates unchanged. Next architect action S02; first review checkpoint remains end of S03. The Git commit containing this receipt is the durable S01 receipt; verify branch SHA after write and report it to owner.


### S02 — campaign customer storage foundation (2026-12-05)

**Plan:** TOOBA-CAMPAIGN-CUSTOMER-SELECTION-10 / S02
**Base:** a1daf59c50327a38396ebbac9affb52716c612fa
**Status:** SOURCE_IMPLEMENTED; build, tests, DB migration and runtime verification NOT_RUN. Next S03.

- CampaignCustomerSelectionSet and CampaignCustomerSelectionMember: Promotion-owned, unique (CampaignId, Side, CriterionId), distinct CustomerUserId membership PK (SelectionSetId, CustomerUserId), no foreign module FK. Empty initial count, maximum 500,000 distinct members per criterion, optimistic revision and overflow-safe count delta. Include/exclude and multiple direct criteria remain isolated. Store must apply actual inserted/deleted counts and advance campaign revision atomically in S03. Count arithmetic tests do not prove scale persistence.
- Cohesive CampaignCustomerSelectionMapping invoked by existing PromotionAuthoringMapping; campaign deletion restricted while sets exist, cascade only from set to own members. Composite scope index, bounded keyset membership PK, reverse customer index, check constraints for IDs, side, count/revision. Existing rule-selection tables untouched.
- Additive migration 20261205153000_CampaignCustomerSelectionFoundation, frozen designer and model snapshot authored from existing frozen baseline (not dotnet-generated here). Downgrade locks owned tables and rejects any retained sets/members. Verify actual EF model parity/provider SQL in OpenCode. No migration applied.
- New CampaignCustomerSelectionSetTests and expanded PromotionAuthoringMigrationMetadataTests: invalid identities/side, stale revision, 15k/500k count boundary, rejection without mutation, schema uniqueness, FK ownership, frozen snapshot parity and migration SQL/downgrade. NOT_RUN; database uniqueness, isolation and real scale still require provider evidence.
- AQ-01 existing localized CampaignValidation/AuthoringRevisionConflict error codes reused; no language-specific logic or user text added. AQ-02/06/07/08 source separation and cohesive mapping, no foreign DB or Host changes. AQ-03/04/05 integration outside this slice; no full AQ certification.
- S03 must bind stable criterion to campaign authoring tree, authenticated actor/owner and campaign/set revision, sparse edit lifecycle, atomic confirm/cancel including new criteria. No API, session, campaign tree persistence or checkout eligibility claim yet. Resolve Order source authorization before S04/S06. Central registry remains binding.
- S01 SOURCE_AUDIT_COMPLETE; S02 SOURCE_IMPLEMENTED / verification NOT_RUN; S03–S10 PENDING. Checkpoint A requires S03. No new infrastructure. The atomic source/migration/test/recovery commit is this receipt.


### S03 — campaign customer edit lifecycle checkpoint (2026-12-05)

Base ef8846f567e58cf4e24fd6f0e7ea8ec90a34b19d. Source implementation: actor/campaign/criterion-bound session and sparse overlay, two-hour expiry, begin request ID replay, revision-bound confirm/cancel replay, independent read CQRS, transactional campaign revision and membership commit, set-based SQL with actual affected-row checks, cancel discards overlay. New criterion does not create committed selection until confirm. New mapping/migration 20261205164000_CampaignCustomerEditSessions and frozen model metadata; source-level lifecycle tests. Source-only, Build/test/migration NOT_RUN.

Important limitations: S03 internal scope must be resolved by authorized endpoint in S06; no HTTP endpoint added. Order identity admission, real staged delta/all-matching writes, selected page/search, durable campaign condition-tree attachment, expiry cleanup and actual provider/independent reread evidence remain S04–S08. The direct criterion set is keyed to campaign+side+criterion, not yet linked to a persisted full tree. Expired sessions cannot mutate; read reports expiry; physical cleanup deferred to bounded cleanup integration. No new locale strings: existing stable Promotion errors; registry obligation remains. No claim of full S03 runtime certification or completed connected UI.

Checkpoint A: source foundations ready for bounded OpenCode build, focused tests and two authorized DEV migration checks. No new port/DB/branch/worktree; preserve existing preview if frontend unchanged. Owner requests OpenCode handoff now, before S04. Do not claim preview is connected or execute S04 automatically. S01 source audit complete; S02 source implemented; S03 lifecycle source implemented with limitations above, validation NOT_RUN. Next after verification: architect reviews evidence and closes remaining S03 gaps before dependent bulk operations.


### Checkpoint A — owner-requested OpenCode validation handoff

S03 source candidate a86a8cf1da43e817b0b7ff3aaed91ef256961c5a; hardened request-ID cross-scope collision at 2180b3a5aeb94bc4301b19d7bc1e026081cbc546. Validation-only handoff: [TOOBA-CAMPAIGN-CUSTOMER-CHECKPOINT-A](../opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-CHECKPOINT-A/TASK.md), matrix and requirements beside it. Source implementation is partial for full S03 acceptance (no public API, full tree attachment, staged admission, expiry cleanup or provider lifecycle evidence). Build/test/migration NOT_RUN. Next: owner forwards task to OpenCode; verify exact candidate on existing authorized DEV editions and preview; STOP_FOR_ARCHITECT before S04. No connected UI claim.


### Checkpoint A — architect repair of A04 metadata mismatch (2026-12-05)

**Worker receipt:** ff7f17cc2ac11dca83591e6940f23373c6dd0e11, RESULT.md in TOOBA-CAMPAIGN-CUSTOMER-CHECKPOINT-A; reported 22/23 focused tests, 3/3 guards, both S02/S03 migrations applied to both existing DEV editions (four tables, 4 FK, 9 indexes), fixture preview on :3000. No raw TRX/logs/RECEIPTS.md committed with receipt; these are worker-reported observations, not independently accepted. The AQ labels in worker RESULT.md are not canonical AQ-01..08 meanings; correct in final review per ARCHITECT-QUALITY-GATE, not by relabeling missing proof PASS.

**Source review:** current PromotionAuthoringMapping has a composite FK (PromotionVersionId, NodeId, NodeDepth) on PromotionConditionSelectionSet, but only explicit unique NodeId index; historical 20261204127000 migration and its frozen target create only NodeId index. Current snapshot omits explicit FK composite index. Metadata assertion compares Describe(runtime) first and Describe(frozen) second, so the abbreviated failure summary alone does not establish which side contains the convention-derived index. Explicitly synchronize runtime mapping, new frozen snapshot, new migration and regression test rather than filtering comparison or editing applied historical migrations. New nonunique index ix_promotion_condition_selection_sets_version_node on promotion.promotion_condition_selection_sets (promotion_version_id, node_id, node_depth), preserving unique NodeId and FK. Migration 20261205195000_PromotionSelectionSetForeignKeyIndex is index-only, no row rewrite or table changes. The exact raw assertion output and provider metadata parity still require verification; no other potential differences declared resolved without test execution.

**Next OpenCode continuation:** same checkpoint A, same branch/worktree, fast-forward exact repair HEAD, run focused Promotion tests from original TASK (same filter, now one extra regression), relevant existing architecture guards; obtain full A04 actual/expected diff if any failure. First verify prior migration histories; apply ONLY pending new index migration once per already-authorized DEV edition with verified backup/identity, independently verify index columns and uniqueness plus intact prior keys/history/data. No rerun or downgrade of S02/S03 migrations, no new infrastructure, no frontend rebuild if unchanged, retain fixture preview. Save actual raw logs/TRX and per-test matrix results/receipts with hashes and canonical AQ dispositions; no automatic S04 or broad correction loops. Stop for architect; independent lifecycle/provider evidence, authorization, expiry cleanup, full tree linkage, actual 15k/500k selection, connected UI and central locale integration still open. Source repair only; new build/test/migration NOT_RUN.


### Owner visual rejection — AppMultiSelect compact summary (2026-12-05)

Owner screenshot of membership-level criterion in customer design preview rejects the current layout: each checked option adds another full-width selected-summary row above the open dropdown. This grows the criterion card, shifts the popup downward, duplicates option labels and counts, and is visually unacceptable. Source verified at 9005bc19caee90fffe87581f9383ca864b0a6b6a: design-system/app-multi-select/AppMultiSelect.tsx renders summary.visible as an external ul, then positions absolute dropdown at top-full of the growing root; trigger shows selectedCountLabel and a separate numeric count. Earlier approved vertical option rows are not permission to render selected rows outside the dropdown. This owner feedback supersedes the earlier selected-summary visual proposal only, not the existing selection behavior or task A04 backend repair.

**Architect proposed replacement — OWNER_DESIGN_REVIEW_PENDING:** Keep one shared AppMultiSelect. Closed trigger remains one fixed-height field, showing placeholder for zero or a single localized selected-count summary (no duplicated number, no external chips/rows). Open popup anchored immediately beneath trigger, independent of selection count, containing search, optional All/Selected filter within the popup and one scroll-bounded vertical checkbox list. Selected options remain checked in that list, never duplicated above/below the field. Count updates without moving popup or increasing criterion height; deselection and search retain controlled selection, including filtered-out items. Width follows field with a sensible feature layout rather than unnecessarily full-width card; preserve responsive layout, focus, keyboard, Escape/outside close, disabled states, RTL/LTR and central registry culture/direction, localized labels via existing resources. Apply to small-list membership and customer group through the shared component, not a feature-specific fork. Server mode stays count/reference only; do not alter storage, API or large-selection plan. No new FA/EN branches. Verify 0/1/3/many selections, stable geometry with popup open/closed, selection/search/selected-filter, keyboard, other consumers, RTL/LTR and registry-driven additional culture in a focused preview check.

Status: STOP_FOR_DESIGN_APPROVAL. Proposal only, not implemented, no new worker dispatch or build. Existing checkpoint A metadata verification remains a separate outstanding task; no S04 or redesign implementation automatically authorized. Record owner approval before changing shared code; follow existing Frontend Design/Impeccable/OpenCode governance.


### Owner-approved compact AppMultiSelect source correction (2026-12-05)

Owner explicitly requested immediate architect implementation. Base be26d5c2c1a8830086ac145b213c9af58e33dbf4. Fixed-height trigger, one localized count, no selected rows or chips outside popup; search and caller-localized All/Selected filter inside bounded vertical list. Same shared component for membership/group, server mode duplicate badge removed without changing reference/adapter/storage. Legacy props retained for compatibility. Preview caller uses central useRegistryLocale and culture-keyed reference resources for count/filter, fixture fallback only when registry unavailable; existing preview-wide FA/EN authority remains a known S07/S08 integration gap. Responsive max width in caller. Updated mount assertions for owner-approved visual contract, actual retained selection on reopen, count and filter behavior. Source only; tests/build/browser NOT_RUN. OpenCode: fast-forward, npm run test:customer-targeting, typecheck, test:architecture, one necessary frontend build on existing :3000; verify actual geometry for 0/1/3/many, RTL/LTR, selected filter and existing server mode. No new dependency/port/DB/Host, no backend change, no S04. A04 backend verification remains independent. STOP_FOR_OWNER_VISUAL_REVIEW.


### Checkpoint A — architect review of continuation receipt (2026-12-06)

Worker receipt and verified remote HEAD: a0473260dcc80c03b03275730e64e00f004e846d. Compared with architect compact UI commit 13e6b6e835437363ec44548f9303270ca0865ef2: remote ahead 2, behind 0; net diff only checkpoint RESULT.md and one XML documentation line in index migration Designer. Preserve all existing changes. RESULT.md at exact worker SHA reports 24/24 focused tests, 3/3 prior applicable architecture guards, A04 parity PASS and index migration 20261205195000 applied once to both authorized DEV editions, independent history and pg_indexes check; existing Host 5088 and Next 3000 healthy, SingleStore restored. Prior S02/S03 migrations reported preserved, do not reapply or downgrade. These are worker-reported, not independent execution by architect.

**Architect disposition: CHECKPOINT_A_REVIEW_PENDING_EVIDENCE.** Repository task directory verified to contain only TASK.md, REQUIREMENTS.json, ACCEPTANCE-MATRIX.json, RESULT.md, preview-customer-1440.png. Exact fetches for focused-test-continuation.log, checkpoint-a-continuation.trx, architecture-guards.log, db-alpha-195000.log, db-marketplace-195000.log and RECEIPTS.md returned NOT_FOUND at receipt SHA. No independent per-test manifest/hash receipt was available. Obtain already-existing evidence, no unnecessary rerun/build/migration. Do not equate report presence with independent test/provider acceptance. Worker AQ labels are not canonical (AQ-01 multilingual, 02 backend layering, 03 frontend layering, 04 CQRS, 05 reuse, 06 physical ownership, 07 responsibility/size, 08 module isolation/Host). Reassess against actual gate; no 7/8 AQ PASS claim. Independent store write/reread, authenticated public API, staged admission, full customer tree linkage, expiry cleanup, actual 15k/500k scale and registry-connected UI remain NOT_RUN/open.

Separate UI workstream: compact AppMultiSelect source commit 13e6b6e is ancestor of worker receipt, but this continuation RESULT explicitly pulled be26d5c2 (before compact source); no evidence of frontend tests/typecheck or current served compact UI. Visual review remains pending. Reuse current healthy frontend if actual candidate proven; otherwise one frontend-only build on 3000, no backend/database repetition. Retrieve already-produced evidence and canonical dispositions, then STOP_FOR_ARCHITECT / STOP_FOR_OWNER_VISUAL_REVIEW respectively. Do not automatically dispatch S04; next architect implementation after bounded checkpoint review is S04, all-matching selection, with remaining S03 integration gaps explicitly tracked. No code changed by this review receipt.


### Compact AppMultiSelect — worker preview receipt and focused TF-013 repair (2026-12-06)

Worker chat receipt at 7ec567d821a5c21a4c48c05d461273ca20c4d4c6: customer-targeting 18/18 PASS, TypeScript PASS, one Next build PASS, Next 3000 PID 14408, Host 5088 PID 29944 unchanged, no DB/migrations. Existing preview http://127.0.0.1:3000/fa/admin/promotions/design-preview?previewOwner=marketplace-admin ready for owner visual review. This is worker-reported, not independent browser evidence. Architecture FAIL reported: TF-013 AppDataGrid.tsx 1088 > baseline 1086; additionally reported preexisting 23 flat paths / 9 exports / 14 size identities. Do not mark architecture green or classify those counts as verified without raw guard output.

Architect independently fetched AppDataGrid and the immutable source-size guard/baseline, confirmed physical LOC 1088 and allowed 1086. Extracted the existing pure five-page presentation window and row-range calculations to a cohesive private pagination-window.ts helper in the same Design System capability; no query, selection, popup, locale, rendering or API behavior change intended. AppDataGrid physical LOC 1081; baseline/guards unchanged, no suppression or whitespace manipulation. Added regression cases to existing app-grid-canonical.test.ts covering empty, first, middle, last and partial page. Source-only correction; tests/typecheck/architecture/build NOT_RUN for this new candidate. Existing served visual preview remains valid for compact design review (not for new source identity); do not interrupt owner review or rebuild merely to validate this refactor. Next bounded verification: fast-forward after owner visual review, run existing grid canonical test or npm run test:grid, typecheck and architecture guard, save exact debt output; combine any required frontend build with next authorized delivery, no repeated backend/migrations. Do not claim all remaining historical debt resolved. Checkpoint A raw evidence and S03 integration limitations remain separately open; no S04 started.


### Owner visual follow-up — local AppMultiSelect select all (2026-12-06)

Owner requested only missing select-all control and fast preview. Base 12880681729a6cdeb5786cdf7b1e0606b4b023ec. Implemented shared local-mode bulk action inside existing popup: select all enabled displayed options, toggle to deselect when all in scope selected; when search or selected-only filter active, explicitly label scope as displayed items, preserving hidden/unknown/disabled selections. No external rows, no server-mode ID enumeration, no duplicate components. Local labels passed through existing culture-keyed central reference resources; preview applies to membership and customer group. Server-owned all-matching remains S04 and is not claimed implemented by this local UI change. Existing server adapter unchanged. Regression source tests for disabled, hidden, unknown, duplicate and empty IDs, search/filter toggling, count and popup stability. Tests/build NOT_RUN on this candidate.

Fast owner preview: OpenCode fetch and pull --ff-only same branch/worktree, run focused customer-targeting and grid canonical test plus typecheck/architecture if needed, use existing Next dev/HMR on :3000; if production Next is running, switch only verified task-owned frontend PID on same port to npm run dev -- -p 3000, never run concurrently in same output directory, confirm actual preview loads and bulk toggle works. No production build for owner visual iteration unless dev fails and explicitly report blocker before falling back. Host 5088, DB, migrations unchanged. No S04, no repeat builds. STOP_FOR_OWNER_VISUAL_REVIEW.


### S04 — owner-approved all-matching source slice (2026-12-06)

Owner approved the compact AppMultiSelect visual design and explicitly authorized S04. Base 61d3492be6d879baaef4ec560df51cc1dc709f47. The existing Order customer endpoints /v1/admin/customers and /query require IOrderAdminAuthorizer.RequireAdminAsync (tenant admin boundary), and the source reader evaluates all normalized filters over that tenant's Checkouts, ignoring page and sort. The source is not seller/market-restricted. S04 therefore introduces a trusted in-process admin-directory grant bound to the same actor, with a fail-closed restriction on caller seller scope and seller-owned campaigns; no endpoint constructs the grant yet. S06 must independently resolve this grant using the actual authenticated customer-directory boundary and same commerce context (never from JSON or campaign permission alone); seller/market-specific admission and hydration remain open. No claim of seller-targeting runtime support.

Source: internal SelectAllCampaignCustomersCommand + result, Order Contracts adapter, existing session store partial with one transaction/campaign lock, bounded distinct 200-UUID streaming, exact count guard against the confirmed count, sparse union (restore base deletions, insert new non-base members), actual affected-row counts, capacity limit, session revision and expiry checks, no committed membership until Confirm. Order remains owner of the source snapshot and Promotion of membership; no foreign DbContext, join, bulk ID response, new schema or queue. On count mismatch, source failure, cancellation, cap/expiry or concurrency conflict, the transaction is disposed without commit. Old session revision replay is rejected; caller must independently reread before another operation. This is not a durable operation-id/fingerprint receipt: lost response cannot be certified as an exact replay until S05/S06 implement receipt semantics. Count-only confirmation cannot detect a changed filter with equal count; normalized filter binding is still required for the public operation. No in-flight progress transport; final receipt contains exact matching/added/selected counts. Long campaign lock and two SQL statements per 200 IDs need provider/scale evidence before choosing optimization. Existing tenant-wide grant is intentionally not generalized to restricted scopes.

Tests added for 0/201/15k/500k streamed IDs (source-level bounded batching, not database proof), union counts, changed count, cap, duplicate and cancellation, actor binding and seller denial. Build, tests, SQL translation/provider execution, migration and runtime NOT_RUN. Existing checkpoint A raw evidence, full tree attachment and expiry cleanup remain open. No new port, host, database or branch; no UI/backend public endpoint or migration in this slice. S04 SOURCE_PARTIAL (core staging implemented; durable replay/filter binding, scope integration and runtime evidence outstanding). Continue with S04 hardening and S05/S06; do not present this as connected preview or completed 15k/500k verification.


### S04 — durable replay and normalized filter binding (2026-12-06)

Base d1a90fb02aad98d1cfae16d2e344f51b15b037a8. Added Order-owned normalized matching predicate fingerprint (SHA-256, versioned, excludes page/sort/UI-only condition IDs; preserves search, filters and ordered advanced connectors), count-only preview CQRS and execution fingerprint equality check. Same canonical predicate used for count and stream. Exact count checked again during staging; same-count customer population changes between preview and execution are not frozen by this contract (execution evaluates one repeatable-read snapshot). S06 must authorize both preview and execution and carry the confirmed fingerprint/count/revision, never treat a fingerprint as an access credential.

Added immutable successful session-local operation receipt, keyed (SessionId, OperationId), input revision, result revision, fingerprint and exact matching/added/selected counts. Receipt and sparse staging commit in one Promotion transaction; exact replay returns historical result without enumerating source or advancing revision, conflicting input rejected. Current session state remains available via independent Get. Session owner and campaign lock checked before receipt read. New additive migration 20261206040000_CampaignCustomerMatchingOperations, explicit frozen target and snapshot, downgrade refuses retained receipts. Retention/cleanup to preserve defined retry window remains S05/S06. No prior migration edited. Source tests for fingerprint, receipt/replay and metadata. Build/tests/provider/migrations NOT_RUN. Existing tenant-wide admin-only grant is still restricted: no seller/market directory access until real authorization policy and scoped source/hydration/admission established. No API/UI/queue or new infrastructure. S04 source hardening advances replay and predicate binding; provider and scope work remain open.

S04 frozen-model source correction: repaired an escaped end-anchor substitution in the new receipt constraint; regenerated only the two frozen metadata files from the previous verified baseline and exact mapping check text. Static size/occurrence and regex literal checks passed; EF metadata tests remain NOT_RUN. Use the repair HEAD rather than the preceding candidate for any build/migration.


### S04 — scoped customer population and authorization binding (2026-12-06)

Base ff91c8217fce9862a730c2ec744e682296b70b7a. Inspected the existing Order admin endpoint/HostOrderAdminAuthorizer (tenant admin panel), Promotion seller endpoint/HostPromotionSellerAuthorizer (authenticated seller Party), CommerceContext (edition/tenant/database, no authorized market claim), CheckoutGroup.Market and SellerOrders.SellerPartyId. Do not infer authorization from a default market, raw request field, or campaign permission. S04 adds trusted actor+campaign+seller+market directory grants with explicit owner checks at preview and transaction-locked execution; seller grant requires one authorized canonical market. Admin may target a platform campaign tenant-wide or within an authorized market; seller-owned campaigns require their actual seller and a market even for admin. Seller/market scope changes also change Order fingerprint (version 2). Plan must carry the same grant as execution. No endpoint constructs grants yet; S06 must resolve actual actor, commerce context, independent directory access and market authorization from existing authorities or deny. No new authority, permissions or Host logic invented.

Order-owned scope is applied to Checkouts before grouping and to all basic/advanced text filters, search, count and stream; seller association uses Order's own SellerOrders navigation. Scoped page hydration and bounded explicit admission (1–200 IDs) use the same restriction. Latest display rows are projected per customer in SQL rather than loading all checkout history. No cross-module DB joins or raw membership ID lists. The old tenant-wide admin grid route keeps its existing authorization and unrestricted default; new Promotion calls pass the explicit resolved population. Scoped semantics are customers with checkout history in seller/market, not a new Identity registry; counts refer to scoped checkout groups. Multiple seller orders in one checkout do not duplicate its customer identity. All persisted selection membership remains Promotion-owned.

Source tests cover seller/market intersection before grouping/search, grant actor/campaign/owner mismatch, market-required seller scope, and fingerprint separation. Test execution, provider SQL translation (including grouped latest projection), actual scope denial/hydration, 15k/500k persistence and performance NOT_RUN. Existing membership across authorized markets is not silently removed; S05/S06 must decide and enforce admission, selected-page/probe visibility and confirm policy when an actor's allowed markets change, before exposing public seller routes. S04 scoped data-plane source implemented; public grant resolution and end-to-end acceptance remain pending. No new migration, branch, port, host or database. Prior receipt migration is still pending verification/application. Continue S05 with explicit bounded delta, read/probe and cleanup while preserving scope; checkpoint B verifies S04–S06 together. No claim of full architecture or runtime PASS.

S04 scope follow-up: split scope input validation (Order Application) from the actual IQueryable restriction (Order Infrastructure) and update the scope tests to exercise the same infrastructure predicate. No public queryable across module boundaries. Source review only; tests and build remain NOT_RUN. Use this repair HEAD for checkpoint B.


### S05 — bounded explicit changes and clear (2026-12-06)

Owner authorized S05; base b2a3b265535917800d22bfda22c8f83a36d6a994. Implemented internal CQRS for explicit add/remove combined 1–200 distinct non-empty IDs (reject duplicates and overlap), exact row-count deltas, and clear of staged effective membership. Shared campaign row lock, actor/campaign/owner directory grant, revision and expiry guard, base campaign/set revision check, atomic transaction. Order contract admits each explicit batch in the same authorized seller/market population. Added base members restore FALSE overrides; new additions are TRUE overrides; removal reverses that; clear deletes staged additions and inserts only missing base removals with set-based SQL, never copies all IDs to application or browser. Committed membership changes only at Confirm. Restricted clear validates every effective member through bounded 200-ID keyset/admission batches before any mutation; mismatch rejects entire clear, not a partial cross-market clear. Tenant-wide authorized admin can clear obsolete IDs as well. The scope check is based on current Order history per batch, not one cross-module distributed snapshot. Public actor/grant resolution and session scope retention/confirm authorization must be completed at S06; no new public route.

Added shared effective membership keyset SQL helper, receipt with actual added/removed and count/revision, and source tests for 200/201 combined limit, duplicate/overlap/empty rejection, domain count, stale revision and clear retaining base. Explicit delta and clear reject stale revisions; durable operation-ID replay for these new commands remains S06 (all-matching receipt unchanged). No new migration. Build, tests, relational execution and performance NOT_RUN. Next S05 candidate page, selected-page full search/count before paging, probe, bounded expiration cleanup and verification matrix. No new branch/host/port/DB or frontend change; S05 SOURCE_PARTIAL.


### S05 — bounded candidate and selected reads, visible-page probe (2026-12-06)

Base f346826414c4f00c803e24a02f246d6b1a8731bf. Added internal CQRS candidate page, selected page and probe with expected session revision, actor/campaign/owner/grant validation, base revision and expiry checks. Candidate query is Order-owned, 1–20 rows, existing sort/filter language, repeatable-read count and page; selected status comes from Promotion effective base+overlay. Probe admits only 1–20 distinct IDs before returning selected subset. Selected search applies the full Order predicate and authorization over one source snapshot, streams ordered matches into <=200-ID Promotion membership probes in one Promotion repeatable-read transaction, counts the full filtered intersection before returning only the requested <=20 IDs hydrated through Order. No full ID array, cross-module DB join, or post-page filter. Empty late pages retain filtered total. Hydration happens after Order source enumeration; a missing page identity triggers conflict instead of an inaccurate partial response. Display attributes can change after the source snapshot; no distributed snapshot claimed. Selected arbitrary sorting is explicitly rejected for now; stable UserId order only, S06/S07 must expose that limitation or extend the ordered bounded contract. The selected scan cost is proportional to matching directory size, not only selected size; provider query plan/latency at 15k/500k and optimization remain checkpoint B work. All new read DTOs return only authorized filtered totals and visible rows, not unscoped global counts. Existing session snapshots still require scope-binding/authorization in S06. Source tests cover page/probe 20/21, full filtered count and late empty page; Build/test/SQL/runtime NOT_RUN. No schema, port, branch, database or UI change. Next S05 expiration cleanup; S06 durable delta/clear retries, authorization resolution and API contracts.


### S05 — bounded expiration cleanup (2026-12-06)

Base 271a8d49a8997af7a68caf8c7f4e179bf654110d. Implemented internal cleanup for 1–20 expired sessions per call, using campaign-first locking and FOR UPDATE OF c SKIP LOCKED to avoid colliding with active campaign mutations. Under the same transaction, expired editing sessions become terminal, revision advances once, ClosedAt is set, and sparse edit-member rows are deleted. Committed selections, session identity, and durable all-matching operation receipts are retained for retry/audit; no session/receipt deletion policy invented. Begin opportunistically cleans at most one expired session in its already-authorized and locked campaign. Other idle campaigns can use the internal maintenance port; no scheduler/Host worker added yet, and no background work is claimed. Scope remains the current resolved edition/tenant database. Source test of terminal expiry and revision; relational concurrency, cleanup cost at 500k overlay rows, no race with confirm/cancel, and retention policy require verification. No new migration in S05.

S05 SOURCE_IMPLEMENTED for core explicit delta/clear, candidate/selected read/filter/count and probe, plus bounded expiry cleanup. Remaining limitations: selected pages stable UserId order only; full matching directory stream intersection requires measured cost/optimization; restricted grants currently single market and S06 must bind session access and confirm policy so an actor cannot access unrelated stored membership counts or commit out-of-scope edits; exact durable replay for delta/clear, public auth/API and cleanup scheduling/retention integration remain S06. Build/test/migration/provider and runtime NOT_RUN. Checkpoint B remains S04–S06 combined; no green architecture claim. No new branch/port/database/Host/UI changes.


### S01–S05 architecture audit — owner gate before S06 (2026-12-06)

Reviewed dd331e29d427af4cbc6b9ba6531c335af6cc930d against S01 baseline 0af16d4 (23 commits). [Scoped architect review](../opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-S01-S05-AUDIT/ARCHITECT-REVIEW.md): REPAIR_REQUIRED; AQ01/02/03/07 source findings, AQ04/05/06/08 structurally aligned but formal NOT_RUN. No S06 started. Correct immutable session grant/confirm and tree attachment, selected-read scalability, preview locale/adapter, delta/clear replay, maintenance/verification gaps; see audit for exact evidence and scope. No source, migration, test or guard changes in this audit commit. Latest candidate tests/build not run; do not claim architecture acceptance.


### S01–S05 repair: immutable session directory scope

Base 60b84ddadab64d71d69481b2c9850cee37a3af6a. All begin/get/confirm/cancel and existing all-matching/delta/read/probe paths require the trusted grant; actor/campaign/caller role/seller/market fingerprint is persisted on new sessions. Legacy NULL sessions fail closed and are not retroactively granted scope; cleanup remains allowed. Restricted begin validates the inherited base before returning counts; confirm validates effective members and removed base members in bounded batches, under campaign lock. Fresh server grant resolution and revocation authority remain S06; no public endpoint. Additive migration 20261206043000_CampaignCustomerSessionScope, frozen model and test authored; not run/applied. No cross-module DB join. Tree attachment and performance repairs remain open. No S06 started.


### S01–S05 repair: selected-first bounded search

Base efe6bffbe4ea01087d8822fb2ce959f67fd1718c. Replaced full-directory scan with effective membership keyset batches (<=200) through a new Order Contracts read. Order restricts Checkout population to supplied selected IDs before grouping, search, and advanced predicates; one Order repeatable-read transaction across batches, Promotion separate repeatable-read snapshot. Full filtered count before page, only <=20 hydrated rows. A 20-member set no longer scans 500k directory identities at application level; work scales with selected membership, though SQL plan/index use still needs provider proof. Large selection still requires up to 2500 batch queries per module at 500k; no measured latency claim. Stable UserId order only. Source-only, build/test/SQL NOT_RUN. No new schema or infrastructure. S06 not started.


### S01–S05 repair: customer preview presentation resources

Base 2d1fc266ffd9bd01413114ca26b8abfa76a6d618. Moved customer-target static and interpolated labels into central culture-keyed resources with English fallback, central registry metadata for number/date/direction, and existing Order grid page transport validation into admin-customers feature adapter. Preview-only fixture selection stays explicitly preview-only; no durable adapter or S06 endpoint fabricated. Shared condition-field label pairs and fixture membership/group values still legacy preview shape; connected feature must replace those with registry/real references. No approved layout change intended. Frontend tests/typecheck/guard/visual NOT_RUN. No new port or DB. S06 not started.


### S01–S05 repair: durable delta and clear replay

Base e1101b203a18e79bb9a5109314144edc4240eb3a. Shared session-local operation ledger extended with kind and removed-count; caller operationId mandatory, normalized delta fingerprint order-independent and kind-bound, same key changed payload/kind conflicts. Replay after bound authorization returns historical result, not a mutation. Receipt and overlay share atomic transaction. Migration 20261206045000_CampaignCustomerDeltaReceipts backfills legacy matching receipts only, removes transient defaults, guarded downgrade; frozen model and tests authored, NOT_RUN. Public API transport not started. No new branch/port/DB. Full tree attachment, scheduled retention, provider/scale and exact-candidate acceptance remain open.


### S01–S05 repair: durable campaign customer tree linkage

Base b8d386282a2f87726aba37a8dbf5eb6c9125733c. New bounded campaign-owned draft tree topology (max 256 nodes, depth <=8, separate include/exclude roots, exclusion root any/flat, stable UUIDs) stored as JSONB in one Promotion row, separate from relational large member sets. Internal CQRS save/read under campaign revision/lock; saving rejects orphaning existing selection-set criteria; begin/active reads/mutations/confirm require exact direct criterion/side in persisted tree. Legacy sets untouched; require explicit authoring of exact stable criterion before edits, no invented operator/topology backfill. Membership-level/group nodes are topology placeholders only: real reference values/admission and connected UI remain S06–S08. No new eligibility execution claim. No FK from bulk set to JSON node; transactional application invariant under campaign lock, tests for wrong side/kind and cross-side parent. Additive migration 20261206050000_CampaignCustomerTargetTree, frozen model and metadata inventory authored; build/test/provider NOT_RUN. No public API or S06 started.


### S01–S05 repair: adaptive intersection and row-bounded cleanup

Base 617d0f1563b0b293bd03dbd00ad7767096ddda2a. For small selections selected-first remains mandatory; large selections use an optional Order count hint and two ordered streaming readers when selected >=2,000 and matching hint <=4x selected. Count hint is strategy only; exact filtered count comes from actual snapshot intersection. No foreign schema join or full-ID buffering; one Promotion effective-set stream and one Order match stream in merge path, only 20 visible IDs retained. Thresholds are unmeasured tuning decisions; provider plans/streaming memory/latency require validation. Added synthetic 15k/500k merge/count tests (NOT_RUN). Maintenance now bounds each call to <=20 terminal transitions and <=200 overlay rows physically deleted, including previously expired residue. Begin opportunistic maintenance remains bounded; no scheduler added. No new migration/port/Host/DB. No S06 started.


### S01–S05 repair: registry-driven field labels and direction

Base e12a96d50633b529eb48ed23725ceb6b82f4da06. Customer field and title labels, row noun and group accessible name are now central resource keys. The preview maps existing legacy label slots to the same resolved current-culture text, uses active language identity and culture fallback for sample catalog translations, preserves multilingual fixture search and passes registry direction explicitly to shared AppConditionBuilder. Third-locale resource fallback test added to existing test suite; actual DB active-language runtime remains NOT_RUN. Shared builder's old fallback remains for other callers to preserve source compatibility. This does not connect fake sample values or durable adapter; those are S07/S08. No layout/CSS change intended; verify visual regression. No S06 started.


### S01–S05 repair: independent committed reference reread

Base 9ac437e270c0cf6df595af137f50ac56bdc0400a. Added internal CQRS inspect of one committed direct criterion, returning only stable selection reference/count/set and campaign revisions; absence has zero set revision. Requires persisted tree, fresh trusted grant and campaign owner; restricted scope proves all stored members are admitted in bounded batches before disclosing count. SaveTree may remove only independently verified empty orphan sets under the campaign lock, with revision invalidating stale active sessions; populated criteria require clear/confirm first. No migration, API or UI connection in this follow-up. Build/test/provider NOT_RUN. S06 not started.


### S01–S05 repair checkpoint — before S06

Source candidate 6002d7ac1732eaadc94a4d9fb4f73765323b65ff; 9 repair commits after 60b84dd. [Independent audit and repair follow-up](../opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-S01-S05-AUDIT/ARCHITECT-REVIEW.md). Main source repairs recorded; formal verification NOT_RUN and remaining limitations explicit. No S06 started. Existing branch only. Next: exact candidate validation and architecture review; do not claim acceptance before evidence.


### S01–S05 second validation and provider harness — 2026-12-06

Worker evidence f627e25bf01d09a32fcd1368df326f700fc16754: raw Grid 101/101, customer-targeting 29/29, Promotion 120/120, Promotion guards 3/3, Host focused 24/25 (unrelated media-DAM assertion), typecheck clean and prior Next build success. Reported four migrations current in both DEV databases. Architect compared 189 changed paths against pre-S01; reported 23 flat paths, nine admin-api exports and 13 size identities are outside changed source scope, not global PASS. Architect created opt-in real Promotion PostgreSQL harness a27a59239d6b17a562594d95ed75fcf7469c19d2 / 827d88b92825fe322a24a94db429c71e194c7698 to replace missing executable relational tests. Four tests, controlled Order seam; not compiled or run yet. [Exact review and targeted command](../opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-S01-S05-AUDIT/ARCHITECT-REVIEW.md) at e0afaec210cb409ae384d666b01464f9b7d112a9. No repeat frontend build/migrations; no new infrastructure. Status BLOCKED_EVIDENCE, not accepted; real Order/provider plans, auth/connected locale and remaining proof explicitly open. S06 not started. 


### S06 — owner-authorized development start (2026-12-06)
Owner approved the explicit development-only transition from S01–S05 in da9e1d5dc8929e7218c41b0bb4601534c27504e4; see [deferred ledger and independent disposition](../opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-S01-S05-AUDIT/ARCHITECT-REVIEW.md). No predecessor ACCEPT, no altered matrix/gate, no automatic S07/S08 or release. Promotion provider 10/10 and actual Order small-scope 8/8 accepted only for those executed checks. Real Order 15k/500k, combined scale, registry third active language, baseline guard debts, NU1900 and machine gate remain tracked. 

S06 source slice (base 75df4ba2eeca238b90694faa17f07612c92765b2): 14 platform-admin customer authoring routes under /v1/admin/promotion-campaigns/{campaignId}/customer-targeting, in Promotion.Endpoints/Authoring/CampaignCustomerEndpoints.cs. GET/PUT tree, GET committed/{side}/{criterionId}, POST edit-sessions, POST matching/preview, and session GET, candidates/query, selected/query, probe, delta, select-all, clear, confirm, cancel. Bodies carry revisions, operation/request IDs, filter fingerprint and bounded query/IDs only; no wire actor/grant/market or seller scope. All dispatch existing typed MediatR requests via ISender and ApiResponseFactory. CampaignCustomerAccess resolves fresh IPromotionAdminAuthorizer then neutral IAdminPanelAccess per request; inspected actual Order AdminCustomersEndpoints and HostOrderAdminAuthorizer.RequireAdminAsync which delegates to the same admin panel authority. This matches existing admin route privilege, not a newly invented distinct permission. The underlying Host admin panel access checks tenant#view and existing Promotion write guard OpenPromotionUseCaseGuard is open; explicitly audit write/capability policy before production acceptance, do not claim fine-grained role write separation. Platform-only grant has null seller/market; store and preview independently reject seller-owned campaign using owner policy; no seller routes or market authorization inferred. No shared/Host auth changes. New API route choice is architect-authored, not a previously existing contract. Endpoint map and scoped resolver wired through PromotionEndpointModule. Test-only InternalsVisibleTo plus CampaignCustomerAccessTests for refreshed actor, denial/unavailable and empty identity; these are seam tests, not actual HTTP or real revocation proof. Commits bd4bf6624f7e8d28b0e650242a831a0cbddfe3c3, 7850b75710dfa308cba48744e02dd4962d4e10ac, 86c1de077f80c96023d6a657bde22ee5b2f9a9de, 460bb5dd93584b083fab1cf3a056662d6c7f29c0, 13ac814f56d7b03e8c601de03469872c03183946.

Found remaining committed-set read admission keyset amplification; replaced it with existing adaptive ordered stream (b341d9913205b5091a0f1327eb48068d4230c9dd). Extended existing scale harness with restricted committed inspection single Order stream/zero explicit batches and denied final identity (391eaba7b66396f580e4f77feee0b64c7f8962b3). This changes product scope, so only affected tests require fresh evidence; prior unaffected measurements remain valid for prior candidate, not automatic current-candidate PASS. No schema/migration/new infrastructure or frontend change.

S06 is SOURCE_PARTIAL, not complete. Build/tests/authenticated HTTP NOT_RUN; local bridge list_projects failed internally. Next architect work: inspect actual seller/market authorization authority and promotion mutation capability catalog, campaign draft public contract and real membership-level/customer-group values; fail closed where authority missing. Complete transport validation and real MediatR DI/public endpoint integration tests (auth denial/revocation/outage, wrong owner, wrong actor/tenant, stale revisions, same/different replay, 20/200 bounds, confirmation/cancel and independent reread), validate typed errors via central resource catalog and no mass ID exposure; ensure existing API composition actual Host binding, no premature worker dispatch or S07. No extra repair loop. Source-only checkpoint, all eight AQ not accepted.


### S06 — scoped customer targeting HTTP source delivery (2026-12-06)
Candidate 51bf12d829ed5ad720b161bece085a914b9e96bb, continuing 46557eeebddb00d0ed906c8cda1d727c1df03b0f. Independently inspected AccessControl.Application/Permissions/PermissionCatalog.cs: promotion.view/manage are delegable global-only; order.view supports global/category. Existing Shipping admin and seller settings authority show canonical panel, permission service, effective access and resolved edition/tenant patterns. StoreContext.Contracts/Current/StoreCommerceContext.cs exposes the control-plane effective Market and AllowedMarkets (null = legacy effective market). Its scoped accessor is registered by StoreContextModule. No invented permission, market header authority, new service or cross-module implementation reference. 

Production source: shared 14 operations on three route groups (42 route mappings), server metadata differentiates platform admin, admin editing a seller-owned campaign, and authenticated seller. Base routes /v1/admin/promotion-campaigns/{campaignId}/customer-targeting, /v1/admin/promotion-campaigns/{campaignId}/seller/{sellerPartyId}/customer-targeting and /v1/seller/promotion-campaigns/{campaignId}/customer-targeting. Admin seller ID is a resource selector, never a grant; owning CQRS store/preview checks actual campaign owner equals population seller. Seller identity comes exclusively from ISellerPanelAccess; seller paths unavailable in SingleStore. Require current coherent edition/tenant, whole-owner effective promotion.view and order.view for reads plus promotion.manage for mutation, non-ceiling-denied grant; admin additionally uses canonical IAuthorizationService per capability (deny/unavailable fail closed). Seller uses canonical owner-scoped effective grant/ceiling policy. Resolve seller-owned population to the trusted current market and check AllowedMarkets when present; no client-selected grant. Platform-wide admin grant intentionally has no seller/market filter, based on explicit whole-platform order.view; no default-market inference. Existing session fingerprint binds actor, caller role/seller and market; a changed authorized scope does not resume another scope's session. Auth checked per request, not distributed atomic revocation during in-flight transactions. Route bodies never contain actor/grant. No shared Host changes; Contracts-only StoreContext reference added in Promotion.Endpoints. No activation API or checkout eligibility change.

Added fourteen FluentValidation request validators in existing Application/Validation and one stable shape key with neutral and Persian resources in Promotion.Contracts; central fallback retained, no new language authority. Scope, revision, primitive shape, page/probe <=20 and explicit delta <=200 are checked; owning domain/store still enforce uniqueness, scope, idempotency, membership and atomic persistence. Tests in CampaignCustomerAccessTests.cs and .Http.cs cover platform view vs manage, owner-specific grant, trusted market, wrong edition, denied/ceiling/category grants, fresh authorization and outage. In-process route delegate test uses real route mapping, registered MediatR handlers/validation pipeline and ApiResponseFactory/error service, with controlled platform and persistence seams, verifies 42 routes/14 per owner and exact validator registration, grant mapping, 403/400/409/503 and success dispatch. Central resource fallback test is not active third locale runtime. Test-only fake persistence is not real HTTP/SQL or identity proof. Existing prior provider harness remains applicable to persisted direct selection; committed inspect changed at b341d991 so affected scale test must rerun. New source was not compiled/executed by architect, local bridge list_projects failed internally again. 

Disposition: S06 direct-customer API source implemented; runtime validation NOT_RUN. Scope limits: existing CommercialCampaign identity must already exist (new campaign CRUD is not added in this customer API); membership_level/customer_group are still topology-only until real owning reference values are integrated in S07/S08, no fake catalog or executable eligibility asserted. Real authenticated Host permission/revocation and persisted read/write/replay must be verified on both editions; if DEV actors lack actual grants do not bootstrap arbitrary permissions. No new migration, database, port, frontend build or branch. No repeat of unchanged predecessor tests; one consolidated S06 validation after source handoff. Preserve existing owner-authorized deferred ledger for final integrated scale, active locale, connected UI and machine acceptance; no S07 auto-start. Existing baseline debts remain unwaived. Source commit is not ACCEPT.


### S06 — architect disposition of live HTTP evidence (2026-12-07)

Product candidate def06712311f76ed9ed8cc09905a131a3d5cc3a9; evidence tip 02d7d87d754c5060ab7594dd99580dafd4941225. Backend build/restart on existing :5088 and actual Kestrel 401/403/404 in both editions reported; SingleStore 201/400 authoring-draft operations are not customer-targeting success/validation evidence. Six access tests pass. Actual authenticated persisted customer-targeting lifecycle remains NOT_RUN. Status BLOCKED_EVIDENCE, not a demonstrated product-source defect.

Root cause: authoring-draft identity is not CommercialCampaign identity. Existing CampaignCustomerProviderTests.Fixture.CreateAsync uses CommercialCampaign.CreateDraft and explicit confirmed DEV database preflight, with unique campaign ID and campaign-scoped cleanup. Do not change production identity semantics, add a public fixture endpoint, bypass permissions, or use an authoring-draft ID as a substitute. Architect narrows the earlier no-seed constraint: a single uniquely identified temporary test-owned CommercialCampaign per necessary DEV owner scope is permitted solely as a disposable test fixture (not general seed data, not customer/user creation). Prefer existing supported domain/application creation and cleanup; if unavailable use test-only Promotion-owned fixture setup patterned on the existing provider fixture, only after confirming actual existing DEV database/edition and authorized existing actor/owner/market. Adapt scope to platform vs seller, never use the synthetic actor/seller IDs from provider tests as live identities. No persistent test data, new permissions, cross-module writes, schema changes or unrelated deletes. Record fixture IDs, cleanup in finally and verify absence of all fixture-owned rows with an independent read; if safe cleanup/preflight cannot be established, stop without writing. Do not add test switches or fake authorization to production Host. 
Only missing live customer-targeting evidence is outstanding: authenticated 200, malformed customer-targeting body/limits, persisted save/read, begin/select/delta/confirm and cancel, independent reread, replay/idempotency and stale 409 on fixture; both editions and applicable authorized owner scopes. The 503 authorization decision occurs before CQRS campaign lookup: lack of CommercialCampaign is not its blocker. Use only an existing approved isolated DEV outage mechanism; do not disable shared services or grant permissions merely to manufacture an HTTP status. Record actual revocation/outage HTTP evidence or precisely report inaccessible safe prerequisites; route-level simulated decisions are not live HTTP. Keep previous successful results without rerun.
Important correction: b341d9913205b5091a0f1327eb48068d4230c9dd changed committed selection read admission, and 391eaba7b66396f580e4f77feee0b64c7f8962b3 extended the provider assertions. Rerun only the affected 15k and 500k provider cases on both explicitly confirmed existing DEV databases, including stream/batch counters and denied final identity where applicable. Prior unchanged results do not establish PASS for changed assertions; do not seed real Order customers to simulate 15k/500k live populations. Keep the previously deferred real integrated-scale obligation and distinguish synthetic directory/store evidence from actual HTTP/Order evidence.

No product change authorized merely for lack of test fixture. Existing branch, worktree, ports :5088/:3000, DBs and baseline architecture guards unchanged. No frontend build, migration, general seeding, new infrastructure, repeat of already proven tests, or automatic S07 start. This is an architect recovery decision, not executed evidence or acceptance. S06 remains BLOCKED_EVIDENCE pending independently reviewed mandatory runtime evidence and affected provider results.


### S06 — architect review of partial runtime acceptance (2026-12-07)

Evidence tip b3c92c4da152e3019f9b98ff62ab34c2b7a2030f; product source remains def06712311f76ed9ed8cc09905a131a3d5cc3a9. Independently read both committed-inspect TRX files (2/2 each, four passed, zero failed/skipped), the live fixture logs and report. Accept the affected PostgreSQL tests as executed PASS (synthetic directory plus actual PostgreSQL, not actual 500k Order population or live HTTP). Reported stage/page/confirm/count timings are not committed-inspect timings. The 15k test source includes the denied-final-identity committed-inspect assertion. Accept authenticated platform tree GET 200 and observed negative HTTP statuses in both editions; the seller 403 on admin route is not a positive authorized seller-route test, and authoring-draft 400 is not customer-targeting 400. Cleanup count is reported, not independently executed by architect. Do not repeat passed build, scale, or access tests on unchanged product source.

The remaining lifecycle is explicitly within the previously authorized disposable CommercialCampaign fixture: all targeting tree/session/member writes must be exercised via existing public HTTP routes, not inserted directly in SQL. No additional pre-existing targeting data is required. Use a fresh authorized disposable campaign and actual authorized existing Order customer(s) (discover through candidates/query or existing supported read, no synthetic live IDs). Repeat only missing scenarios on each edition and applicable owner scope with real authorized actors; report missing real grants/population rather than fabricate success. Existing source reference: CampaignCustomerProviderTests.Tree_delta_replay_scope_confirm_cancel_and_independent_reread and CampaignCustomerEndpoints.cs, CampaignCustomerTargetTree.cs.

Concrete lifecycle wire sequence, relative to applicable customer-targeting route prefix:
1. On new fixture with campaignRevision=1, PUT /tree with expectedCampaignRevision=1 and definition {mode:"selected",nodes:[{id:I,parentId:null,side:"include",sortOrder:0,kind:"group",operator:"all"},{id:E,parentId:null,side:"exclude",sortOrder:0,kind:"group",operator:"any"},{id:C,parentId:I,side:"include",sortOrder:0,kind:"direct_customer",operator:"in"}]}; I,E,C are distinct generated GUIDs. First send malformed definition or revision to demonstrate customer API 400, then valid PUT yields campaignRevision=2; independently GET tree and verify exact definition.
2. POST /edit-sessions {requestId:S,side:"include",criterionId:C,expectedCampaignRevision:2,expectedSetRevision:0}. Assert revision=1, replay identical body and same session receipt; use returned sessionId for subsequent requests. POST /edit-sessions/{sessionId}/candidates/query with expectedRevision and actual GridQueryRequest (page=1,pageSize=20, valid filters/sort); reject pageSize=21 with 400. Select only actual authorized customer GUID(s) returned. No customer creation.
3. POST /edit-sessions/{sessionId}/delta {operationId:O,expectedRevision:1,add:[authorized IDs],remove:[]}; first exercise over-limit 201-ID transport rejection with 400 (generated placeholders only in rejected request, never persist). Valid delta yields revision=2 and exact member count. Replay same request/operationId: identical receipt and no extra members. New operationId with stale revision=1 must yield 409; same key/different payload must be rejected. POST selected/query with expectedRevision=2 and pageSize=20; check rows/count, bounded payload; exercise probe. If fewer than 20 authorized customers exist, document actual positive row count plus oversize rejection, not an invented 20-row proof.
4. GET /committed/include/{C} before confirmation: committed memberCount=0. POST /edit-sessions/{sessionId}/confirm {expectedRevision:2}; verify confirmed state and independent GET committed receipt, exact member count, campaignRevision=3 and setRevision=2 for the one-delta scenario. Independently read persisted rows scoped to fixture. POST /edit-sessions with a new requestId, expectedCampaignRevision=3, expectedSetRevision=2; confirm reopened count and revision=1. POST /clear {operationId:new GUID,expectedRevision:1}; verify staged count 0, original committed count unchanged; POST /cancel {expectedRevision:2}; independent reread proves committed membership unchanged. Also exercise explicit remove and select-all using actual matching preview fingerprint and count (separate session or use returned current revisions; do not hard-code revisions after extra mutations). For zero authorized customers report the positive nonempty lifecycle prerequisite absent rather than simulate membership.
5. Record sanitized request/response/status, exact returned revisions, replay receipts, independent SQL counts and fixture-scoped finally cleanup proof in both editions. No raw credentials. Reuse verified runtime where possible; switch existing edition as required, restore SingleStore and existing ports. Do not build unchanged frontend, migrate, general-seed, add permissions or use fake authorization.
6. Actual revoked-access and 503 are separate authorization prerequisites; use existing approved isolated mechanism only, never disrupt shared authorization or weaken production. Route-level simulated 503 remains PASS, live 503 remains NOT_RUN until safe proof exists or owner explicitly accepts a documented gate change. Do not count missing CommercialCampaign as reason for 503; do not silently waive.

Architect disposition: BLOCKED_EVIDENCE. No product defect demonstrated and no product code change justified by this report. Mandatory live lifecycle/409/limits/idempotency and applicable authorization evidence remain open; S07 not started. This runbook is source-derived and not an executed HTTP test. Preserve integrated real Order scale obligations, prior architecture baseline and final machine/locale gates.


### S06 — architect review of HTTP lifecycle completion (2026-12-07)

Evidence tip 432ce0e40e9e66e9aa9a468a00c4cef07a9c4975; unchanged product source candidate def06712311f76ed9ed8cc09905a131a3d5cc3a9. Independently compared evidence commit and parsed both s06-lifecycle-tooba_alpha.json and s06-lifecycle-tooba_marketplace.json: 29/29 recorded checks true in each, 58/58 total. Actual platform-admin HTTP receipts show invalid shape/page/delta 400, valid tree/save/reopen, begin/replay, selected/probe, stale 409, confirm and independent GET committed receipt, remove/add-back, matching preview/select-all, clear/cancel, identical persisted count after cancel (alpha 2, marketplace 1; both campaignRevision=3/setRevision=2). Select-all actual matching population 8/1; cleanup reports 0 campaign/tree/set/session in each database. Accept these recorded lifecycle results, prior 6/6 access tests and affected provider 4/4 results; architect did not independently rerun live services. HTTP receipt/re-read is not an independent SQL membership assertion; cleanup counts are recorded, not independently executed by architect. No live positive 200-ID payload or 20-row population is claimed (DEV populations 8/1); existing provider bounds/scale evidence remains distinct. Same-key identical replay and stale new-operation conflict are recorded; do not claim live same-key/different-payload rejection from these JSON logs. Positive seller/admin-seller lifecycle is not demonstrated by admin-route seller 403; route-level scope coverage remains valid. Live real revocation and 503 remain NOT_RUN; existing CampaignCustomerAccessTests.Revocation_outage_and_missing_actor_never_use_cached_authority and production-delegate coverage establish controlled fail-closed decisions, not real dependency outage. Future evidence should redact customer names, contact details and unnecessary identity values.

Architect disposition: S06 functional platform API/CQRS and affected persistence/performance evidence ACCEPTED in the demonstrated scope; no blocking product defect shown. Under the existing mandatory live-security gate, overall status remains BLOCKED_EVIDENCE, not full PASS. Do not issue another identical S06 execution task or alter working product code to manufacture an outage. Recommended owner decision: authorize starting S07 development conditionally, transferring outstanding real authorization revocation/outage 503 and applicable positive seller/admin-seller live coverage, remaining live replay/boundary/independent persistence proofs to S09 integrated acceptance (using safe isolated mechanism and authorized populations, without bypass or shared-service disruption). Existing final real Order scale, eight architecture standards, machine and locale obligations remain unwaived. S10 release remains blocked until mandatory evidence closes or an explicit owner-approved alternative acceptance criterion is recorded. This recommendation is NOT an owner approval or permission to start S07; previous gate remains until owner explicitly approves this change. No code changes or S07 start in this checkpoint.


### S06 — isolated authorization HTTP closure, not deferred (2026-12-07)

The earlier proposal to defer security evidence does not resolve the environmental limitation. Source review: AccessControl.Infrastructure/Authorization/AuthorizationRegistration.cs resolves existing InMemory, SpiceDb, or FailClosedAuthorizationAdapter (Disabled). InMemory has process-local tuples and no external network service to take offline; DualEditionDevTarget requires InMemory for the permanent DEV launcher. The real missing condition is controlled authorization unavailability, not a missing product feature. Never turn off the shared :5088 authorization or add production switches/endpoints.

Architect implemented test-only CampaignCustomerAuthorizationHttpTests.cs in the existing Tooba.Host.Tests project, using its existing WebApplicationFactory<Program>/TestServer infrastructure. The full real Host routing, middleware, real effective-access reader, CQRS and error presentation run in a private service provider, with real InMemoryAuthorizationAdapter and FailClosedAuthorizationAdapter. One test per edition: an existing authorized DEV actor and random nonexistent campaign must first yield typed promotion.missing 404 (authorization passed), actual deletion of its promotion.view tuple in the private adapter must yield typed admin.authorization.denied 403 on the same request, restoration must yield 404, test-only switch delegates only that capability check to the existing real fail-closed adapter and must yield typed admin.authorization.unavailable 503, recovery must yield 404. No changes to durable permissions, no new users, campaign or business data, no production flag, no replacement of real effective-access reader or Host panel gate. The test private connection must be local, exact approved database/port/system identity and read-only verified; background workers are not started; the permanent DEV Host remains untouched. No new listening port/DB/worktree/branch. The actual externally hosted SpiceDB outage is not applicable to InMemory DEV; this is full Host HTTP via TestServer with controlled dependency unavailability, not an actual Kestrel socket outage or proof of a real external SpiceDB failure. Do not relabel it as such. Proposed S06 closure criterion: accept this full-pipeline isolated test for the two remaining fault cases once both pass and the owner accepts the equivalent safe method; keep production SpiceDB resilience verification where that deployment actually exists. Positive seller/admin-seller coverage remains separate and must use genuinely authorized Marketplace actors/scopes; SingleStore seller routes are intentionally unavailable.

Single execution pass: git pull --ff-only; in a dedicated test process set TOOBA_S06_AUTH_OPT_IN=CONFIRMED_DEV, TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP=1, ensure TOOBA_DUAL_EDITION_SWITCH is not 1, supply TOOBA_S06_AUTH_ALPHA_CONNECTION / TOOBA_S06_AUTH_MARKETPLACE_CONNECTION from verified existing DEV configuration (never print/commit), TOOBA_S06_AUTH_ALPHA_ACTOR / TOOBA_S06_AUTH_MARKETPLACE_ACTOR from the existing authorized admin identities, TOOBA_S06_AUTH_PG_PORT and TOOBA_S06_AUTH_PG_SYSTEM_ID from the verified local database target. Run dotnet test src/backend/Host/Tooba.Host.Tests/Tooba.Host.Tests.csproj --filter FullyQualifiedName~CampaignCustomerAuthorizationHttpTests --logger trx. Build test project as needed, no permanent Host restart, no frontend build/migration/seed. Require 2/2 passed, 0 skipped. Record actual HTTP statuses and canonical codes (test output or sanitized assertion evidence), test command/TRX, unchanged durable authority and existing :5088/:3000 identity. If missing real actor/grants, report exact prerequisite, do not add grants to force PASS. If a mechanical compilation/test-only configuration issue is found, correct it once in the existing test file; do not alter product code, guards, or existing acceptance tests. Complete the remaining positive Marketplace seller/admin-seller evidence in the same execution pass if actual authorized actors are available, using existing disposable fixture protocol and only unproven checks. No repeated successful S06 tests. No S07 automatic start.

Source committed, not built or executed by architect (local runtime unavailable). S06 remains BLOCKED_EVIDENCE until this test and remaining applicable coverage are reviewed; no claim of runtime PASS from source-only delivery.


### S06 — authorization accepted; correct seller evidence preflight (2026-12-07)

Evidence tip 8219af25fcd1d5fe6b0489ac8b927d249dd32048. Independently inspected s06-auth-http-final.trx: both CampaignCustomerAuthorizationHttpTests theory cases passed, 2/2, 0 failed/skipped. Accept full Host TestServer authorization revocation and controlled fail-closed 503 in both editions (not physical external SpiceDB outage; InMemory DEV has no such external dependency). Retain production external-engine resilience obligations where applicable. Do not repeat this test or the prior accepted 58/58 platform lifecycle, access tests, or provider scale tests on unchanged source.

Seller report correction: SellerPanelAccess.RequireAuthorizedAsync calls ResolveActorUserId, RequireSellerPartyId, then AuthorizeActorForSellerAsync. RequireSellerPartyId throws seller.identity.missing when X-Tooba-Seller-Party-Id is absent, malformed or Guid.Empty. Thus observed 400 proves request context invalid, NOT that there is no seller identity, membership or grant. A valid DEV request requires two separate headers: X-Tooba-Dev-Actor-User-Id=<actual ActorUserId> (or existing authenticated Bearer session), X-Tooba-Seller-Party-Id=<actual SellerPartyId>. They are distinct identifiers; the seller header is not authority. Actual membership check is party#view, followed by CampaignCustomerAccess whole-owner effective permissions promotion.view/order.view (read) and promotion.manage (mutate), no denied ceiling. Do not alter security code.

Existing GET /v1/seller/dev-contexts (AccessControl-owned, Development only) returns actors with actorUserId and sellerPartyId. Read this first and verify the pair using actual seller endpoint and effective grants; do not guess a party GUID or assume the legacy published pair has all permissions. Inspect existing durable seller-owner assignments/read-only effective permissions and existing checkout populations for candidate pairs as needed; use existing owner-scoped authorities and the trusted control-plane market, not client market headers. Existing MarketplaceSellerDevBootstrap and optional commissioning are NOT authorization to re-run bootstrap or grant missing permissions. Do not create identities or alter persistent grants.

The earlier order-customer-provider-marketplace.trx records a real seller+market scoped population of 1, while the latest Admin-Seller fixture used a different or as-yet-unverified scope with 0. This establishes that a nonempty restricted population existed at the prior checkpoint, not that any particular current actor has access. Recover exact previous provider seller/market from local sanitized invocation records or discover current nonempty seller/market groups using read-only Order-owned provider semantics (AdminCustomerSelectionPopulation.Restrict: checkout.Market and SellerOrders.Any(s.SellerPartyId == seller); distinct PlacedByUserId). Intersect with existing authorized actor/seller pairs and actual current control-plane market. Do not assert all Marketplace sellers have no customers from a single zero-result scope.

Single remaining verification pass, Marketplace only: (1) record sanitized existing pair/market/count/grant preflight; distinguish malformed header 400, actual 403, authorized absent-campaign typed 404 and positive fixture GET 200. (2) If an existing authorized pair has a nonempty population, create disposable CommercialCampaign for that exact SellerPartyId, use the correct headers and existing HTTP tree/session/candidates/delta/confirm/reread/cancel contract; verify real candidate IDs are within seller+market population, exact membership and no cross-owner access (use a separate disposable foreign-owner fixture or valid existing other-owner context, not missing headers); Admin-Seller can read same committed set under its own authority, with independent session where needed. Clean up only fixture-owned rows and verify. (3) If authorized pairs exist but population zero, verify legitimate empty page/preview and zero-member select-all/confirm/cancel where contract allows, plus cross-owner denial; record nonempty positive membership NOT_RUN. If no pair has required grants, record actual missing grant/party membership from valid-header 403 or verified read-only grant inspection, not 400. Do not force success by manufacturing persistent permissions/customer data. Any additional fixture/data commissioning would need explicit owner authorization and module-owned safe creation/cleanup design; do not move this unresolved prerequisite to S09 without a decision. No repeats of passed evidence, no new infrastructure, no changes to product code, no S07 auto-start.

Disposition: isolated security gate accepted in demonstrated scope. Admin-Seller tree/save/begin/empty candidates and fixture cleanup recorded; direct seller authorization and positive seller selection remain unproven, no product defect established. Overall S06 remains BLOCKED_EVIDENCE pending correct preflight and outstanding seller coverage. No source fix needed for malformed request. Architect has not executed DEV preflight.


### S06 — seller preflight accepted; deterministic test-fixture decision (2026-12-07)

Evidence commit 24347b347ef8f948af0d47cf8e91b4bf2060315f reviewed, including s06-seller-final.json/.txt and S06-AUTHORIZATION-CLOSURE-EVIDENCE.md. Correct headers and actual pairs established; seller-owned fixture GET returned 403 seller.authorization.denied; absent campaign typed 404 does not establish permission to read an existing campaign. Reported durable effective grant absence and zero population apply to checked pairs only; raw JSON proves the HTTP denial and records cleanup 0/0/0/0, not a complete database-wide grant/population audit. No product defect proven. Accept prior platform and isolated authorization evidence without reruns. S06 remains BLOCKED_EVIDENCE for direct positive seller lifecycle and cross-owner isolation.

Architect decision: do not repeat live discovery or weaken product security. Design deterministic Marketplace integration coverage in the existing test project, using the actual Host routes, middleware, CQRS, effective owner authorization and actual Order/PostgreSQL population provider. Use two distinct test seller scopes and a trusted market, known disjoint customer memberships (and a different-market exclusion where feasible), with test-only owner-scoped grants established via the real AccessControl contract; no stubbed authorization result or mocked candidate provider. Reuse isolated Host/worker suppression from CampaignCustomerAuthorizationHttpTests where suitable; its read-only connection must not be repurposed silently for writes. Prefer an already available isolated test environment with deterministic module-owned fixture setup/teardown. Do not introduce any database, port, branch or permanent grant. If no already-authorized isolated writable fixture environment exists, stop before any shared DEV customer/order/authority writes; provide precise fixture scope and cleanup plan for explicit owner approval. Existing permission/customer population constraints are not permission to commission shared DEV. Never run general bootstrap or seed. Temporary data in an authorized shared DEV environment would additionally require unique fixture ownership, verified database identity, no access by existing user accounts, safe side-effect suppression and module-owned teardown with independently verified cleanup.

Acceptance in the deterministic integration scope: authorized seller GET 200 on existing owner campaign, real candidates exactly expected, tree/session/delta/confirm/reread/cancel and exact persisted membership, valid second seller forbidden from accessing first seller campaign/session, no other seller or market customers, Admin-Seller independent read, and negative missing-grant case. Capture test command/TRX, actual HTTP codes, exact set assertions and cleanup. No repeat of previously accepted gates. Test source changes only (and evidence/docs), no production change unless a separately evidenced defect is presented to architect. Distinguish test-fixture integration coverage from live DEV seller commissioning and external production authority resilience. No claim of live positive seller coverage from isolated fixture. Architect must review actual evidence and explicitly decide scope acceptance before S07. No build/test executed by architect in this entry.


### S06 — owner-approved deterministic seller fixture source handoff (2026-12-07)

Owner authorized temporary fixture setup/cleanup in existing DEV after the 409767fea0ce3286402065d03084dc04528289df environment blocker. Previous read-only preflight is accepted and will not be repeated. Architect implemented test-only CampaignCustomerSellerFixtureHttpTests.cs in existing Host.Tests (source commits 7cd68d7aec8be4ddff9694e31d47f191c1e9414f and 7f29acabb65dc3541fea97b40dc6c681bd8ffebe). Actual PermissionCatalog confirms promotion.view, promotion.manage and order.view delegable. The fixture constructs two unique synthetic actor/seller scopes and three unique checkout customer IDs (A/M1, B/M1, A/M2), not actual registered login accounts or Party master records. The existing Development actor-header seam only requires a valid GUID and actual party#view relationship; the test writes member tuples into a private real InMemoryAuthorizationAdapter and persists actual owner-scoped roles/permissions/assignments/ceilings in the AccessControl-owned PostgreSQL context. The unchanged real effective-access directory applies catalog and ceiling; no mocked authorization outcomes. Actual Order domain CheckoutGroup/SellerOrder/OrderLine are stored via owning PostgreSQL context; terminal cancelled seller orders and cleared domain events, no payment/fulfilment/outbox workflow. Actual CommercialCampaign drafts via Promotion context. TestServer invokes production routes, DI/CQRS, real Order population, persisted selection and typed errors. Existing admin authority must pass a typed 404 before any fixture writes. Direct seller positive, valid foreign owner/session 404, header spoof/missing grants 403, wrong customer/market 404, exact candidates, delta, select-all, confirm, independently reread persisted identity sets, Admin-Seller independent selected-page read, cancel without changing committed membership, and cleanup are asserted. No existing account/grant, production source, migration, broad seed, database, branch, port, running Host or frontend is changed.

The test writes ONLY to verified local tooba_marketplace under explicit opt-in and confirmed SingleStore-only runtime (no other running Marketplace workers/Host). It checks PostgreSQL system ID/port, transaction mode, unique IDs and existing-row absence, writes an exclusive local recovery journal BEFORE any fixture inserts, and cleans via finally with independent module cleanup attempts and fresh-context absence assertions. A cleanup failure retains the journal; do not rerun or destroy the journal until exact fixture-owned recovery is verified. The private authorization tuples disappear with disposal. No external credentials, existing real customer IDs, contact data, or journal contents should be committed. This is full Host integration with deterministic synthetic identities and real shared PostgreSQL rows, NOT live registered seller login or actual production SpiceDB proof. Architect has no verified local execution connection (local bridge list_projects failed internally); source is committed but not compiled/run by architect. No claim of PASS.

Single OpenCode execution: existing worktree/branch only; git pull --ff-only, verify running SingleStore Host :5088 and Next :3000 unchanged and no Marketplace process/worker is using the shared Marketplace data; confirm exact local Marketplace DB and trusted control-plane market before opting in. Use a dedicated test process; set TOOBA_S06_SELLER_OPT_IN=CONFIRMED_SHARED_DEV_FIXTURE, TOOBA_S06_SELLER_RUNTIME_GUARD=CONFIRMED_SINGLESTORE_ONLY, TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP=1, ensure TOOBA_DUAL_EDITION_SWITCH is not 1, supply existing verified TOOBA_S06_AUTH_MARKETPLACE_CONNECTION, TOOBA_S06_AUTH_MARKETPLACE_ACTOR, TOOBA_S06_AUTH_PG_PORT, TOOBA_S06_AUTH_PG_SYSTEM_ID, TOOBA_S06_SELLER_MARKET (trusted control-plane market, not request header), and TOOBA_S06_SELLER_FIXTURE_JOURNAL (new unique local path outside repo, no pre-existing file). Never print secrets. Run only dotnet test src/backend/Host/Tooba.Host.Tests/Tooba.Host.Tests.csproj --filter FullyQualifiedName~CampaignCustomerSellerFixtureHttpTests --logger trx. If a mechanical compilation or test-only environment defect is encountered, correct once within test source, not production guards; do not repeat prior accepted tests or silently change expected behavior. Require executed 1/1 PASS, 0 skip, actual HTTP codes, exact persisted membership assertions and independent cleanup proof, recovery journal absent after verified cleanup, unchanged existing ports/edition, commit/push evidence. If actual runtime safety preflight or cleanup fails, stop safely with exact reason; no repeat discovery tasks or permission bypass. S06 is SOURCE_READY_NOT_RUN for this missing deterministic scope; overall acceptance remains pending architect review. S07 does not automatically start.


### S06 — architect acceptance and closure (2026-12-07)

**STATUS: ACCEPTED / CLOSED for the agreed S06 development integration scope; READY_FOR_S07.** Evidence tip 584f1a1f056eb1415da1ef236e00737f35e57896, verified identical to branch tip before this documentation update. Independently read S06-SELLER-FIXTURE-FINAL-EVIDENCE.md and s06-seller-fixture.trx. TRX counters total=1 executed=1 passed=1 failed=0 error=0 notExecuted=0; individual test Passed in 6.5956644 s. Actual logged seller A and B own-campaign GETs 200, missing grants and spoofed seller header 403 seller.authorization.denied, foreign owner/campaign/session/customer/market 404 promotion.missing, valid save/begin/candidates/delta/selected/confirm/committed reread/admin independent selected/cancel/clear/matching preview/select-all/confirm all 200. Exact fixture membership and independent persisted sets asserted by the executed test, including cancel preserving committed A set and B confirmation preserving A. Cleanup log confirms fresh-context absence checks; report records independent SQL zero campaigns/roles/role_permissions and removed journal; these are reviewed execution artifacts, not an independently rerun SQL query by architect. Host/Next unchanged per evidence. Compared 98fc5123256751997ede5c3309a113a60c4781a3 to evidence tip: only one test source changed plus evidence files. Independently inspected source change: four private TestServer StoreCommerce settings (Market, AllowedMarkets:0, DefaultCurrency, SalesChannel); no removed lines, production/security source changes or weakened assertions. Initial 503 correctly failed closed; this correction supplies trusted test deployment context.

Accept the owner-approved deterministic synthetic-identity full Host/real PostgreSQL integration as closure of the missing direct seller positive lifecycle and scope isolation gate. Prior accepted 58/58 platform HTTP, 6/6 access, 2/2 isolated authorization, 4/4 affected PostgreSQL provider and Admin-Seller evidence stand; do not rerun on unchanged source. No open S06 corrective task. Not a certification of live registered seller login/commissioning, physical external SpiceDB outage or full production readiness. Carry forward the existing final integrated evidence ledger without waiver: actual Order large-population and combined-scale coverage, active third registry language, machine and baseline architecture debts, applicable deployment authorization resilience/live account commissioning, remaining live transport replay/boundary checks as tracked. S07 next: connect the common AppMultiSelect server-backed session/selection contract using Promotion feature adapters, bounded paging (20) and delta (200), server selection references/counts rather than massive browser ID lists, exact revision/receipt handling, staged confirm/cancel and all-filtered matching preview; preserve existing shared component compatibility and central Language Registry. S08 is full target/excluded customer tab integration; no automatic start of S07/S08 in this documentation-only closure. No new branch, port, database, build or migration; architect did not rerun local tests.


### S07 — scoped AppMultiSelect transport and adapter checkpoint (2026-12-07)

**STATUS: SOURCE_PARTIAL / NOT_RUN; S06 stays closed.** Owner authorized S07. Base fc2f1a640147af5bd067ef7ff4836cc98af95b12; source commits aeaf9838d8431c5febb83a1b321977fa70dc6544 (HTTP transport), 2328fe993fad57d285a2f153658ba20360fa2762 (generic adapter), 66968f102cb6aa8d15355e14f35288ea9dad06f1 (focused source tests). Verified actual CampaignCustomerEndpoints.cs and recorded S06 HTTP payload shapes. Feature-local client supports platform, admin-seller and seller routes with caller-injected authenticated panel transport; no actor/grant/market in body, bounded page/probe 20 and delta 200, canonical grid query mapper, typed HTTP errors, separate sessionId and selectionSetId, committed campaign/set revisions. Adapter implements existing AppGridServerSelectionAdapter and candidate query, retains at most active session, one pending UUID/signature and matching preview; no complete member set. Explicit previewMatching must be called BEFORE user confirmation, and select-all rejects different predicate/revision; selected-page sort limitation is explicit. Four source tests specify route/bounds/500k count, 15k preview/receipt, ambiguous delta replay and 403; not executed. No product backend/security/schema change.

**Next S07 work (do not start S08):** wire the real adapter into the canonical AppGridSelectionDialog server path and an existing-campaign direct-customer AppMultiSelect integration surface; retain prior local/preview consumers and no new selector. Gate candidate mount/read until session begin completes; ensure page/probe generation guards and mutation serialization, clear stale selection and confirmation after predicate/tab/scope changes, freeze preview predicate/count/fingerprint before showing confirmation, block background close/reopen during in-flight writes, await explicit cancel and surface its errors, resolve ambiguous begin/delta/clear/select-all/confirm/cancel without stale revisions or new UUID on same operation (including committed reread). Review selected paging refresh and prevent unsupported sorts in UI rather than silently dropping them. Bind existing authenticated panel transport (including standard credentials/CSRF where applicable), registry-owned localization and canonical error mapping. Validate typecheck, focused adapter tests, existing grid and targeting tests, architecture no new debt, one necessary preview build on :3000 and actual HTTP on :5088 against an authorized existing/disposable campaign; no arbitrary writes to real campaigns, no grant changes. Include test discovery, mount tests for preview before confirmation, close/cancel/error/reopen/selection counts and stale-response isolation. S08 remains full customer target/excluded tree integration, membership-level/group owning reference values and page workflow. S09 deferred evidence ledger remains unchanged. Local bridge list_projects failed internally; no verified local runtime or build/test execution by architect. No new branch, port, database, dependencies or migration. This is a recoverable source checkpoint, NOT a worker handoff for acceptance or completed integration.


### S07 — architect source audit and single execution handoff (2026-12-07)

**STATUS: SOURCE_READY_FOR_EXECUTION / RUNTIME_NOT_RUN; S07 not accepted.** S06 closure base fc2f1a640147af5bd067ef7ff4836cc98af95b12; audited product tip 51057afe8ecf36109f00279b340558a28fb34ae9. Compared base to tip (29 commits ahead, 0 behind, 16 paths including this document); all changes in frontend and documentation, no backend, migrations, dependencies, authority/permission changes or baseline modifications. Read actual S06 routes, validators, lifecycle store and executed wire receipts; corrected cancellation against authoritative same-session state, bounded exact-delta retry, scope identity normalization and review isolation, 64-hex fingerprint and input validation, Node strip-types-compatible error class, and wired the real shared selector mount test plus focused script. The canonical AppMultiSelect remains the only selector; existing local mode and normal design preview remain separate from real S07 review. Feature boundary exposes reusable scoped API/component for S08; server session ID and durable set ID/revisions remain distinct. Registry culture/direction drives resources/formatting; selected sort is disabled because S06 contract disallows it. Direct-customer only; membership/group values, full tree/target/excluded integration, and other S09 deferred evidence are not claimed complete.

**Static size audit:** all 14 changed TS/TSX files satisfy their actual unchanged baseline limits, including AppDataGrid 1086/1086 and AppGridSelectionDialog 800/800. New API/adapter/feature files stay below 800. No new flat admin files or admin-api capability exports and no new shared-to-feature reverse imports identified by source review. Full architecture guard suite/typecheck/build and browser/Host execution NOT_RUN: OpenCode local bridge list_projects failed internally and container git ls-remote failed DNS. Do not infer full architecture, UI, runtime, 15k/500k end-to-end or production acceptance from source/mock tests. Temporary abandoned sessions on external navigation remain subject to S05 expiry; actual cleanup and ambiguous response handling must be verified. No separate worktree, port or database requested.

**Single task: TOOBA-S07-FINAL-INTEGRATION-EXECUTION.** Existing worktree D:\Users\User\source\repos\SarvNewVer-opencode-iso-002, branch opencode/iso-agents-002. Verify clean tracked source, remote ancestry, fast-forward only to this handoff (source tip above), existing Host :5088 and Next :3000 and active edition/DB; no new branch/port/database, no migration, no backend rebuild/retest of closed S06 on unchanged product source, no permission seeding/bypass or dependencies. From src/frontend run node --experimental-strip-types --test features/admin-promotions/api/campaign-customer-selection.test.ts, npm run test:customer-targeting (includes AppMultiSelect mount), npm run test:grid, npm run typecheck and npm run test:architecture once. Preserve evidence and compare any existing architecture violations by identity against the pre-S07 baseline; no baseline edits or masking. One frontend build only if tests/typecheck meet gate, restart existing Next :3000 without disturbing Host :5088. Existing preview route /admin/promotions/design-preview?s07Campaign=<existing disposable campaign GUID>&s07Criterion=<saved direct-customer criterion GUID>&s07Side=include (exclude where applicable; s07Seller=<authorized seller GUID> for admin-seller). Use actual authorized DEV identity and verified disposable campaign/criterion only; do not mutate operational campaigns. If a disposable test campaign must be commissioned, use existing owner-approved isolated fixture discipline, narrow cleanup journal and existing authorized scope; no new grants, synthetic live identity/customer seeding or broad cleanup. If not safely available, record the exact missing prerequisite and NOT_RUN rather than manufacture evidence. Verify the ordinary design preview unchanged. Capture sanitized network requests/response status/count/revisions, screenshots, persisted reread, cleanup and exact URL; no customer PII/secrets in evidence.

**Acceptance:** no request before begin; candidate/selected pages <=20, probe <=20, explicit delta <=200; real search and advanced filters, page selection/reopen, remove/clear and cancel preserve committed membership; all-matching authoritative preview before confirmation, exact frozen predicate/fingerprint/count, stage not committed until final confirmation, stale/failed operations visible, same-operation retry and terminal receipt recovery, no mass IDs or chip rendering; selected paging no unsupported sort; actual persisted independent reread and exact membership after confirm and cancel; correct owner isolation/403/404/409 behavior where feasible with actual authorized scope, no security bypass; FA/EN UI regression and registry-driven third-culture fallback without new UI language branches (actual active third locale remains S09 unless available). Distinguish actual population from mocked 15k/500k count-only and prior provider scale; never claim real integrated large-population coverage from these. Confirm no stale selection across query/owner changes or stale async responses, no search reset on revision, existing local picker compatibility. Report per check PASS/FAIL/NOT_RUN, command exit codes, exact SHA, evidence, runtime health, and unresolved baseline items. If a minor mechanical defect is found, fix once in S07 scope without weakening tests; if substantive product/runtime/security failure, stop with root cause and evidence rather than repeated correction loops. Commit/push all evidence and any bounded correction to existing branch. STOP_FOR_ARCHITECT_AND_OWNER_REVIEW, no S08 automatic start.


### S07 — architect acceptance of bounded development integration (2026-12-07)

**STATUS: ACCEPTED/CLOSED for S07 development integration scope; READY_FOR_S08 subject to owner direction.** Evidence tip 4bf281a79a3e8dbaae19d1ebc18246eecd6f4ef1 verified on origin/opencode/iso-agents-002; handoff 8b2aa23e74330e1194982bb501065720de4edf18 is its ancestor (2 commits ahead, 0 behind). Independently read S07-FINAL-INTEGRATION-EVIDENCE.md, focused, customer-targeting, grid, architecture, typecheck/build logs and runtime-final/continuation/built-preview JSON. Focused 8/8, targeting 30/30, grid 101/101, typecheck/build PASS per logs; architecture 8/11, remaining FE-FOLDER-001 (23 paths), FE-FOLDER-002 (9 exports), FE-SIZE (13 files), no affected S07 path listed and no baseline change. Compared the two modified source/test files: AdvancedFilterDrawer portal now uses the open dialog to keep nested filter UI accessible; search-commit.test.ts regex follows the changed debounce dependency, not a removed assertion. No backend/product security/schema changes.

**Runtime evidence inspected:** initial committed zero; begin precedes candidates, pages and probe bounded by 20; actual search and advanced filter 7 of 8, clear restores 8; matching preview count 8 and 64-hex fingerprint match select-all payload; stage revision 2, confirm 200 revision 3 with committed campaign/set revisions 3/2. Initial browser script did terminate with a harness TypeError reading memberCount after successful confirm; continuation independently starts at committed 8, rereads 8 IDs, removes exactly the ID carried by the delta (no added IDs), rereads 7, clears and commits 0, stages one then cancels preserving committed 0. Continuation records same-UUID retry 200/200 revision 2, stale revision 409, distinct API pages with selected total 2, 201-ID rejection 400. Built-preview JSON verifies advanced filter usable, successful Host requests, RTL and ordinary design preview unchanged. Cleanup 0/0/0/0 and journal removal reported by worker, not independently rerun. Host/Next health reported, not directly rechecked by architect. No further S07 correction task required for this bounded development gate.

**Explicit residual ledger (no waiver or production certification):** live population 8 only; 15k/500k counts are frontend unit/provider evidence, not actual browser/Order population integrated verification; multi-page selection verified at API level, not full browser multi-page UAT; browser transport ambiguity/fault injection, stale async/owner-transition stress and live seller/Admin-Seller lifecycle through shared UI not fully demonstrated by this runtime evidence (S06 authorization evidence stands). Active third registry language runtime and other existing S09/deployment ledger remain outstanding. Initial script exception is preserved, not reclassified as a clean one-shot run. Temporary review fixture has been deleted; its exact S07 URL is not a live fixture for owner review. Normal preview remains on existing :3000. No new infrastructure or permissions.

**S08 next:** integrate the accepted server-owned direct-customer picker in actual campaign customer tree authoring (included and excluded), using persisted criterion identities, campaign/set revisions, reference-only membership, central registry locale, existing shared condition builder and local multiselect for membership-level/group reference values as appropriate. Do not mix fixture IDs with live mutations; establish save/reopen and revision orchestration, preserve all/dynamic and distinct excluded tab UX. S08 owner visual review before final S09 audit; do not auto-start from this acceptance entry.


### S08 — owner-authorized source implementation checkpoint (2026-12-07)

**STATUS: SOURCE_PARTIAL / NOT_RUN. S07 remains accepted.** Owner authorized S08. Started from bec509a11295204de34c36d8e4779952585669d5 on opencode/iso-agents-002. Source tip 5dbf481f1470e6d3071c4c8d8684b14c44e35f6b.

Reviewed actual CampaignCustomerEndpoints.cs, CampaignCustomerEditStore.Tree.cs, CampaignCustomerTargetTree.cs and accepted S06 lifecycle payloads. Real GET/PUT tree use CommercialCampaign GUID and owner-scoped routes, expectedCampaignRevision, bounded topology and distinct roots; saved tree may be absent on initial read. Existing preview screen stores synthetic fixture identities and in-memory saves and MUST NOT be wired to live mutation with those IDs. Existing backend tree is topology-only: membership_level/customer_group kinds have no reference-value field, no owning reference validation or executable eligibility. A populated direct criterion cannot be orphaned by tree save (409); clear via its existing session first only after explicit user intent. Selection confirm advances shared campaign revision. No general campaign CRUD or authoring-draft substitution in this API.

Implemented reusable campaign owner route scope and tree GET/PUT client with typed errors, bounded explicit topology decoding, no member arrays or actor fields in the write payload, revision-checked read of both sides' direct-selection references, and feature-boundary export. Six focused source tests added for route/reopen, absent tree, 500k count-only reference, mixed revisions, invalid topology/fixture identity, and typed stale conflict. These are source tests, not executed or real scale evidence. Local bridge list_projects failed internally on both bridge interfaces; no local typecheck/build/runtime executed by architect. No migration, backend change, dependency, port, DB, branch, or permission change.

**Next S08 implementation:** connect an actual saved CommercialCampaign editor to the accepted shared AppConditionBuilder and CampaignCustomerMultiSelect, independent include/exclude tabs with warning/count, central registry locale, serialized tree saves and picker confirmations with one campaign revision and authoritative reread, explicit persisted GUID creation, dirty/unsaved/ambiguous-response handling, no destructive removal or silent rebase. Resolve real owning membership/group reference-value contract before enabling these controls; do not claim topology-only rows are populated. Maintain fixture-only preview. Verify actual campaign creation/read entrypoint and identity semantics rather than manufacture CRUD or use authoring-draft ID. Add UI/integration tests before a single consolidated OpenCode build/runtime handoff; S08 remains open and S09 residual ledger unchanged. STOP before owner visual acceptance; no automatic S09.


### S08 — connected direct-customer tree source checkpoint (2026-12-08)

**STATUS: SOURCE_PARTIAL / NOT_RUN; no S08 acceptance.** Source tip cc85b13cf9dbcd701739a3d78e6361d0e41cdee0. Real persisted customer tree editor now uses the existing shared AppConditionBuilder and CampaignCustomerMultiSelect. Added typed tree mapping, stable GUID identities, root/side preservation, protection against orphaning populated selections, and preservation of unsupported reference criteria. A single revision coordinator serializes tree saves and acknowledges picker commits only after an independent snapshot exactly matches the receipt and unaffected criteria; no silent rebase or automatic retry of ambiguous tree PUT. Dirty topology disables the picker until explicitly saved. Picker confirmation independently persists that criterion; reload with unsaved changes requires explicit discard confirmation. Include mode and independent exclude tab retain selected count, warning tone and registry direction/culture; exclusion root remains any, no nested exclusion groups. New direct criterion allowed once per side in the authoring UI, existing persisted multiple criteria retained with separate sets. Exclusion count is the sum of committed criterion selections, not unique effective excluded customers. Actual saved reference criteria are visibly unavailable, and new membership/group choices disabled until owning values exist.

Explicit authenticated admin review entry on existing /admin/promotions/design-preview?s08Campaign=<real authorized CommercialCampaign GUID> (optional s08Seller=<authorized seller GUID>); no fixture IDs, no mount write, ordinary fixture and S07 review unchanged. This is a connected review surface, NOT integration into a general campaign CRUD editor or proof of seller-panel runtime. CampaignCustomerTreeEditor accepts caller-injected owner scope and authenticated request; actual seller caller remains unconnected. Added five model tests and registered them plus previous six tree API tests in test:customer-targeting. These source tests, TypeScript, architecture and browser runtime have not been executed. Local bridge list_projects failed internally again. No new branch, port, database, dependency, migration or backend change.

**Remaining before S08 execution handoff:** establish owning membership/group catalog and durable validated reference-value contract (current backend tree node has no values; default-branch code search returned no matching owning type, not proof of absence on active branch). Resolve real campaign authoring workflow/identity entrypoint, including seller panel as applicable; do not use authoring-draft or fixture identity. Add mount tests for explicit save, independent include/exclude counts and cross-criterion revisions, dirty/conflict, disabled reference kinds, actual owner transitions, cancel and read-only. Inspect source/type correctness and unchanged preview; then one consolidated execution handoff on existing runtime, no correction loop or automatic S09. Preserve S09 residual ledger. No production certification.


### S08 — mounted authoring regression and owning reference investigation (2026-12-08)

**STATUS: SOURCE_PARTIAL / NOT_RUN; reference and actual campaign creation gates still open.** Source tip 7e6fa6c5abe9423b6862cc2e508cdd80151018db. Added five mounted-editor regression cases: mount GET-only and separate counts/side, explicit topology save + retained dirty state across equivalent scope rerender, newly persisted criterion before server picker and unsupported reference kinds disabled, stale PUT/read-only, and late previous-owner response isolation. Added one model regression for membership reference preservation on topology PUT; coordinator now requires exact new revision, definition and unchanged surviving set identities/revisions/counts, and newly created criteria must have zero committed members/no selection-set reference. Removed empty sets remain permitted. Registered mount tests in existing test:customer-targeting; total S08 authored tests now 17 (6 API, 6 model, 5 mount), none executed. Stabilized same-scope rerender and retained tab accessibility. No backend/schema change.

**Reference inventory on the actual active branch:** inspected Host/Tooba.Host/Tooba.Host.csproj (CustomerProfile, Party, Identity, Promotion present; no composed Loyalty module reference); CustomerProfile.Domain/Aggregates/CustomerProfile.cs and CustomerProfile.Infrastructure/Persistence/CustomerProfileDbContext.cs contain only descriptive profile data plus module outbox; CustomerProfileEndpointModule exposes profile/dashboard, not customer-level/group masters. PartyDbContext memberships are UserId/PartyId/RelationCode organizational relationships, not customer loyalty tiers. IdentityDbContext owns users/login/auth, not customer groups. PromotionEndpointModule and PromotionAuthoringEndpoints use distinct PromotionDefinition authoring-drafts; they do not demonstrate a public CommercialCampaign create/read workflow. CommercialCampaign is a distinct aggregate. Existing CampaignCustomerTargetTree stores only topology, not membership/group reference values. Default-branch search no matching names and known paths inspected do not constitute exhaustive active-branch inventory: GitHub connector has no directory/tree enumeration read, container Git clone cannot resolve github.com, and local bridge health failed internally. Do not use arbitrary fake GUIDs, organizational memberships, roles, preview labels, or authoring-draft IDs to fill these missing contracts.

**Proposed next architecture (not implemented or approved as an ownership decision):** first verify active-branch full tree with local read-only git ls-tree/rg for membership/loyalty/tier/group/segment and CommercialCampaign creation handlers/ports/route, including module ownership and edition/market scoping. If an existing master exists, reuse its Contracts-only bounded directory and validation; if absent, define an explicit customer-audience master capability in the appropriate existing owner, with stable reference identity, centrally localized names, active/retired status, owner/tenant authorization and lifecycle/assignment semantics (membership level is not access-control membership). Do not create a duplicate catalog in Promotion or encode fake values. Small reference catalog contract must state hard size bound; otherwise use paged server selector rather than load a large group list. Promotion can store only bounded typed reference IDs in its existing JSON tree after owner-side admission of all IDs, preserve direct-customer relational sets, use same campaign revision, reject unknown/inactive/out-of-scope values without partial saves, and support safe historical reread. Any new storage/model migration must follow existing module ownership and migration process for both editions. Add source tests for shape, scope, active/retired, absence/outage, persistence/reopen and no massive customer IDs. Do not claim executable eligibility in this authoring phase. Resolve actual campaign editor/identity separately, never use a preview fixture or a different aggregate ID. This is not a final execution handoff; no S09, no branch/port/DB/dependency changes and no architecture baseline waiver.


### S08 — real commercial draft authoring entrypoint (2026-12-08)

**STATUS: SOURCE_PARTIAL / NOT_RUN; direct-customer authoring now has a real campaign workflow; reference masters remain open.** Source tip 572aaaa85d2fa5c0a8018d74c898fcfc259c67c1, previous 07fd89c5be4eeca16a303685c3e78cb78916b80e. Corrected previous inventory limitation: GitHub generic fetch of /git/trees/<commit>?recursive=1 returned 29,029 entries with truncated=false at 07fd89c5. This is full path inventory, not full-text inspection of every file. There is no composed Loyalty/CustomerAudience module and no named customer-level/group/segment master aggregate, contract or endpoint in that inventory; inspected CustomerProfile source inventory and descriptive profile schema, Party organizational membership and Identity schemas. Found actual CommercialCampaign domain and existing internal CreatePromotionCampaignDraftCommand, GetPromotionCampaignDraftQuery, IPromotionCampaignDraftStore and PromotionCampaignDraftStore. Never substitute a standalone PromotionDefinition/merchandising/fixture identity.

Source changes: module-owned CommercialCampaignEndpoints maps nine GET/POST collection/item routes (platform, admin-seller, seller) under existing /v1/admin/promotion-campaigns and /v1/seller/promotion-campaigns; admin-seller collection suffix /seller/{sellerPartyId}, item /{campaignId}/seller/{sellerPartyId}. Existing fresh owner-wide Promotion/Order authority is reused via a shared RequireAuthorityAsync (no dummy campaign ID for collection), preserving tenant/edition, actual seller and market checks. Server derives owner; create body contains name and validity only. Create uses existing server ID generator/domain store and Party-owned ISellerReferenceLookup for seller-capable identity admission; list exact owner (null means platform only), deterministic order, repeatable-read count/page <=20; read verifies exact owner before returning. Three shape validators in existing Validation folder; no schema change, migration or Host-owned route. Existing S06 access code refactored, so affected S06 access regressions must rerun, not claim unchanged source. No activation or update of other campaign authoring tabs is claimed.

Frontend: strict actual campaign list/create/read client, bounded page, exact owner and receipt validation, timezone-bearing ISO transport, no fixture IDs. One shared CommercialCampaignWorkspace opens the persisted customer-tree editor only after metadata read; explicit create, list/reopen, dirty-exit guard, registry culture/calendar (existing Jalali picker reused; its legacy resource limitations remain in S09), no auto-retry of ambiguous POST; unknown result or failed read after accepted POST requires list reconciliation before another explicit create. Backend create still uses server-generated IDs and does not have durable operation-id replay; lost response remains a manual reconciliation workflow and is not exactly-once creation evidence. Existing admin review: /admin/promotions/design-preview?s08Workspace=1 (optional s08Seller=<actual authorized seller GUID>); seller review: /vendor-panel/coupons?s08Workspace=1, existing shell's actual seller/actor storage and sellerHeaders, common scope-bound transport/CSRF, no default seller substitution. Normal design preview and existing coupons behavior remain as separate surfaces; no production menu or complete campaign editor cutover. All new copy via culture-keyed central promotion resources.

Added four commercial campaign API source tests in test:customer-targeting and one real endpoint delegate/CQRS/validator test using controlled persistence (nine routes, owner read/create/list, cross-owner rejection, permission denial, invalid input and controlled outage). S08 total authored source tests: 21 frontend + 1 backend; no executed test results. Local bridge list_projects failed internally again. No new DB, port, branch, dependency or migration. Source changes have not been compiled; do not claim runtime/architecture PASS.

**Next necessary reference work:** no existing customer classification master was found in the inspected active branch; this is a missing owning capability, not an adapter bug. Establish a separate customer-audience reference owner (not Promotion, Party authorization membership, or Identity roles), with explicit platform/seller/market scope, assignment lifecycle, stable IDs, centralized localized labels and active/retired semantics. Membership levels and customer groups have different assignment semantics. Define actual master administration and bounded contract; do not invent membership values or create a parallel fake catalog. Proposed ownership boundary requires explicit architectural decision before migration; existing CustomerProfile is a descriptive private profile aggregate, not automatically the classification owner. Promotion stores only validated reference IDs, keeps direct-customer sets unchanged. Complete this integration and relevant provider/HTTP/mount tests before the single final S08 execution/owner visual review. S09 remains not started, earlier residual ledger unchanged.

### S08 — creation replay and customer-audience ownership checkpoint (2026-12-08)

**STATUS: SOURCE_PARTIAL / NOT_RUN.** Architect selected a proposed independent CustomerAudience bounded capability; see [S08-CUSTOMER-AUDIENCE-OWNERSHIP.md](S08-CUSTOMER-AUDIENCE-OWNERSHIP.md). No master implementation, schema, assignment API or Promotion reference admission yet; reference kinds stay disabled. Public commercial campaign create now requires an opaque creationId, adopted as campaign identity only after existing owner authorization; exact owner and immutable normalized payload replay returns current draft, different payload conflicts, foreign owner returns missing. PostgreSQL unique-violation race rereads identity; no new schema. UI explicit same-operation recovery freezes key/payload while mounted; not durable across reload/unmount. Old internal callers can omit identity; public callers cannot. Auth remains required on every retry. Added replay domain and client tests, extended route test. No execution/typecheck/build; bridge list_projects/health failed internally. Next implement CustomerAudience owner using real module conventions, then connect typed bounded references and complete PostgreSQL race/HTTP/mount evidence before one consolidated S08 execution. No S09, no new branch, port or physical database.

### S08 — CustomerAudience master foundation (2026-12-08)

**STATUS: SOURCE_PARTIAL / NOT_RUN.** Independent CustomerAudience Contracts, Domain, Application, Infrastructure and Tests projects added to solution, following the reference-module layering; not reference-complete. Master aggregate supports both distinct kinds, stable identity/code, exact tenant/market/seller ownership, optimistic revision, non-destructive retirement and multilingual labels keyed by real Localization language GUID. EF model owns customer_audience schema, scoped unique master key (non-null internal platform/Marketplace keys), local label FK only and revision concurrency token. Store implements bounded page <=20, exact count, code/label search, bounded all-or-nothing typed resolution <=200, same-scope and retirement checks, and Registry-admitted writes requiring the configured active default language. CQRS handlers return Result; domain and EF metadata tests authored. No Host composition, endpoints, permission inventory, error catalog, migration, or DB changes in this checkpoint. No assignments implemented yet. Scope contract is internal trusted caller only; it must not be exposed until actual authority/control-plane and edition checks are implemented. Next: assignment history/cardinality and owner-side customer admission through Order.Contracts; finalize authorization, validation, module-owned HTTP/error resources, DI, manifests and generated migration/snapshot; then connect Promotion and shared UI. Tests/build not run: local .NET/runtime inaccessible. Existing branch only; no S09 or preview switch.

### S08 — CustomerAudience assignment source checkpoint (2026-12-08)

**STATUS: SOURCE_PARTIAL / NOT_RUN.** Added CustomerAudience assignment CQRS, customer-scope revision state, historical periods with server actor and UTC start/end, atomic bounded 1..200 explicit customer changes and paged 20-row customer history. Membership level replacement closes prior period then inserts new period in one serializable transaction; group add/remove uses individual current-group identity. Partial PostgreSQL unique indexes enforce one current level per customer/scope and one active association per distinct group; composite module-local FK binds exact master kind/tenant/market/owner. Version checks, conflict mapping and exact admission via Order.Contracts ReadAdmittedUserIdsAsync; no cross-module SQL/foreign FK. Scope guard checks actual ICurrentCommerceContext and ICurrentStoreCommerceContext (effective market on both owners, exact SingleStore tenant/platform, Marketplace tenant null). This guard is NOT actor/seller authorization; endpoints still absent and caller must be trusted. Retirement retains existing historical/current assignment rows; new assignment to retired reference denied, removal allowed. New tests cover aggregate history, scoped rejection, model indexes and trusted context; not executed. Assignment commands are explicit delta only; bulk all-filtered staging, durable operation receipts, reference-centric member page, retired effective-membership semantics and live provider concurrency are not complete. Promotion reference integration and authority, error catalog, module composition/manifests, generated migration and runtime tests remain open. Existing campaign platform grant is tenant-wide; resolve explicit market alignment before connecting reference criteria, do not infer or silently broaden. No branch/port/database change, no migration applied, no S09.


### S08 — CustomerAudience independent authority and presentation checkpoint (2026-12-08)

**STATUS: SOURCE_PARTIAL / NOT_RUN.** Added the module-owned Endpoints project, 18 prepared routes (six operations for each of platform, admin-seller and seller), separate fresh whole-owner permissions customeraudience.view/manage/assign, plus order.view for any customer-specific read/write. Tenant, market, actor and seller are obtained from trusted context/authority; admin seller selector is admitted through Party.Contracts. Seller effective access applies delegation ceilings, platform checks additionally call canonical authorization; no Promotion grant substitutes for audience authority. CQRS handles all six operations. Explicit assignment remains bounded to 200 and page to 20 through owning store. No bulk all-filtered operation is claimed. Module-owned stable HTTP errors and central ResourceManager fallback added (neutral and Persian resource files, no hardcoded locale branches). Permission catalog definitions registered with existing permission-label dictionary; existing legacy FA/EN dictionary is not a new language architecture and still needs registry migration in the broader ledger. No role/ceiling grant seeding or privilege bypass. Infrastructure composition seam binds both internal stores and Contracts to the same scoped adapter and configures current DB context; deliberately does not register a startup migrator. Neither module nor endpoints are yet activated in Host. Added authored permission-policy and error-resource tests. Not compiled or executed; local bridge list_projects failed internally. Next: verify permission catalog/ceiling bootstrap impact, add real HTTP authorization and CQRS validation tests, module manifest and Host composition/presentation/CQRS registrations with actual generated migration/snapshot and explicit migration runner for both existing editions; do not map live routes before schema/authorization gate. Resolve exact campaign market scope and typed reference admission, set-based staged assignments, UI and consolidated evidence. No new branch, port, DB, migration application or S09. Source checkpoint, not acceptance.


### S08 — CustomerAudience Host composition and validation checkpoint (2026-12-08)

**STATUS: SOURCE_PARTIAL / NOT_RUN.** Host project references, explicit module composition, CQRS assembly scan and module-owned error presentation are wired; public routes remain unmapped until verified schema and authority. All six requests now have FluentValidation shape gates: scope and kind, label uniqueness, revisions, bounded 1..200 exact customer delta, bounded 1..20 page; owning store/domain validation remains. Three independent validation tests authored. Existing command/query folder layout still requires capability-first consolidation before certification; no baseline or certified manifest changes. No local .NET SDK, no Git DNS, bridge health failed; build and tests not executed. Next: initial migration candidate with real EF parity gate and explicit runner, then activation/security checks, bulk assignment, Promotion and UI. No new branch/port/DB or S09.


### S08 — CustomerAudience initial migration candidate (2026-12-08)

**STATUS: SOURCE_PARTIAL / NOT_RUN.** See [S08-CUSTOMER-AUDIENCE-ACTIVATION.md](S08-CUSTOMER-AUDIENCE-ACTIVATION.md). Initial hand-authored EF migration, frozen target metadata and snapshot cover four module-local tables and scoped keys/checks/indexes; explicit CLI registry entry appended, no auto-start migration. Added migration discovery, model parity and generated SQL tests. **No local .NET SDK, no git DNS, bridge health failed; neither build, EF parity, SQL generation nor DB application executed.** Do not infer schema readiness or certification; before applying, regenerate from actual EF if parity fails; existing named DEV databases only. No new grants, no route activation, no new branch/port/DB. Manifest certification not claimed. Continue independent reference admission and bulk assignment work; runtime gate remains mandatory, no S09.


### S08 CustomerAudience — all-filtered preview checkpoint

Source-only checkpoint following `14e565c20c1acb3ab9e69b54346aa0809c06c5ae`: internal CQRS bulk preview, bounded revision read, versioned deterministic operation fingerprint; no public activation, no bulk write/receipt yet. Resume from current branch tip and `docs/architecture/S08-CUSTOMER-AUDIENCE-ACTIVATION.md`. Tests/build/provider/migration NOT_RUN; local bridge unavailable. Next implement staged atomic assignment and durable receipt before exposing routes. S08 remains OPEN.


### S08.1 — Owner-locked selection reuse audit (2026-12-08)

Read [S08-SELECTION-REUSE-AUDIT.md](S08-SELECTION-REUSE-AUDIT.md) before continuing S08. Do not redevelop S01–S07. Existing Order population and UI are reusable; Promotion session/persistence is owner-specific, extract only genuinely shared mechanics without weakening ownership/atomicity. **Owner UI rule: total eligible options <=20 -> existing AppMultiSelect local mode; >20 -> existing AppGridSelectionDialog paged mode.** Existing level/group small-list design retained; no unapproved business cap or fake reference data. Unknown/incomplete totals must not use truncated local list. Customer membership populations use shared server-side picker/adapter. S08.1 first; route activation, migration and runtime acceptance remain gated; no S09. Audit source `0fff2e080ace26d04f74ba05f05b1398ef06c32f`; no runtime rerun.


### S08.1 — minimal shared selection source correction

After owner audit checkpoint `6d707ee17d757f6285e6a3a4e248f0781835dbd4`, extracted the proven bounded UUID enumeration loop into BuildingBlocks.Grid.OrderedSelectionBatches, reused by both existing Promotion stage wrapper and CustomerAudience internal preview. Existing UI and selection persistence unchanged. Audience-specific revisions retained; invalid grid filter translated to audience error. Common and prior Promotion tests require execution, source-only NOT_RUN. Do not initiate generic persistence rewrite or repeat S01–S07. Next S08.2 validation and assignment-specific integration per audit. No new route/migration/port/database/branch.

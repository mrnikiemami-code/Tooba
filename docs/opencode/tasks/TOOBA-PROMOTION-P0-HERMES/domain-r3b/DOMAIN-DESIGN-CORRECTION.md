# DOMAIN-DESIGN-CORRECTION — R3B (version 1)

**Task:** TOOBA-PROMOTION-P0-DOMAIN-R3B · **Base:** `bf0e2adabb7ff2e36b3dd0bb17eca946cf012ce1` ·
**Candidate at execution:** `456701323d028908d43d719aaf899323c30bdee3` · **Branch:** `opencode/iso-agents-002`
**Scope:** domain and architecture **design** only. No production implementation, no UI redesign, no
migration, no runtime change.

This document **supersedes** named sections of the R2 package. The R2 files, the R2 acceptance matrix,
the R3A evidence and the scale addendum are **preserved unchanged**; nothing here rewrites them. Where R2
was wrong, the old statement is quoted and the correction follows.

Status vocabulary used throughout: **DESIGN** (resolved in design, not implemented), **DESIGN-GAP**
(design decision still missing), **OPEN-POLICY** (owner decision, not engineering), **RUNTIME NOT_RUN**
(nothing was executed and nothing here claims it was).

---

## D01 · AQ-01 — real multilingual authority

**Actual source, traced**

| Concern | Real path | What it proves |
| --- | --- | --- |
| Language registry (authority) | `src/backend/Modules/Localization/Tooba.Localization.Domain/Aggregates/Language.cs` | DB-backed aggregate: `LanguageId`, `Code`, `UrlPrefix`, `DisplayName`, `NativeName`, **`Direction: LanguageDirection`**, `Culture`, `CalendarDisplay: LanguageCalendarPolicy`, `IsActive`, `IsDefault`, `SortOrder` |
| Registry read path | `Tooba.Localization.Application/Languages/Queries/ListActiveLanguagesQuery.cs` | active languages are a module query, not a config file |
| Registry projection | `Tooba.Localization.Application/Composition/LanguageMappings.cs` | `Direction == Rtl ? "rtl" : "ltr"`; `ParseDirection(string?)`; `IsDefault`/`IsActive` projected |
| Locale mutation | `Languages/Commands/{Create,Update}LanguageCommand.cs` + `Validators/` | registry changes are authorised commands with validation |

**Design rule (DESIGN).** Promotion UI takes direction, culture and calendar from the **registry row**, never
from the language code and never from a feature-local constant. There is no promotion-local locale
authority, no query-param language override, and no hard-coded FA/EN mapping. Error text resolves through
the module `Errors` root (`Tooba.Promotion.Contracts.Errors` is an allowed Contracts root — see D06).

**Correction of R2.** `10-UX-DESIGN.md` described "DB-driven direction" and the preview implemented a
*fixture* registry. That is a design demonstration only. It is not runtime proof of the real registry path,
and R2 did not trace `Language.cs` or `LanguageMappings.cs` at all. Recorded as a gap, not a pass.

**Design oracle (future).** A case that configures a language whose `Direction` contradicts its `Code`
(e.g. an RTL culture under a Latin-looking code) and asserts the rendered `dir` follows the registry. That
oracle fails on any code-derived implementation and passes only on the registry path. **RUNTIME NOT_RUN.**

---

## D02 · AQ-02 — aggregate invariants, orchestration, persistence, permissions

**Actual source**

| Layer | Real path | State today |
| --- | --- | --- |
| Domain aggregate | `Tooba.Promotion.Domain/Aggregates/PromotionDefinition.cs` | `PromotionId, Name, Status, Priority, EffectiveFrom, EffectiveTo?, StackingPolicy, DiscountKind, PercentageRate, FixedAmount` |
| Domain value objects | `ValueObjects/PromotionEligibilityFacts.cs`, `ValueObjects/PromotionStackingPolicy.cs` | typed facts; `Stackable = 0`, `Exclusive = 1` |
| Application orchestration | `Application/Promotions/Commands/*.cs` via `PromotionOperation.ExecuteAsync` | one transactional wrapper per operation |
| Persistence / directories | `Infrastructure/Directories/{PromotionDirectory, ScopedPromotionCandidateSource, MerchandisingCampaignDirectory}.cs` | module-owned; `IClock`/`IIdGenerator` injected, guard forbids `?? new SystemUtcClock()` defaults |
| **Redemption ledger** | `Infrastructure/Directories/DeferredPromotionRedemptionLedger.cs` | **`CanRedeemAsync(...) => Task.FromResult(true)`** — limits are not enforced at all |
| **Use-case guard** | `Infrastructure/Directories/OpenPromotionUseCaseGuard.cs` | **`Task.CompletedTask`** — no authorisation executed |

**Proposed invariants (DESIGN)**

1. A published revision is immutable; editing creates a new revision under optimistic concurrency.
2. Funding shares sum to exactly the customer benefit, and each share names an authorised payer (see D09-7).
3. Limits are `reserve → commit → release`; "check only" is not permitted because it loses the race.
4. One engine: merchandising may reference a promotion and may never carry discount arithmetic.
5. `PromotionDefinition.PromotionId` survives; existing rows become standalone draft rules.

**Transaction and rollback (DESIGN).** Claim, budget movement and the redemption row commit in one
transaction; a partial financial effect is never reported as success. Publish is one transaction that
either freezes a complete revision or writes nothing.

**Permission boundary (DESIGN).** Publish requires an `ActorContext`, an authorisation check and a
funding-owner check, in that order, all-or-nothing (R2 `06-CONTRACTS.md` §C9). Until
`OpenPromotionUseCaseGuard` is implemented, publish **fails closed** rather than calling a no-op.

**Correction of R2.** R2 described the guard and the ledger as "seams to replace" without stating the
consequence plainly: today there is **no** authorisation and **no** limit enforcement on the existing path.
Confirmed by direct source read; this is baseline behaviour, not a regression from any campaign.

**Design oracle (future).** Direct SQL count of `promotion_redemptions` in `reserved|committed` for a
revision with limit 1 must be exactly 1 after two concurrent claims; and a publish attempted without the
publish permission must leave the revision table unchanged. **RUNTIME NOT_RUN.**

---

## D03 · AQ-03 — frontend layering and server-owned policy

**Actual source**

| Layer | Real path | Note |
| --- | --- | --- |
| Route (composes) | `src/frontend/app/admin/promotions/page.tsx`, `.../design-preview/page.tsx` | routes render, they do not decide policy |
| Feature behaviour | `src/frontend/features/admin-promotions/components/promotions-screen.tsx` (213 LOC) | grid + actions |
| Transport | `src/frontend/features/admin-promotions/api/promotions-api.ts` (116 LOC) | `AdminPromotionRow`, `adminHeaders`, `ADMIN_DEV_ACTOR_HEADER` |
| Public surface | `src/frontend/features/admin-promotions/index.ts` | feature entrypoint |

**Design rule (DESIGN).** Route composes, feature owns behaviour, the api client owns transport, shared
components own rendering, and **all discount policy stays server-side**. The preview simulator is a
hypothetical surface and already says so in both languages ("شبیه‌سازی فرضی"/"Hypothetical simulation");
that label is a design requirement, not decoration, and must survive into the real screen.

**Correction of R2.** R2's preview computed money in the browser (correctly, for a preview) but did not
state the boundary as a rule for the production path. It is stated here: browser arithmetic is allowed
only in the explicitly labelled simulator and never as the authority for a placed order.

**Design oracle (future).** A production-screen case asserting the payable shown equals the server
response byte-for-byte and that no monetary field is recomputed client-side. **RUNTIME NOT_RUN.**

---

## D04 · AQ-04 — CQRS per use case

**Actual source**

| Element | Real path |
| --- | --- |
| MediatR pin | `Tooba.Promotion.Application/Tooba.Promotion.Application.csproj:11` — `<PackageReference Include="MediatR" Version="12.5.0" />` |
| Command + handler | `Application/Promotions/Commands/CreateSellerPromotionCommand.cs` — `IRequest<Result<PromotionReference>>`, `IRequestHandler<…>`, body wrapped in `PromotionOperation.ExecuteAsync` |
| Other commands | `ActivateSellerPromotionCommand`, `UpdateSellerPromotionCommand`, `Deactivate{Seller,Admin}PromotionCommand` |
| Query | `Application/Promotions/Queries/GetAdminPromotionQuery.cs` |
| Validation | `Application/Validation/PromotionRequestValidators.cs`, `PromotionValidationCodes.cs` |
| Endpoint | `Endpoints/Seller/PromotionSellerEndpoints.cs` — dispatches `ISender`, returns via `ApiResponseFactory` |
| Authoriser | `Endpoints/Seller/IPromotionSellerAuthorizer.cs` |

**Proposed operation map (DESIGN)** — every new HTTP operation, no exceptions:

| Operation | Kind | Request | Handler | Validator | Endpoint | Permission | Transaction | Error |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Evaluate for display | **Query** | `EvaluatePreviewQuery` | `…QueryHandler` | — | storefront/admin read | read | none (read-only) | typed |
| Evaluate for checkout | **Query** (pure) | `EvaluateCheckoutQuery` | `…QueryHandler` | — | checkout port | checkout | none | typed |
| Reserve claim | **Command** | `ReserveClaimCommand` | `…CommandHandler` | `ClaimValidator` | claim port | checkout | single tx | `ClaimRejected` |
| Commit claim | **Command** | `CommitClaimCommand` | `…CommandHandler` | `ClaimValidator` | order-placed port | order | single tx | typed |
| Release claim | **Command** | `ReleaseClaimCommand` | `…CommandHandler` | `ClaimValidator` | cancel/expiry port | order/reaper | single tx | typed |
| Publish revision | **Command** | `PublishRevisionCommand` | `…CommandHandler` | `RevisionValidator` | admin endpoint | promotion publisher | single tx + freeze | typed |
| List admin promotions | **Query** | `ListAdminPromotionsQuery` | `…QueryHandler` | — | admin endpoint | admin scoped | none + paged | typed |

**Separation rule (DESIGN).** The two evaluate operations are **pure queries with zero writes** — this is
why the v1 port maps to Preview and never claims (D09-3). `reserve/commit/release` are the only write
paths for limits. No handler writes inside a read path.

**Design oracle (future).** For each row above: one case asserting the endpoint returns the typed
`Result`/`SemanticError` shape unchanged, and a separate case asserting the read paths create zero rows.
**RUNTIME NOT_RUN.**

---

## D05 · AQ-05 — shared components, and the R3A oracle correction

**Actual shared surface (reuse, never duplicate)**

| Component | Real path | Used by |
| --- | --- | --- |
| `AppDataGrid` | `src/frontend/design-system/app-data-grid/` | admin grids, incl. `preview-campaign-list.tsx` |
| `SearchableSelect` | `src/frontend/design-system/primitives/searchable-select.tsx` | rule builder pickers (`aria-haspopup="listbox"`, real `role="listbox"`) |
| Row actions | `design-system/app-data-grid/AppGridRowActionsCell` | promotion rows |
| Offer workspace | `src/frontend/lib/offer-workspace/gated-tabs.tsx` (`DiscountsTab`, `data-testid="offer-tab-discounts"`, empty placeholder) | offer detail |

**Correction of the R3A result — the architect is right and I was wrong.** My R3A record
(`ux-r3a/RUNTIME-VERIFICATION.md`, defect "D1") attributes the failed search to a shared-grid defect in
`design-system/data-grid/DataGrid.tsx`. That attribution is **wrong**: the admin promotion list renders
`AppDataGrid`, not the legacy `DataGrid`, and `AppDataGrid.tsx:488-513` deliberately keeps the draft query
while typing and **commits on Enter** (Escape restores), which `search-commit.test.ts` asserts. My extended
script typed a term and waited, and never pressed Enter — so it measured a *draft*, not a submitted query.
The R3A failure is therefore a **test-harness mismatch**, not evidence of a product defect; equally, it is
not evidence that correctly submitted search filters. The historical R3A record stays as written (6 PASS /
1 FAIL) and is **not** retroactively amended; the correction lives here. The architect's remedy (a
discoverable preview-local hint plus a retest that presses Enter) supersedes my diagnosis, and their script
`ux-r3a/playwright-r3a-search-retest.cjs` remains **RUNTIME NOT_RUN**.

**Rule.** No parallel grid, picker, notification or localization system. A change to a shared component
requires checking adjacent consumers.

---

## D06 · AQ-06 — physical ownership, and the Contracts-root conflict

**Existing six projects:** `Tooba.Promotion.{Application, Contracts, Domain, Endpoints, Infrastructure, Tests}`.

**Guard allowlists, read from source** (`Tooba.Promotion.Tests/**/PromotionArchitectureGuardTests.cs:9-13`):

```text
Domain         : Aggregates, ValueObjects, Events, Policies, Merchandising
Application    : Checkout, Composition, Merchandising, Promotions, Validation
Contracts      : Checkout, Merchandising, Pricing, Errors, Resources
Infrastructure : Persistence, Directories, Queries, Adapters, Events, Messaging,
                 DependencyInjection, Development, Merchandising
```

plus `AssertNoRootDump(...)` on all four projects, `AssertNamespacesAlign(...)`, and a guard rule that the
Directories must not default-construct `SystemUtcClock`/`UuidV7IdGenerator`.

**The conflict.** R2 `06-CONTRACTS.md` (line 20) proposes `Tooba.Promotion.Contracts.Evaluation.V2`. There
is **no `Evaluation` root on the allowlist**, so that proposal as written would either fail the guard or
require weakening it. Silent weakening is forbidden.

**Resolution (DESIGN-GAP — architect decision required).** Two compliant options, stated with their cost:

| Option | Change | Cost | Recommendation |
| --- | --- | --- | --- |
| **A** | Add `Evaluation` to `AllowedContractsFolders` in the guard, with a one-line rationale in the guard test and an architect approval record | one explicit, reviewable guard change | **preferred** — evaluation is genuinely not "checkout" (storefront, admin preview and simulator all evaluate) |
| **B** | Place evaluation contracts under the existing `Checkout` root | zero guard change | acceptable if the architect prefers no guard edit, but the namespace then misdescribes the storefront and admin callers |

Neither option may be applied silently: A requires the architect's explicit approval of a guard change, and
the guard file itself is not to be edited by this task.

**Everything else stays inside allowed roots:** new domain types in `Domain/Aggregates|ValueObjects|Policies`,
new handlers in `Application/Promotions|Checkout|Composition|Validation`, new errors in
`Contracts/Errors`, new resources in `Contracts/Resources`.

---

## D07 · AQ-07 — responsibility, size discipline, and the exact later checks

**Actual sizes at this revision**

| File | LOC | Guard |
| --- | --- | --- |
| `features/admin-promotions/components/promotions-screen.tsx` | 213 | FE size guard: 800 LOC for new files; shrink-only baseline for oversized legacy files |
| `features/admin-promotions/api/promotions-api.ts` | 116 | same |
| `app/admin/promotions/design-preview/preview-model.ts` | ~1 600 | preview-only, route-local, not a production module |

**Projected responsibilities (DESIGN).** Domain holds invariants and value objects only; Application holds
one handler per use case plus validators; Infrastructure holds directories/persistence and no policy;
Endpoints stay thin (`ISender` + `ApiResponseFactory`); the feature component orchestrates UI state and owns
no policy; the api client owns transport only.

**Exact checks to run at implementation time (not run now):**

```bash
cd src/frontend && npm run test:architecture      # size, import-boundary, flat-folder, feature-boundary, test-discovery
dotnet test src/backend/Modules/Promotion/Tooba.Promotion.Tests   # PromotionArchitectureGuardTests
```

No LOC threshold is invented for backend; its existing structural guards and cohesion rules apply.
**No runtime PASS is claimed anywhere in this document.**

---

## D08 · AQ-08 — Contracts-only dependencies, no foreign DbContext

**Actual guard rules (source)**: the Domain must reference only its own module Contracts; `Pricing.Domain`
and `Pricing.Application` are forbidden; `Pricing.Contracts` is **required**; `PricingDbContext` must not
appear in production sources; `MerchandisingCampaignDirectory` must not default-construct clock or id
generator.

**Design position (DESIGN).** Promotion consumes Offer/Catalog/Inventory/Shipping/Pricing/Order/Payment/Tax
only through `*.Contracts`. Promotion owns `promotion` schema and its own `DbContext`; no cross-module
foreign key is proposed (the R2 schema uses value identifiers plus request-supplied facts, never a join to a
foreign schema). The Host composes modules and gains no business endpoint, handler, policy or persistence.

**Both editions.** Marketplace and SingleStore keep identical module boundaries; isolation is at data and
deployment level, not at engine level, so there is one engine and two deployments.

**Design oracle (future).** The architecture guard itself plus a scan asserting no foreign `DbContext` type
appears in Promotion production sources. **RUNTIME NOT_RUN.**

---

## D09 · R2 inconsistencies, reconciled

| # | R2 statement (quoted) | Correction | Ref |
| --- | --- | --- | --- |
| 1 | Contracts carry a nullable tenant while application requests require `Guid TenantId` | **Tenant is required (`Guid TenantId`) on every command/query and every persisted row.** Nullable tenant is withdrawn; a missing tenant is a typed rejection, never a wildcard | R2 `06`, `05A` |
| 2 | `Money` referenced as a type while a separate `PromotionMoney` was declared | **One money type: `PromotionMoney(decimal Amount, string CurrencyCode)`** declared once in `Tooba.Promotion.Contracts`; the bare `Money` name is withdrawn | R2 `06` §C1/§C10 |
| 3 | v1 port "maps to `Authoritative`" | **v1 maps to `Preview` only.** Authoritative claiming is a separate claim port called by checkout. A v1→Authoritative adapter is a defect (it would mint a claim per product card from `StorefrontComposer.cs:1071`) | R2 `06` corrected |
| 4 | Idempotency replay semantics | **Same key + same intent = replay; same key + different intent = conflict** (`ClaimRejected`), never a silent second claim | R2 `06` §C10 |
| 5 | Error handling described loosely | **Typed errors only**: `Result`/`SemanticError` in handlers, codes from `PromotionValidationCodes`, text from `Contracts/Resources` | R2 `06` |
| 6 | Stacking "priority then id" with a coupon special case | **`Priority` is a total order** `(group asc, priority desc, ruleId asc, revision asc)` that orders *application* and never picks a winner; the coupon is placed last by its group/priority assignment, not by a code branch. Ties fail closed | R2 `02B`, `07` §5 |
| 7 | Unknown facts under `NOT` | **Kleene tri-state**: `Not(Unknown) = Unknown`; quantified scopes preserve it (`line.Any` over `{F, U}` is `U`) | R2 `02B`, `07` §3.2 |
| 8 | 14 reward variants | **Nine owner benefits** + `TierSchedule(AllUnits|Marginal)` + selectors; `ReferralReward` deleted as a benefit | R2 `02B` R2 amendment |
| 9 | `Contracts.Evaluation` root | **Not on the guard allowlist** — see D06, architect decision required | guard `:11` |
| 10 | Catalog ids `P0-*` then `P01`–`P35` | **`P01`–`P35` canonical**, 199 R2 cases preserved under R2 versioning; withdrawn ids remain non-executable | R2 `ACCEPTANCE-MATRIX.json` |
| 11 | "Offer Discounts tab does not exist" | **It exists** as an empty placeholder (`lib/offer-workspace/gated-tabs.tsx`, `offer-tab-discounts`) — the question is authoring, not existence | source |
| 12 | Budget pool without an owner | **`owner_kind ∈ {platform,seller,partner}` + `owner_party_id`** with a shape `CHECK`; a seller may attach only its own pool | R2 `05A` |
| 13 | Multi-currency assumed 0/2 decimals | **Open gap**: both Pricing and this design hardcode scale 0 (IRR/JPY/KRW) and 2 (others); a 3-decimal currency (KWD) would quantise wrongly on both sides. Recorded as DESIGN-GAP, not silently forced to 2 | source + R2 `06` |
| 14 | Refund reversal arithmetic | Arithmetic **is** specified (largest-remainder per unit); the **commercial** rule (gross vs net, priority of funding reversal) remains OPEN-POLICY | R2 `07` §9, `08` |

**Nothing in this table invents a policy.** Rows 13 and 14 are gaps stated as gaps.

---

## D10 · Scale — PROMO-SCALE-001 mapped, no performance claims

Ten scale cases (`scale-addendum/ACCEPTANCE-MATRIX.json`): **SCALE-AC01** catalog/seller baseline,
**AC02** broad publication, **AC03** batch storefront, **AC04** cart/checkout latency, **AC05** version and
cache coherence, **AC06** quota/budget/gift contention, **AC07** seller fairness and isolation, **AC08**
large-scope administration, **AC09** stretch and edition compatibility, **AC10** P0 design gate.

**Design mechanisms mapped to each (DESIGN):**

| Case | Mechanism in this design |
| --- | --- |
| AC01 | scope resolution is bounded by the request's own facts (offer/variant/category/seller), never by scanning the catalog; indexes on the scope keys |
| AC02 | publish is O(revision), not O(catalog); breadth is handled by selectors, not by materialising member rows |
| AC03 | storefront evaluation is Preview and stateless: no claim, no budget write, no lock — batch rendering cannot consume capacity |
| AC04 | checkout evaluation is one bounded pass with a depth-8 / 256-node ceiling and no cross-module joins |
| AC05 | revisions are immutable and versioned; cache keys include revision identity; a publish invalidates by version, never by row mutation |
| AC06 | contention is confined to the counter row; reserve/commit/release with a single transaction and a deterministic lock order |
| AC07 | seller scope is a revision boundary (`scope_seller_party_id`), so a seller's campaign cannot reach another seller's line; fairness follows from isolation plus per-seller budget ownership |
| AC08 | admin reads are paged and authorization-scoped; large-scope edits are bulk operations with idempotency keys |
| AC09 | one engine, two deployments; edition differences are data and configuration, not code paths |
| AC10 | this document is the design gate; every AC above is **RUNTIME NOT_RUN** until a real load protocol is executed |

**No performance number appears in this document and none may be inferred from it.** A load protocol is a
future artefact.

---

## D11 · Canonical preservation and open gates

**Preserved as-is**: `P01`–`P35` (`docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md` §4), the R2 matrix with
199 cases and 35 requirements, the R2 documents, the R3A evidence, the scale addendum.

**Versioned correction, not rewriting**: this file supersedes R2 statement-by-statement (D09 table). Two R2
artefacts are now stale in their own text and are corrected *by reference* here rather than edited:
`TASK.md`'s artifact table (corrected once in R2, still describing R1 ids in places) and `README.md`'s
status line (R2 pre-R3A).

**Seven owner-policy gates (OPEN-POLICY, unchanged, still unanswered):** B2B/Pricing precedence, coupon
entropy and rate limits, manual admin adjustment, tax ordering, refund allocation, payment-method incentive
legality, shipping-charge authority.

**Two further decisions now explicit:**

1. **Conflict winner** — the mechanism fails closed, but which candidate *should* win under a commercial tie
   is still the owner's, not engineering's.
2. **Offer authoring** — whether the existing empty Discounts tab may author promotions or only display them.

**One ownership hole carried forward:** loyalty/referral programme ownership is **not established**
anywhere in the repository. Until the owner names it, `LoyaltyPoints` and referral eligibility have no
owning module, and the design must not pretend otherwise.

---

## D12 · Handoff — eight design statuses

| Gate | Design status | Basis |
| --- | --- | --- |
| AQ-01 multilingual | **DESIGN** | registry traced to `Language.cs` + `ListActiveLanguagesQuery` + `LanguageMappings`; production wiring not implemented |
| AQ-02 backend layering | **DESIGN** | invariants, transactions and permission boundaries stated; no-op guard and no-op ledger named as baseline facts |
| AQ-03 frontend layering | **DESIGN** | route/feature/client/shared split mapped to real paths; policy stays server-side |
| AQ-04 CQRS | **DESIGN** | per-operation map with request/handler/validator/endpoint/permission/transaction/error |
| AQ-05 reuse | **DESIGN** | AppDataGrid, SearchableSelect, row actions, Offer tab identified; R3A oracle corrected |
| AQ-06 ownership | **DESIGN-GAP** | `Evaluation` Contracts root needs an explicit architect decision (guard allowlist) |
| AQ-07 discipline | **DESIGN** | current sizes and exact later commands recorded; no runtime PASS |
| AQ-08 separation | **DESIGN** | Contracts-only traced; guard rules quoted; no foreign DbContext or FK |

**Runtime status of every D0x case: NOT_RUN.** No build, test, browser run or database operation was
performed for R3B, and none is claimed. The R3A runtime evidence remains historical and unchanged.

**OpenSpec.** No design spec under `openspec/changes/` was changed by R3B, so strict validation is
**NOT_APPLICABLE** for this delivery; the R2 change `promotion-composable-engine-p0` is unaffected.

**Not changed:** production source, migrations, UI, OpenCode rules/agents/configuration/guards,
`main`, or any immutable evidence.

**Stop: `STOP_FOR_ARCHITECT`.**

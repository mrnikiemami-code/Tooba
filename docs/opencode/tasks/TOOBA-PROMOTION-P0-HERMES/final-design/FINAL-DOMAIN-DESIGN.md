# FINAL DOMAIN DESIGN — TOOBA-PROMOTION-P0 (FD01–FD05, FD14)

**Base:** `dbdea772…` → **architect candidate:** `19af3c6e68930cd544032e2ad7ea5510882d18ca` ·
**Branch:** `opencode/iso-agents-002` · **Scope:** design only — no production domain code, no migration.

This document supersedes the parts of `domain-r3b/DOMAIN-DESIGN-CORRECTION.md` that the architect
rejected or refined in `domain-r3b/ARCHITECT-DESIGN-DECISIONS.md`. Every rejected R3B statement is named
as rejected below; nothing is quietly dropped. All nine binding corrections are applied.

---

## 1. Tenant and edition — R3B D09-1 is REJECTED and corrected

**Rejected statement (mine):** "Tenant is required (`Guid TenantId`) on every command, query and row."

**Why it was wrong.** Tenant identity in this codebase is a **string-backed value**, not a Guid, and the
Marketplace edition runs **without a tenant**.

| Fact | Real source |
| --- | --- |
| `public readonly record struct TenantId(string Value)`; "مقدار پایدار TenantId؛ برابر Host نیست" | `src/backend/BuildingBlocks/Tooba.BuildingBlocks/CommerceContext.cs:51` |
| `TenantEdition.Marketplace = 1`, `SingleStore`, `Unset` | same file `:18` |
| "در Marketplace مقدار Tenant تهی است و اتصال متعلق به marketplace است" | same file `:99` |
| `TenantContext? Tenant` is nullable on the request context | same file `:106` |
| "ResolvedHost فقط ورودی routing است" — the tenant is stable identity, not hostname | same file `:78-89` |

**Corrected design rule.** Promotion never invents a tenant identifier and never adds `tenant_id` to its
own business tables.

1. Every command/query receives the **trusted, resolved `CommerceContext`** from middleware — never a
   caller header, never a wildcard, never a client-supplied id.
2. In **Marketplace** the tenant is null and the deployment/connection provides isolation; the promotion
   row carries no tenant column.
3. In **SingleStore** the resolved `TenantId` is active and is applied by the same context boundary.
4. Idempotency keys, cache keys and background jobs are scoped to the **trusted commerce namespace**
   derived from that context — not to a fabricated tenant value.
5. Cross-edition tests use the two **existing** databases; no new database is created (see §10 open items).

R2 `05 §2` and the `09` decision register row 16 stand as restored by the architect.

---

## 2. Contract placement — D06 resolved as DECISION B

The architecture guard allowlists exactly `Contracts: Checkout, Merchandising, Pricing, Errors, Resources`
(`Tooba.Promotion.Tests/**/PromotionArchitectureGuardTests.cs:11`).

**Decision B is binding:** versioned evaluation and claim contracts live in the **existing
`Promotion.Contracts.Checkout` root** (`Checkout/V2`), reusable by storefront, admin and internal callers
through an application query. The existing `CheckoutPromotionContracts.cs` already hosts the public
evaluation port and stays wire-compatible.

- No `Evaluation` root, no guard edit, no new project.
- **Internal** admin requests stay in `Application`; they are not public contracts.
- Shared boundary value types sit inside an existing permitted root — no root-level dump.
- This is a **design-level** resolution; physical verification is **NOT_RUN**.

---

## 3. Transaction ownership — the "wrapper" claim is withdrawn

**Rejected statement (mine):** `PromotionOperation.ExecuteAsync` is a transactional wrapper.

**Actual source:** `Application/Composition/PromotionOperation.cs` maps **typed exceptions to `Result`**.
It does not begin, commit or roll back anything. Designing against it as if it did would have silently
placed budget and limit writes outside a transaction.

**Corrected design (DESIGN):**

| Concern | Owner | Rule |
| --- | --- | --- |
| Transaction begin/commit/rollback | application handler with the persistence unit of work | one explicit unit per write use case |
| Claim + budget movement + redemption row | same unit of work | all-or-nothing; a partial financial effect is never reported as success |
| Publish (freeze revision) | one unit | either a complete immutable revision or nothing |
| Read paths | none | zero writes; no ambient transaction |
| Cross-module atomicity | **not** designed | no distributed transaction is invented; the Order/Checkout side confirms via its own contract |

**Baseline facts (confirmed, not regressions):** `OpenPromotionUseCaseGuard` is `Task.CompletedTask` and
`DeferredPromotionRedemptionLedger.CanRedeemAsync` returns `Task.FromResult(true)`. Endpoint authorizers do
exist (`Endpoints/Seller/IPromotionSellerAuthorizer.cs`), so "no authorisation anywhere" would have been an
overstatement; what is missing is the **owner-scoped** guard on the new write paths, which must **fail
closed** until implemented and tested negatively.

---

## 4. Use-case map (FD04) — complete engine surface, not seven operations

R3B listed seven operations; the architect correctly rejected that as incomplete. The full surface below is
the design target. `N/A` means the column genuinely does not apply — it is not an omission.

Kinds: **C** command (writes, explicit transaction), **Q** query (read-only, zero writes), **Q→C** query
that returns a claim token only through the claim contract.

| # | Operation | Kind | Owner request | Handler | Validator | Surface | Permission | Transaction | Idempotency |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | List campaigns | Q | `ListPromotionCampaignsQuery` | `…QueryHandler` | N/A | admin endpoint | admin scoped | none | N/A |
| 2 | Get campaign | Q | `GetPromotionCampaignQuery` | `…QueryHandler` | N/A | admin endpoint | admin scoped | none | N/A |
| 3 | Create campaign | C | `CreatePromotionCampaignCommand` | `…CommandHandler` | `CampaignValidator` | admin endpoint | promotion author | unit of work | client key |
| 4 | Update campaign | C | `UpdatePromotionCampaignCommand` | `…CommandHandler` | `CampaignValidator` | admin endpoint | promotion author | unit of work | client key + row version |
| 5 | Duplicate campaign | C | `DuplicatePromotionCampaignCommand` | `…CommandHandler` | `CampaignValidator` | admin endpoint | promotion author | unit of work | client key |
| 6 | Archive campaign | C | `ArchivePromotionCampaignCommand` | `…CommandHandler` | `StateValidator` | admin endpoint | promotion publisher | unit of work | client key |
| 7 | List / get rules | Q | `GetPromotionRuleQuery` | `…QueryHandler` | N/A | admin endpoint | admin scoped | none | N/A |
| 8 | Add / update rule | C | `UpsertPromotionRuleCommand` | `…CommandHandler` | `RuleValidator` | admin endpoint | promotion author | unit of work | client key + row version |
| 9 | Validate revision | Q | `ValidatePromotionRevisionQuery` | `…QueryHandler` | `RevisionValidator` | internal + admin | author/publisher | none | N/A |
| 10 | Publish revision | C | `PublishPromotionRevisionCommand` | `…CommandHandler` | `RevisionValidator` | admin endpoint | **promotion publisher** | unit of work + freeze | client key |
| 11 | Withdraw published revision | C | `WithdrawPromotionRevisionCommand` | `…CommandHandler` | `StateValidator` | admin endpoint | promotion publisher | unit of work | client key |
| 12 | Schedule activation window | C | `SchedulePromotionRevisionCommand` | `…CommandHandler` | `WindowValidator` | admin endpoint | promotion publisher | unit of work | client key |
| 13 | Scope / catalog pickers | Q | `PromotionScopeCatalogQuery` | `…QueryHandler` | N/A | admin endpoint | admin scoped | none | N/A |
| 14 | List / get templates | Q | `ListPromotionTemplatesQuery` | `…QueryHandler` | N/A | admin endpoint | admin scoped | none | N/A |
| 15 | Create / revoke coupon | C | `IssueCouponCommand` / `RevokeCouponCommand` | `…CommandHandler` | `CouponValidator` | admin endpoint | promotion publisher | unit of work | client key |
| 16 | List coupons | Q | `ListCouponsQuery` | `…QueryHandler` | N/A | admin endpoint | admin scoped | none | N/A |
| 17 | Funding agreement / pool configure | C | `ConfigureFundingPoolCommand` | `…CommandHandler` | `FundingValidator` | admin endpoint | **finance/platform owner** | unit of work | client key + row version |
| 18 | Configure limits | C | `ConfigurePromotionLimitsCommand` | `…CommandHandler` | `LimitsValidator` | admin endpoint | promotion publisher | unit of work | client key + row version |
| 19 | Redemption / usage report read | Q | `GetPromotionUsageQuery` | `…QueryHandler` | N/A | admin endpoint | admin scoped | none | N/A |
| 20 | Simulate | Q | `SimulatePromotionQuery` | `…QueryHandler` | `SimulationValidator` | admin endpoint | promotion author | **none — hypothetical** | N/A |
| 21 | Evaluate for display | Q | `EvaluatePreviewQuery` | `…QueryHandler` | N/A | storefront/admin read | read | none | N/A |
| 22 | Evaluate for checkout | Q | `EvaluateCheckoutQuery` | `…QueryHandler` | N/A | claim contract (Checkout/V2) | checkout | none | N/A |
| 23 | Batch evaluate (40-card boundary) | Q | `EvaluateBatchQuery` | `…QueryHandler` | `BatchValidator` | claim contract (Checkout/V2) | checkout | none | N/A |
| 24 | Reserve claim | C | `ReserveClaimCommand` | `…CommandHandler` | `ClaimValidator` | claim contract | checkout | unit of work | claim id (natural) |
| 25 | Commit claim | C | `CommitClaimCommand` | `…CommandHandler` | `ClaimValidator` | order-placed port | order | unit of work | claim id |
| 26 | Release / expire claim | C | `ReleaseClaimCommand` / `ExpireClaimsCommand` | `…CommandHandler` | `ClaimValidator` | cancel + reaper | order / system | unit of work | claim id |
| 27 | Refund / reversal allocation | C | `ReverseAllocationCommand` | `…CommandHandler` | `ReversalValidator` | returns/settlement port | finance | unit of work | refund id |
| 28 | Associate promotion with an Offer | C | `AssociateOfferPromotionCommand` | `…CommandHandler` | `AssociationValidator` | admin endpoint + Offer Discounts tab | **actor-authorized** on the offer | unit of work | client key |

**Rules that hold for every row:** evaluate/simulate are **pure `Q` with zero writes**; only
`reserve/commit/release/expiry` move capacity; every `C` names its permission and its unit of work; every
error is a typed `Result`/`SemanticError` with a `Contracts/Errors` code and `Contracts/Resources` text.

**Not designed here (and not claimed):** celebration of refund/reversal *commercial* rules, loyalty and
referral ownership (see §9).

---

## 5. Multilingual end-to-end trace (completes FD01)

R3B traced the registry but not the provider/resource/API chain. The full chain:

| Link | Real authority | Rule |
| --- | --- | --- |
| Registry row | `Localization/Tooba.Localization.Domain/Aggregates/Language.cs` — `Code`, `Direction`, `Culture`, `CalendarDisplay`, `IsDefault`, `IsActive` | the only source of language metadata |
| Registry read | `Localization.Application/Languages/Queries/ListActiveLanguagesQuery.cs` | active set is data, not config |
| Projection | `Localization.Application/Composition/LanguageMappings.cs` — `Direction == Rtl ? "rtl" : "ltr"` | direction derives from the row |
| Content storage | promotion revision localized text keyed by registry language id | no hard-coded `fa`/`en` columns |
| API contract | `Contracts.Checkout` DTOs carry the requested culture; responses carry resolved direction | server resolves, client renders |
| UI text | `Contracts/Resources` per-language; UI never authors policy text | one authority |
| Admin surface | `features/admin-promotions/api/promotions-api.ts` + `adminHeaders` | transport only |

**Rule:** direction, culture and calendar come from the registry row, never from the code string and never
from a browser default. A language whose `Direction` contradicts its `Code` is the acceptance oracle for
this rule (design oracle; **runtime NOT_RUN**).

**Production simulator:** calls the **pure server query** (row 20/21). The "hypothetical" label is honest
labelling of the result, **not** authorisation for a second browser-side engine.

---

## 6. Legacy compatibility (correcting D02-5)

**Rejected:** converting all legacy promotions into drafts at migration.

**Rule:** compatibility mapping and shadow evaluation **preserve** published/active/inactive state, ids,
windows and existing behaviour. Activation or withdrawal is an explicit, audited command. v1 caller
behaviour is verified before v2 is enabled; pure evaluation never reserves. Legacy order snapshots are
never mutated.

---

## 7. Money, precision and currency gate

- IRR stays integer; no implicit FX.
- **No second hardcoded precision table.** The authoritative currency-precision contract is a
  dependency on Pricing, not something Promotion re-declares.
- Until Pricing and Promotion agree, unsupported currencies (including 3-decimal ones such as KWD) are
  **explicitly gated** — rejected with a typed error, never silently quantised to 0 or 2.
- No shared-kernel migration in this task.

---

## 8. Scale design for 1 000 sellers / 500 000 distinct products (FD14)

Owner minimums preserved: **1 000 sellers**, **500 000 distinct products**, a campaign targeting up to
**500 000 targets**, with variant and Offer counts tracked **separately** from distinct products. Mapping
labels is not evidence, so this section defines the workload and the mechanisms, and claims **no**
performance number.

### 8.1 Workload manifest (must be executed later, verbatim)

| Dimension | Definition |
| --- | --- |
| Dataset | 1 000 sellers; 500 000 distinct products; variants and Offers counted separately; one campaign with 500 000 targets |
| Storefront batch | a 40-card grid evaluates in **one batch boundary** — one request, one fact resolution, no per-card call |
| Checkout | one cart, ≤ 20 lines, worst-case candidate set bounded by indexed scope resolution |
| Admin reads | paged list/grid at 25–100 rows, scoped by authorization |
| Publish | one revision with 500 000 targets, resumable, version-activated |
| Resources | baseline and approved resource envelope recorded before the run |
| Mix | cold, warm, sustained, burst and soak phases with fixed durations |
| Evidence | raw latency percentiles, DB query counts, `EXPLAIN` for candidate selection, provisional SLOs |

### 8.2 Mechanisms

1. **No N+1.** Candidate selection is one indexed query per evaluation context; facts resolve in bulk for
   the batch, never per card. `ICheckoutPromotionPort` must be called once per request, not per card
   (today `StorefrontComposer.cs` calls it per card — this is the scale defect the design must remove).
2. **Bounded search.** Depth ≤ 8, nodes ≤ 256 per tree; candidate set bounded by scope; stacking search
   bounded by group count and a deterministic cut-off that **fails closed**.
3. **Shallow scope resolution.** Scope rows are matched by indexed keys (`offer`, `variant`, `category`,
   `brand`, `seller`), never by scanning the catalog.
4. **Batch publish.** A 500 000-target publish runs in bounded chunks, is resumable, and activates by
   **version switch**, so readers never see a half-published revision.
5. **Cache isolation.** Cache keys include revision identity **and** commerce namespace (§1). A publish
   invalidates by version. A stale quote is rejected rather than honoured.
6. **Noisy-seller backpressure.** Per-seller budgets and per-seller scope isolation give a hot seller its
   own contention domain; a seller cannot consume another seller's capacity.
7. **Exact allocation.** Money allocation is largest-remainder per unit and exact to the minor unit; the
   sum of allocations equals the benefit.
8. **Contention.** Independent PostgreSQL contention checks for claim/budget under concurrent load; the
   counter row is the only contended resource and is locked in a deterministic order.

**What this is not:** no load test was run, no SLO is asserted as met, and `EXPLAIN` output does not exist
yet. FD14 is a **design** deliverable; its execution is a separate, gated phase.

---

## 9. Owner policies — still unresolved, explicitly listed

These are **proposals awaiting owner ratification**, not engineering facts and not implemented behaviour:

1. B2B/Pricing precedence (negotiated base kept; reduce only when eligible/allowed).
2. Coupon generation: secure random, rate-limited, generic public rejection, auditable custom-code policy.
3. Manual admin adjustment outside the first release.
4. Tax-exclusive adjustment sent to the Tax authority.
5. Refund from immutable paid allocations per Returns/Settlement rules; never exceeding what was paid.
6. Payment-method promotion **disabled** until explicitly approved.
7. Fulfillment owns the composed shipping charge; Promotion only discounts it.
8. Configured stacking / best-of with deterministic ties **once approved**.
9. Offer Discounts tab: display plus authorized link/association/authoring through the existing owner —
   never a second engine.
10. Loyalty and Referral remain separately gated **P2** ownership; they cannot be invented in P1.

**Stable application order is not a commercial winner.** The engine orders application deterministically
(group, priority, rule id, revision) and **fails closed on a tie**; which candidate *should* win is the
owner's decision and is **not implemented**.

---

## 10. Status of FD01–FD05 / FD14

| Case | Status | Basis |
| --- | --- | --- |
| FD01 | **DESIGN** | registry → provider → resource → API → UI chain traced (§5); runtime NOT_RUN |
| FD02 | **DESIGN** | CommerceContext semantics corrected (§1); no invented tenant |
| FD03 | **DESIGN** | contract placement Decision B (§2); physical verification NOT_RUN |
| FD04 | **DESIGN** | 28-row use-case map (§4), every row typed |
| FD05 | **DESIGN** | transaction ownership corrected (§3); fail-closed permission rule |
| FD14 | **DESIGN** | workload manifest + mechanisms (§8); **no** performance claim |

Open cross-edition item: the architect requires cross-edition tests on the **two existing databases**; this
environment exposes them read-only to me at design time, so any execution is **NOT_RUN** here.

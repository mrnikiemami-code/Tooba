# TOOBA-PROMOTION-P0-ECC-CLOSURE — Lane A (Architecture / AQ)

- **Task:** TOOBA-PROMOTION-P0-ECC-CLOSURE (design-preview closure only)
- **Lane:** A — Architecture / OpenSpec / AQ-01..AQ-08
- **Repository:** `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`
- **Branch:** `opencode/iso-agents-002`
- **Actual HEAD at write time:** `3db5f9359a73ccc09f6ab6609d3dd0c8e1c7647e`
- **Task base (TASK.md `Expected-Base-SHA`):** `9710a0083ac266184191a17fa9a891907c4c1c12`
- **Committed closure delta base→HEAD:** 4 files, docs only (see §7)
- **Scope:** read-only source review; this lane wrote **only this document**. No product/source/config/guard/agent/test edits. No backend/DB/migration/Host change. No new branch/worktree.
- **Acceptance posture:** **NO ACCEPT is claimed.** This is source-grounded design-preview evidence plus an explicit candidate-identity gap. Worker/architect/owner acceptance remain separate.

> Evidence-grade convention used below:
> - `DESIGN_EVIDENCE` = source-grounded design review (the proof grade issued for FD01/FD02/FD03).
> - `RUNTIME` = executed production/runtime proof. For a design-only candidate this is **NOT_RUN** by definition, not PASS.
> - No row below converts a design statement or a prior evidence record into a current runtime PASS.

---

## 0. Evidence basis and method

Read for this lane: task-issued `TASK.md`, `REQUIREMENTS.json`, `ACCEPTANCE-MATRIX.json` (119 tests), `PREISSUE-RECEIPT.md`; `AGENTS.md`; `docs/opencode/DEV-HOST-TEST-POLICY.md`; `docs/opencode/ARCHITECT-DELIVERY-METHOD.md` (v1.5.3); `docs/opencode/ARCHITECT-QUALITY-GATE.md`; iso-rules `01`–`05`; Hermes `final-design/{TASK.md,FINAL-DESIGN-VERIFICATION.md,FINAL-DOMAIN-DESIGN.md}`, `16-ARCHITECT-SCREEN-SPEC.md`, `domain-r3b/ARCHITECT-DESIGN-DECISIONS.md`, `scale-addendum/`; `17-ARCHITECT-AQ-PRELIMINARY-REVIEW.md`; `openspec/changes/promotion-composable-engine-p0/**`; the existing preview route `src/frontend/app/admin/promotions/design-preview/**` and the cited backend source (read-only).

Independent commands actually executed in this lane (narrow, not broad suites):

| Command | Result |
|---|---|
| `git rev-parse HEAD` | `3db5f9359a73ccc09f6ab6609d3dd0c8e1c7647e` |
| `git diff --name-only 9710a008… HEAD` | 4 docs files only (§7) |
| `git merge-base --is-ancestor 19af3c6e… HEAD` | exit 0 (prior candidate is an ancestor) |
| `docs/opencode/iso-bin/openspec.cmd validate promotion-composable-engine-p0 --strict` | `Change 'promotion-composable-engine-p0' is valid`, exit 0 |
| Physical LOC via `text.split(/\r\n|\n/).length` (guard formula) | `preview-model.ts` = 1904, `preview-i18n.ts` = 1144, `preview-fixtures.ts` = 749 |
| Baseline census `docs/evidence/TB-TMAR-FE-BASELINE/frontend-source-size-baseline.json` | threshold 800; 9 `CRITICAL_GOD_FILE` + 17 `OVERSIZED_LEGACY` = 26 entries |

**Not re-run in this lane (by instruction):** `npm run test:architecture`, `next build`, `tsc`, model tests, Playwright, Connected Host/DB. Their prior results are cited as **prior records**, not re-attested to current HEAD (see candidate-identity gap, §7).

---

## 1. AQ-01..AQ-08 trace (design evidence vs runtime, explicitly separated)

Status legend per gate: **Design-grade** = the FD01 `SOURCE_GROUNDED_DESIGN_REVIEW` outcome. **Runtime** = production/real execution outcome. **This-closure gate** = whether the applicable applicable check for a *design-only* candidate is satisfied.

| AQ | Design-grade | Runtime | This-closure gate |
|---|---|---|---|
| AQ-01 Central multilingual | PRESENT | NOT_RUN | PASS (design evidence) |
| AQ-02 Clean backend layering | PRESENT | NOT_RUN | PASS (design evidence) |
| AQ-03 Clean frontend layering | PREVIEW-ONLY | NOT_RUN | NOT_APPLICABLE (no production FE diff) |
| AQ-04 CQRS | PRESENT | NOT_RUN | PASS (design evidence) |
| AQ-05 Component reuse | PREVIEW-ONLY | NOT_RUN | NOT_APPLICABLE (no production FE diff) |
| AQ-06 Folder/namespace ownership | PARTIAL | NOT_RUN | PARTIAL (Decision B made; spec text unreconciled) |
| AQ-07 Responsibility / source-size | FAIL (violations exist) | NOT_RUN | FAIL (2 preview-scope + 26 unrelated; closure adds none) |
| AQ-08 Module separation / clean Host | PRESENT | NOT_RUN | PASS (design evidence) |

### AQ-01 — Central multilingual architecture

- **Actual owner paths / symbols**
  - Registry authority: `src/backend/Modules/Localization/Tooba.Localization.Domain/Aggregates/Language.cs` — `Code` (:19), `Direction` (`LanguageDirection`, :23), `Culture` (:24), `CalendarDisplay` (:25), `IsActive` (:26), `IsDefault` (:27).
  - Registry read: `src/backend/Modules/Localization/Tooba.Localization.Application/Languages/Queries/ListActiveLanguagesQuery.cs` (active set is data).
  - Direction projection: `.../Localization.Application/Composition/LanguageMappings.cs:24` — `language.Direction == LanguageDirection.Rtl ? "rtl" : "ltr"`.
  - Transport seam (admin reads only): `src/frontend/features/admin-promotions/api/promotions-api.ts:11` `adminHeaders()`, `:81` `GET /v1/admin/promotions`.
  - Preview fixture registry: `preview-model.ts:47` `PREVIEW_LANGUAGES = parseRegistryLanguages(PREVIEW_LANGUAGE_ROWS)`; `:152` `previewDirection`.
- **Negative boundary:** direction/culture/calendar MUST derive from the registry row, never from the language code string or a browser default; no feature-local locale authority; no query-param locale workaround; no hard-coded FA/EN authority treated as production; no second resource catalog.
- **Applicability:** design (FD01) applicable; production promotion endpoints/runtime are NOT_RUN.
- **Future implementation oracle:** insert/publish a language whose `Direction` contradicts its `Code`, request the API/UI, assert the resolved direction equals the registry `Direction` (not the code); assert fa/en resource parity and RTL shell/grid/API locale from one provider.

### AQ-02 — Clean backend layering

- **Actual owner paths / symbols**
  - Project split & folder law enforced by `src/backend/Modules/Promotion/Tooba.Promotion.Tests/Architecture/PromotionArchitectureGuardTests.cs` — allowed folders Domain (:9), Application (:10), Contracts (:11), Infrastructure (:12–13).
  - `Domain` csproj must not reference Application/Infrastructure/Endpoints/Offer/Pricing and may reference only its own Contracts (`:36–48`).
  - `Infrastructure` uses `Offer.Contracts`/`Pricing.Contracts`, not foreign Application/Domain (`:50–60`).
  - Fault→Result mapping (not a transaction): `src/backend/Modules/Promotion/Tooba.Promotion.Application/Composition/PromotionOperation.cs:21–55` `ExecuteAsync` maps `ContractOperationException`/`SemanticException` to `Result`; it does **not** begin/commit/rollback.
  - Contracts root: `src/backend/Modules/Promotion/Tooba.Promotion.Contracts/` (`Checkout/`, `Merchandising/`, `Errors/`, `Resources/`).
- **Negative boundary:** no Domain→Application/Infrastructure/Endpoints reference; no foreign module Application/Domain or `DbContext`; thin endpoints only; no business policy in Host.
- **Applicability:** design + existing structure/guard; the new engine (aggregates/handlers/validators/endpoints) is **NOT_RUN** (no production code).
- **Future implementation oracle:** run `PromotionArchitectureGuardTests`; add the new aggregate/application/contracts/infrastructure/endpoint files and assert the same guard passes with **no allowlist edit**; assert each write use case has one unit of work and maps typed `Result`.

### AQ-03 — Clean frontend layering

- **This closure:** **no production frontend diff.** See §2 for the explicit N/A reasoning.
- **Preview-only observation (not a production PASS):** `page.tsx:15–22` composes `PromotionDesignPreviewScreen`; `design-preview-screen.tsx:22–111` owns tab/state orchestration; `preview-model.ts` is pure in-memory logic; there is **no transport** (fixtures only: `preview-fixtures.ts`, `PREVIEW_CAMPAIGNS`, `PREVIEW_CARTS`).
- **Negative boundary (production):** domain policy is server-owned; route files compose; typed clients/adapters own transport; no raw transport or repeated multi-domain mutation workflows in presentation; no production `Offer`/`Discounts` mutation from the preview route.
- **Future implementation oracle:** production admin promotion feature split into feature components/hooks/typed client; browser cannot mint authoritative discounts; FE boundary/import guard passes.

### AQ-04 — CQRS

- **Actual baseline owners (verified present):**
  - Command: `src/backend/Modules/Promotion/Tooba.Promotion.Application/Promotions/Commands/CreateSellerPromotionCommand.cs` (`IRequest<Result<PromotionReference>>` + handler).
  - Query: `.../Promotions/Queries/GetAdminPromotionQuery.cs` (separate query, `SemanticError` `Result`).
  - Validators: `.../Validation/PromotionRequestValidators.cs`.
  - Endpoints: `.../Tooba.Promotion.Endpoints/Seller/PromotionSellerEndpoints.cs` (dispatches `ISender`, `ApiResponseFactory`).
  - MediatR pin: `Tooba.Promotion.Application.csproj:11` `MediatR Version="12.5.0"`.
- **Design surface:** `FINAL-DOMAIN-DESIGN.md §4` — 28-row operation map (kind C/Q/Q→C, owner request, handler, validator, surface, permission, transaction, idempotency), including simulate/batch/reserve/commit/release/reversal/associate.
- **Negative boundary:** evaluate/simulate are pure `Q` with **zero writes**; no claim minting from queries; no DB write in a read path; idempotency must distinguish same-key/same-payload vs same-key/changed-intent; permission and transaction named per operation.
- **Applicability:** design applicable; each new operation is **NOT_RUN** (no production implementation).
- **Future implementation oracle:** map every screen/contract operation to exactly one request/handler/validator/`Result`/endpoint-or-adapter; negative test proving no write on evaluate/simulate and typed conflict on changed intent; real MediatR 12.5 dispatch.

### AQ-05 — Component reuse

- **This closure:** **no production frontend diff.** See §2.
- **Preview-only reuse observation:** `preview-campaign-list.tsx:5–6` uses `AppDataGrid`, `createClientGridQueryAdapter`, `useLegacyAdminGridDirectProps`, `AppGridRowActionsCell`; other preview components use `Card/Field/Input/Select/Button/Badge/Dialog/EmptyState/MoneyDisplay` from `../../../../design-system`. No parallel design system/grid observed in the preview.
- **Negative boundary:** no duplicate grid/shell/localization/notification; when shared code changes, adjacent consumers must be checked; no parallel DS.
- **Future implementation oracle:** confirm reuse and adjacent-consumer behavior for any shared-component change; browser-verify grid/search/row-actions on the production surface.

### AQ-06 — Physical folder / namespace ownership

- **Actual guard allowlist:** `PromotionArchitectureGuardTests.cs:11` allows Contracts roots exactly `Checkout, Merchandising, Pricing, Errors, Resources`; `:84–87` enforce folder/namespace alignment; `:137–148` forbid root dumps.
- **Design decision:** `ARCHITECT-DESIGN-DECISIONS.md` #2 and `FINAL-DOMAIN-DESIGN.md §2` adopt **Decision B** — versioned evaluation/claim contracts live in the existing **`Tooba.Promotion.Contracts.Checkout` (`Checkout/V2`)** root; **no `Evaluation` root**, no guard edit, no new project. Actual v1 seam today: `Tooba.Promotion.Contracts/Checkout/CheckoutPromotionContracts.cs:3` (`Contracts.Checkout`), `:50` `ICheckoutPromotionPort`.
- **Unresolved reconciliation (confirmed):** `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/06-CONTRACTS.md:20` still declares `namespace Tooba.Promotion.Contracts.Evaluation.V2;` with `Guid TenantId` (`:23`). This contradicts Decision B (Checkout/V2) and the corrected string/`null` tenant rule. See §3 and §6.
- **Negative boundary:** no silent guard weakening, no root-level dump, namespace must match folder, no new root without explicit architect approval.
- **Applicability:** design decision resolved; **physical on-disk verification NOT_RUN**.
- **Future implementation oracle:** place new contracts under `Checkout/V2`; re-run `PromotionArchitectureGuardTests` unchanged and assert it passes; inspect namespace/folder alignment.

### AQ-07 — Responsibility and source-size discipline

- **Applicable guard:** `src/frontend/package.json:35` `test:architecture` runs `frontend-source-size.guard.test.ts` (+ import-boundary, flat-folder, feature-boundary, test-discovery, seo-rendering).
- **Baseline threshold:** `docs/evidence/TB-TMAR-FE-BASELINE/frontend-source-size-baseline.json` `thresholdNewFileLoc = 800`; 26 shrink-only oversized entries (9 `CRITICAL_GOD_FILE` + 17 `OVERSIZED_LEGACY`).
- **Measured now (guard formula):** `preview-model.ts` = **1904** > 800 → `NEW_OVERSIZED_FILE`; `preview-i18n.ts` = **1144** > 800 → `NEW_OVERSIZED_FILE`; `preview-fixtures.ts` = 749 < 800.
- **Prior recorded guard result (not re-run here):** `FINAL-DESIGN-VERIFICATION.md §2` — `npm run test:architecture` **FAIL, 28 violations = 2 preview-scope (`preview-model.ts`, `preview-i18n.ts`) + 26 unrelated oversized/critical baseline files**; base-vs-change comparison recorded **zero new** violations from that task.
- **Correct scoping:** the **2 preview-scope** items are in-scope debt for the promotion preview; the **26 unrelated** items are pre-existing baseline debt and **out of scope** for this task. The closure commit (docs-only, §7) introduces **no** source-size change.
- **Negative boundary:** never edit the baseline or add exceptions to hide growth; never fold unrelated 26 into promotion scope; no `NEW_OVERSIZED_FILE` growth.
- **Applicability:** applicable to the preview route; **this-closure gate = FAIL/OPEN** (violations exist), with attribution separated.
- **Future implementation oracle:** split `preview-model.ts`/`preview-i18n.ts` by cohesive responsibility; re-run `test:architecture` and assert only the 26 pre-existing unrelated failures remain, or zero if separately remediated.

### AQ-08 — Module separation and clean Host

- **Actual guard:** `PromotionArchitectureGuardTests.cs:65–68` forbid `OfferDbContext`/`PricingDbContext` in Promotion sources and Domain namespace leakage into Contracts; `:94–102` assert **no** `Host/Tooba.Host/Promotion/PromotionEndpoints.cs` / `PromotionPanelComposer.cs` and **no** `PromotionDbContext` under Host; `:104–116` forbid clock/id/capture bypass; `:50–60` require Contracts-only foreign access.
- **Actual contracts boundary:** `Tooba.Promotion.Contracts/Checkout/CheckoutPromotionContracts.cs` (public checkout port) and `.../Contracts/Merchandising/`; Infrastructure depends on `Offer.Contracts`/`Pricing.Contracts`.
- **Negative boundary:** no foreign `DbContext`/internal layer references; Host composition/platform only; no new business endpoints/handlers/policy/persistence in Host; no cross-module SQL.
- **Applicability:** existing structure + guard applicable; new engine/Host changes **NOT_RUN**.
- **Future implementation oracle:** run `PromotionArchitectureGuardTests`; inspect diff for Host additions; assert all foreign access is via Contracts.

---

## 2. AQ-03 / AQ-05 — NOT_APPLICABLE reasoning (no production frontend diff)

The committed closure delta `9710a008 → 3db5f935` contains **only** four `docs/opencode/tasks/TOOBA-PROMOTION-P0-ECC-CLOSURE/` files (§7). It changes **no** `src/frontend/**` file. The only frontend surface relevant to this task is the pre-existing route-local preview `src/frontend/app/admin/promotions/design-preview/**`, last changed at `a020c8dc2` (an ancestor of HEAD), and it is a **bounded in-memory design preview**, explicitly not a production route.

Therefore:
- **AQ-03 (clean frontend layering):** `NOT_APPLICABLE` **to the closure diff** — there is no production frontend change to layer. The preview-source observation in §1 is design evidence only; production FE layering of a real promotions feature (`features/admin-promotions`, typed transport, hooks/components) is **NOT_RUN**.
- **AQ-05 (component reuse):** `NOT_APPLICABLE` **to the closure diff** — no new production component/shell/grid. The preview's reuse of `AppDataGrid`/`design-system` is positive design evidence, but adjacent-consumer and browser verification for a production surface is **NOT_RUN**.

This is the honest N/A: it rests on the actual zero-file frontend diff, not on an assertion that layering/reuse is proven.

---

## 3. OpenSpec reconciliation (promotion design change)

**Applicable change located:** `openspec/changes/promotion-composable-engine-p0/` (`proposal.md`, `design.md`, `tasks.md`, `specs/promotion-engine/spec.md`). This is the change referenced by `FINAL-DESIGN-VERIFICATION.md §6` and `design.md`'s authoritative-document table.

**Strict validation status (executed this lane):**

```
docs/opencode/iso-bin/openspec.cmd validate promotion-composable-engine-p0 --strict
→ "Change 'promotion-composable-engine-p0' is valid"
→ exit 0
```

**"Changed design spec" status:** In this closure **no spec file is changed** — the closure delta is docs-only (§7), and this lane edited nothing under `openspec/`. Relative to the task base, the change is **unchanged**. So a "changed-spec strict validation" is **N/A for a new diff**, while **current strict validity = PASS (exit 0)** as recorded above.

**Semantic reconciliation — NOT done (confirmed gap, not invented):**
- `specs/promotion-engine/spec.md` and `proposal.md` contain **no** `TenantId`/`Evaluation.V2`/tenant-column wording (grep returned no matches), and `05-DOMAIN-MODEL-AND-SCHEMA.md` already states the corrected rule (isolation by database selection; no `tenant_id`; Marketplace tenant null).
- However `design.md` points to `06-CONTRACTS.md` as authoritative, and `06-CONTRACTS.md:20–23` still declares `namespace Tooba.Promotion.Contracts.Evaluation.V2` with `Guid TenantId`. That directly contradicts binding Decision B (`FINAL-DOMAIN-DESIGN.md §2`: `Contracts.Checkout`/`Checkout/V2`, no `Evaluation` root) and the corrected string/`null` tenant rule (§1).
- `FINAL-DESIGN-VERIFICATION.md §6` already records: "OpenSpec reconciliation is NOT done … `design.md` still reflects the pre-correction tenant/contract wording … I did not silently rewrite a spec whose content the architect has not yet ratified."

**Conclusion:** strict validation passes; **semantic reconciliation of the change corpus to the binding architect corrections is outstanding and architect-owned.** This lane did not rewrite the spec (that would be an unauthorized semantic/authority edit). It is a gated reconciliation item (§6), not a strict-validation failure.

---

## 4. Mapping-matrix invariants for FD01 / FD02 / FD03 / FD18 / FD19

Source of truth: this task's issued `ACCEPTANCE-MATRIX.json` (119 tests; 10 `SOURCE_GROUNDED_DESIGN_REVIEW`, 37 `EXECUTED_PREVIEW_MODEL_OR_REAL_BROWSER_AS_SPECIFIED`, 70 `EXECUTED_PREVIEW_SEMANTICS`, 2 `DIFF_AND_PROVENANCE`). Statuses are **this-lane** statuses; runtime is separately NOT_RUN.

| testId | Type | Required expected | Evidence / oracle binding | This-lane status |
|---|---|---|---|---|
| `FD01-P1` | positive | all eight AQ design traces with concrete symbols + independent future tests | §1 AQ table; `FINAL-DOMAIN-DESIGN.md §5` (registry→provider→resource→API→UI); registry symbols verified (`Language.cs`, `LanguageMappings.cs`, `promotions-api.ts`) | **DESIGN_EVIDENCE PRESENT** |
| `FD01-N2` | negative | language whose direction differs from code → no code-derived direction / no local registry / no unproved runtime PASS | `FINAL-DOMAIN-DESIGN.md §5`; `LanguageMappings.cs:24`; AQ-01 negative boundary | **DESIGN_EVIDENCE PRESENT** (runtime NOT_RUN) |
| `FD02-P1` | positive | complete one-operation CQRS map + typed errors/permission/transaction/idempotency | `FINAL-DOMAIN-DESIGN.md §4` (28 rows); baseline CQRS owners verified; `MediatR 12.5.0` | **DESIGN_EVIDENCE PRESENT** |
| `FD02-N2` | negative | evaluate/simulate zero writes; malformed input typed; no claim from queries | AQ-04 negative boundary; baseline `PromotionOperation` fault mapping | **DESIGN_EVIDENCE PRESENT** (runtime NOT_RUN) |
| `FD03-P1` | positive | Marketplace null tenant, active string SingleStore identity, Checkout/V2, preserve legacy state/ID/v1 | `CommerceContext.cs:51/99/106`; `CheckoutPromotionContracts.cs`; `FINAL-DOMAIN-DESIGN.md §1/§2/§6` | **DESIGN_EVIDENCE PRESENT** (physical NOT_RUN) |
| `FD03-N2` | negative | reject fake Guid tenant / foreign DbContext / unsupported currency; no guard change | AQ-02/AQ-08 guard; `FINAL-DOMAIN-DESIGN.md §1/§7`; `PromotionArchitectureGuardTests` | **DESIGN_EVIDENCE PRESENT** |
| `FD18-P1` | positive | typecheck/build/model/guard/OpenSpec/Playwright bound to served build; corrected OpenSpec semantics | Prior record `FINAL-DESIGN-VERIFICATION.md` (tsc exit 0, build `m8iD2T-w1SEx7qWshknyW`, model 34/34, guard 28, Playwright 13/13) — but bound to prior candidate/`9710a008`, **not** current HEAD; not re-run | **NOT_RUN (this closure)** — prior evidence recorded, SHA-binding gap |
| `FD18-N2` | negative | task-local checker negative controls reject missing/changed/tampered | Task-local checker not run in this lane | **NOT_RUN** |
| `FD18-B3` | boundary | oversized route files split by responsibility; all changed/new files comply; unrelated failures separate; no baseline edit | §1 AQ-07: `preview-model.ts` 1904, `preview-i18n.ts` 1144 > 800; split **not** performed; 2 preview + 26 unrelated separated | **NOT_RUN / OPEN (FAIL)** |
| `FD19-P1` | positive | only authorized preview/design/evidence changed; no backend/migration/DB/OpenCode config/agents/guards/main | §7 committed diff (4 docs files); source untouched | **DIFF/PROVENANCE PASS (design-doc grade)** |
| `FD19-N2` | negative | unresolved policy or missing proof → explicit scoped BLOCKED, no P1/auto-continuation | §6 gated items; §7 no ACCEPT/P1 | **DIFF/PROVENANCE PRESENT** |

Notes:
- `FD01/02/03` are design-grade (`SOURCE_GROUNDED_DESIGN_REVIEW`) by construction; their design evidence is present and source-cited, but **no row is a runtime PASS**.
- `FD18` execution is a closure-time gap because the prior executed evidence is bound to a different candidate SHA and this lane did not re-run the broad suites. It is **NOT_RUN**, not PASS.
- `FD19` is diff/provenance grade and is genuinely satisfiable from the actual committed diff; it does **not** imply functional acceptance.

---

## 5. Existing architecture-guard evidence (commands/results in repo; not re-run)

| Guard | Exact command | Result (source) | Current relevance |
|---|---|---|---|
| Frontend source-size + import/flat/feature/test-discovery/seo | `npm run test:architecture` (from `src/frontend`) — `package.json:35` | **FAIL** — 28 violations, recorded in `FINAL-DESIGN-VERIFICATION.md §2` (base vs change: 28 both, zero new) | **28 = 2 preview-scope + 26 unrelated** (below) |
| Promotion backend architecture | `Tooba.Promotion.Tests` class `PromotionArchitectureGuardTests` (xUnit) | Not executed in this lane; guard source inspected (`:9–13`, `:36–60`, `:65–68`, `:94–116`) | Design/structure evidence; execution NOT_RUN |
| OpenSpec strict | `docs/opencode/iso-bin/openspec.cmd validate promotion-composable-engine-p0 --strict` | **PASS, exit 0** (executed this lane) | Valid structure; semantic reconciliation open (§3) |

**The known 28 — evidenced split:**
- **2 preview-scope (in scope):** `preview-model.ts` (measured here 1904; prior record 1855/base 1607) and `preview-i18n.ts` (measured here 1144; prior record 1144). Both `> 800` → `NEW_OVERSIZED_FILE`.
- **26 unrelated (pre-existing, out of scope):** exactly the 26 shrink-only entries in `frontend-source-size-baseline.json` — 9 `CRITICAL_GOD_FILE` (e.g. `category-admin-screen.tsx` 2215, `product-workspace-screen.tsx` 1570, `content-article-admin-screen.tsx` 1528, `admin-landing-page-composer.tsx` 1440, `catalog-attribute-api.ts` 1259, `host-client.ts` 1254, `access-control-center.tsx` 1248, `seller-api.ts` 1211, `admin-api.ts` 1002) and 17 `OVERSIZED_LEGACY` (e.g. `category-attributes-panel.tsx` 1190, `admin-order-detail-screen.tsx` 1096, `AppDataGrid.tsx` 1086, `storefront-shipping.tsx` 945 …).

The prior record states base and changed runs both report 28 with **zero new** violations from that work. The closure commit is docs-only, so it cannot add size violations. The **2 preview-scope** items remain open in-scope debt; the **26 unrelated** are explicitly excluded per task scope. This lane did **not** re-run the guard and does **not** certify the current 28 count as freshly executed.

---

## 6. Unresolved owner-policy / commercial-decision items (GATED — do not invent)

These are proposals awaiting owner ratification, **not** engineering facts, and must be gated before any dependent implementation. Source: `FINAL-DOMAIN-DESIGN.md §9`, `FINAL-DESIGN-VERIFICATION.md §5`, `ARCHITECT-DESIGN-DECISIONS.md` "Product policies".

1. B2B / Pricing precedence (negotiated base; reduce only when eligible/allowed).
2. Coupon generation: secure random, rate limits, generic public rejection, auditable custom-code policy.
3. Manual admin adjustment in/out of release 1.
4. Tax-exclusive adjustment ownership (sent to Tax authority).
5. Refund allocation rule (from immutable paid allocations; never exceed paid).
6. Payment-method promotion (disabled until explicitly approved).
7. Shipping-charge authority (Fulfillment composes; Promotion discounts only).
8. Configured stacking / best-of and deterministic tie behaviour.
9. Offer Discounts tab: display-only vs authorized authoring through existing Promotion owner.
10. Loyalty / Referral remain P2 — cannot be invented in P1.

Engineering is blocked on **1, 5, 8, 9** for any dependent behaviour. Stable application order (group, priority, rule id, revision) with fail-closed ties is an **engine determinism rule**, not a commercial winner decision; which candidate *should* win remains owner policy (`FINAL-DOMAIN-DESIGN.md §9` closing note).

**Separate non-policy (engineering/architect-owned) open items — not gated as policy:**
- OpenSpec semantic reconciliation of `06-CONTRACTS.md` (`Evaluation.V2` + `Guid TenantId`) to Decision B / string-tenant (§3). Architect-owned.
- Preview gaps to complete before any preview acceptance: comma-separated raw IDs in `preview-scope.tsx:12–18,47,63`; single-rule/placeholder base fields in `design-preview-screen.tsx:100`; tier editor (`preview-tier-editor.tsx:86–164`) does not expose upper bound/`includeMax`/`all-units`↔`marginal`/multiple benefits even though `preview-model.ts:922,931–937,944` supports them; simulator (`preview-simulator.tsx:115`) offers fixed presets only (no editable items/qty/customer/shipping/time/unknown); Offer tab (`preview-offer-discounts-tab.tsx:146–152`) is a mock, not live Offer source; 1024/390 responsive and per-pattern independent expected outputs not executed.

---

## 7. Receipt

**Actual Git identity**
- HEAD: `3db5f9359a73ccc09f6ab6609d3dd0c8e1c7647e`
- Task base: `9710a0083ac266184191a17fa9a891907c4c1c12`
- Committed closure delta base→HEAD (verified `git diff --name-only`):
  - `docs/opencode/tasks/TOOBA-PROMOTION-P0-ECC-CLOSURE/ACCEPTANCE-MATRIX.json`
  - `docs/opencode/tasks/TOOBA-PROMOTION-P0-ECC-CLOSURE/PREISSUE-RECEIPT.md`
  - `docs/opencode/tasks/TOOBA-PROMOTION-P0-ECC-CLOSURE/REQUIREMENTS.json`
  - `docs/opencode/tasks/TOOBA-PROMOTION-P0-ECC-CLOSURE/TASK.md`
  - plus this lane's new doc `…/lanes/A-ARCHITECTURE-AQ.md` (uncommitted at write time; docs only).
- **No** `src/**`, backend, migration, Host, OpenSpec, guard, agent, or config file is changed by the committed closure delta. (Working tree also contains pre-existing unrelated `.opencode/opencode.json` modification and untracked files from other tasks; those are **not** part of this candidate and were left untouched.)

**Candidate-identity gap (explicit)**
- There is **no production implementation** for the promotion engine in any candidate commit. The design is documentation only.
- Prior executed evidence (`FINAL-DESIGN-VERIFICATION.md`) is bound to architect candidate `19af3c6e68930cd544032e2ad7ea5510882d18ca` and build `m8iD2T-w1SEx7qWshknyW` (recorded at `9710a008`). Current HEAD is `3db5f935`; the preview source last changed at `a020c8dc2`. Prior typecheck/build/model/guard/Playwright results are therefore **prior records, not re-attested to current HEAD**, and the measured file LOC here (1904/1144) differs from the prior record (1855/1144) — reported as a drift, not silently reconciled.
- This closure **did not re-run** `test:architecture`, build, typecheck, model tests, Playwright, or Host/DB.

**Acceptance statement**
- **No ACCEPT is claimed** by this lane, by the worker, or on behalf of the architect or owner. Worker/OpenCode PASS ≠ Architect ACCEPT ≠ owner acceptance.
- The architect is responsible for the independent `ARCHITECT-REVIEW.md`/`ARCHITECT-REVIEW.json` + `architect-review-gate.cjs` receipt before any acceptance or P1.
- No P1, no production backend/API/migration/DB write, and no new environment is authorized or claimed here.

**STOP_FOR_ARCHITECT.**

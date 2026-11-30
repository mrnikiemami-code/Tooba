# TOOBA-PROMOTION-P0-HERMES

Task-ID: **TOOBA-PROMOTION-P0-HERMES**
Parent-Task: NONE
Repository: `https://github.com/mrnikiemami-code/Tooba`
Local workspace: `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`
Branch: `opencode/iso-agents-002` (pre-existing; no new branch, no new worktree)
Expected-Base-SHA: `4d020cbfbaf85b1035c843ea609b7ddf51456008`
Channel: OpenCode architect-issued task
Worker-Id: `master-plan-architect`
Agent-Type: opencode
Protocol: `TOOBA-OPENCODE-DELIVERY-V1@1.5.3`
Mode: **DESIGN ONLY — STOP_FOR_DESIGN_APPROVAL**
automaticNextImplementationTask: NONE
Goal: one immutable, reviewable P0 design contract for a composable Promotion engine that expresses all 35 catalogued
promotion patterns as configuration of seven axes (T/C/R/S/F/L/X), with machine-readable requirements and a
175-case-plus-cross-cutting acceptance matrix that states what must later be proven.

> **Catalog honesty statement (binding).** The 35-pattern catalog in [`02-PATTERN-CATALOG.md`](02-PATTERN-CATALOG.md)
> is **CONSTRUCTED by this campaign, not recovered**. No 35-pattern document exists in this repository or its git
> history (`01-RECOVERY-VERIFICATION.md` §"there is no 35 documented promotion patterns artifact"). The patterns are
> design inputs and must be confirmed or amended by the owner at design approval. Confirmation or amendment changes
> `ACCEPTANCE-MATRIX.json`; until then the matrix is a proposal of the acceptance obligation, not an accepted one.

## Status of the identifiers (fix 1)

- **`R1` (withdrawn).** The first matrix used `P0-01-AC01 … P0-35-AC05`, derived from a **constructed**
  catalog. Those ids do not correspond to the owner's `P01`–`P35` and **must not be executed**.
- **`R2` (current).** `ACCEPTANCE-MATRIX.json` is reissued with `P01-AC01 … P35-AC05`, plus `XC-*`
  cross-cutting cases and `SEC-01-AC01 … SEC-18-AC01` security cases. `REQUIREMENTS.json` is reissued with
  authored `proven_by` mappings.
- No case in either revision has been executed. Every status is `not-implemented`.

## 1. Authority and precedence

1. `docs/architecture/22-promotion-discount.md` (§A–§BF, 786 lines) — the binding Promotion architecture.
2. `02B-DESIGN-KERNEL.md` — binding names, boundaries, condition/reward/stacking/money/funding/limit/claim law.
3. `TOOBA-OPENCODE-DELIVERY-METHOD.md@1.5.3` §0–§1A, §5A — issuance, test-coverage and evidence rules.
4. `ARCHITECT-QUALITY-GATE.md` AQ-01…AQ-08 — architecture gates.
5. This TASK.md and its two machine-readable companions:
   [`REQUIREMENTS.json`](REQUIREMENTS.json) (48 requirements, `REQ-P0-001…048`) and
   [`ACCEPTANCE-MATRIX.json`](ACCEPTANCE-MATRIX.json) (194 cases).

Conflict order is 1 → 5. A lower item may narrow but never contradict a higher one. Real source is the final
arbiter of any claim about today's behaviour: a statement in these documents that source disproves is a defect in
the document, not a licence to change source.

## 2. Immutable scope

In scope (design artefacts only):

- A source-grounded model of the Promotion module as it exists at the base commit, with `file:line` evidence
  (`03-ARCHITECTURE-AUDIT.md`, `04-MODULE-OWNERSHIP-DEPENDENCY-MAP.md`).
- The target engine design: aggregates, condition tree, reward set, stacking, funding, limits, claim protocol,
  contracts, schema and migration strategy (`02B`, `05`, `05A`, `06`).
- A reviewable UX design preview for promotion authoring, simulation and evidence display — produced at `src/frontend/app/admin/promotions/design-preview/`, documented in `10-UX-DESIGN.md`, verified in real Chromium (`evidence/PLAYWRIGHT-VERIFICATION.md`).
- A validated OpenSpec change for the engine — produced at `openspec/changes/promotion-composable-engine-p0/`, `openspec validate --strict` passes.
- The decision register that separates what the design closed from what remains owner policy — produced at `09-DECISION-CLOSURE-REGISTER.md`.
- This contract, its requirement manifest and its acceptance matrix.

Out of scope, permanently for this task:

- Production code, tests, fixtures, migrations, seeds, database connections, `dotnet build`/`dotnet test`, Host start,
  Playwright runs, or any runtime invocation.
- Any change under `src/**` other than the route-local design-preview directory, any change to
  `docs/architecture/**` other than nothing at all (the owner documents are read, never edited by this
  task), or another task's evidence directory. The `openspec/changes/promotion-composable-engine-p0/`
  change IS in scope and is produced by this issue; an earlier revision of this contract wrongly
  excluded it while listing it as a deliverable.
- P1, merchandising redesign, settlement/commission redesign, pricing refactor, manual admin price overrides.

## 3. Non-goals and forbidden actions

| # | Forbidden |
| --- | --- |
| N1 | Implementing any part of the engine before explicit owner design approval. |
| N2 | Creating a Git branch, worktree, tag or commit that rewrites history. |
| N3 | Executing code, opening a database, or claiming a build/test/migration result. |
| N4 | Inventing the recovered catalog, recovery documents, metrics, screenshots or review outcomes. |
| N5 | Presenting the acceptance matrix, or a row inside it, as evidence that anything works today. |
| N6 | Introducing a second discount engine, a second money type, a second rounding rule, or a second simulation calculator. |
| N7 | Renaming kernel aggregates, renumbering enums, or editing existing contract record types. |
| N8 | Weakening, deleting or reinterpreting an issued case to make a later implementation pass. |
| N9 | Persian/English copy invented as runtime authority; locale text must come from the DB-driven language registry. |
| N10 | Declaring `STOP_FOR_DESIGN_APPROVAL` while a named deliverable is missing, unlabelled or contradicted by its own text. |

## 4. Binding architecture rules

These are normative for the design and for any later implementation issued against it. Each is traceable to a
requirement ID and at least one acceptance family.

| ID | Rule | Source | Requirements |
| --- | --- | --- | --- |
| AB-01 | `Promotion` owns rule, reward, coupon trigger, redemption, funding and evaluation evidence; it does **not** own base price (Pricing), cart truth (Cart), order snapshot (Order), payable acceptance (Checkout), money movement (Payment), carrier rates (Fulfillment) or customer history (Party/Order projections). | 02B §Ownership boundary | REQ-P0-012, REQ-P0-039, REQ-P0-042 |
| AB-02 | Merchandising (`MerchandisingCampaign`, `AMAZING`) stays a separate aggregate in the same module; it may reference a `PromotionId` and may not carry discount arithmetic. | 02B §Ownership; 06 §C6 | REQ-P0-029; XC-ARCH-01 |
| AB-03 | Eligibility is a typed `All`/`Any`/`Not` tree over closed-set predicate leaves; depth ≤ 8, nodes ≤ 256, no empty group, `Not` exactly one child, all validated at publish. No expression string, script or formula. | 02B §Condition tree | REQ-P0-004, 005 |
| AB-04 | A version carries 1..n typed rewards from the closed kernel set; a pattern is configuration, never a code path. | 02B §Reward set | REQ-P0-009, 011, 047 |
| AB-05 | All money is `decimal`; one rounding policy (half away from zero at the currency minor-unit scale), applied once per allocation step; largest-remainder allocation so Σ allocations equals the discount exactly. | 02B §Money; 06 §C1 | REQ-P0-035, 036, 037 |
| AB-06 | `FundingSplit` is declared per reward, shares sum to exactly 1 at scale 8, validated at publish; Σ funding over lines equals the customer benefit. | 02B §Funding; 05 §4.1 | REQ-P0-017, 018, 019 |
| AB-07 | Limits use scoped counter rows and a budget ledger; claim is **reserve → consume → release**, never check-only; idempotency key `(version, key)` is caller-supplied and unique-constrained. | 02B §Limits; 06 §C2; 05 §10 | REQ-P0-020…024 |
| AB-08 | Stacking resolution: drop ineligible → partition by exclusive group → best-of on benefit → order by (priority desc, promotion id asc) → apply with caps and `MinPriceFloor`; unresolved tie fails closed with `ConflictPolicyFailClosed`. | 02B §Stacking | REQ-P0-014, 015, 016 |
| AB-09 | Contracts are the only cross-module surface; v1 `ICheckoutPromotionPort` is retained and behaviourally identical, served by projecting v2; enum values are never renumbered. | 06 §Versioning, §C8 | REQ-P0-027, 028, 045 |
| AB-10 | Schema change is one additive, revertible migration; legacy rows (`rule_schema_version = 0`) keep today's semantics and default open. | 05 §11 | REQ-P0-031, 043, 044 |
| AB-11 | Tenant isolation is database selection; no `tenant_id` column, no RLS, no cross-database statement. | 05 §2, §13; 03 D11 | REQ-P0-034 |
| AB-12 | The admin simulator runs the same evaluation path in `Preview` mode; `Preview` never claims, reserves or decrements. | 06 §C1, §C7 | REQ-P0-025, 041 |

## 5. Design-approval gate

No production implementation of this engine may start before **all** of the following are recorded:

1. Owner confirmation of the constructed 35-pattern catalog, pattern by pattern, with any amendment written back into
   `02-PATTERN-CATALOG.md` and this contract's successor issue (the acceptance matrix changes if a pattern changes).
2. Owner decision on the seven open policy items that engineering may not decide: B2B Pricing-vs-Promotion precedence,
   coupon entropy/format, manual admin adjustment, tax ordering and shipping-discount tax treatment, refund allocation
   rule, payment-method incentive legality, shipping-charge composition authority (`03-ARCHITECT-AUDIT.md` §6).
3. Owner acceptance of the v2 contract shape and the additive migration plan, including the `rule_schema_version`
   flag and per-tenant rollout order (`05` §11.5–§11.6).
4. Owner approval of the UX preview (`07`) as the interaction model, or a written amendment.
5. Independent design review with a recorded receipt, including the pre-issue coverage check in §7.

Until then the terminal state is `STOP_FOR_DESIGN_APPROVAL`. Implementation issued before this gate is a contract
breach regardless of who requests it.

## 6. Acceptance obligation

`ACCEPTANCE-MATRIX.json` carries **194 cases**:

| Family | Suffix | Cases | Obligation |
| --- | --- | --- | --- |
| positive | `-AC01` | 35 | reward applies, exact money, exact evidence |
| negative | `-AC02` | 35 | one eligibility dimension fails ⇒ no reward and a stated machine reason |
| boundary | `-AC03` | 35 | threshold, cap or precision edge (≥ vs >, min/max, currency scale) |
| concurrency | `-AC04` | 35 | two simultaneous claims respect the limit exactly once |
| financial reconciliation | `-AC05` | 35 | funding sums to the benefit; Σ allocations = order total; refund allocation matches the snapshot |
| cross-cutting | `XC-…` | 19 | multi-currency rounding (5), tenant isolation (4), legacy v1 byte-identical behaviour (4), order snapshot immutability (3), no-duplicate-engine architecture guard (3) |

Every pattern `P0-01…P0-35` has exactly its five family cases; the mapping is mechanical
(`<pattern_id>-ACNN`). Every case carries an **independent oracle** — fixture arithmetic fixed before the call, a
direct SQL read, a separate SQL aggregate, a golden artifact captured at the base commit, or an independent
source/guard scan. "Compare the engine to itself" is not an oracle and invalidates the case.

Every case has `status: "not-implemented"`. That is the truth: nothing in this engine has been implemented, and no
case may be marked PASS/FAIL/NOT_RUN until an implementation issue exists and executes it.

The matrix is **not proof**. It is the specification of what proof must look like later. A PASS will require the
oracle artifact at a recorded path, the executed command, the observed value and a hash, in the manner of
`ARCHITECT-DELIVERY-METHOD` §5/§5A.

## 7. Requirements manifest and pre-issue coverage

`REQUIREMENTS.json` holds 48 requirements `REQ-P0-001…REQ-P0-048` in thirteen axes: targeting (3), conditions (5),
rewards (5), stacking (3), funding (3), limits (4), execution (3), contracts (4), schema (4), money (4),
integration (4), legacy-compat (3), ux (3). Each entry names a source clause and the pattern IDs it serves.

Pre-issue coverage check (per §1A.6) performed on these artefacts:

- **coverage is authored, not derived**: each requirement in `REQUIREMENTS.json` names the specific cases
  that prove it in `proven_by`, chosen by hand. It is deliberately *not* computed from case ids, because a
  derived mapping only proves that ids resolve, not that a case actually tests the requirement. A
  requirement with no honest case is left without one and is called out, rather than pointed at a
  convenient neighbour;
- every `proven_by` id resolves to an existing case;
- every pattern has exactly five family cases and every family is populated;
- every case's oracle is non-empty and names an external computation;
- IDs are unique and stable; no case exists without a pattern or cross-cutting family.

These checks are reproducible with the proving command in §9.

## 8. Required evidence

For this design issue, evidence means reviewable documents plus a reproducible machine check — not execution.

| Deliverable | Evidence that it is real |
| --- | --- |
| `03-ARCHITECTURE-AUDIT.md` | every claim carries `file:line`; the "what I could NOT verify" section states the limits plainly |
| `05`/`05A` | column-level schema with constraints, money types and migration order; labelled unexecuted |
| `06` | versioned contract shapes, error-code groups, v1 compatibility rule |
| `TASK.md`/`REQUIREMENTS.json`/`ACCEPTANCE-MATRIX.json` | JSON parses; the §9 command prints 194 cases / 194 unique / 40 pattern families / 48 requirements |
| `07` UX preview | renders from the existing design system, Persian and English, RTL/LTR, responsive; no invented production values |
| `08` OpenSpec change | `openspec validate --strict` exit 0 with command and log recorded |
| `09` decision register | each §BF item classified CLOSED / OWNER-POLICY with the authority named |
| independent review | a receipt naming what was re-read, what was contradicted, and the residual risks |

Later implementation evidence (not part of this issue) must satisfy each case's oracle; a test that asserts a count
only, or reads the engine's own result object, is `NOT_PROVEN`.

## 9. Proving command

```bash
cd /d/Users/User/source/repos/SarvNewVer-opencode-iso-002 && python -c "import json;m=json.load(open('docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/ACCEPTANCE-MATRIX.json',encoding='utf-8'));c=m['cases'] if isinstance(m,dict) else m;ids=[x['id'] for x in c];print('cases',len(c),'unique',len(set(ids)));import collections;print('patterns',len({x['pattern_id'] for x in c}))" && python -c "import json;r=json.load(open('docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/REQUIREMENTS.json',encoding='utf-8'));print('reqs',len(r if isinstance(r,list) else r.get('requirements',[])))" && wc -l docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/TASK.md
```

Expected: `cases 194 unique 194`, `patterns 40` (35 pattern families + 5 cross-cutting families), `reqs 48`.

## 10. Assumptions (each one is a risk, not a fact)

| # | Assumption | Why it may be wrong | Consequence if wrong |
| --- | --- | --- | --- |
| A1 | **The 35-pattern catalog is constructed, not recovered.** | No source document lists 35 patterns; `PromotionDiscountKind` has two members. | Owner amendment changes pattern IDs and the 175-case set. |
| A2 | The seven axes are the right decomposition of promotion behaviour. | Derived from reading one architecture document plus source, not from a validated taxonomy exercise. | A pattern that needs an eighth axis falsifies the engine thesis and the design must change. |
| A3 | The 11 `NEEDS_LATER_P00_DETAIL` items split into 4 closed and 7 owner-policy. | The classification is an architect judgement, not an owner decision. | An item judged "closed" may be reopened, invalidating the corresponding requirement. |
| A4 | Money law (scale table, half-away-from-zero, largest remainder) is correct for Tooba. | Mirrors Pricing's `AuthoredCurrency` scale and `PromotionRounding`; not reconciled with Settlement or Tax rounding. | Cross-module rounding disagreement would need a shared money decision (recorded in `09`). |
| A5 | `ICheckoutPromotionPort` v1 must remain byte-identical, not merely semantically equivalent. | Chosen because the existing tests pin behaviour; "byte-identical" is stricter than the architecture demands. | If the owner accepts semantic equivalence, `XC-LEGACY-01` should be relaxed by a new issue, not silently. |
| A6 | Per-database tenant isolation is sufficient; no `tenant_id` column is added. | Follows `05` §2 and `03` D11; the SingleStore alternative is an open architect decision. | A move to column-based isolation would invalidate `XC-TENANT-04` and parts of the schema. |
| A7 | Numeric(19,4)/(19,8)/(9,8) is the right precision envelope. | Arithmetic only; no production-data load test was run. | A larger IRR budget would need a type change, which the additive migration forbids. |
| A8 | No case can be executed in this issue because no engine exists. | The matrix is design output; the module today cannot express 31 of 35 patterns. | Marking any case PASS today would be fabrication. |

## 11. Deliverable artifacts of this design campaign

Base status is at `4d020cb`. Paths are relative to `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/` unless absolute.

| # | Path | Status at this issue | Owner |
| --- | --- | --- | --- |
| 00 | `00-GOAL.md` | present | campaign |
| 01 | `01-RECOVERY-VERIFICATION.md` | present | campaign |
| 02 | `02-PATTERN-CATALOG.md` | present — **constructed, needs owner confirmation** | campaign |
| 02B | `02B-DESIGN-KERNEL.md` | present — binding | campaign |
| 03 | `03-ARCHITECTURE-AUDIT.md` | present | campaign |
| 04 | `04-MODULE-OWNERSHIP-DEPENDENCY-MAP.md` | present | campaign |
| 05 | `05-DOMAIN-MODEL-AND-SCHEMA.md` | present | campaign |
| 05A | `05A-schema-reference.sql` | present | campaign |
| 06 | `06-CONTRACTS.md` | present | campaign |
| — | `TASK.md` | **this issue** | architect |
| — | `REQUIREMENTS.json` | **this issue** | architect |
| — | `ACCEPTANCE-MATRIX.json` | **this issue** | architect |
| 07 | `07-ENGINE-SPEC.md` | PRESENT (1723 lines) | engineering |
| 08 | `08-FINANCIAL-POLICY-TABLES.md` | PRESENT (301 lines) | engineering |
| 09 | `09-DECISION-CLOSURE-REGISTER.md` | PRESENT | architect |
| 10 | `10-UX-DESIGN.md` + `src/frontend/app/admin/promotions/design-preview/` | PRESENT (preview verified in Chromium) | design |
| 11 | `11-SECURITY-REVIEW.md` | PRESENT (515 lines) | security |
| 12 | `12-INDEPENDENT-REVIEW.md` | PRESENT — verdict NOT_READY | independent reviewer |
| 13 | `13-RECONCILIATION-WITH-OWNER-TARGET.md` | PRESENT — read this first | architect |
| — | `openspec/changes/promotion-composable-engine-p0/` | PRESENT, `openspec validate --strict` passes | design |

**This table was originally written before those artifacts existed and incorrectly reported them as
absent; it also named a non-existent directory (`composable-promotion-engine-p0`) and a non-existent
spec (`specs/promotion-claims/`). Corrected after independent review. The correct change directory is
`openspec/changes/promotion-composable-engine-p0/` with a single capability, `promotion-engine`.**

**STATUS: this contract is NOT ISSUED and must not be dispatched.** Its requirement and acceptance ids
derive from a constructed pattern catalog that contradicts the owner-registered `P01`–`P35` taxonomy.
See `13-RECONCILIATION-WITH-OWNER-TARGET.md` and `12-INDEPENDENT-REVIEW.md` (verdict: NOT_READY).

## 12. Stop conditions

| State | When | What must be recorded |
| --- | --- | --- |
| `STOP_FOR_DESIGN_APPROVAL` | design package complete, §9 command green, independent review receipt present | the five approval items in §5, each with current status |
| `BLOCKED_DESIGN_INPUT` | owner rejects/amends the catalog, a kernel clause contradicts itself, or an owner-policy item blocks a pattern | the exact pattern or clause, the two conflicting statements, and the smallest owner decision that unblocks it |
| `BLOCKED_EVIDENCE` | a deliverable asserts something its own text or source cannot support (for example a claimed test run) | the claim, the contradicting evidence, and the corrected wording |
| Forbidden | stopping at "partial design" with no exact unresolved list, or issuing an implementation task from this issue | — |

Scope-local blockage does not stop unrelated design work: a single unconfirmed pattern or owner-policy item is
recorded individually and the remaining artifacts continue, per `ARCHITECT-DELIVERY-METHOD` §0A.

## 13. Final gate

- This TASK.md, `REQUIREMENTS.json` and `ACCEPTANCE-MATRIX.json` are immutable once issued. Correction means a new
  versioned issue; silent edits to IDs, expected values or families are a contract breach.
- The matrix describes required proof and states `not-implemented` everywhere. It is not a test result, not a
  readiness claim and not owner acceptance.
- Worker PASS is not architect ACCEPT; architect ACCEPT is not owner design approval.
- Terminal: `STOP_FOR_DESIGN_APPROVAL`. No implementation, no next task, no automatic progression.

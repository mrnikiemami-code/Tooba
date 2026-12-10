# TASK: TOOBA-S11-A-FINAL-UI-PREVIEW

## 1. Mission

Complete the consolidated, interactive, design-only preview of the Tooba Promotion Engine and deliver a working browser preview for owner acceptance.

This is the final S11-A UI design implementation task before owner visual UAT.

Do not deliver another documentation-only package. The owner must be able to open the application, navigate all campaign tabs, change sample settings and inspect the proposed behavior.

No real integration or economic engine implementation is authorized.

## 2. Repository and baseline

- Repository: `mrnikiemami-code/Tooba`
- Branch: `opencode/iso-agents-002`
- Existing design implementation: `961133e3fbf71b858345516cb4650b0a34f4eb16`
- Final design package: `6ed20281f4ee229764a6af23a453bb993c1ea407`
- Existing worktree must remain unchanged.
- Existing Next.js port: `3000`
- Existing Host port: `5088`

Fetch the latest remote HEAD and use fast-forward only.

Do not reset the branch to either baseline SHA.

Preserve all subsequent architect and owner decisions.

## 3. Mandatory design sources

Read the complete package:

`docs/opencode/tasks/TOOBA-S11-A-FINAL-DESIGN/`

- README.md
- FINAL-DESIGN.md
- FIELDS-AND-BEHAVIOR.md
- RELATIONS.md
- OWNER-DECISIONS.md
- ARCHITECTURE-COMPLIANCE.md

Also read:

- COMPOSABLE-PROMOTION-ENGINE.md, sections 13–23
- FUNDING-DESIGN-PLAN.md
- S11-A DECISION-REGISTER.md
- S11-A task amendments
- Canonical ARCHITECT-QUALITY-GATE
- Existing S11-A preview implementation and acceptance evidence

Latest approved owner decisions override earlier preview behavior.

Pending economic decisions must not silently become approved business rules.

## 4. Execution strategy

Reuse the existing S11-A preview.

Do not create a second preview application or duplicate previously implemented components.

Perform a complete source and design gap assessment at the beginning, then implement all required UI changes within this task.

Where independent work is possible, parallelize by feature dependencies:

- Benefits and Basic design corrections
- Funding design
- Limits design
- Simulator design and fixtures
- Localization and shared-component compliance
- Final integration and acceptance evidence

Use isolated file ownership for parallel work. Do not create new branches or worktrees.

Assign one integration owner to prevent conflicting shared-model changes.

Do not run a separate full build for each workstream.

## 5. Scope A — Preserve previously accepted designs

Preserve:

- Existing campaign form structure.
- Basic information, except approved amendments.
- All 19 Conditions families.
- Customers tab.
- Excluded customers.
- Existing rule navigation.
- Existing selection components.
- Existing campaign design styles.

Do not redesign previously accepted Conditions and Customers.

No AND/OR/NOT builder may be introduced into campaign Conditions.

Each rule remains independent.

Each benefit belongs to its own rule.

## 6. Scope B — Basic information and composition

Implement the approved simplified composition design.

- One checkbox: «امکان ترکیب با سایر کمپین‌ها».
- Default unchecked.
- Remove complex manual stacking controls.
- Remove manual priority controls from the preview.
- No manual economic execution order.
- Provide a concise explanation of combination behavior.
- Display unresolved best-deal policies as pending.

Preserve the existing multilingual campaign content fields.

Do not introduce a separate language selector.

## 7. Scope C — Benefits and rewards

Apply all approved deltas to the existing Benefits tab.

### C01 — Percentage discount

Exactly three target choices:

1. کالاهای منطبق با شرایط دریافت
2. کل سبد یا کالاهای فروشنده، متناسب با دامنه کمپین
3. کالاهای انتخابی

Requirements:

- Percentage input.
- No calculation-basis selector.
- No repeat multiplier.
- Matched-items target enabled only when applicable item conditions exist.
- Explicit compact summary of selected items.
- Limits edited only in Limits tab.

### C02 — Fixed amount discount

Use the same three approved targets.

Exactly two calculation bases:

- به ازای هر واحد کالای هدف
- یک مبلغ ثابت روی مجموع کالاهای هدف

Do not implement per-order-line semantics.

Show currency using campaign context.

Show repeat controls only where permitted by the approved repetition matrix.

### C03 — Special price

Two modes:

- قیمت ویژه کالا
- قیمت ویژه بسته

For individual items:

- Explicit authorized Offer selection.
- Business-facing product selection labels.
- Show product, variant and seller identity.
- Current price.
- Special price.
- Percentage reduction.
- Abnormal discount warning/gate.
- No broad dynamic category or brand targeting.

The numeric abnormal-discount threshold remains pending unless explicitly approved in canonical decisions.

For bundles:

- Select an existing shared catalog bundle.
- Fixed bundle and choose-N bundle examples.
- Read-only composition.
- Quantity and measurement unit.
- Total special price.
- Complete/incomplete bundle examples.
- Extra items outside bundle benefits.
- Repeat controls according to approved matrix.

Do not create a separate bundle definition inside Promotion.

### C04 — Product gift

- Remove automatic same-item gift mode.
- Explicit selection of gift product, variant and authorized Offer.
- Fixed gift quantity.
- Approved repeat options.
- Existing legacy `same` drafts must be visibly invalid in preview.
- No silent conversion of old drafts.

### C05 — Gift bundle

- Select an existing catalog bundle.
- Show bundle composition read-only.
- Show quantity and repeat options.
- Reuse the same bundle fixture used by special-price bundles.
- No separate gift-bundle definition.

### C06 — Gift choice

- Explicit selection of eligible products or bundles.
- Fixed quantity per option.
- Number of options the customer may choose.
- Distinguish options by variant/bundle variant, not merely OfferId.
- Show a sample customer-facing gift-selection grid.
- Unavailable options disabled.
- No automatic substitution.
- Pending checkout policies clearly marked.

Do not invent unresolved repetition or stock-allocation rules.

### C07 — Shipping discount

Exactly three modes:

- ارسال رایگان
- تخفیف درصدی ارسال
- تخفیف مبلغی ارسال

Requirements:

- All authorized shipping methods or selected methods.
- Correct campaign ownership scope.
- No product target selector.
- Shipping cost and availability examples.
- No repeat multiplier.
- No negative shipping payable.
- Unknown shipping quote visibly distinguished from zero shipping cost.

### C08 — Cashback

- Percentage and fixed amount.
- Approved three targets.
- Based on eligible net merchandise after direct discounts.
- Clearly labeled as future purchase credit.
- Display pending and released examples.
- Never reduce the current order payable.
- No bank withdrawal or separate seller wallet design.
- Unresolved release, expiration and refund policies marked pending.

### C09 — Loyalty points

- Fixed points.
- Points per approved complete monetary increment.
- Platform-wide common loyalty program.
- No separate seller loyalty ledger.
- Display deferred points.
- Clearly show P2 dependency.
- No real Loyalty Club integration.

### C10 — Repetition and composition

Implement the exact approved type-specific repeat matrix.

- Show controls only for eligible benefit families.
- No repeat multiplier for percentage discounts, shipping, individual SetPrice or percentage Cashback.
- Preserve the independent rule model.
- Multiple benefits may belong to one rule.
- No manually configured calculation order.
- Include approved threshold and tier examples.
- Do not create a second tier engine.

## 8. Scope D — Funding tab

Create a complete interactive design preview.

### D01 — Campaign funding defaults

Show the applicable modes:

- Platform/store funded.
- Seller funded, where applicable.
- Business partner funded.
- Shared funding.

Adapt labels and permitted illustrative options to SingleStore and Marketplace.

Do not show seller-specific controls when the edition has no such role.

### D02 — Benefit-level funding

- Campaign-level default.
- Group benefits by their existing rule.
- Display each benefit and its funding status.
- Inherit campaign funding.
- Override individual benefit funding.
- Restore inherited funding.

Keep the interface compact when a campaign has many benefits.

### D03 — Shared funding

Provide an interactive allocation editor.

Each allocation row contains:

- Funding party type.
- Funding party identity, when applicable.
- Percentage share.
- Agreement status.
- Remove action.

Requirements:

- Add/remove funding allocations.
- Total must equal exactly 100%.
- Negative shares invalid.
- Duplicate parties invalid.
- All-zero allocations invalid.
- No silent normalization.
- No implicit debt assignment.

Architect amendment:

Design the allocation structure as extensible to multiple authorized business partners. Do not hard-code a permanent one-partner-only limitation.

Multi-partner authorization and settlement policy remain pending business decisions. Demonstrate using fixtures only.

### D04 — Funding examples

Include examples of:

- 100% platform funding.
- 100% seller funding.
- 100% partner funding.
- 25% platform / 75% seller.
- Shared allocations across authorized parties.
- Invalid 90% total.
- Invalid 110% total.
- Missing or expired sample agreement.
- Unknown gift cost.

Shares are illustrated against actual benefit cost after applicable caps, not the original merchandise price.

### D05 — Funding boundaries

- Budget summary read-only.
- Budget editing belongs exclusively to Limits.
- Gift reimbursement based on agreement, not automatically on retail price.
- No assumed monetary value for loyalty points.
- No real settlement, accounting or financial agreement integration.

All proposed funding defaults and unsettled financial policies remain distinguishable from approved rules.

## 9. Scope E — Limits tab

Create a complete interactive design preview.

### E01 — Campaign budget

- Limited/unlimited selection.
- Budget amount.
- Campaign currency.
- Budget period.
- Reserved amount.
- Consumed amount.
- Available amount.
- Released amount.
- Sample as-of timestamp.

Unlimited is explicitly selectable only as an illustrative policy option.

Do not silently treat empty amounts as unlimited.

### E02 — Usage limits

Design controls for:

- Total campaign usage count.
- Usage count per customer.
- Applicable customer usage period.
- Maximum monetary benefit per order.
- Maximum reward quantity or receipt count.

Clearly distinguish:

- No limit.
- Zero.
- Missing value.
- Invalid value.

### E03 — Seller and funder limits

Distinguish two different concepts:

1. Campaign-defined seller/funder limits.
2. Contractual limits belonging to the funding agreement.

Contractual limits are read-only examples with an explicit source.

Do not merge or overwrite contractual limits through campaign settings.

Use compact tables and existing selectors.

### E04 — Limit-exceeded behavior

Illustrate separately:

- A monetary discount exceeding a cap.
- An indivisible gift exceeding a cap.
- A bundle exceeding the available budget.
- Campaign budget exhausted.
- Customer usage limit exhausted.

Demonstrate rejection and partial-grant policy alternatives without declaring an unresolved universal policy approved.

No fractional indivisible gift.

No benefit may be illustrated as exceeding the permitted cap.

### E05 — Design boundaries

- Do not duplicate Conditions.
- Do not add customer targeting controls.
- Do not add product eligibility conditions.
- No real budget reservation.
- No real usage counters.
- No financial transaction.

All consumption figures must be visibly identified as sample data.

## 10. Scope F — Simulator tab

Create a usable interactive simulator design, not a real calculation engine.

### F01 — Inputs

Include:

- Sample customer.
- Market.
- Campaign currency.
- Channel.
- Sample basket.
- Product and variant.
- Seller.
- Quantity and measurement unit.
- Sample item price.
- Shipping method and cost.
- Coupon.
- Evaluation date/time.
- Payment method, gated where required.
- Known/unknown customer facts.

Allow sample basket row addition and removal.

Provide several ready-made sample scenarios.

### F02 — Evaluation result design

Show separately:

- Matched conditions.
- Unmatched conditions.
- Unknown conditions.
- Eligible campaign/rule examples.
- Applicable benefits.
- Rejected benefits.
- Applied limits.
- Funding distribution.
- Gift selection and availability.
- Deferred Cashback.
- Deferred loyalty points.
- Explanations of rejection and pending dependencies.

Unknown is a separate state, not false or true.

Do not combine unknown facts with failed conditions under a single indicator.

### F03 — Financial summary

Show:

- Merchandise subtotal.
- Special-price reduction.
- Direct merchandise discounts.
- Shipping cost.
- Shipping discount.
- Payable amount before tax.
- Tax status: «مالیات محاسبه نشده است».

Do not label an amount as the final payable including tax when tax was not calculated.

Cashback and points must appear separately and must not reduce current payable.

### F04 — Required sample scenarios

Provide labeled, internally consistent fixtures for:

1. Percentage discount.
2. Fixed amount per unit.
3. Fixed amount over target total.
4. Individual special price.
5. Fixed bundle special price.
6. Choose-N bundle.
7. Product gift.
8. Gift bundle.
9. Gift choice with unavailable option.
10. Shipping discount.
11. Cashback.
12. Loyalty points.
13. Shared funding.
14. Budget exhausted.
15. Customer usage exhausted.
16. Unknown condition.
17. Multiple sellers.
18. Combination enabled/disabled.
19. Repeated eligible benefit.
20. Abnormal special-price reduction.

All examples are illustrative.

The user must be able to switch scenarios and inspect their distinct states.

Do not present an unchanged static result as the result of arbitrary edited inputs.

If inputs no longer match the selected fixture, mark the result stale or unavailable until a supported sample scenario is selected.

Only simple UI calculations such as allocation totals and sample subtotal display are allowed.

Do not implement general-purpose promotion evaluation.

## 11. Mandatory UI and UX standards

### Shared components

Reuse existing design-system components.

- `AppMultiSelect` for appropriate collections of 20 items or fewer.
- `AppGridSelectionDialog` for large collections.
- Page size no more than 20.
- Explicit bulk operation boundary no more than 200.
- Existing large-selection summaries.
- Existing AppDataGrid and form components.
- Existing validation and notification components.

Do not introduce replacement selection components.

### Large-scale design

The eventual production design must support:

- 500,000 products.
- 1,000 sellers.
- Large customer populations.
- Multiple rules and benefits.

No complete large-list loading or expansion in the browser.

Do not generate hundreds of thousands of fixtures to simulate scalability.

This is design compatibility, not runtime scale certification.

### Multilingual

- Central Language Registry.
- All new labels, validation messages and sample explanatory text in approved central resources.
- No feature-local language dictionaries.
- No hard-coded FA/EN branching.
- Verify Persian, English and Russian.
- Preserve extensibility to additional registered languages.
- Economic identifiers independent of language.
- Correct currency, numbers, calendar and direction formatting.

### RTL/LTR

Verify:

- Logical spacing.
- Correct table direction.
- Dialog direction.
- Form alignment.
- Dropdown and validation positioning.
- Icons and navigation direction.
- Mixed Persian text, numeric values and identifiers.
- Responsive behavior.
- No unintended horizontal page scrolling.

### Visual consistency

- Existing Tooba design system.
- Existing accepted campaign visual style.
- Clear business-facing terminology.
- Compact summaries.
- Progressive disclosure of complex settings.
- No excessive nested cards.
- No unnecessary technical identifiers in primary labels.
- Usable empty, incomplete, valid, invalid and pending states.

## 12. Architecture restrictions

Strict design-only scope.

Allowed:

- Existing preview feature.
- Preview-only models.
- Clearly marked fixtures.
- Shared localization resources.
- Focused preview tests.
- Design and acceptance documentation.

Forbidden:

- Backend production changes.
- API implementation or real integration.
- Database changes.
- Migrations.
- Real campaign persistence.
- Promotion runtime engine.
- Real budget reservation.
- Real wallet or loyalty operations.
- Real pricing, inventory or order connections.
- New production endpoints.
- New branches.
- New worktrees.
- New ports or hosts.
- New databases.
- Docker rebuild.
- Changes to accepted backend modules.
- Bypassing architecture guards.
- Starting S11-B or S12.

No real financial or operational side effects may result from using the preview.

## 13. Verification strategy

After all implementation workstreams are integrated:

1. Review the complete source diff.
2. Verify every approved design decision against the implemented UI.
3. Run frontend typecheck.
4. Run existing focused preview tests and new tests.
5. Run architecture guards.
6. Perform one consolidated frontend build.
7. Serve the updated preview using the existing Next.js environment on port 3000.
8. Perform actual browser acceptance.

Fix the previously identified S11A-03 assertion defect: pass the evaluated Boolean result rather than the Regex object.

Preserve the intent of the test.

Do not weaken tests, guards or assertions to obtain PASS.

Previously documented unrelated architecture debt must remain explicitly identified. No new violations are permitted.

## 14. Acceptance matrix

| ID | Acceptance criterion |
|---|---|
| A01 | Existing campaign design opens successfully |
| A02 | Basic composition checkbox follows approved design |
| A03 | Previously accepted Conditions remain unchanged |
| A04 | Previously accepted Customers remain unchanged |
| A05 | Percentage discount has exactly three targets |
| A06 | Fixed amount has exactly two calculation bases |
| A07 | Individual SetPrice uses explicit Offer selection |
| A08 | Special-price bundle uses shared bundle definition |
| A09 | Automatic same-item gift removed |
| A10 | Explicit product gift works in preview |
| A11 | Gift bundle uses shared bundle |
| A12 | Gift choice design and unavailable states work |
| A13 | Shipping has exactly three modes |
| A14 | Cashback separate from current payable |
| A15 | Loyalty points show platform-wide ownership and pending dependency |
| A16 | Repeat controls follow approved matrix |
| A17 | Funding default and benefit override work |
| A18 | Funding allocation rows can be added and removed |
| A19 | Allocation total validates exactly 100% |
| A20 | Funding agreement pending/error states visible |
| A21 | Funding budget summary is read-only |
| A22 | Campaign budget design works |
| A23 | Usage limits design works |
| A24 | Seller/funder limits separated from contractual limits |
| A25 | Limit-exceeded scenarios visible |
| A26 | Simulator sample customer and basket controls work |
| A27 | All 20 simulator scenarios available |
| A28 | True/False/Unknown visually distinct |
| A29 | Simulator financial summary internally consistent |
| A30 | Payable-before-tax correctly labeled |
| A31 | Stale fixture results cannot misrepresent changed inputs |
| A32 | SingleStore design verified |
| A33 | Marketplace platform design verified |
| A34 | Marketplace seller design verified |
| A35 | Persian RTL verified |
| A36 | English LTR verified |
| A37 | Russian localization verified |
| A38 | Responsive design verified |
| A39 | Shared component compliance verified |
| A40 | Pending policies clearly distinguished |
| A41 | No real API/database mutations |
| A42 | No backend or database changes |
| A43 | Typecheck and focused tests PASS |
| A44 | No new architecture violations |
| A45 | Consolidated frontend build PASS |
| A46 | Existing preview URL opens the new implementation |
| A47 | Commit and remote branch verified |

Report each criterion independently as PASS, FAIL or NOT_RUN.

Do not report PASS without corresponding evidence.

Owner visual approval is not an automated acceptance criterion and remains pending until the owner personally approves.

## 15. Browser evidence

Capture actual browser screenshots of:

- Campaign form overview.
- Benefits tab.
- Percentage/fixed discount forms.
- Individual and bundle special price.
- Gift choice.
- Funding default.
- Funding allocation editor.
- Invalid funding allocation.
- Limits tab.
- Exhausted budget scenario.
- Simulator input and results.
- Unknown condition.
- Multi-seller scenario.
- Marketplace seller edition.
- Persian RTL.
- English and Russian LTR.
- Desktop and narrow viewport layouts.

Store evidence under the existing task evidence convention.

Preserve all previous evidence.

Screenshots must represent the actual running application, not generated mockups.

## 16. Git discipline

Mandatory:

- Work only on `opencode/iso-agents-002`.
- No force push.
- No history rewriting.
- No deletion of previous evidence.
- Keep all completed coherent work committed.
- Push checkpoints before context exhaustion.
- Push final implementation and acceptance evidence.
- Verify final remote SHA using `git ls-remote`.

Do not leave completed changes uncommitted.

If blocked, preserve and push all coherent completed work with an accurate blocker report.

## 17. Final delivery to owner

The final response must prioritize the working browser preview link.

Provide:

**PREVIEW URL:** exact tested URL on existing port 3000.

**OWNER TEST INSTRUCTIONS:** how to open the campaign design, navigate each tab and access the sample scenarios.

**BASELINE SHA**

**FINAL COMMIT SHA**

**REMOTE SHA**

**PUSH STATUS**

**DESIGN IMPLEMENTATION STATUS**

**FRONTEND TYPECHECK**

**FOCUSED TEST RESULTS**

**ARCHITECTURE GUARD RESULTS**

**FRONTEND BUILD RESULT**

**ACCEPTANCE MATRIX:** A01–A47

**BROWSER EVIDENCE PATH**

**CHANGED FILES**

**PENDING BUSINESS POLICIES**

**KNOWN BLOCKERS**

**BACKEND CHANGES: NONE**

**DATABASE CHANGES: NONE**

**REAL INTEGRATIONS: NONE**

**S11-B: NOT STARTED**

## 18. Stop condition

If technical preview acceptance succeeds, final status:

`STOP_FOR_OWNER_VISUAL_UAT`

If any technical acceptance is blocked, report:

`BLOCKED_PREVIEW_ACCEPTANCE`

Do not declare S11-A fully accepted.

Do not start integration.

Do not issue another documentation-only task.

The owner must receive an actual working browser preview for visual inspection.

Implement, verify, commit, push and stop.

MANDATORY AMENDMENT — PROMO-LANG-002
Tooba is a dynamically extensible multilingual platform, not a fixed FA/EN/RU application.

* All registered languages must be supported through the Central Language Registry.
* Adding a new language must not require modifying any Promotion UI component or business model.
* All UI labels, placeholders, tooltips, validation messages, notifications, table headers and simulator explanations must use centralized localization resources.
* Dynamic multilingual campaign content must use registered language IDs, not fixed language properties.
* Direction, calendar, number formatting and currency formatting must follow centralized context.
* Missing translations must use the existing centralized fallback mechanism.
* Do not hard-code supported language lists or language-specific conditions.
* Verify extensibility by registering an additional temporary test language and checking the preview without modifying Promotion components.
* Remove temporary test configuration after verification.
* No backend, API or database changes are authorized.

Add this requirement to the final acceptance matrix:
A48 — Dynamic language extensibility: PASS / FAIL / NOT_RUN.
Commit and push the verification evidence.
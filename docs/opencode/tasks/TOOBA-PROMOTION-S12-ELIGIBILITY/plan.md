# S12 | Campaign eligibility — implementation order for Claude

Branch `opencode/iso-agents-002`. Source review at `2eb8441deac46d89a7f5e3892e21b443e76d4f51`. Preserve newer changes. One backend delivery. Read this once and implement directly. No separate planning, discovery report or intermediate sign-off.

## What ships

A registered, read-only Promotion Application use case `EvaluateCampaignEligibilityBatch` for S13. Accept a trusted commerce context, authenticated customer identity when available, evaluation instant from IClock, purchased line IDs/Offer IDs/quantities and verified delivery/payment selections. Resolve authoritative values server-side. Return stable CampaignId + RevisionId + rule/version identity, decision (True, False, Unknown), reason code, distinct matching line IDs and qualifying quantities, and source versions used. Only True is eligible. Keep separate rules distinguishable without emitting duplicate campaign awards. No reward math, checkout wiring, activation changes, new HTTP endpoint, UI, or writes during evaluation.

## Source decisions

Paths relative to src/backend/Modules/Promotion/Tooba.Promotion.*.

- Infrastructure/Directories/ScopedPromotionCandidateSource.cs loads schema 0 as a snapshot. Domain/Aggregates/PromotionDefinition.cs also gates activation and eligibility. Leave both intact. Implement a batch candidate reader behind an Application port in the same module. Do not load all schema 1 definitions or remove the execution gate.
- Infrastructure/Directories/CampaignContractStore.cs reads draft version IDs for authoring and uses CampaignConsentScopeSnapshot for participation. Neither latest draft nor a seller-facing summary is an executable rule. Bind CommercialCampaign + CampaignContractRevision to the exact confirmed rule version and customer tree by the existing identity and semantic fingerprint. Reuse the store's canonical fingerprint logic, extract a shared pure helper if required. Never equate RevisionId with PromotionVersionId. Reject missing, ambiguous or changed bindings as Unknown. If no durable binding exists, report that concrete dependency and keep execution closed. Do not invent S14 publication or claim S11 closure.
- Domain/Aggregates/PromotionConditionNode.cs and Domain/ValueObjects/Promotion{Scalar,ReferenceSet,ProductQuantity,SalePrice}Operands.cs define stored semantics. Dispatch by validated family, fact and operator. Follow COMPOSABLE-PROMOTION-ENGINE.md §12 for COND-01…19, preserving newer typed S11 representations below. No new condition registry, duplicate editor or schema renumbering.
- Reuse existing CampaignCustomerEligibilityPolicy and AudienceMembershipDirectory through owner contracts. Use existing module DI, CQRS, permissions, eight architecture guards and edition provider. No cross-module SQL or new source of business truth.

## Execution path

**Select candidates in the database.** Filter active lifecycle, effective window, authorized tenant/edition, owner, participation, market and currency before materialization. Respect platform-wide scope and explicit seller exclusions. SingleStore uses its real scope. Marketplace cannot borrow a different seller’s facts. Use indexed version/node/set/member lookups against distinct input keys. Retain candidates with unrestricted scope, negative branches or OR alternatives when positive membership alone cannot prove rejection. Never truncate results silently. Use existing indexes first. Add only a necessary missing lookup index through the normal migration path, never reapply existing migrations.

**Load once per batch.** Project required nodes, selection sets, matching members and customer targets for candidate versions in sets. Deduplicate fact requests by owner, context, identity and window. Fetch through bulk owner contracts only. Evaluate in memory without I/O inside line, campaign or predicate loops. Do not expand dynamic scope into the catalog. Missing owner capabilities must produce explicit Unknown for affected predicates and a named delivery gap. A fake implementation or permanent Unknown is not completion.

**Evaluate a pure typed tree.** For all, False dominates, otherwise Unknown dominates True. For any, True dominates, otherwise Unknown dominates False. NOT preserves Unknown. Reject invalid trees, unsupported operands and stale references without allowing an inverted match. Apply exclusions before inclusion. A missing mandatory authorization or invalid scope blocks the entire candidate independently of OR. Evaluate related item leaves on the same authorized Offer, then aggregate qualifying rows once by line ID. Keep cart-wide facts independent of item filters.

| Stored condition | Required semantics |
|---|---|
| COND-01–07 and S11 item scope | Offer, product, variant, brand, category with optional descendants, seller, market and currency from actual owner facts. Preserve direct/dynamic selection, all_of and exact bundle_revision binding. Never combine brand on one line with category on another. |
| offer_sale_price | Use the same Offer’s authoritative pre-promotion price and exact currency. Preserve ne and inclusive between, decimal precision, no rounding or FX. |
| COND-08–10 | Use Order’s successful purchase facts for the configured platform/seller and all/days/dates window. First purchase requires known empty history. Count distinct orders. For spend deduct attributed returns and use historical purchase-time conversion to the requested basis, including returns at original basis. Missing required rate or undefined order status mapping is Unknown. Do not invent a return policy. |
| COND-11–14 | Authorized cart merchandise amount before campaign adjustments excluding shipping/tax, actual line count, total purchased quantity and normalized weight. Respect g/kg and valid UOM precision. Never count gifts. |
| COND-15–18 | Shipping equality compares the exact selected set, in means intersection, not_in means disjoint. Payment uses verified method IDs. Weekday and clock_range use commerce timezone and support midnight crossing. Missing selection or timezone is Unknown when needed. |
| COND-19 and product_qty | Keep qualifying_quantity as the stored aggregate over selected products/variants. For product_qty sum purchased quantities by required ProductId across eligible lines, then require every distinct product to meet its own minimum. Enforce 1–40 unique positive requirements. No substitution by excess units of another product. |
| Customer audience | Direct customer, current level and concurrent current groups in exact owner scope. Preserve explicit all/any, exclusions win, retired or foreign references never broaden eligibility. |

## Acceptance and handoff

Use focused backend assertions in the existing test project, reusing coverage. Check the real registered path from persisted selection to decision with a controlled fixture. No activation workaround. The following outcomes define acceptance.

- Each approved condition has a matching and nonmatching case and missing required facts cannot qualify through negation. An unbound revision or a later edited draft cannot silently change a confirmed decision.
- A customer in retail and wholesale matches either once, loses only retail on removal, fails an explicit both requirement after removal, and is denied when excluded. Another seller’s membership cannot qualify.
- A basket with A×10 and B×20 has 2 rows and 30 units. A≥11 AND B≥19 fails. A≥10 AND B≥20 passes. Splitting A across two lines preserves totals. A gift cannot fill a shortfall. Separate lines cannot jointly satisfy a same-Offer price and product check.
- Known zero history and unavailable history differ. Missing historical FX never becomes zero. A 22:00–02:00 window includes 01:00 and excludes noon. Shipping {A,B} fails equality with {A} and matches inclusion of A.
- Compare one line with 40 in the same scope within one batch limit. Query and owner-call counts must not grow per line or campaign. Inspect the candidate query plan on representative available data for indexed access. No catalog scan or per-item full rule scan. Legacy schema 0 remains unchanged.
- Run only affected build, focused checks and required scoped guards. No browser, screenshots, video, evidence files, benchmark project, full regression, unrelated cleanup or extra documentation. No local deployment or port changes.

Commit only implementation and focused checks on the existing branch, push without force and verify remote SHA. Return SHA, build/check counts and concrete remaining gaps only. If a required owner contract is absent, complete the independent code and push it, identify the missing contract and affected predicates, and do not claim full acceptance. No S13 work.

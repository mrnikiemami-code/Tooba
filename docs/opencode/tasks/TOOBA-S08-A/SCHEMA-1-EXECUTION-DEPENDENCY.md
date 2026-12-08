# S08-A — schema-1 checkout execution is an explicit architectural dependency

Date: 2026-12-09. Branch: `opencode/iso-agents-002`. Status: dependency recorded, not a PASS.

## Decision

The P0 architecture intentionally disables economic execution for `RuleSchemaVersion = 1` campaign
rules. S08-A keeps that boundary intact and delivers only the typed customer-targeting foundation that
a future composable engine will consume. Schema-1 checkout execution is therefore recorded as an
explicit architectural dependency of a later package, not as delivered capability.

Guards preserved (unchanged in this package):

| Guard | Location | Behavior |
| --- | --- | --- |
| `IsEffectiveAt` | `PromotionDefinition` | requires `RuleSchemaVersion == 0 && Status == Active` |
| `IsEligible` | `PromotionDefinition` | returns `false` for any schema ≠ 0 |
| `ComputeDiscount` | `PromotionDefinition` | returns `0m` for any schema ≠ 0 |
| `RequireLegacyMutation` | `PromotionDefinition` | throws `promotion.mutation.rejected` for schema ≠ 0 |
| Candidate source | `ScopedPromotionCandidateSource` | reads only `RuleSchemaVersion == 0` rows |
| Decision engine | `PromotionDecisionEngine` | filters time/attribute eligibility first, so schema-1 rules never reach the audience owner |

`PromotionDefinition.CreateCampaignRuleDraft` remains the only path that stamps `CampaignId`, and it
always produces a schema-1 rule. That is why a persisted typed campaign tree is reachable (authoring,
admission, persistence, runtime source) while the same rule is never economically executed.

## What S08-A delivers on the schema-1 side (non-executable)

- Typed target tree domain + persistence (`campaign_customer_target_trees`, one row per campaign).
- Owner-side admission of `membership_level` / `customer_group` leaves at save (`ICampaignCustomerMembershipAdmission`).
- Explicit campaign market scope (`CommercialCampaign.Market`, bound once on first typed save, `ck_commercial_campaigns_market`).
- Runtime targeting source and eligibility policy (`ICampaignCustomerTargetingSource`, `ICampaignCustomerEligibilityFactory`,
  `ICampaignCustomerEligibilityPolicy`) that reads only the campaign-owned tree and proves one buyer through the
  CustomerAudience owner contract (`ICustomerAudienceMembershipEligibility`) — no cross-module SQL.
- CustomerAudience owner implementation `AudienceMembershipDirectory` (active master + open membership period,
  exact tenant/market/seller/kind scope; unknown or foreign scope is "not a member").
- Legacy `RuleSchemaVersion = 0` promotions keep their original evaluation behavior (`UnconstrainedPromotionTargeting`
  in test/foundation hosts returns a null policy).

## What is NOT delivered (dependency for a later package)

1. Re-enabling economic execution for schema-1 rules (activation, eligibility, discount, redemption paths).
2. Composable economic engine evaluation (conditions, reward composition, qualifying quantity) for campaign rules.
3. Checkout integration of schema-1 totals: `CheckoutPromotionEvaluationRequest` / result shapes were deliberately
   left at their original arity; no buyer level/group facts are plumbed through Order/Pricing checkout.
4. A decision on how the checkout boundary supplies buyer identity for typed targeting (currently `CustomerPartyId`
   from the existing 13-argument request only).

These are guarded by the table above; none is claimed as passing or complete.

## Verification evidence for this package

Executed 2026-12-09 (worktree `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`):

- `dotnet build src/backend/Tooba.slnx` → `Build succeeded. 0 Error(s)`.
- `dotnet test Tooba.Promotion.Tests` → `Passed! Failed: 0, Passed: 139, Skipped: 5, Total: 144`.
- `dotnet test Tooba.CustomerAudience.Tests` → `Passed! Failed: 0, Passed: 52, Skipped: 20, Total: 72`.
- `dotnet test Tooba.Host.Tests` (PromotionPanel, PromotionFoundation, MerchandisingCampaignFoundation, W1/W3 guards)
  → `Passed: 20, Failed: 1`. The single failure is `MerchandisingCampaignFoundationTests` assertion 17
  (`PriceQualifierKind` expected `["Base"]`, actual `["Base","MerchandisingCampaign"]`), introduced by branch
  commit `a1d77e3fc` (Pricing workstream) against a stale foundation assertion; it is unrelated to S08-A and is
  reported here rather than waived or edited.

Services: Host `http://localhost:5088/health` → 200; Next `http://localhost:3000` → 308 (redirect, serving).

## Fixed during S08-A runtime verification

`CampaignCustomerTargetingPolicy.ReadValidated` deserialized persisted trees with default options while
`CampaignCustomerTargetTree` writes camelCase (`JsonSerializerDefaults.Web`), so any saved tree failed
validation on read. The reader now uses the same web shape (case-insensitive), matching the aggregate contract.
`ReadAsync` was also reduced to the single-row read it already was (no wrapping transaction), which is
consistent with every other single-row targeting read and lets the in-memory runtime integration tests exercise
the real persisted row.

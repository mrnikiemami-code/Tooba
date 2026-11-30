# 06 — Versioned inter-module contracts

Contract types live in `src/backend/Modules/Promotion/Tooba.Promotion.Contracts`. Nothing outside that
project may reference `Tooba.Promotion.Domain` or `Tooba.Promotion.Infrastructure`. The 5 existing
contract files stay valid; everything below is additive.

## Versioning law

| Rule | Consequence |
| --- | --- |
| A contract version is a major number in the namespace or type name (`V1`, `V2`), never a mutable type | consumers compiled against V1 keep working |
| Additive-only inside a major | new optional members with defaults, new records, new enum members **only if** every consumer has a defined default branch |
| Removing or narrowing a member requires a new major plus a deprecation window | V1 is served by projecting V2, not by branch-duplicating logic |
| Enum members are never renumbered | persisted numeric values are permanent |
| Every contract record is immutable and carries no behaviour | serialisation-safe across HTTP/gRPC/outbox |

## C1 — Evaluation (Checkout / Pricing composition → Promotion)

```csharp
namespace Tooba.Promotion.Contracts.Evaluation.V2;

public sealed record PromotionEvaluationRequest(
    Guid TenantId,
    string Market,
    string SalesChannel,
    string Currency,
    DateTimeOffset At,
    Guid? CustomerPartyId,
    Guid? OrganizationPartyId,
    string? CouponCode,
    IReadOnlyList<PromotionEvaluationLine> Lines,
    PromotionShippingFacts? Shipping,
    string? PaymentMethodCode,
    string IdempotencyKey,
    EvaluationMode Mode);          // Preview | Authoritative

public sealed record PromotionEvaluationLine(
    Guid OfferId, Guid CatalogVariantId, Guid? CategoryId, Guid? BrandId,
    Guid SellerPartyId, decimal Quantity, Money BaseTaxExclusiveAmount,
    decimal TaxExclusiveLineTotal, int LineNumber);

public sealed record PromotionEvaluationResult(
    Money TotalCustomerBenefit,
    Money PostDiscountTaxExclusiveAmount,
    IReadOnlyList<AppliedPromotion> Applied,
    IReadOnlyList<RejectedPromotion> Rejected,
    IReadOnlyList<GrantedGiftLine> Gifts,
    Money PostDiscountShippingCharge,
    PromotionEvaluationEvidence Evidence);

public interface IPromotionEvaluationPort
{
    Task<PromotionEvaluationResult> EvaluateAsync(PromotionEvaluationRequest request, CancellationToken ct);
}
```

`EvaluationMode.Preview` never claims, never reserves, never decrements budget; it is what Cart and
Admin simulation use. `EvaluationMode.Authoritative` requires a claim and is what Checkout uses.

`Money` is declared once in `Tooba.Promotion.Contracts` as
`readonly record struct PromotionMoney(decimal Amount, string CurrencyCode)` (single money type; no second name), with the same rounding law as Pricing:
`decimal.Round(amount, Scale(currency), MidpointRounding.AwayFromZero)`.

**Why not reuse Pricing's `Money`.** Verified in source: `Money` is
`Tooba.Pricing.Domain.ValueObjects.Money` (`src/backend/Modules/Pricing/Tooba.Pricing.Domain/ValueObjects/Money.cs:9`)
— it lives in Pricing's *Domain* assembly, not in `Tooba.BuildingBlocks`, and it wraps
`AuthoredCurrency`, another Pricing-domain type. A Promotion type cannot reference it without
violating the module boundary that `04-MODULE-OWNERSHIP-DEPENDENCY-MAP.md` enforces, and moving it
into the shared kernel would refactor Pricing, which is outside this P0's authority.

Verified currency scale rule (from `AuthoredCurrency.Scale`,
`src/backend/Modules/Pricing/Tooba.Pricing.Domain/ValueObjects/AuthoredCurrency.cs`): `IRR`, `JPY`,
`KRW` have scale 0; every other currency has scale 2. `TMN`, `IRT` and `TOMAN` are explicitly
**rejected** as currencies — the design must not introduce a toman display unit. Promotion mirrors
this exact scale table so a discount and a base price can never disagree about precision.

So Promotion owns an equivalent money primitive with identical semantics, and the Checkout/Pricing
composition adapter converts at the boundary. The alternative — promoting one shared `Money` into
`Tooba.BuildingBlocks` and refactoring Pricing onto it — is a legitimate but larger option and is
recorded as an architect decision in `09-DECISION-CLOSURE-REGISTER.md`, not taken unilaterally here.

## C2 — Claim (Checkout/Order → Promotion)

```csharp
public interface IPromotionClaimPort
{
    Task<PromotionClaim> ReserveAsync(PromotionClaimRequest request, CancellationToken ct);
    Task CommitAsync(Guid claimId, Guid orderId, CancellationToken ct);
    Task ReleaseAsync(Guid claimId, ReleaseReason reason, CancellationToken ct);
}

public enum ReleaseReason { Cancelled, PaymentFailed, Expired, Superseded }
public enum ClaimState { Reserved, Committed, Released, Expired }
```

Idempotency: `PromotionClaimRequest.IdempotencyKey` is supplied by the caller and unique per tenant.
Re-issuing the same key returns the existing claim (same state, same claim id) — never a second
reservation, never an error. `ReserveAsync` on an exhausted limit returns a `ClaimRejected` result
with a typed reason; it does not throw.

## C3 — Customer history (read-only, Party/Order → Promotion)

```csharp
public interface ICustomerHistoryFactsReader
{
    Task<CustomerHistoryFacts?> GetAsync(Guid tenantId, Guid customerPartyId, CancellationToken ct);
}

public sealed record CustomerHistoryFacts(
    int LifetimeOrderCount,
    Money LifetimeSpend,
    Guid? MembershipTierId,
    bool HasPriorUsageOf(Guid promotionId, DateTimeOffset since));
```

Promotion never queries the Order database. First-purchase (P0-23) and loyalty tier (P0-27)
eligibility resolve through this contract only. If the reader is unavailable during an
**authoritative** evaluation, the result fails closed with `PromotionUnavailable` — it does not
assume "customer is new".

## C4 — Referral (Party/Identity → Promotion)

```csharp
public interface IReferralFactsReader
{
    Task<ReferralFacts?> GetAsync(Guid tenantId, Guid customerPartyId, CancellationToken ct);
}
public sealed record ReferralFacts(Guid ReferralId, Guid ReferrerPartyId, bool IsConfirmed, DateTimeOffset ConfirmedAt);
```

Referral reward (P0-28) produces **two** reward allocations with distinct recipients. This is the only
contract whose reward output is multi-recipient, and it is why `AppliedPromotion` carries
`IReadOnlyList<BeneficiaryAllocation>` rather than a single customer amount.

## C5 — Inventory / Fulfillment facts (gifts and shipping)

```csharp
public interface IGiftAvailabilityProbe
{
    Task<GiftAvailability> ProbeAsync(Guid tenantId, Guid variantId, decimal qty, CancellationToken ct);
}
public sealed record GiftAvailability(bool IsAvailable, decimal AvailableQuantity);

public interface IShippingRateFactsReader
{
    Task<ShippingRateFacts> GetAsync(Guid tenantId, ShippingQuoteRef quote, CancellationToken ct);
}
public sealed record ShippingRateFacts(Guid QuoteRef, Money CustomerShippingCharge, string MethodCode, string ZoneCode);
```

Gift rewards must be **probed before they are granted**; an unavailable gift makes that reward not
apply (recorded as `GiftUnavailable`) rather than granting a phantom line. The shipping promotion
reduces `CustomerShippingCharge` and never touches the carrier raw rate (§V).

## C6 — Merchandising reference (unchanged)

`IMerchandisingCampaignDirectory` and the `AMAZING` system type keep their current shape. A
merchandising campaign that needs a price effect must reference a `PromotionId`; it may not carry its
own discount arithmetic. The existing `CampaignCartPriceAuthority` adapter becomes an *evaluation
caller*, not a second engine.

## C7 — Admin / Seller application contracts

Existing `Get/List` queries keep their shapes. Additive additions for the new surface:

| Contract | Adds |
| --- | --- |
| `IPromotionVersionAdminContract` | get working draft/revision, publish revision (immutable snapshot), list revisions |
| `IPromotionSimulationContract` | run `EvaluationMode.Preview` against a supplied cart fixture, return the same `PromotionEvaluationResult` shape as production so the simulator cannot drift from real evaluation |
| `IPromotionTemplateContract` | list the 35 pattern templates and instantiate a draft from one |
| `ICampaignBudgetAdminContract` | read budget/quota state, set a limit, read consumption |

The simulator must call the **same** evaluation path as checkout in `Preview` mode. A separate
simulation calculator is forbidden — that is how simulators start lying.

## C8 — Legacy `ICheckoutPromotionPort` (v1) compatibility

`ICheckoutPromotionPort` and `CheckoutPromotionContracts.cs` today carry a flat single-line request
and return `DiscountAmount`, `PostDiscountTaxExclusiveAmount`, `Applied[]`, `RejectionReasons[]`.

Compatibility rule: `ICheckoutPromotionPort` is retained and implemented by an adapter. The v1 types
are not edited. The existing tests
(`PromotionBatchEvaluationTests`, `PromotionCqrsNormalizationTests`, `PromotionArchitectureGuardTests`)
must stay green unchanged — that is the legacy-compatibility proof.

**The v1 port has two callers with different semantics, verified in source.** This was corrected after
the security review:

| Caller | Location | What it is |
| --- | --- | --- |
| Storefront composition | `src/backend/Modules/Catalog/Tooba.Catalog.Infrastructure/Storefront/StorefrontComposer.cs:1071` | called **once per product card** to render a discount label; passes quantity 1, `At: now`, a real `categoryId`, channel `"storefront"` |
| Checkout | `src/backend/Modules/Order/Tooba.Order.Infrastructure/Checkout/Persistence/CheckoutDirectory.Reservations.cs` (per line) | authoritative money for payable |

A single v1 adapter cannot infer which caller it serves, so **v1 maps to `EvaluationMode.Preview`
unconditionally** — it never claims, never reserves, never decrements a budget. This is both safe for
the listing-page caller (which must never consume capacity, or browsing would drain campaign budgets)
and behaviourally identical to today, because today the redemption ledger is a literal no-op
returning `true` and therefore nothing observable changes.

Authoritative claiming is therefore **not** obtained by calling v1. It is obtained by the checkout path
calling `IPromotionClaimPort` (C2) explicitly during implementation. The mapping is:
v1 → Preview, always; claims → C2, from checkout only; the storefront is structurally incapable of
claiming because it has no claim port reference.

Any future adapter that maps v1 to `Authoritative` is a defect: it would mint a claim per product card
on a listing page.

## C9 — Publish authority (fix 4: closes SEC-01 at the contract, not in prose)

Publishing is the moment a funding split becomes economically binding, so it is an authorised act with a
named actor, not an unauthenticated write.

```csharp
public interface IPromotionVersionAdminContract
{
    Task<Guid> CreateDraftAsync(CreateDraftRequest request, ActorContext actor, CancellationToken ct);
    Task<RevisionSnapshot> GetRevisionAsync(Guid revisionId, CancellationToken ct);
    Task<IReadOnlyList<RevisionSnapshot>> ListRevisionsAsync(Guid ruleId, CancellationToken ct);
    Task<Guid> PublishAsync(Guid revisionId, ActorContext actor, CancellationToken ct);   // actor is required
    Task PauseAsync(Guid revisionId, string reason, ActorContext actor, CancellationToken ct);
    Task ArchiveAsync(Guid revisionId, ActorContext actor, CancellationToken ct);
}

public readonly record struct ActorContext(Guid ActorId, Guid? TenantId, Guid? SellerPartyId, bool IsPlatformAdmin);
```

`PublishAsync` performs, in order and all-or-nothing:

1. **Authorisation.** `IAuthorizationGuard.EnsureCanAsync(ActorContext, PromotionPermission.PublishRevision, revisionId)`.
   The implied relation is `promotion:revision#publisher` and `promotion#owner`. A seller-scoped actor is
   rejected unless `revision.scope_seller_party_id == actor.SellerPartyId`.
2. **Funding-owner check.** Every attached `campaign_budget` must satisfy
   `budget.owner_kind = 'platform' ? actor.IsPlatformAdmin : budget.owner_party_id == actor.SellerPartyId`.
   A funding share naming the platform or a partner requires `actor.IsPlatformAdmin`.
3. **Validation.** Tree bounds, benefit set, tier bounds, funding shares summing to 1, limit sanity.
4. **Optimistic concurrency** on the rule's revision number, then the immutable freeze.

A permission that is only checked in the UI is not a permission. `OpenPromotionUseCaseGuard` — today a
`Task.CompletedTask` stub — is the seam this replaces; until it is implemented, publish must fail closed.

## C10 — Contract type definitions (fix 13)

These types are referenced by the contracts above and were previously undeclared. One money type, one
name: `Money`, declared once in `Tooba.Promotion.Contracts` (§C1), identical in rounding law to Pricing's
type and converted at the composition boundary.

```csharp
public readonly record struct PromotionMoney(decimal Amount, string CurrencyCode);   // the ONE money type

public enum EvaluationMode { Preview, Authoritative }

public sealed record PromotionShippingFacts(
    Guid QuoteRef, int MethodCode, string ZoneCode, PromotionMoney CustomerShippingCharge);

public sealed record GiftCandidates(IReadOnlyList<GiftCandidate> Items, int MaxSelection);
public sealed record GiftCandidate(Guid OfferId, Guid VariantId, PromotionMoney? ReferencePrice);

public sealed record AppliedBenefit(
    Guid RuleId, Guid RevisionId, BenefitKind Kind, string ApplicationOrder,
    PromotionMoney BenefitAmount, IReadOnlyList<BenefitAllocation> Allocations);

public sealed record BenefitAllocation(
    int LineNumber, Guid OfferId, Guid SellerPartyId, decimal Quantity,
    PromotionMoney PreBenefitAmount, PromotionMoney BenefitAmount,
    IReadOnlyList<BeneficiaryAllocation> Funding);

public sealed record BeneficiaryAllocation(FundingParty Party, decimal Ratio, PromotionMoney Amount);
public enum FundingPartyKind { Seller, Platform, Partner }
public sealed record FundingParty(FundingPartyKind Kind, Guid? PartyId);

public sealed record GrantedGiftLine(Guid OfferId, Guid VariantId, decimal Quantity, GiftGrantState State);
public enum GiftGrantState { Granted, PendingSelection, Unavailable }

public sealed record RejectedRule(Guid RuleId, Guid RevisionId, string ReasonCode, string FailedAxis);

public sealed record ConflictResolutionRecord(
    IReadOnlyList<RankedCandidate> Ranking, Guid? WinnerRuleId, string PolicyOutcome);
public sealed record RankedCandidate(Guid RuleId, Guid RevisionId, int Priority, PromotionMoney? Benefit);

public sealed record PromotionEvaluationEvidence(
    string EvaluationHash, string SnapshotHash, DateTimeOffset EvaluatedAtUtc,
    IReadOnlyList<AppliedBenefit> Benefits,
    IReadOnlyList<RejectedRule> Rejected,
    IReadOnlyList<ConflictResolutionRecord> Conflicts,
    IReadOnlyList<UnknownFact> Unknowns);
public sealed record UnknownFact(string PredicateFamily, string PredicateFact, string Reason);

public sealed record PromotionClaim(Guid ClaimId, ClaimState State, string IdempotencyKey, DateTimeOffset ExpiresAtUtc);
public sealed record PromotionClaimRequest(
    Guid TenantId, Guid RevisionId, string IdempotencyKey,
    Guid? CustomerPartyId, Guid? OrganizationPartyId, Guid? SellerPartyId,
    string Market, string SalesChannel, string Currency, PromotionMoney AuthorizedBenefit);

public sealed record ClaimRejected(string ReasonCode, string ScopeKind, Guid? ScopeId);

public sealed record PromotionClaimOutcome(bool Succeeded, PromotionClaim? Claim, ClaimRejected? Rejected);
```

`PromotionClaimRequest.AuthorizedBenefit` is the intent fingerprint: a repeated key with a **different**
amount is a conflict, not a replay. `EvaluationMode.Preview` never produces a claim.

## Error contract

`PromotionErrorCodes` gains codes; existing codes never change value. New codes are grouped:

| Group | Examples |
| --- | --- |
| evaluation | `EvaluationUnavailable`, `ConflictPolicyFailClosed`, `NoPromotionMatched` |
| eligibility | `EligibilityFailed.<Axis>`, `CurrencyMismatch`, `TenantMismatch` |
| reward | `GiftUnavailable`, `RewardTargetEmpty`, `RewardExceedsBase` |
| claim | `ClaimRejected.LimitReached`, `ClaimRejected.BudgetExhausted`, `ClaimConflict` |
| rule config | `ConditionTreeTooDeep`, `ConditionTreeTooLarge`, `ConditionGroupEmpty`, `PredicateUnknown` |
| publish | `VersionAlreadyPublished`, `InvalidTierRange`, `FundingSplitInvalid` |

Every rejection carries a machine code plus the axis that failed, so the UI can render a precise
reason in Persian and English from the DB-driven language registry rather than a hardcoded string.

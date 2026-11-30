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

`Money` is `PromotionMoney(decimal Amount, string CurrencyCode)` declared in
`Tooba.Promotion.Contracts.Evaluation.V2`, with the same rounding law as Pricing:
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
| `IPromotionVersionAdminContract` | get working version, publish version (immutable snapshot), list versions |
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

using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Application.Promotions;
using Tooba.Promotion.Application.Promotions.Ports;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Application.Checkout;
using Tooba.Promotion.Contracts.Merchandising;
using Tooba.Promotion.Domain.Events;
using Tooba.Promotion.Domain.Merchandising;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>
/// مالک schema promotion: تعریف، فعال‌سازی و ارزیابی قطعی. Pricing را بازنویسی نمی‌کند.
/// نقض قاعده با کد پایدار نوع‌دار اعلام می‌شود — نه با متن و نه با heuristic روی Message.
/// </summary>
public sealed class PromotionDirectory : IPromotionDirectory
{
    private readonly PromotionDbContext _db;
    private readonly IPromotionUseCaseGuard _guard;
    private readonly IPromotionRedemptionLedger _ledger;
    private readonly IPromotionCandidateSource _candidates;
    private readonly ICampaignCustomerEligibilityFactory _targeting;
    private readonly IClock _clock;
    private readonly IIdGenerator _ids;

    /// <summary>
    /// دایرکتوری را به schema promotion وصل می‌کند.
    /// </summary>
    public PromotionDirectory(
        PromotionDbContext db,
        IPromotionUseCaseGuard guard,
        IPromotionRedemptionLedger ledger,
        IClock clock,
        IIdGenerator ids,
        IPromotionCandidateSource candidates,
        ICampaignCustomerEligibilityFactory targeting)
    {
        _db = db;
        _guard = guard;
        _ledger = ledger;
        _candidates = candidates;
        _targeting = targeting;
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
        ArgumentNullException.ThrowIfNull(ids);
        _ids = ids;
    }

    /// <inheritdoc />
    public async Task<PromotionReference> CreateAsync(
        string name,
        int priority,
        DateTimeOffset effectiveFrom,
        DateTimeOffset? effectiveTo,
        PromotionStackingPolicy stackingPolicy,
        PromotionDiscountKind discountKind,
        decimal percentageRate,
        decimal fixedAmount,
        string? fixedAmountCurrency,
        string? couponCode,
        Guid? offerId,
        Guid? catalogVariantId,
        Guid? categoryId,
        Guid? sellerPartyId,
        string? market,
        string? salesChannel,
        string? currency,
        Guid? customerPartyId,
        Guid? organizationPartyId,
        int? minimumQuantity,
        decimal? minimumSubtotal,
        CancellationToken cancellationToken)
    {
        await _guard.EnsureCanMutateAsync(cancellationToken);
        var promotion = PromotionDefinition.Create(_ids.NewId(),
            name,
            priority,
            effectiveFrom,
            effectiveTo,
            stackingPolicy,
            discountKind,
            percentageRate,
            fixedAmount,
            fixedAmountCurrency,
            couponCode,
            offerId,
            catalogVariantId,
            categoryId,
            sellerPartyId,
            market,
            salesChannel,
            currency,
            customerPartyId,
            organizationPartyId,
            minimumQuantity,
            minimumSubtotal,
            _clock.UtcNow);
        _db.Promotions.Add(promotion);
        await _db.SaveChangesAsync(cancellationToken);
        _candidates.Invalidate();
        return ToReference(promotion);
    }

    /// <inheritdoc />
    public async Task ActivateAsync(Guid promotionId, CancellationToken cancellationToken)
    {
        await _guard.EnsureCanMutateAsync(cancellationToken);
        var promotion = await _db.Promotions.SingleAsync(x => x.PromotionId == promotionId && x.RuleSchemaVersion == 0, cancellationToken);
        promotion.Activate(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        _candidates.Invalidate();
    }

    /// <inheritdoc />
    public async Task ChangeAsync(Guid promotionId, string name, int priority, CancellationToken cancellationToken)
    {
        await _guard.EnsureCanMutateAsync(cancellationToken);
        var promotion = await _db.Promotions.SingleAsync(x => x.PromotionId == promotionId && x.RuleSchemaVersion == 0, cancellationToken);
        promotion.Change(name, priority, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        _candidates.Invalidate();
    }

    /// <inheritdoc />
    public async Task ExpireAsync(Guid promotionId, CancellationToken cancellationToken)
    {
        await _guard.EnsureCanMutateAsync(cancellationToken);
        var promotion = await _db.Promotions.SingleAsync(x => x.PromotionId == promotionId && x.RuleSchemaVersion == 0, cancellationToken);
        promotion.Expire(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        _candidates.Invalidate();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PromotionReference>> ListBySellerAsync(
        Guid? tenantId,
        Guid sellerPartyId,
        CancellationToken cancellationToken)
    {
        _ = tenantId;
        var rows = await _db.Promotions.AsNoTracking()
            .Where(x => x.SellerPartyId == sellerPartyId && x.RuleSchemaVersion == 0)
            .OrderByDescending(x => x.UpdatedAt)
            .ThenBy(x => x.PromotionId)
            .ToListAsync(cancellationToken);
        return rows.Select(ToReference).ToList();
    }

    /// <inheritdoc />
    public async Task<PromotionReference?> GetForSellerAsync(
        Guid? tenantId,
        Guid sellerPartyId,
        Guid promotionId,
        CancellationToken cancellationToken)
    {
        _ = tenantId;
        var promotion = await _db.Promotions.AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.PromotionId == promotionId && x.SellerPartyId == sellerPartyId && x.RuleSchemaVersion == 0,
                cancellationToken);
        return promotion is null ? null : ToReference(promotion);
    }

    /// <inheritdoc />
    public async Task<PromotionReference> CreateForSellerAsync(
        Guid? tenantId,
        Guid sellerPartyId,
        string name,
        DateTimeOffset effectiveFrom,
        DateTimeOffset? effectiveTo,
        PromotionDiscountKind discountKind,
        decimal percentageRate,
        decimal fixedAmount,
        string? fixedAmountCurrency,
        string? couponCode,
        decimal? minimumSubtotal,
        CancellationToken cancellationToken)
    {
        _ = tenantId;
        if (sellerPartyId == Guid.Empty)
        {
            throw new ContractOperationException(PromotionErrorCodes.MutationRejected);
        }

        return await CreateAsync(
            name,
            priority: 100,
            effectiveFrom,
            effectiveTo,
            PromotionStackingPolicy.Exclusive,
            discountKind,
            percentageRate,
            fixedAmount,
            fixedAmountCurrency,
            couponCode,
            offerId: null,
            catalogVariantId: null,
            categoryId: null,
            sellerPartyId,
            market: null,
            salesChannel: null,
            currency: discountKind == PromotionDiscountKind.FixedAmountOff
                ? (fixedAmountCurrency ?? "IRR")
                : null,
            customerPartyId: null,
            organizationPartyId: null,
            minimumQuantity: null,
            minimumSubtotal,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<PromotionReference> UpdateForSellerAsync(
        Guid? tenantId,
        Guid sellerPartyId,
        Guid promotionId,
        string name,
        DateTimeOffset effectiveFrom,
        DateTimeOffset? effectiveTo,
        PromotionDiscountKind discountKind,
        decimal percentageRate,
        decimal fixedAmount,
        string? fixedAmountCurrency,
        string? couponCode,
        decimal? minimumSubtotal,
        CancellationToken cancellationToken)
    {
        _ = tenantId;
        await _guard.EnsureCanMutateAsync(cancellationToken);
        var promotion = await RequireOwnedAsync(sellerPartyId, promotionId, cancellationToken);
        promotion.UpdateEditableFields(
            name,
            effectiveFrom,
            effectiveTo,
            discountKind,
            percentageRate,
            fixedAmount,
            fixedAmountCurrency,
            couponCode,
            minimumSubtotal,
            _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        _candidates.Invalidate();
        return ToReference(promotion);
    }

    /// <inheritdoc />
    public async Task ActivateForSellerAsync(
        Guid? tenantId,
        Guid sellerPartyId,
        Guid promotionId,
        CancellationToken cancellationToken)
    {
        _ = tenantId;
        await _guard.EnsureCanMutateAsync(cancellationToken);
        var promotion = await RequireOwnedAsync(sellerPartyId, promotionId, cancellationToken);
        promotion.Activate(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        _candidates.Invalidate();
    }

    /// <inheritdoc />
    public async Task DeactivateForSellerAsync(
        Guid? tenantId,
        Guid sellerPartyId,
        Guid promotionId,
        CancellationToken cancellationToken)
    {
        _ = tenantId;
        await _guard.EnsureCanMutateAsync(cancellationToken);
        var promotion = await RequireOwnedAsync(sellerPartyId, promotionId, cancellationToken);
        promotion.Expire(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        _candidates.Invalidate();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PromotionReference>> ListForAdminAsync(
        Guid? tenantId,
        Guid? sellerPartyId,
        CancellationToken cancellationToken)
    {
        _ = tenantId;
        var query = _db.Promotions.AsNoTracking().Where(x => x.RuleSchemaVersion == 0);
        if (sellerPartyId is Guid seller && seller != Guid.Empty)
        {
            query = query.Where(x => x.SellerPartyId == seller);
        }

        var rows = await query
            .OrderByDescending(x => x.UpdatedAt)
            .ThenBy(x => x.PromotionId)
            .ToListAsync(cancellationToken);
        return rows.Select(ToReference).ToList();
    }

    /// <inheritdoc />
    public async Task<PromotionReference?> GetForAdminAsync(
        Guid? tenantId,
        Guid promotionId,
        CancellationToken cancellationToken)
    {
        _ = tenantId;
        var promotion = await _db.Promotions.AsNoTracking()
            .SingleOrDefaultAsync(x => x.PromotionId == promotionId && x.RuleSchemaVersion == 0, cancellationToken);
        return promotion is null ? null : ToReference(promotion);
    }

    /// <inheritdoc />
    public async Task DeactivateForAdminAsync(
        Guid? tenantId,
        Guid promotionId,
        CancellationToken cancellationToken)
    {
        _ = tenantId;
        await _guard.EnsureCanMutateAsync(cancellationToken);
        var promotion = await _db.Promotions.SingleOrDefaultAsync(
            x => x.PromotionId == promotionId,
            cancellationToken)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
        promotion.Expire(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        _candidates.Invalidate();
    }

    /// <inheritdoc />
    public async Task<PromotionEvaluationResult> EvaluateAsync(
        PromotionEvaluationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var candidates = await _candidates.GetAsync(cancellationToken);
        // Typed customer targeting is resolved once for the whole candidate set; a targeting fault
        // (retired reference, owner outage) propagates and never silently widens eligibility.
        var targeting = await _targeting.CreateAsync(candidates, request.Market, request.SellerPartyId, cancellationToken);
        return await PromotionDecisionEngine.EvaluateAsync(
            candidates,
            request,
            (promotionId, token) => _ledger.CanRedeemAsync(promotionId, request.CustomerPartyId, token),
            targeting,
            cancellationToken);
    }

    private async Task<PromotionDefinition> RequireOwnedAsync(
        Guid sellerPartyId,
        Guid promotionId,
        CancellationToken cancellationToken)
    {
        var promotion = await _db.Promotions.SingleOrDefaultAsync(
            x => x.PromotionId == promotionId && x.SellerPartyId == sellerPartyId && x.RuleSchemaVersion == 0,
            cancellationToken);
        if (promotion is null)
        {
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        }

        return promotion;
    }

    private static PromotionReference ToReference(PromotionDefinition promotion) =>
        new(
            promotion.PromotionId,
            promotion.Name,
            promotion.Status,
            promotion.Priority,
            promotion.EffectiveFrom,
            promotion.EffectiveTo,
            promotion.StackingPolicy,
            promotion.DiscountKind,
            promotion.PercentageRate,
            promotion.FixedAmount,
            promotion.FixedAmountCurrency,
            promotion.CouponCode,
            promotion.SellerPartyId,
            promotion.MinimumSubtotal);
}

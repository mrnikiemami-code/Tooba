using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Tax.Application.Ports;
using Tooba.Tax.Contracts.Dtos;
using Tooba.Tax.Contracts.Errors;
using Tooba.Tax.Contracts.Ports;
using Tooba.Tax.Domain.Aggregates;
using Tooba.Tax.Domain.Enums;
using Tooba.Tax.Domain.Policies;
using Tooba.Tax.Infrastructure.Persistence;

namespace Tooba.Tax.Infrastructure.Adapters;

/// <summary>Open Tax use-case guard.</summary>
public sealed class OpenTaxUseCaseGuard : ITaxUseCaseGuard
{
    /// <inheritdoc />
    public Task EnsureCanMutateAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Tax configuration and calculation in the tax schema. Does not rewrite Pricing or Order.</summary>
public sealed class TaxDirectory : ITaxDirectory, ITaxQueryGateway
{
    private readonly TaxDbContext _db;
    private readonly ITaxUseCaseGuard _guard;
    private readonly IClock _clock;
    private readonly IIdGenerator _ids;

    /// <summary>Binds the directory to the tax schema.</summary>
    public TaxDirectory(TaxDbContext db, ITaxUseCaseGuard guard, IClock? clock = null, IIdGenerator? ids = null)
    {
        _db = db;
        _guard = guard;
        _clock = clock ?? new SystemUtcClock();
        _ids = ids ?? new UuidV7IdGenerator();
    }

    /// <inheritdoc />
    public async Task<TaxCategoryReference> CreateCategoryAsync(string code, string displayName, CancellationToken cancellationToken)
    {
        await _guard.EnsureCanMutateAsync(cancellationToken);
        var category = TaxCategory.Create(_ids.NewId(), code, displayName, _clock.UtcNow);
        _db.Categories.Add(category);
        await _db.SaveChangesAsync(cancellationToken);
        return new TaxCategoryReference(category.CategoryId, category.Code, category.DisplayName);
    }

    /// <inheritdoc />
    public async Task AssignOfferCategoryAsync(Guid offerId, Guid categoryId, CancellationToken cancellationToken)
    {
        await _guard.EnsureCanMutateAsync(cancellationToken);
        if (!await _db.Categories.AnyAsync(x => x.CategoryId == categoryId, cancellationToken))
        {
            throw new ContractOperationException(TaxErrorCodes.CategoryMissing);
        }

        var existing = await _db.OfferClassifications.SingleOrDefaultAsync(x => x.OfferId == offerId, cancellationToken);
        if (existing is not null)
        {
            _db.OfferClassifications.Remove(existing);
        }

        _db.OfferClassifications.Add(TaxOfferClassification.Assign(offerId, categoryId));
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<TaxRuleReference> CreateRuleAsync(
        string jurisdiction,
        string market,
        Guid categoryId,
        TaxRuleKind kind,
        decimal rate,
        DateTimeOffset effectiveFrom,
        DateTimeOffset? effectiveTo,
        int specificity,
        TaxOverridePolicy overridePolicy,
        CancellationToken cancellationToken)
    {
        await _guard.EnsureCanMutateAsync(cancellationToken);
        if (!await _db.Categories.AnyAsync(x => x.CategoryId == categoryId, cancellationToken))
        {
            throw new ContractOperationException(TaxErrorCodes.CategoryMissing);
        }

        var rule = TaxRule.Create(
            _ids.NewId(),
            jurisdiction,
            market,
            categoryId,
            kind,
            rate,
            effectiveFrom,
            effectiveTo,
            specificity,
            overridePolicy,
            _clock.UtcNow);
        _db.Rules.Add(rule);
        await _db.SaveChangesAsync(cancellationToken);
        return ToRuleReference(rule);
    }

    /// <inheritdoc />
    public async Task ActivateRuleAsync(Guid ruleId, CancellationToken cancellationToken)
    {
        await _guard.EnsureCanMutateAsync(cancellationToken);
        var rule = await _db.Rules.SingleAsync(x => x.RuleId == ruleId, cancellationToken);
        rule.Activate(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task ChangeRuleRateAsync(Guid ruleId, decimal rate, CancellationToken cancellationToken)
    {
        await _guard.EnsureCanMutateAsync(cancellationToken);
        var rule = await _db.Rules.SingleAsync(x => x.RuleId == ruleId, cancellationToken);
        rule.ChangeRate(rate, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<TaxCalculationResult> CalculateAsync(TaxCalculationRequest request, CancellationToken cancellationToken) =>
        (await CalculateWithRuleAsync(request, cancellationToken)).Result;

    // One calculation and one selected rule object. The legacy port returns exactly
    // the same result; the isolated historical candidate can freeze this rule without
    // a second lookup (which could select a newer version after a concurrent update).
    internal async Task<(TaxCalculationResult Result, TaxRule? Rule)> CalculateWithRuleAsync(
        TaxCalculationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var at = request.At;
        var exclusive = request.TaxExclusiveAmount;
        if (string.IsNullOrWhiteSpace(request.Jurisdiction))
        {
            return (Fail(request, TaxOutcome.CalculationError, exclusive), null);
        }

        if (string.IsNullOrWhiteSpace(request.Currency) || request.Quantity <= 0 || exclusive < 0)
        {
            return (Fail(request, TaxOutcome.CalculationError, exclusive), null);
        }

        var classification = await _db.OfferClassifications.AsNoTracking()
            .SingleOrDefaultAsync(x => x.OfferId == request.OfferId, cancellationToken);
        if (classification is null)
        {
            return (Fail(request, TaxOutcome.NoApplicableRule, exclusive), null);
        }

        // The same half-open TaxRule.IsEffectiveAt window and maximum
        // specificity policy, applied before materialization. Two rows are
        // sufficient to detect an ambiguous maximum: no arbitrary first winner.
        var effectiveAt = at.ToUniversalTime();
        var effective = await _db.Rules.AsNoTracking()
            .Where(x => x.Status == TaxRuleStatus.Active
                        && x.Jurisdiction == request.Jurisdiction.Trim()
                        && x.Market == request.Market.Trim()
                        && x.CategoryId == classification.CategoryId
                        && x.EffectiveFrom <= effectiveAt && (x.EffectiveTo == null || effectiveAt < x.EffectiveTo))
            .OrderByDescending(x => x.Specificity)
            .Take(2).ToArrayAsync(cancellationToken);
        if (effective.Length == 0)
        {
            return (Fail(request, TaxOutcome.NoApplicableRule, exclusive), null);
        }

        if (effective.Length == 2 && effective[0].Specificity == effective[1].Specificity
            || !effective[0].IsEffectiveAt(at))
        {
            return (Fail(request, TaxOutcome.CalculationError, exclusive), null);
        }

        return (CalculateResolvedRule(request, effective[0]), effective[0]);
    }

    // Bounded owner reads for an entire V2 checkout in a single read-only
    // primary snapshot. Category selection remains exactly the legacy maximum
    // specificity / tie-deny rule; no per-line query or arbitrary winner.
    internal async Task<IReadOnlyDictionary<Guid, Guid>> ReadOfferCategoriesAsync(
        Guid[] offerIds, CancellationToken token)
    {
        var rows = await _db.OfferClassifications.AsNoTracking()
            .Where(x => offerIds.Contains(x.OfferId)).ToArrayAsync(token);
        return rows.ToDictionary(x => x.OfferId, x => x.CategoryId);
    }

    internal async Task<IReadOnlyDictionary<Guid, TaxRule[]>> ReadEffectiveRulesAsync(Guid[] categoryIds,
        string jurisdiction, string market, DateTimeOffset at, CancellationToken token)
    {
        // A lateral top-two using the existing category/effective-window index filter for each real category. Each result
        // contains no more than two active/effective rule rows per category.
        var rows = await _db.Rules.FromSqlInterpolated($"""
            SELECT r.* FROM unnest(CAST({categoryIds} AS uuid[])) AS c(category_id)
            CROSS JOIN LATERAL (
                SELECT t.* FROM tax.rules t
                WHERE t.category_id = c.category_id AND t.jurisdiction = {jurisdiction}
                    AND t.market = {market} AND t.status = 'Active'
                    AND t.effective_from <= {at} AND (t.effective_to IS NULL OR {at} < t.effective_to)
                ORDER BY t.specificity DESC LIMIT 2
            ) r
            """).AsNoTracking().ToArrayAsync(token);
        return rows.GroupBy(x => x.CategoryId).ToDictionary(g => g.Key,
            g => g.OrderByDescending(x => x.Specificity).ToArray());
    }

    internal static TaxCalculationResult CalculateResolvedRule(TaxCalculationRequest request, TaxRule rule)
    {
        var at = request.At;
        var exclusive = request.TaxExclusiveAmount;
        var rate = rule.Rate;
        if (request.AllowTrustedOverride
            && request.TrustedOverrideRate is { } trusted
            && rule.OverridePolicy == TaxOverridePolicy.TrustedInternal)
        {
            if (trusted < 0 || trusted > 1)
            {
                return Fail(request, TaxOutcome.CalculationError, exclusive);
            }

            rate = trusted;
        }

        var lineExclusive = TaxRounding.Round(exclusive * request.Quantity, request.Currency, request.RoundingMode);
        decimal taxAmount;
        TaxOutcome outcome;
        switch (rule.Kind)
        {
            case TaxRuleKind.Exempt:
                taxAmount = 0m;
                outcome = TaxOutcome.Exempt;
                rate = 0m;
                break;
            case TaxRuleKind.ZeroRated:
                taxAmount = 0m;
                outcome = TaxOutcome.ZeroRated;
                rate = 0m;
                break;
            default:
                taxAmount = TaxRounding.Round(lineExclusive * rate, request.Currency, request.RoundingMode);
                outcome = TaxOutcome.Taxable;
                break;
        }

        return new TaxCalculationResult(
            outcome,
            lineExclusive,
            rate,
            taxAmount,
            lineExclusive + taxAmount,
            request.Currency.Trim().ToUpperInvariant(),
            rule.RuleId,
            rule.CategoryId,
            at);
    }

    internal bool UsesContext(TaxDbContext context) => ReferenceEquals(_db, context);

    private static TaxCalculationResult Fail(TaxCalculationRequest request, TaxOutcome outcome, decimal exclusive) =>
        new(
            outcome,
            exclusive,
            0m,
            0m,
            exclusive,
            request.Currency.Trim().ToUpperInvariant(),
            null,
            null,
            request.At);

    private static TaxRuleReference ToRuleReference(TaxRule rule) =>
        new(
            rule.RuleId,
            rule.Jurisdiction,
            rule.Market,
            rule.CategoryId,
            rule.Kind,
            rule.Rate,
            rule.EffectiveFrom,
            rule.EffectiveTo,
            rule.Status,
            rule.Specificity);

    /// <inheritdoc />
    public async Task<TaxCategorySnapshot?> FindCategoryByCodesAsync(
        IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(codes);
        if (codes.Count == 0)
        {
            return null;
        }

        var wanted = codes.Where(code => !string.IsNullOrWhiteSpace(code)).Select(code => code.Trim()).ToArray();
        var existing = await _db.Categories.AsNoTracking()
            .FirstOrDefaultAsync(category => wanted.Contains(category.Code), cancellationToken);
        return existing is null
            ? null
            : new TaxCategorySnapshot(existing.CategoryId, existing.Code, existing.DisplayName);
    }

    /// <inheritdoc />
    public Task<bool> HasActiveRuleAsync(
        Guid categoryId,
        string jurisdiction,
        string market,
        CancellationToken cancellationToken) =>
        _db.Rules.AsNoTracking().AnyAsync(
            rule => rule.CategoryId == categoryId
                    && rule.Jurisdiction == jurisdiction
                    && rule.Market == market
                    && rule.Status == TaxRuleStatus.Active,
            cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TaxClassificationSnapshot>> ListClassificationsByOfferIdsAsync(
        IReadOnlyCollection<Guid> offerIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(offerIds);
        if (offerIds.Count == 0)
        {
            return [];
        }

        var ids = offerIds.Distinct().ToArray();
        var rows = await _db.OfferClassifications.AsNoTracking()
            .Where(x => ids.Contains(x.OfferId))
            .ToListAsync(cancellationToken);
        return rows.Select(row => new TaxClassificationSnapshot(row.OfferId, row.CategoryId)).ToArray();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TaxCategorySnapshot>> ListCategoriesByIdsAsync(
        IReadOnlyCollection<Guid> categoryIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(categoryIds);
        if (categoryIds.Count == 0)
        {
            return [];
        }

        var ids = categoryIds.Distinct().ToArray();
        var rows = await _db.Categories.AsNoTracking()
            .Where(x => ids.Contains(x.CategoryId))
            .ToListAsync(cancellationToken);
        return rows.Select(row => new TaxCategorySnapshot(row.CategoryId, row.Code, row.DisplayName)).ToArray();
    }
}

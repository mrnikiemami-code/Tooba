using Microsoft.EntityFrameworkCore;
using Tooba.Tax.Contracts.Dtos;
using Tooba.Tax.Contracts.Ports;
using Tooba.Tax.Domain.Enums;
using Tooba.Tax.Infrastructure.Adapters;
using Tooba.Tax.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Tax.Tests.Infrastructure;

public sealed class TaxDirectorySelectionTests
{
    [Fact]
    public async Task Effective_window_and_ambiguous_maximum_keep_legacy_calculation_semantics()
    {
        // Relational primary/read-only evidence is NOT proven by this InMemory fixture.
        var options = new DbContextOptionsBuilder<TaxDbContext>()
            .UseInMemoryDatabase("tax-selection-" + Guid.NewGuid().ToString("N")).Options;
        await using var db = new TaxDbContext(options);
        var directory = new TaxDirectory(db, new OpenTaxUseCaseGuard());
        var at = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var category = await directory.CreateCategoryAsync("TEST", "Test", default);
        var offer = Guid.NewGuid();
        await directory.AssignOfferCategoryAsync(offer, category.CategoryId, default);
        async Task<Guid> Add(decimal rate, DateTimeOffset from, DateTimeOffset? until, int rank)
        {
            var rule = await directory.CreateRuleAsync("J", "M", category.CategoryId, TaxRuleKind.Percentage,
                rate, from, until, rank, TaxOverridePolicy.Disabled, default);
            await directory.ActivateRuleAsync(rule.RuleId, default);
            return rule.RuleId;
        }
        await Add(0.03m, at.AddDays(-1), null, 1);
        await Add(0.50m, at.AddDays(-2), at, 20); // exclusive end
        await Add(0.80m, at.AddSeconds(1), null, 30); // future
        var expected = await Add(0.09m, at, null, 5);
        var request = new TaxCalculationRequest(offer, "J", "M", "IRR", 100m, 1m, at,
            null, false, null);
        var success = await directory.CalculateAsync(request, default);
        Assert.Equal(TaxOutcome.Taxable, success.Outcome);
        Assert.Equal(expected, success.RuleId);
        Assert.Equal(9m, success.TaxAmount);
        await Add(0.11m, at.AddDays(-1), null, 5);
        var ambiguous = await directory.CalculateAsync(request, default);
        Assert.Equal(TaxOutcome.CalculationError, ambiguous.Outcome);
        Assert.Null(ambiguous.RuleId);
    }
}

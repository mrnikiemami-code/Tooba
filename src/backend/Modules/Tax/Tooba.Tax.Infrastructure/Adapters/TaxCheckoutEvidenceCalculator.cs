using System.Data;
using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tooba.BuildingBlocks;
using Tooba.Persistence;
using Tooba.Tax.Application.Ports;
using Tooba.Tax.Contracts.Dtos;
using Tooba.Tax.Contracts.Ports;
using Tooba.Tax.Domain.Policies;
using Tooba.Tax.Infrastructure.Persistence;

namespace Tooba.Tax.Infrastructure.Adapters;

// Read-only deployment-owned Tax configuration. Each child value is one complete
// JSON policy version; no built-in production policy, jurisdiction or rate. A
// version needs explicit approval reference/validity and a real exact scope.
// This is not a user/admin HTTP write path or an inferred approval from a rule hash.
internal sealed class TaxCheckoutPolicyCatalog(IConfiguration configuration)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    internal TaxCheckoutPolicySnapshot? Find(TaxEvidenceScope scope, TaxCheckoutEvidenceRequest source, DateTimeOffset now)
    {
        var children = configuration.GetSection("Tax:PromotionCheckoutPolicies").GetChildren().Take(65).ToArray();
        if (children.Length > 64 || now < source.At || now >= source.AcceptedUntil) return null;
        var entries = new List<TaxCheckoutPolicySnapshot>(children.Length);
        foreach (var section in children)
        {
            if (section.Value is not { Length: > 0 and <= 8192 } value) return null;
            var p = JsonSerializer.Deserialize<TaxCheckoutPolicySnapshot>(value, Json);
            if (p is null) return null;
            entries.Add(p);
        }
        return TaxCheckoutEvidencePolicy.SelectPolicy(entries, scope, source, now);
    }
}

// Internal owner port. One routed primary READ ONLY MVCC transaction for the
// complete original classified paid/gift vector and real configured shipment category.
// Order is responsible for authenticating and reconciling source material; a hash
// or caller-supplied completeness flag cannot grant checkout or money execution.
internal sealed class TaxCheckoutEvidenceCalculator(TaxDbContext db, ITaxDirectory directory,
    ICurrentCommerceContext commerce, IDatabaseConnectionResolver database, IClock clock,
    TaxCheckoutPolicyCatalog policies) : ITaxCheckoutEvidenceCalculator
{
    public async Task<TaxCheckoutEvidenceResult> CalculateAsync(TaxCheckoutEvidenceRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var source = TaxCheckoutEvidencePolicy.FreezeRequest(request);
        if (source is null) return new(TaxPaidLineEvidenceStatus.CalculationError, null);
        var context = commerce.Current;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null
            && ReferenceEquals(context, commerce.Current)
            && (context.Edition.Edition == ToobaEdition.Marketplace && context.Tenant is null
                || context.Edition.Edition == ToobaEdition.SingleStore && context.Tenant is { Status: TenantStatus.Active })
            && source.At <= clock.UtcNow && clock.UtcNow < source.AcceptedUntil;
        if (context is null || !Current() || directory is not TaxDirectory owner || !owner.UsesContext(db) || !db.Database.IsNpgsql()
            || db.Database.CurrentTransaction is not null || db.ChangeTracker.Entries().Any()) return Unavailable();

        try
        {
            var scope = new TaxEvidenceScope(context.Edition.DeploymentId, context.Edition.Edition, context.Tenant?.TenantId.Value);
            bool Routed() => Current() && string.Equals(db.Database.GetConnectionString(),
                ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);
            if (!Routed() || policies.Find(scope, source, clock.UtcNow) is not { } policy) return Unavailable();

            // Every unsupported or unauthorized dimension denies the entire
            // checkout before any rule query. No inferred exempt/zero tax.
            foreach (var slice in source.Slices)
            {
                token.ThrowIfCancellationRequested();
                if (TaxCheckoutEvidencePolicy.TaxableBasis(policy, source.FundingPresence, slice) is null) return Unavailable();
            }

            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
            await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", token);
            bool Same() => Routed() && ReferenceEquals(tx, db.Database.CurrentTransaction);
            var observed = await PrimaryNowAsync(token);
            if (!Same() || observed is not DateTimeOffset now || policies.Find(scope, source, now) != policy) return Unavailable();

            var offers = source.Slices.Where(x => x.OfferId.HasValue).Select(x => x.OfferId!.Value).Distinct().ToArray();
            var classes = await owner.ReadOfferCategoriesAsync(offers, token);
            if (!Same()) return Unavailable();
            if (classes.Count != offers.Length) return new(TaxPaidLineEvidenceStatus.NoApplicableRule, null);
            var categories = new Guid[source.Slices.Count];
            for (var i = 0; i < source.Slices.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var slice = source.Slices[i];
                categories[i] = slice.OfferId is Guid offer ? classes.GetValueOrDefault(offer) : policy.ShippingCategoryId.GetValueOrDefault();
                if (categories[i] == Guid.Empty) return new(TaxPaidLineEvidenceStatus.NoApplicableRule, null);
            }
            var distinct = categories.Distinct().ToArray();
            var knownCategories = await db.Categories.AsNoTracking().Where(x => distinct.Contains(x.CategoryId))
                .Select(x => x.CategoryId).ToArrayAsync(token);
            if (!Same()) return Unavailable();
            if (knownCategories.Length != distinct.Length) return new(TaxPaidLineEvidenceStatus.NoApplicableRule, null);
            var rules = await owner.ReadEffectiveRulesAsync(distinct, source.Jurisdiction, source.Market, source.At, token);
            if (!Same()) return Unavailable();

            var rows = new List<TaxCheckoutSliceEvidence>(source.Slices.Count);
            var factor = source.CurrencyScale == 0 ? 1m : 100m;
            for (var i = 0; i < source.Slices.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var slice = source.Slices[i]; var category = categories[i];
                if (!rules.TryGetValue(category, out var effective) || effective.Length == 0)
                    return new(TaxPaidLineEvidenceStatus.NoApplicableRule, null);
                if (effective.Length > 2 || effective.Length == 2 && effective[0].Specificity == effective[1].Specificity
                    || !effective[0].IsEffectiveAt(source.At))
                    return new(TaxPaidLineEvidenceStatus.CalculationError, null);
                var basis = TaxCheckoutEvidencePolicy.TaxableBasis(policy, source.FundingPresence, slice);
                if (basis is null) return Unavailable();
                // The category and rule are already resolved by Tax. A shipping
                // group has no synthetic Offer and no caller-supplied tax category.
                var calculation = TaxDirectory.CalculateResolvedRule(new(slice.OfferId.GetValueOrDefault(),
                    source.Jurisdiction, source.Market, source.Currency, basis.Value / factor, 1m,
                    source.At, null, false, null, policy.RoundingMode!.Value), effective[0]);
                if (TaxCheckoutEvidencePolicy.CaptureSlice(source, scope, policy, slice, category, effective[0], calculation)
                    is not { } frozen) return new(TaxPaidLineEvidenceStatus.CalculationError, null);
                rows.Add(frozen);
            }
            var evidence = TaxCheckoutEvidencePolicy.CaptureCheckout(source, scope, policy, rows);
            if (evidence is null) return new(TaxPaidLineEvidenceStatus.CalculationError, null);
            var finished = await PrimaryNowAsync(token);
            if (!Same() || finished is not DateTimeOffset end || end < now || policies.Find(scope, source, end) != policy)
                return Unavailable();
            await tx.RollbackAsync(token);
            return Routed() && policies.Find(scope, source, clock.UtcNow) == policy
                ? new(TaxPaidLineEvidenceStatus.Calculated, evidence) : Unavailable();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or ArgumentException
            or OverflowException or JsonException or ContractOperationException or NotSupportedException)
        {
            token.ThrowIfCancellationRequested();
            return Unavailable(); // never surface raw provider, approval config or customer data
        }
    }

    private async Task<DateTimeOffset?> PrimaryNowAsync(CancellationToken token)
    {
        var rows = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).ToArrayAsync(token);
        return rows is [var now] ? now : null;
    }

    private static TaxCheckoutEvidenceResult Unavailable() => new(TaxPaidLineEvidenceStatus.Unavailable, null);
}

internal sealed class TaxHistoricalAdjustmentCalculator : ITaxHistoricalAdjustmentCalculator
{
    public TaxHistoricalAdjustmentResult? Calculate(TaxHistoricalAdjustmentRequest request) =>
        TaxCheckoutEvidencePolicy.Adjust(request);
}

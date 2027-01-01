using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Persistence;
using Tooba.Tax.Application.Ports;
using Tooba.Tax.Contracts.Dtos;
using Tooba.Tax.Contracts.Ports;
using Tooba.Tax.Domain.Policies;
using Tooba.Tax.Infrastructure.Persistence;

namespace Tooba.Tax.Infrastructure.Adapters;

// Isolated S16 D02 candidate. Deliberately not registered/activated until the
// contract and actual Order/Tax policy boundary are approved. One calculation
// on the existing Tax directory and same routed owner context, no re-read of the
// selected mutable rule, manual rate, inferred jurisdiction, or zero fallback.
internal sealed class TaxPaidLineEvidenceCalculator(TaxDbContext db, ITaxDirectory directory,
    ICurrentCommerceContext commerce, IDatabaseConnectionResolver database, IClock clock)
    : ITaxPaidLineEvidenceCalculator
{
    public async Task<TaxPaidLineEvidenceResult> CalculateAsync(TaxPaidLineEvidenceRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TaxPaidLineEvidencePolicy.ValidRequest(request))
            return new(TaxPaidLineEvidenceStatus.CalculationError, null);
        var context = commerce.Current;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null
            && ReferenceEquals(context, commerce.Current)
            && (context.Edition.Edition == ToobaEdition.Marketplace && context.Tenant is null
                || context.Edition.Edition == ToobaEdition.SingleStore && context.Tenant is { Status: TenantStatus.Active })
            && request.At <= clock.UtcNow;
        if (!Current() || directory is not TaxDirectory owner || !owner.UsesContext(db)
            || !db.Database.IsNpgsql() || db.Database.CurrentTransaction is not null
            || db.ChangeTracker.HasChanges()) return Unavailable();
        try
        {
            bool Routed() => Current() && string.Equals(db.Database.GetConnectionString(),
                ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);
            if (!Routed()) return Unavailable();
            // Both Offer classification and effective rule must be read in the
            // same primary MVCC snapshot; this transaction is read-only.
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", cancellationToken);
            if (!await IsPrimaryAsync(cancellationToken) || !Routed()) return Unavailable();
            var factor = request.CurrencyScale == 0 ? 1m : 100m;
            var (result, rule) = await owner.CalculateWithRuleAsync(new(request.OfferId,
                request.Jurisdiction, request.Market, request.Currency, request.NetMinor / factor,
                Quantity: 1m, At: request.At, CustomerPartyId: null, AllowTrustedOverride: false,
                TrustedOverrideRate: null, RoundingMode: request.RoundingMode), cancellationToken);
            if (!Routed() || !ReferenceEquals(tx, db.Database.CurrentTransaction)
                || !await IsPrimaryAsync(cancellationToken)) return Unavailable();
            TaxPaidLineEvidenceResult evidence;
            if (result.Outcome == TaxOutcome.NoApplicableRule)
                evidence = new(TaxPaidLineEvidenceStatus.NoApplicableRule, null);
            else if (rule is null || result.Outcome is not (TaxOutcome.Taxable or TaxOutcome.Exempt or TaxOutcome.ZeroRated))
                evidence = new(TaxPaidLineEvidenceStatus.CalculationError, null);
            else
            {
                var scope = new TaxEvidenceScope(context!.Edition.DeploymentId, context.Edition.Edition,
                    context.Tenant?.TenantId.Value);
                var frozen = TaxPaidLineEvidencePolicy.Capture(request, scope, rule, result);
                evidence = frozen is null ? new(TaxPaidLineEvidenceStatus.CalculationError, null)
                    : new(TaxPaidLineEvidenceStatus.Calculated, frozen);
            }
            await tx.RollbackAsync(cancellationToken);
            return Routed() ? evidence : Unavailable();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or OverflowException
            or ArgumentException or ContractOperationException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Unavailable(); // no provider or sensitive configuration details cross the port
        }
    }

    private async Task<bool> IsPrimaryAsync(CancellationToken token)
    {
        var rows = await db.Database.SqlQuery<bool>($"SELECT NOT pg_is_in_recovery() AS \"Value\"").ToArrayAsync(token);
        return rows is [true];
    }

    private static TaxPaidLineEvidenceResult Unavailable() => new(TaxPaidLineEvidenceStatus.Unavailable, null);
}

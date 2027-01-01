using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Inventory.Application.Ports;
using Tooba.Inventory.Contracts.Checkout;
using Tooba.Inventory.Infrastructure.Persistence;
using Tooba.Offer.Contracts.Ports;
using Tooba.Persistence;

namespace Tooba.Inventory.Infrastructure.Directories;

/// <summary>Real owning adapter candidate, not yet DI-registered. Scope and Cart source authority
/// must also be independently established by the owning Order/Cart command; no caller DTO grants
/// this authority. No ambient or separate DB transaction enlistment for final Order lock.</summary>
internal sealed class PromotionCheckoutStockOwnerPort(IInventoryDirectory directory,
    DbContextOptions<InventoryDbContext> options, ICurrentCommerceContext commerce,
    IDatabaseConnectionResolver database, ICurrentAuthenticatedUser user,
    IOfferGiftEligibilityLookup capabilities, IOfferBundleLookup bundles, ICatalogCheckoutLookup catalog)
    : IPromotionCheckoutStockOwnerPort
{
    private static PromotionCheckoutStockResult Unknown => new(PromotionCheckoutStockOutcome.Unknown, null);

    private bool Current(PromotionCheckoutStockRequest request) => request is not null
        && user.IsAuthenticated && user.UserId == request.ActorUserId && request.ActorUserId != Guid.Empty
        && System.Transactions.Transaction.Current is null
        && commerce.Current is { } context && (context.Edition.Edition switch
        {
            ToobaEdition.SingleStore => context.Tenant is { Status: TenantStatus.Active } tenant
                && tenant.ConnectionReference == context.DatabaseConnectionReference,
            ToobaEdition.Marketplace => context.Tenant is null,
            _ => false,
        });

    private bool Configured(InventoryDbContext db) => db.Database.IsNpgsql()
        && db.Database.CurrentTransaction is null && !db.GetService<ILoggingOptions>().IsSensitiveDataLoggingEnabled
        && !new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()).IncludeErrorDetail
        && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);

    public async Task<PromotionCheckoutStockResult> ReserveAsync(PromotionCheckoutStockRequest request,
        IReadOnlyDictionary<Guid, Guid> originalCartHolds, int maximumRows, int maximumPoolRows, CancellationToken token)
    {
        if (!Current(request) || directory is not InventoryDirectory owner)
            return Unknown;
        await using var scope = new InventoryDbContext(options);
        if (!Configured(scope))
            return Unknown;
        var result = await owner.ReservePromotionCheckoutStockAsync(request, maximumRows, maximumPoolRows,
            originalCartHolds, capabilities, bundles, catalog, token);
        return Current(request) ? result : Unknown;
    }

    public async Task<PromotionCheckoutStockResult> ReadAsync(PromotionCheckoutStockRequest request,
        int maximumRows, CancellationToken token)
    {
        if (!Current(request) || directory is not InventoryDirectory owner)
            return Unknown;
        await using var scope = new InventoryDbContext(options);
        if (!Configured(scope))
            return Unknown;
        var result = await owner.ReadPromotionCheckoutStockAsync(request, maximumRows, token);
        return Current(request) ? result : Unknown;
    }

    public async Task<PromotionCheckoutStockResult> LockForOrderAsync(PromotionCheckoutStockRequest request,
        DbTransaction transaction, int maximumRows, CancellationToken token)
    {
        if (!Current(request) || transaction is not NpgsqlTransaction
            || transaction.IsolationLevel != IsolationLevel.ReadCommitted
            || transaction.Connection is not NpgsqlConnection { State: ConnectionState.Open } connection)
            return Unknown;
        await using var db = new InventoryDbContext(options);
        if (!Configured(db))
            return Unknown;
        var expected = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString());
        var actual = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        if (actual.IncludeErrorDetail || expected.Host != actual.Host || expected.Port != actual.Port
            || expected.Database != actual.Database || expected.Username != actual.Username
            || expected.SearchPath != actual.SearchPath)
            return Unknown;
        db.Database.SetDbConnection(connection, contextOwnsConnection: false);
        await db.Database.UseTransactionAsync(transaction, token);
        if (db.Database.CurrentTransaction?.GetDbTransaction() != transaction || !Current(request))
            return Unknown;
        var result = await InventoryDirectory.LockPromotionStockForOrderAsync(db, request, maximumRows, token);
        return Current(request) && db.Database.CurrentTransaction?.GetDbTransaction() == transaction ? result : Unknown;
        // External non-owned wrapper disposal does not dispose the actual caller transaction.
    }
}

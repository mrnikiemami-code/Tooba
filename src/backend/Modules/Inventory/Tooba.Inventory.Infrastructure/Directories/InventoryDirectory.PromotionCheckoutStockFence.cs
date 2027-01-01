using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.Inventory.Contracts.Checkout;
using Tooba.Inventory.Infrastructure.Persistence;

namespace Tooba.Inventory.Infrastructure.Directories;

public sealed partial class InventoryDirectory
{
    private static Task<bool> IsPromotionStockPrimaryAsync(InventoryDbContext db, CancellationToken token) =>
        db.Database.SqlQuery<bool>($"SELECT NOT pg_is_in_recovery() AS \"Value\"").SingleAsync(token);

    /// <summary>Read original owner receipt then lock exact reservation IDs (same order as release
    /// and expiry) inside the caller's actual Order local transaction. A failed/partial lock
    /// authorizes no order and must abort. No new stock, price/benefit evaluation or expiry extension.</summary>
    internal static async Task<PromotionCheckoutStockResult> LockPromotionStockForOrderAsync(
        InventoryDbContext db, PromotionCheckoutStockRequest request, int maximumRows, CancellationToken token)
    {
        var vector = PromotionCheckoutStockPlanner.Capture(request, maximumRows);
        if (vector is null || maximumRows == int.MaxValue || db.Database.CurrentTransaction is not { } tx
            || !db.Database.IsNpgsql() || System.Transactions.Transaction.Current is not null
            || !await IsPromotionStockPrimaryAsync(db, token))
            return StockResult(PromotionCheckoutStockOutcome.Unknown);
        request = vector.Request;
        var prior = await db.Set<PromotionCheckoutStockReceiptRecord>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.OperationId == request.OperationId, token);
        if (prior is null)
            return StockResult(PromotionCheckoutStockOutcome.Unknown);
        var original = await ProjectPromotionStockReceiptAsync(db, request, vector, prior, maximumRows, tx, token);
        if (original.Outcome != PromotionCheckoutStockOutcome.Live || original.Receipt is not { } receipt)
            return original;
        var ids = receipt.Holds.Select(x => x.ReservationId).Distinct().Order().ToArray();
        if (ids.Length != receipt.Holds.Count)
            return StockResult(PromotionCheckoutStockOutcome.Unknown);
        var locked = await LockLiveHeldReservationIdsAsync(db.Database.GetDbConnection(), tx.GetDbTransaction(),
            ids, token);
        if (locked.Count != ids.Length)
            return StockResult(PromotionCheckoutStockOutcome.Unknown);
        // Revalidate all exact quantities/expiry/receipt after acquisition of ALL locks.
        return await ProjectPromotionStockReceiptAsync(db, request, vector, prior, maximumRows, tx, token);
    }
}

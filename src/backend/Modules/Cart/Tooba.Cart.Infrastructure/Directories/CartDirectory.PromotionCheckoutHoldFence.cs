using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Errors;
using Tooba.Cart.Domain.Aggregates;
using Tooba.Cart.Domain.Entities;

namespace Tooba.Cart.Infrastructure.Directories;

public sealed partial class CartDirectory
{
    /// <summary>Serialize an existing Cart-held stock release with the V2 Cart root fence.
    /// Without this check, an earlier legacy read could release the exact hold even after
    /// a concurrent V2 Order converted the Cart. Do not change the legacy release intent:
    /// hold the root lock during the existing Inventory call and reject stale root/line facts.
    /// Non-PostgreSQL test providers retain the existing legacy behavior (V2 is PG-only).</summary>
    private async Task ReleaseCartLineHoldAsync(ShoppingCart cart, CartLine line, Guid reservationId,
        CancellationToken token)
    {
        if (!_db.Database.IsNpgsql())
        {
            await _inventory.ReleaseAsync(reservationId, token);
            return;
        }

        var originalVersion = _db.Entry(cart).Property(x => x.Version).OriginalValue;
        await using var transaction = _db.Database.CurrentTransaction is null
            && System.Transactions.Transaction.Current is null
                ? await _db.Database.BeginTransactionAsync(token) : null;
        var locked = await _db.Database.SqlQuery<Guid>($"""
            SELECT cart_id AS "Value" FROM cart.carts
            WHERE cart_id={cart.CartId} AND version={originalVersion} AND status='Active'
                AND NOT pg_is_in_recovery()
            FOR UPDATE
            """).ToArrayAsync(token);
        if (locked.Length != 1 || locked[0] != cart.CartId
            || !await _db.Lines.AsNoTracking().AnyAsync(x => x.CartId == cart.CartId
                && x.LineId == line.LineId && x.ReservationId == reservationId, token))
            throw new SemanticException(new SemanticError(CartErrorCodes.VersionConflict));
        await _inventory.ReleaseAsync(reservationId, token);
        if (transaction is not null)
            await transaction.CommitAsync(token);
    }
}

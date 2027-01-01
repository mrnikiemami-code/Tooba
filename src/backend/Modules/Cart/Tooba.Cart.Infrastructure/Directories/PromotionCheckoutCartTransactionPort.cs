using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Cart.Application.Ports;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Domain.Aggregates;
using Tooba.Cart.Domain.Entities;
using Tooba.Cart.Domain.ValueObjects;
using Tooba.Cart.Infrastructure.Persistence;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Cart.Infrastructure.Directories;

/// <summary>Actual Cart-owned co-located transaction adapter candidate. Never opens a separate
/// Cart write transaction for checkout; the exact existing Order primary local transaction owns
/// commit/rollback. Only trusted owning continuation may use it; not registered until approved.</summary>
internal sealed class PromotionCheckoutCartTransactionPort(DbContextOptions<CartDbContext> options,
    ICurrentCommerceContext commerce, IDatabaseConnectionResolver database,
    ICurrentStoreCommerceContext stores, ICurrentAuthenticatedUser user, ICartUseCaseGuard guard)
    : IPromotionCheckoutCartTransactionPort
{
    public async Task<IPromotionCheckoutCartFence?> AcquireAsync(PromotionCheckoutCartRequest request,
        DbTransaction transaction, int maximumLines, CancellationToken token)
    {
        var original = Freeze(request, maximumLines);
        if (original is null || !Current(original.Request) || transaction is not NpgsqlTransaction
            || transaction.IsolationLevel != IsolationLevel.ReadCommitted
            || transaction.Connection is not NpgsqlConnection { State: ConnectionState.Open } connection)
            return null;
        await guard.EnsureCanMutateAsync(token);
        var db = new CartDbContext(options);
        var handedOff = false;
        try
        {
            if (!ConfiguredPrimary(db) || !SameDatabase(connection, db.Database.GetConnectionString()))
                return null;
            db.Database.SetDbConnection(connection, contextOwnsConnection: false);
            await db.Database.UseTransactionAsync(transaction, token);
            if (!OwnsExactTransaction(db, transaction) || !Current(original.Request))
                return null;
            var input = original.Request;
            // Root first, then stable line-id order. Existing Cart mutations and expiry use the
            // same root row; legacy hold release must acquire and check this row before side effects.
            var locked = await db.Database.SqlQuery<Guid>($"""
                SELECT cart_id AS "Value" FROM cart.carts
                WHERE cart_id={input.CartId} AND version={input.OriginalVersion}
                    AND owner_user_id={input.ActorUserId} AND access_kind='Authenticated'
                    AND status='Active' AND market={input.Market} AND channel={input.Channel}
                    AND expires_at>clock_timestamp() AND NOT pg_is_in_recovery()
                FOR UPDATE
                """).ToArrayAsync(token);
            if (locked.Length != 1 || locked[0] != input.CartId)
                return null;
            if (await db.Set<PromotionCheckoutCartConversionRecord>().AsNoTracking()
                .AnyAsync(x => x.CartId == input.CartId || x.OperationId == input.OperationId
                    || x.CheckoutId == input.CheckoutId, token))
                return null;
            var lineIds = await db.Database.SqlQuery<Guid>($"""
                SELECT line_id AS "Value" FROM cart.cart_lines WHERE cart_id={input.CartId}
                ORDER BY line_id LIMIT {maximumLines + 1} FOR UPDATE
                """).ToArrayAsync(token);
            if (lineIds.Length != input.Lines.Count || lineIds.Length > maximumLines)
                return null;
            var cart = await db.Carts.Include(x => x.Lines).SingleAsync(x => x.CartId == input.CartId, token);
            if (!Current(input) || !OwnsExactTransaction(db, transaction)
                || !MatchesRoot(cart, input, converted: false) || !MatchesLines(cart.Lines, input))
                return null;
            var now = await DatabaseNowAsync(db, token);
            if (now == default || now >= input.CartExpiresAt)
                return null;
            var originalHolds = cart.Lines.Where(x => x.ReservationId.HasValue)
                .ToDictionary(x => x.LineId, x => x.ReservationId!.Value);
            if (originalHolds.Values.Distinct().Count() != originalHolds.Count)
                return null;
            var result = new Fence(this, db, transaction, original, cart,
                new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, Guid>(originalHolds));
            handedOff = true;
            return result;
        }
        finally
        {
            if (!handedOff)
                await db.DisposeAsync();
        }
    }

    public async Task<PromotionCheckoutCartReceipt?> ReadCommittedAsync(PromotionCheckoutCartRequest request,
        int maximumLines, CancellationToken token)
    {
        var original = Freeze(request, maximumLines);
        if (original is null || !Current(original.Request))
            return null;
        var input = original.Request;
        await using var db = new CartDbContext(options);
        if (!ConfiguredPrimary(db))
            return null;
        var now = await DatabaseNowAsync(db, token);
        if (now == default || !Current(input))
            return null;
        var row = await db.Set<PromotionCheckoutCartConversionRecord>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.OperationId == input.OperationId, token);
        if (row is null || row.CartId != input.CartId || row.CheckoutId != input.CheckoutId
            || row.ActorUserId != input.ActorUserId || row.StoreId != input.StoreId
            || row.OriginalVersion != input.OriginalVersion || row.OriginalCaptureFingerprint != input.OriginalCaptureFingerprint
            || row.RequestFingerprint != original.Fingerprint || row.ConvertedVersion != input.OriginalVersion + 1
            || row.ConvertedAt > now || row.ConvertedAt >= input.CartExpiresAt)
            return null;
        var cart = await db.Carts.AsNoTracking().SingleOrDefaultAsync(x => x.CartId == input.CartId, token);
        var lines = await db.Lines.AsNoTracking().Where(x => x.CartId == input.CartId)
            .OrderBy(x => x.LineId).Take(maximumLines + 1).ToArrayAsync(token);
        return Current(input) && cart is not null && MatchesRoot(cart, input, converted: true)
            && cart.Version == row.ConvertedVersion && MatchesLines(lines, input)
            ? ToReceipt(row) : null;
    }

    private bool Current(PromotionCheckoutCartRequest input)
    {
        var context = commerce.Current;
        var store = stores.Current;
        return System.Transactions.Transaction.Current is null && context is not null && store is not null
            && user.IsAuthenticated && user.UserId == input.ActorUserId
            && store.MerchandisingStoreId == input.StoreId
            && (store.AllowedMarkets is { } allowed ? allowed.Contains(input.Market)
                : string.Equals(store.Market, input.Market, StringComparison.Ordinal))
            && (context.Edition.Edition switch
            {
                ToobaEdition.SingleStore => context.Tenant is { Status: TenantStatus.Active } tenant
                    && tenant.ConnectionReference == context.DatabaseConnectionReference && input.Channel == nameof(SalesChannel.Direct),
                ToobaEdition.Marketplace => context.Tenant is null && input.Channel == nameof(SalesChannel.Marketplace),
                _ => false,
            });
    }

    private bool ConfiguredPrimary(CartDbContext db) => db.Database.IsNpgsql()
        && db.Database.CurrentTransaction is null && !db.GetService<ILoggingOptions>().IsSensitiveDataLoggingEnabled
        && !new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()).IncludeErrorDetail
        && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);

    private static bool SameDatabase(NpgsqlConnection connection, string? configured)
    {
        if (configured is null)
            return false;
        var expected = new NpgsqlConnectionStringBuilder(configured);
        var actual = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        // Open Npgsql connections may redact the password; do not log credentials. The trusted
        // caller's transaction is accepted only for the exact configured primary endpoint/account.
        return !actual.IncludeErrorDetail && expected.Host == actual.Host && expected.Port == actual.Port
            && expected.Database == actual.Database && expected.Username == actual.Username
            && expected.SearchPath == actual.SearchPath;
    }

    private static bool OwnsExactTransaction(CartDbContext db, DbTransaction transaction) =>
        db.Database.CurrentTransaction?.GetDbTransaction() == transaction
        && db.Database.GetDbConnection() == transaction.Connection
        && System.Transactions.Transaction.Current is null;

    private static Task<DateTimeOffset> DatabaseNowAsync(CartDbContext db, CancellationToken token) =>
        db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).SingleOrDefaultAsync(token);

    private static bool MatchesRoot(ShoppingCart cart, PromotionCheckoutCartRequest request, bool converted) =>
        cart.CartId == request.CartId && cart.OwnerUserId == request.ActorUserId
        && cart.AccessKind == CartAccessKind.Authenticated && cart.Market == request.Market
        && cart.Channel.ToString() == request.Channel && cart.ExpiresAt == request.CartExpiresAt
        && (converted ? cart.Status == CartStatus.Converted && cart.ConversionIntent == CartConversionIntent.OnlinePurchase
            : cart.Status == CartStatus.Active && cart.ConversionIntent == CartConversionIntent.None
                && cart.Version == request.OriginalVersion);

    private static bool MatchesLines(IReadOnlyCollection<CartLine> actual, PromotionCheckoutCartRequest request)
    {
        if (actual.Count != request.Lines.Count)
            return false;
        var expected = request.Lines.ToDictionary(x => x.CartLineId);
        foreach (var line in actual)
            if (!expected.Remove(line.LineId, out var original)
                || line.CartId != request.CartId || line.OfferId != original.OfferId
                || line.CatalogVariantId != original.VariantId || line.SellerPartyId != original.SellerPartyId
                || line.PriceId != original.PriceId || line.MerchandisingCampaignId != original.MerchandisingCampaignId
                || line.ReservationId != original.ExistingReservationId || line.Quantity != original.Quantity
                || line.QuotedAmount != original.QuotedUnitAmount || line.QuotedCurrency != request.Currency
                || !line.QuotedTaxExclusive || line.QuotedAt != original.QuotedAt)
                return false;
        return expected.Count == 0;
    }

    private sealed record Frozen(PromotionCheckoutCartRequest Request, string Fingerprint);

    private static Frozen? Freeze(PromotionCheckoutCartRequest request, int maximumLines)
    {
        if (request is null || maximumLines <= 0 || maximumLines == int.MaxValue
            || request.OperationId == Guid.Empty || request.CheckoutId == Guid.Empty || request.CartId == Guid.Empty
            || request.ActorUserId == Guid.Empty || request.StoreId == Guid.Empty
            || request.OriginalVersion <= 0 || request.OriginalVersion == int.MaxValue
            || request.Market is not { Length: > 0 and <= 16 }
            || request.Channel is not (nameof(SalesChannel.Direct) or nameof(SalesChannel.Marketplace))
            || request.Currency is not { Length: 3 } || request.OriginalCaptureFingerprint is not { Length: 64 }
            || !request.OriginalCaptureFingerprint.All(Uri.IsHexDigit)
            || request.CartExpiresAt.Offset != TimeSpan.Zero || request.Lines is null
            || request.Lines.Count == 0 || request.Lines.Count > maximumLines)
            return null;
        var lineIds = new HashSet<Guid>();
        var held = new HashSet<Guid>();
        foreach (var line in request.Lines)
            if (line is null || line.CartLineId == Guid.Empty || !lineIds.Add(line.CartLineId)
                || line.OfferId == Guid.Empty || line.VariantId == Guid.Empty || line.SellerPartyId == Guid.Empty
                || line.PriceId == Guid.Empty || line.Quantity <= 0 || line.QuotedUnitAmount < 0
                || (line.ExistingReservationId is { } reservation && (reservation == Guid.Empty || !held.Add(reservation))))
                return null;
        var frozen = request with { Lines = request.Lines.OrderBy(x => x.CartLineId).ToArray() };
        var canonical = new
        {
            frozen.OperationId, frozen.CheckoutId, frozen.CartId, frozen.OriginalVersion,
            frozen.ActorUserId, frozen.StoreId, frozen.Market, frozen.Channel, frozen.Currency,
            CartExpiryUtcTicks = frozen.CartExpiresAt.UtcDateTime.Ticks, frozen.OriginalCaptureFingerprint,
            Lines = frozen.Lines.Select(x => new
            {
                x.CartLineId, x.OfferId, x.VariantId, x.SellerPartyId, x.PriceId,
                x.MerchandisingCampaignId, x.ExistingReservationId,
                Quantity = x.Quantity.ToString("G29", CultureInfo.InvariantCulture),
                Unit = x.QuotedUnitAmount.ToString("G29", CultureInfo.InvariantCulture),
                QuotedAtUtcTicks = x.QuotedAt.UtcDateTime.Ticks,
            }),
        };
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("cart.promotion-checkout.conversion.v1:"
            + JsonSerializer.Serialize(canonical)));
        return new(frozen, Convert.ToHexString(hash));
    }

    private static PromotionCheckoutCartReceipt ToReceipt(PromotionCheckoutCartConversionRecord row) =>
        new(row.OperationId, row.CheckoutId, row.CartId, row.OriginalVersion, row.ConvertedVersion,
            row.ActorUserId, row.StoreId, row.OriginalCaptureFingerprint, row.RequestFingerprint, row.ConvertedAt);

    private sealed class Fence(PromotionCheckoutCartTransactionPort owner, CartDbContext db,
        DbTransaction transaction, Frozen original, ShoppingCart cart,
        IReadOnlyDictionary<Guid, Guid> originalHolds) : IPromotionCheckoutCartFence
    {
        private bool attempted;
        private bool disposed;
        public IReadOnlyDictionary<Guid, Guid> OriginalCartHolds => originalHolds;

        public async Task<PromotionCheckoutCartReceipt?> StageConversionAsync(CancellationToken token)
        {
            if (disposed || attempted || !owner.Current(original.Request) || !OwnsExactTransaction(db, transaction))
                return null;
            attempted = true;
            var input = original.Request;
            var now = await DatabaseNowAsync(db, token);
            if (now == default || now >= input.CartExpiresAt || !MatchesRoot(cart, input, converted: false)
                || !MatchesLines(cart.Lines, input))
                return null;
            cart.MarkConverted(CartConversionIntent.OnlinePurchase, now);
            if (cart.Version != input.OriginalVersion + 1)
                return null;
            var row = new PromotionCheckoutCartConversionRecord
            {
                OperationId = input.OperationId, CheckoutId = input.CheckoutId, CartId = input.CartId,
                ActorUserId = input.ActorUserId, StoreId = input.StoreId, OriginalVersion = input.OriginalVersion,
                ConvertedVersion = cart.Version, OriginalCaptureFingerprint = input.OriginalCaptureFingerprint,
                RequestFingerprint = original.Fingerprint, ConvertedAt = now,
            };
            db.Set<PromotionCheckoutCartConversionRecord>().Add(row);
            await db.SaveChangesAsync(token);
            return owner.Current(input) && OwnsExactTransaction(db, transaction) ? ToReceipt(row) : null;
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed)
                return;
            disposed = true;
            // EF's non-owned transaction wrapper is disposed, NOT the supplied transaction or
            // its connection. Row locks persist until the actual Order transaction commits/rolls back.
            await db.DisposeAsync();
        }
    }
}

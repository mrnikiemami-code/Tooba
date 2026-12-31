using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Infrastructure.Persistence;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Persistence;

namespace Tooba.Cart.Infrastructure.Directories;

/// <summary>Owner-local, one indexed primary query; never reads lines or guest credentials.</summary>
public sealed class CartAuthenticatedAccessReader(DbContextOptions<CartDbContext> options,
    ICurrentCommerceContext commerce, IDatabaseConnectionResolver database, ICurrentAuthenticatedUser user)
    : ICartAuthenticatedAccessReader
{
    private sealed class AccessRow
    {
        public Guid CartId { get; set; }
        public int Version { get; set; }
        public Guid ActorUserId { get; set; }
        public string Market { get; set; } = "";
        public string Channel { get; set; } = "";
        public DateTimeOffset CheckedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
    }

    /// <inheritdoc />
    public async Task<AuthenticatedCartAccessSnapshot?> ReadAsync(Guid cartId, int version, Guid actorUserId,
        string market, string channel, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null
            && ReferenceEquals(context, commerce.Current) && actorUserId != Guid.Empty
            && user.IsAuthenticated && user.UserId == actorUserId
            && (context.Edition.Edition switch
            {
                ToobaEdition.Marketplace => context.Tenant is null,
                ToobaEdition.SingleStore => context.Tenant is { Status: TenantStatus.Active } tenant
                    && tenant.ConnectionReference == context.DatabaseConnectionReference,
                _ => false
            });
        if (!Current() || cartId == Guid.Empty || version <= 0 || market is not { Length: > 0 and <= 16 }
            || !Enum.TryParse<SalesChannel>(channel, true, out var parsedChannel) || !Enum.IsDefined(parsedChannel)) return null;
        var canonicalChannel = parsedChannel.ToString();
        if (!string.Equals(canonicalChannel, channel, StringComparison.OrdinalIgnoreCase)) return null;
        await using var db = new CartDbContext(options);
        if (!Current() || !db.Database.IsNpgsql() || db.Database.CurrentTransaction is not null
            || db.GetService<ILoggingOptions>().IsSensitiveDataLoggingEnabled
            || new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()).IncludeErrorDetail
            || !string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
                StringComparison.Ordinal)) return null;

        var rows = await db.Database.SqlQuery<AccessRow>($"""
            SELECT cart_id AS "CartId", version AS "Version", owner_user_id AS "ActorUserId",
                market AS "Market", channel AS "Channel", statement_timestamp() AS "CheckedAt",
                expires_at AS "ExpiresAt"
            FROM cart.carts
            WHERE cart_id={cartId} AND version={version} AND owner_user_id={actorUserId}
                AND access_kind='Authenticated' AND status='Active'
                AND market={market} AND channel={canonicalChannel}
                AND expires_at>statement_timestamp() AND NOT pg_is_in_recovery()
            LIMIT 2
            """).ToArrayAsync(token);
        if (!Current() || rows.Length != 1) return null;
        var row = rows[0];
        return row.CartId == cartId && row.Version == version && row.ActorUserId == actorUserId
            && row.Market == market && row.Channel == canonicalChannel && row.CheckedAt < row.ExpiresAt
            ? new(row.CartId, row.Version, row.ActorUserId, row.Market, row.Channel, row.CheckedAt, row.ExpiresAt) : null;
    }
}

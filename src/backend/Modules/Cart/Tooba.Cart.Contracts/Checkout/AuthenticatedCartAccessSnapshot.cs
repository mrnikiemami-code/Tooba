namespace Tooba.Cart.Contracts.Checkout;

/// <summary>Primary owner proof for an authenticated, active, exact Cart version. No line or credential data.</summary>
public sealed record AuthenticatedCartAccessSnapshot(Guid CartId, int Version, Guid ActorUserId,
    string Market, string Channel, DateTimeOffset CheckedAt, DateTimeOffset ExpiresAt)
{
    public override string ToString() => nameof(AuthenticatedCartAccessSnapshot);
}

/// <summary>Read-only point access decision, not an acceptance, price, or customer/funding proof.</summary>
public interface ICartAuthenticatedAccessReader
{
    Task<AuthenticatedCartAccessSnapshot?> ReadAsync(Guid cartId, int version, Guid actorUserId,
        string market, string channel, CancellationToken token);
}

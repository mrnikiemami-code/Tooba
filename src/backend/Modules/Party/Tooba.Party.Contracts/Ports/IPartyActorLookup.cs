namespace Tooba.Party.Contracts.Ports;

/// <summary>
/// Resolves the single Party identity bound to an authenticated user for server-authoritative
/// commands. Returns null when no unambiguous link exists.
/// </summary>
public interface IPartyActorLookup
{
    /// <summary>Returns the single Party identity linked to the user, or null when absent or ambiguous.</summary>
    Task<Guid?> FindPartyIdByUserIdAsync(Guid userId, CancellationToken cancellationToken);
}

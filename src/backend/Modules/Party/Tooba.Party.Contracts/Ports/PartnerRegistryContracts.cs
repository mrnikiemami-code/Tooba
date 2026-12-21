namespace Tooba.Party.Contracts.Ports;

/// <summary>
/// Authoritative cross-module read contract for the commercial partner registry owned by Party.
/// <para>
/// A commercial partner is a pre-established business relationship maintained by an authorized
/// operator outside a campaign: the capability <c>partner</c> on an active organization Party is
/// the eligibility source of truth. No campaign-level agreement/approval state is represented here.
/// Every method returns only eligible, active commercial partners; missing or ineligible identities
/// are absent/null so consumers fail closed. Historical references stay keyed by stable PartyId.
/// </para>
/// </summary>
public interface ICommercialPartnerRegistry
{
    /// <summary>Resolves one eligible commercial partner by exact Party identity, or null.</summary>
    Task<CommercialPartnerReference?> FindEligibleAsync(Guid partyId, CancellationToken cancellationToken);

    /// <summary>
    /// Batch-resolves eligible commercial partners by exact identity. Missing, inactive or
    /// non-partner identities are omitted from the returned map (never fabricated).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, CommercialPartnerReference>> ResolveEligibleAsync(
        IReadOnlyCollection<Guid> partyIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Bounded, server-side search over eligible commercial partners for the central paged
    /// selector. Initial page size is 20; implementations clamp to their documented bounds.
    /// </summary>
    Task<CommercialPartnerPage> SearchEligibleAsync(
        PartnerRegistrySearch search,
        CancellationToken cancellationToken);

    /// <summary>
    /// Grants the commercial partner capability to an existing organization Party (idempotent).
    /// Returns null when the Party does not exist or is not an organization.
    /// </summary>
    Task<CommercialPartnerReference?> RegisterAsync(Guid partyId, CancellationToken cancellationToken);

    /// <summary>
    /// Revokes the commercial partner capability from the organization Party (idempotent).
    /// Returns true when an active capability was revoked.
    /// </summary>
    Task<bool> DeactivateAsync(Guid partyId, CancellationToken cancellationToken);
}

/// <summary>
/// Bounded commercial partner search request. <see cref="Term"/> matches the partner code or
/// display name.
/// </summary>
public sealed record PartnerRegistrySearch(string? Term, int Page, int PageSize);

/// <summary>
/// Stable commercial partner identity and eligibility fact. <see cref="PartyStatus"/> is the
/// owning Party lifecycle status; <see cref="IsEligible"/> is true only when the Party is an
/// active organization holding the <c>partner</c> capability; <see cref="Code"/> is the stable
/// partner code recorded on the active capability.
/// </summary>
public sealed record CommercialPartnerReference(
    Guid PartyId,
    string DisplayName,
    string PartyKind,
    string PartyStatus,
    bool IsEligible,
    string? Code = null);

/// <summary>Stable-ordered page of eligible commercial partners with exact total count.</summary>
public sealed record CommercialPartnerPage(
    IReadOnlyList<CommercialPartnerReference> Items,
    int Page,
    int PageSize,
    int TotalCount);

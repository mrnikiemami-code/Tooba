using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Party.Contracts.Ports;
using Tooba.Party.Domain.Aggregates;
using Tooba.Party.Domain.Enums;
using Tooba.Party.Infrastructure.Persistence;

namespace Tooba.Party.Infrastructure.Admin;

/// <summary>
/// Party-owned commercial partner registry backed by the existing <c>party.parties</c> and
/// <c>party.party_capabilities</c> tables. Eligibility is an active organization Party holding
/// the <see cref="PartyCapabilityCodes.Partner"/> capability; no Promotion persistence is touched.
/// </summary>
public sealed class PartnerRegistryStore(PartyDbContext db, IClock clock) : ICommercialPartnerRegistry
{
    /// <summary>Initial and default page size for the central partner selector.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>Upper bound accepted for a single page.</summary>
    public const int MaxPageSize = 100;

    /// <inheritdoc />
    public async Task<CommercialPartnerReference?> FindEligibleAsync(Guid partyId, CancellationToken cancellationToken)
    {
        if (partyId == Guid.Empty)
        {
            return null;
        }

        var row = await EligibleQuery()
            .Where(p => p.PartyId == partyId)
            .Select(p => new { p.PartyId, p.DisplayName, p.Kind, p.Status })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : Map(row.PartyId, row.DisplayName, row.Kind, row.Status);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, CommercialPartnerReference>> ResolveEligibleAsync(
        IReadOnlyCollection<Guid> partyIds,
        CancellationToken cancellationToken)
    {
        if (partyIds is null || partyIds.Count == 0)
        {
            return new Dictionary<Guid, CommercialPartnerReference>();
        }

        var ids = partyIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, CommercialPartnerReference>();
        }

        var rows = await EligibleQuery()
            .Where(p => ids.Contains(p.PartyId))
            .Select(p => new { p.PartyId, p.DisplayName, p.Kind, p.Status })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(
            row => row.PartyId,
            row => Map(row.PartyId, row.DisplayName, row.Kind, row.Status));
    }

    /// <inheritdoc />
    public async Task<CommercialPartnerPage> SearchEligibleAsync(
        PartnerRegistrySearch search,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var page = Math.Max(1, search.Page);
        var pageSize = Math.Clamp(search.PageSize <= 0 ? DefaultPageSize : search.PageSize, 1, MaxPageSize);
        var query = EligibleQuery();
        if (!string.IsNullOrWhiteSpace(search.Term))
        {
            var term = search.Term.Trim().ToLowerInvariant();
            query = query.Where(p => p.DisplayName.ToLower().Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(p => p.DisplayName)
            .ThenBy(p => p.PartyId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new { p.PartyId, p.DisplayName, p.Kind, p.Status })
            .ToListAsync(cancellationToken);
        var items = rows.Select(row => Map(row.PartyId, row.DisplayName, row.Kind, row.Status)).ToList();
        return new CommercialPartnerPage(items, page, pageSize, total);
    }

    /// <inheritdoc />
    public async Task<CommercialPartnerReference?> RegisterAsync(Guid partyId, CancellationToken cancellationToken)
    {
        if (partyId == Guid.Empty)
        {
            return null;
        }

        var party = await db.Parties
            .Include(p => p.Capabilities)
            .SingleOrDefaultAsync(p => p.PartyId == partyId, cancellationToken);
        if (party is null || party.Kind != PartyKind.Organization)
        {
            return null;
        }

        if (!party.Capabilities.Any(c => c.CapabilityCode == PartyCapabilityCodes.Partner))
        {
            party.GrantCapability(PartyCapabilityCodes.Partner, clock.UtcNow);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Map(party.PartyId, party.DisplayName, party.Kind, party.Status);
    }

    /// <inheritdoc />
    public async Task<bool> DeactivateAsync(Guid partyId, CancellationToken cancellationToken)
    {
        if (partyId == Guid.Empty)
        {
            return false;
        }

        var party = await db.Parties
            .Include(p => p.Capabilities)
            .SingleOrDefaultAsync(p => p.PartyId == partyId, cancellationToken);
        if (party is null)
        {
            return false;
        }

        var capability = party.Capabilities.FirstOrDefault(c => c.CapabilityCode == PartyCapabilityCodes.Partner);
        if (capability is null)
        {
            return false;
        }

        db.Capabilities.Remove(capability);
        party.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private IQueryable<BusinessParty> EligibleQuery() =>
        db.Parties.AsNoTracking().Where(p =>
            p.Kind == PartyKind.Organization
            && p.Status == PartyStatus.Active
            && p.Capabilities.Any(c => c.CapabilityCode == PartyCapabilityCodes.Partner));

    private static CommercialPartnerReference Map(
        Guid partyId,
        string displayName,
        PartyKind kind,
        PartyStatus status) =>
        new(
            partyId,
            displayName,
            kind.ToString(),
            status.ToString(),
            kind == PartyKind.Organization && status == PartyStatus.Active);
}

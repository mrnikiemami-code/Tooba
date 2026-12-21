using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Party.Contracts.Ports;
using Tooba.Party.Domain.Aggregates;
using Tooba.Party.Domain.Enums;
using Tooba.Party.Infrastructure.Persistence;

namespace Tooba.Party.Infrastructure.Admin;

/// <summary>
/// Party-owned commercial partner registry backed by the existing <c>party.parties</c> and
/// <c>party.party_capabilities</c> tables. Eligibility is an active organization Party holding an
/// active <see cref="PartyCapabilityCodes.Partner"/> capability; no Promotion persistence is touched.
/// Revoked capabilities remain persisted with <see cref="PartyCapability.DeactivatedAt"/> as history.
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
            .Select(p => new
            {
                p.PartyId,
                p.DisplayName,
                p.Kind,
                p.Status,
                Code = p.Capabilities
                    .Where(c => c.CapabilityCode == PartyCapabilityCodes.Partner && c.DeactivatedAt == null)
                    .Select(c => c.PartnerCode)
                    .FirstOrDefault(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : Map(row.PartyId, row.DisplayName, row.Kind, row.Status, row.Code);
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
            .Select(p => new
            {
                p.PartyId,
                p.DisplayName,
                p.Kind,
                p.Status,
                Code = p.Capabilities
                    .Where(c => c.CapabilityCode == PartyCapabilityCodes.Partner && c.DeactivatedAt == null)
                    .Select(c => c.PartnerCode)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(
            row => row.PartyId,
            row => Map(row.PartyId, row.DisplayName, row.Kind, row.Status, row.Code));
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
            query = query.Where(p => p.DisplayName.ToLower().Contains(term)
                || p.Capabilities.Any(c => c.CapabilityCode == PartyCapabilityCodes.Partner
                    && c.DeactivatedAt == null
                    && c.PartnerCode != null
                    && c.PartnerCode.ToLower().Contains(term)));
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(p => p.DisplayName)
            .ThenBy(p => p.PartyId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new
            {
                p.PartyId,
                p.DisplayName,
                p.Kind,
                p.Status,
                Code = p.Capabilities
                    .Where(c => c.CapabilityCode == PartyCapabilityCodes.Partner && c.DeactivatedAt == null)
                    .Select(c => c.PartnerCode)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var items = rows.Select(row => Map(row.PartyId, row.DisplayName, row.Kind, row.Status, row.Code)).ToList();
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

        var existing = party.Capabilities
            .Where(c => c.CapabilityCode == PartyCapabilityCodes.Partner)
            .OrderByDescending(c => c.DeactivatedAt == null)
            .ThenByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .FirstOrDefault();
        if (existing is not null && existing.DeactivatedAt is null)
        {
            if (string.IsNullOrWhiteSpace(existing.PartnerCode))
            {
                existing.PartnerCode = party.ResolvePartnerCode();
                party.UpdatedAt = clock.UtcNow;
                AppendHistory(party.PartyId, existing, "code_assigned", clock.UtcNow);
                await db.SaveChangesAsync(cancellationToken);
            }

            return await FindEligibleAsync(party.PartyId, cancellationToken);
        }

        var now = clock.UtcNow;
        var granted = party.GrantCapability(PartyCapabilityCodes.Partner, now);
        AppendHistory(party.PartyId, granted, existing is null ? "granted" : "reactivated", now);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return await FindEligibleAsync(party.PartyId, cancellationToken);
        }

        return await FindEligibleAsync(party.PartyId, cancellationToken);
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

        var capability = party.Capabilities.FirstOrDefault(c => c.CapabilityCode == PartyCapabilityCodes.Partner
            && c.DeactivatedAt == null);
        if (capability is null)
        {
            return false;
        }

        var now = clock.UtcNow;
        party.RevokeCapability(capability, now);
        AppendHistory(party.PartyId, capability, "revoked", now);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private void AppendHistory(Guid partyId, PartyCapability capability, string action, DateTimeOffset now) =>
        db.CapabilityHistory.Add(new PartyCapabilityHistory
        {
            HistoryId = UuidV7.New(),
            PartyId = partyId,
            CapabilityId = capability.Id,
            CapabilityCode = capability.CapabilityCode,
            PartnerCode = capability.PartnerCode,
            Action = action,
            OccurredAt = now,
        });

    private IQueryable<BusinessParty> EligibleQuery() =>
        db.Parties.AsNoTracking().Where(p =>
            p.Kind == PartyKind.Organization
            && p.Status == PartyStatus.Active
            && p.Capabilities.Any(c => c.CapabilityCode == PartyCapabilityCodes.Partner
                && c.DeactivatedAt == null && c.PartnerCode != null && c.PartnerCode != ""
                && !db.Capabilities.Any(other => other.PartyId != p.PartyId
                    && other.CapabilityCode == PartyCapabilityCodes.Partner && other.PartnerCode == c.PartnerCode)));

    private static CommercialPartnerReference Map(
        Guid partyId,
        string displayName,
        PartyKind kind,
        PartyStatus status,
        string? code) =>
        new(
            partyId,
            displayName,
            kind.ToString(),
            status.ToString(),
            kind == PartyKind.Organization && status == PartyStatus.Active && !string.IsNullOrWhiteSpace(code),
            code);
}

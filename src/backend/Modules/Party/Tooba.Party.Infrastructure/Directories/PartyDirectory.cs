using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Party.Application.Models;
using Tooba.Party.Application.Ports;
using Tooba.Party.Contracts.Errors;
using Tooba.Party.Contracts.Ports;
using Tooba.Party.Domain.Aggregates;
using Tooba.Party.Domain.Enums;
using Tooba.Party.Infrastructure.Persistence;

namespace Tooba.Party.Infrastructure.Directories;

/// <summary>
/// پیاده‌سازی نوشتن/خواندن Party روی schema همین ماژول. SpiceDB را در SaveChanges صدا نمی‌زند.
/// </summary>
public sealed class PartyDirectory : IPartyDirectory, IPartyLookupGateway, IPartyLookup, IPartyActorLookup
{
    private readonly PartyDbContext _db;

    /// <summary>
    /// دایرکتوری را به DbContext Tenant-aware وصل می‌کند نه به parse Host.
    /// </summary>
    public PartyDirectory(PartyDbContext db) => _db = db;

    async Task<Guid?> IPartyActorLookup.FindPartyIdByUserIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty) return null;
        var linked = await _db.UserLinks.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => x.PartyId)
            .Distinct()
            .Take(2)
            .ToListAsync(cancellationToken);
        if (linked.Count == 1) return linked[0];
        if (linked.Count > 1) return null;
        var memberships = await _db.Memberships.AsNoTracking()
            .Where(x => x.UserId == userId && x.RelationCode == MembershipRelationCodes.Member)
            .Select(x => x.PartyId)
            .Distinct()
            .Take(2)
            .ToListAsync(cancellationToken);
        return memberships.Count == 1 ? memberships[0] : null;
    }

    /// <inheritdoc />
    public async Task<PartyReference?> FindByIdAsync(Guid partyId, CancellationToken cancellationToken)
    {
        var party = await _db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.PartyId == partyId, cancellationToken);
        return party is null ? null : new PartyReference(party.PartyId, party.Kind, party.DisplayName);
    }

    async Task<PartyLookupResult?> IPartyLookup.FindByIdAsync(Guid partyId, CancellationToken cancellationToken)
    {
        var party = await _db.Parties.AsNoTracking()
            .SingleOrDefaultAsync(x => x.PartyId == partyId, cancellationToken);
        return party is null ? null : new PartyLookupResult(party.PartyId, party.Kind.ToString(), party.DisplayName);
    }

    /// <inheritdoc />
    async Task<IReadOnlyDictionary<Guid, string>> IPartyLookup.GetDisplayNamesAsync(
        IReadOnlyList<Guid> partyIds,
        CancellationToken cancellationToken)
    {
        if (partyIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var rows = await _db.Parties.AsNoTracking()
            .Where(x => partyIds.Contains(x.PartyId))
            .Select(x => new { x.PartyId, x.DisplayName })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(x => x.PartyId, x => x.DisplayName);
    }

    /// <inheritdoc />
    async Task<IReadOnlyList<Guid>> IPartyLookup.SearchIdsByDisplayNameAsync(
        string term,
        int take,
        CancellationToken cancellationToken)
    {
        var normalized = term.Trim().ToLower();
        return await _db.Parties.AsNoTracking()
            .Where(p => p.DisplayName.ToLower().Contains(normalized))
            .Select(p => p.PartyId)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    async Task<IReadOnlyList<Guid>> IPartyLookup.FilterIdsByDisplayNameAsync(
        string? op,
        string? value,
        IReadOnlyList<string>? values,
        int take,
        CancellationToken cancellationToken)
    {
        var operatorKind = (op ?? string.Empty).Trim();
        var text = (value ?? string.Empty).Trim().ToLowerInvariant();
        IQueryable<BusinessParty> q = _db.Parties.AsNoTracking();
        q = operatorKind switch
        {
            "blank" => q.Where(x => x.DisplayName == null || x.DisplayName.Trim() == ""),
            "notBlank" => q.Where(x => x.DisplayName != null && x.DisplayName.Trim() != ""),
            "equals" => q.Where(x => x.DisplayName.ToLower() == text),
            "notEqual" => q.Where(x => x.DisplayName.ToLower() != text),
            "startsWith" => q.Where(x => x.DisplayName.ToLower().StartsWith(text)),
            "endsWith" => q.Where(x => x.DisplayName.ToLower().EndsWith(text)),
            "notContains" => q.Where(x => !x.DisplayName.ToLower().Contains(text)),
            _ => q.Where(x => x.DisplayName.ToLower().Contains(text)),
        };
        return await q.Select(x => x.PartyId).Take(take).ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<PartyReference> CreatePersonAsync(string displayName, CancellationToken cancellationToken)
    {
        var party = BusinessParty.CreatePerson(displayName, DateTimeOffset.UtcNow);
        _db.Parties.Add(party);
        await _db.SaveChangesAsync(cancellationToken);
        return new PartyReference(party.PartyId, party.Kind, party.DisplayName);
    }

    /// <inheritdoc />
    public async Task<OrganizationReference> CreateOrganizationAsync(string displayName, string? legalName, CancellationToken cancellationToken)
    {
        var party = BusinessParty.CreateOrganization(displayName, legalName, DateTimeOffset.UtcNow);
        _db.Parties.Add(party);
        await _db.SaveChangesAsync(cancellationToken);
        return new OrganizationReference(party.PartyId, party.DisplayName, party.LegalName);
    }

    /// <inheritdoc />
    public async Task<UserPartyLinkReference> LinkUserAsync(Guid userId, Guid partyId, CancellationToken cancellationToken)
    {
        if (!await _db.Parties.AnyAsync(x => x.PartyId == partyId, cancellationToken))
        {
            throw new SemanticException(new SemanticError(PartyErrorCodes.OperationRejected));
        }

        var link = UserPartyLink.Bind(userId, partyId, DateTimeOffset.UtcNow);
        _db.UserLinks.Add(link);
        await _db.SaveChangesAsync(cancellationToken);
        return new UserPartyLinkReference(link.LinkId, link.UserId, link.PartyId);
    }

    /// <inheritdoc />
    public async Task<MembershipReference> EstablishMembershipAsync(Guid userId, Guid partyId, string relationCode, CancellationToken cancellationToken)
    {
        if (!await _db.Parties.AnyAsync(x => x.PartyId == partyId, cancellationToken))
        {
            throw new SemanticException(new SemanticError(PartyErrorCodes.OperationRejected));
        }

        var membership = PartyMembership.Establish(userId, partyId, relationCode, DateTimeOffset.UtcNow);
        _db.Memberships.Add(membership);
        await _db.SaveChangesAsync(cancellationToken);
        return new MembershipReference(membership.MembershipId, membership.UserId, membership.PartyId, membership.RelationCode, membership.Status);
    }

    /// <inheritdoc />
    public async Task<OrganizationRelationshipReference> RelateOrganizationsAsync(Guid fromPartyId, Guid toPartyId, string relationCode, CancellationToken cancellationToken)
    {
        var from = await _db.Parties.SingleAsync(x => x.PartyId == fromPartyId, cancellationToken);
        var to = await _db.Parties.SingleAsync(x => x.PartyId == toPartyId, cancellationToken);
        if (from.Kind != PartyKind.Organization || to.Kind != PartyKind.Organization)
        {
            throw new SemanticException(new SemanticError(PartyErrorCodes.OperationRejected));
        }

        var relationship = OrganizationRelationship.Connect(fromPartyId, toPartyId, relationCode, DateTimeOffset.UtcNow);
        _db.OrganizationRelationships.Add(relationship);
        await _db.SaveChangesAsync(cancellationToken);
        return new OrganizationRelationshipReference(
            relationship.RelationshipId,
            relationship.FromPartyId,
            relationship.ToPartyId,
            relationship.RelationCode);
    }

    /// <inheritdoc />
    public async Task GrantOrganizationCapabilityAsync(Guid organizationPartyId, string capabilityCode, CancellationToken cancellationToken)
    {
        var party = await _db.Parties.Include(x => x.Capabilities).SingleAsync(x => x.PartyId == organizationPartyId, cancellationToken);
        party.GrantCapability(capabilityCode, DateTimeOffset.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OrganizationProfileSnapshot?> GetOrganizationProfileAsync(Guid partyId, CancellationToken cancellationToken)
    {
        var party = await _db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.PartyId == partyId, cancellationToken);
        if (party is null || party.Kind != PartyKind.Organization)
        {
            return null;
        }

        return MapOrganizationProfile(party);
    }

    /// <inheritdoc />
    public async Task<OrganizationProfileSnapshot> UpdateOrganizationProfileAsync(
        Guid partyId,
        OrganizationProfileWrite input,
        CancellationToken cancellationToken)
    {
        var party = await _db.Parties.SingleOrDefaultAsync(x => x.PartyId == partyId, cancellationToken)
            ?? throw new SemanticException(new SemanticError(PartyErrorCodes.SellerSettingsRejected));
        party.UpdateOrganizationProfile(
            input.DisplayName,
            input.LegalName,
            input.Description,
            input.SupportPhone,
            input.SupportEmail,
            input.AddressLine,
            DateTimeOffset.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        return MapOrganizationProfile(party);
    }

    private static OrganizationProfileSnapshot MapOrganizationProfile(BusinessParty party) =>
        new(
            party.PartyId,
            party.DisplayName,
            party.LegalName,
            party.Description,
            party.SupportPhone,
            party.SupportEmail,
            party.AddressLine,
            party.UpdatedAt);
}

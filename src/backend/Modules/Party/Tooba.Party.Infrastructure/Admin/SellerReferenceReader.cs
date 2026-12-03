using Microsoft.EntityFrameworkCore;
using Tooba.Party.Application.Admin.Sellers.Queries;
using Tooba.Party.Domain.Enums;
using Tooba.Party.Infrastructure.Persistence;

namespace Tooba.Party.Infrastructure.Admin;

/// <summary>Party-owned seller capability references, without Offer or Order metrics or foreign persistence.</summary>
public sealed class SellerReferenceReader(PartyDbContext db) : ISellerReferenceReader
{
    /// <inheritdoc />
    public async Task<SellerReferencePage> QueryAsync(QuerySellerReferences request, CancellationToken token)
    {
        var query = db.Parties.AsNoTracking().Where(p => p.Capabilities.Any(c => c.CapabilityCode == PartyCapabilityCodes.Seller));
        if (request.IncludeIds is not null)
        {
            var ids = request.IncludeIds.Distinct().ToArray();
            query = query.Where(p => ids.Contains(p.PartyId));
        }
        else if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLowerInvariant();
            query = query.Where(p => p.DisplayName.ToLower().Contains(term));
        }
        var total = await query.CountAsync(token);
        var rows = await query.OrderBy(p => p.DisplayName).ThenBy(p => p.PartyId)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(p => new SellerReferenceRow(p.PartyId, p.DisplayName)).ToListAsync(token);
        return new SellerReferencePage(rows, total);
    }
}

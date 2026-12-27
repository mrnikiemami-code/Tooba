using Microsoft.EntityFrameworkCore;
using Tooba.Order.Contracts.Shipping;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Infrastructure.Persistence;

namespace Tooba.Order.Infrastructure.Integrations.Shipping;

internal sealed class PromotionShippingSelectionReader(OrderDbContext db) : IPromotionShippingSelectionReader
{
    public async Task<IReadOnlyList<PromotionShippingSelection>> ReadAsync(
        IReadOnlyList<PromotionShippingSelectionKey> keys, CancellationToken token)
    {
        if (keys.Count is < 1 or > 40 || keys.Any(k => k.CartId == Guid.Empty || k.CartVersion < 0)
            || keys.Distinct().Count() != keys.Count)
            return [];
        var requested = keys.ToHashSet();
        var ids = keys.Select(k => k.CartId).Distinct().ToArray();
        // One database statement: group and membership must belong to the same selection revision.
        var drafts = await db.ShippingDrafts.AsNoTracking().AsSingleQuery()
            .Where(x => ids.Contains(x.CartId) && x.SelectionRevision > 0)
            .Include(x => x.ShippingGroups).ThenInclude(x => x.Lines).ToArrayAsync(token);
        var result = new List<PromotionShippingSelection>();
        foreach (var draft in drafts)
        {
            var key = new PromotionShippingSelectionKey(draft.CartId, draft.CartVersion);
            if (!requested.Contains(key) || draft.ShippingGroups.Count == 0
                || draft.ShippingGroups.Any(g => g.CartId != draft.CartId || g.State != CartShippingDraftGroup.DraftState
                    || g.ShippingGroupId == Guid.Empty || g.SellerPartyId == Guid.Empty
                    || string.IsNullOrWhiteSpace(g.MethodCode) || string.IsNullOrWhiteSpace(g.Currency)
                    || g.Lines.Count == 0 || g.Lines.Any(l => l.ShippingGroupId != g.ShippingGroupId || l.CartLineId == Guid.Empty)))
                continue;
            if (draft.ShippingGroups.Select(g => g.ShippingGroupId).Distinct().Count() != draft.ShippingGroups.Count)
                continue;
            var lines = draft.ShippingGroups.SelectMany(g => g.Lines).Select(l => l.CartLineId).ToArray();
            if (lines.Distinct().Count() != lines.Length) continue;
            result.Add(new(key, draft.SelectionRevision, draft.ShippingGroups.Select(g =>
                new PromotionShippingSelectionGroup(g.ShippingGroupId, g.SellerPartyId, g.Currency,
                    g.MethodCode, g.Lines.Select(l => l.CartLineId).ToArray())).ToArray()));
        }
        return result;
    }

    public Task<long?> ReadRevisionAsync(PromotionShippingSelectionKey key, CancellationToken token) =>
        db.ShippingDrafts.AsNoTracking().Where(x => x.CartId == key.CartId && x.CartVersion == key.CartVersion
            && x.SelectionRevision > 0).Select(x => (long?)x.SelectionRevision).SingleOrDefaultAsync(token);
}

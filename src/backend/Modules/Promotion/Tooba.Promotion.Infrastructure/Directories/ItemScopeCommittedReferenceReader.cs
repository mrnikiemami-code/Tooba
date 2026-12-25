using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Validates an exact committed selection snapshot before exposing any of its members.</summary>
internal static class ItemScopeCommittedReferenceReader
{
    internal static async Task<IReadOnlyList<Guid>> ReadAsync(
        IPromotionItemScopeSelectionStore store, Guid? ownerSellerId, string market, string currency,
        string kind, PromotionItemScopeSelectionRef reference, CancellationToken token)
    {
        if (reference.SelectionSetId == Guid.Empty || reference.SetRevision < 1 || reference.MemberCount < 0)
            throw Invalid();

        var owner = new PromotionItemScopeSelectionOwner(ownerSellerId);
        var before = await store.GetSetAsync(owner, reference.SelectionSetId, token);
        if (before.SelectionSetId != reference.SelectionSetId || before.OwnerSellerId != ownerSellerId
            || !string.Equals(before.Kind, kind, StringComparison.Ordinal)
            || !string.Equals(before.Market, market, StringComparison.Ordinal)
            || !string.Equals(before.Currency, currency, StringComparison.Ordinal)
            || before.Revision != reference.SetRevision || before.MemberCount != reference.MemberCount)
            throw Invalid();

        var members = await store.GetSetMemberIdsAsync(ownerSellerId, reference.SelectionSetId, kind, token);
        // The store's membership PK guarantees unique IDs. A concurrent commit between the metadata
        // and member reads must not be interpreted as the selected revision, even at the same count.
        var after = await store.GetSetAsync(owner, reference.SelectionSetId, token);
        if (before != after || members.Count != reference.MemberCount || members.Any(id => id == Guid.Empty))
            throw Invalid();

        return members;
    }

    private static ContractOperationException Invalid() =>
        new(PromotionErrorCodes.BenefitSelectionInvalid);
}

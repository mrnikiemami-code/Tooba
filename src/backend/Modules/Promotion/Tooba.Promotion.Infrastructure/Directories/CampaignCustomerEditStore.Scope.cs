using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignCustomerEditStore
{
    // A restricted confirmation must authorize removals too, including base rows absent from the effective set.
    // The campaign lock makes the overlay count and ordered stream stable until confirmation completes.
    private async Task RequireRemovedMembersAdmittedAsync(CampaignCustomerEditSession session,
        CampaignCustomerDirectoryGrant grant, CancellationToken token)
    {
        var removed = db.Set<CampaignCustomerEditMember>().AsNoTracking()
            .Where(x => x.SessionId == session.SessionId && !x.IsSelected);
        var count = await removed.CountAsync(token);
        if (count == 0) return;
        await RequireAdmissionStreamAsync(removed.OrderBy(x => x.CustomerUserId)
            .Select(x => x.CustomerUserId).AsAsyncEnumerable(), count, grant, token);
    }
}

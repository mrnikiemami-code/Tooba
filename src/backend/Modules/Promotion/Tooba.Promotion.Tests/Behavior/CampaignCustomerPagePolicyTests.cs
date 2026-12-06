using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerPagePolicyTests
{
    [Fact]
    public void Page_and_probe_limit_is_twenty()
    {
        var query = new GridQueryRequest(1, 20, null, [], []);
        CampaignCustomerPagePolicy.Validate(query);
        Assert.Throws<ContractOperationException>(() => CampaignCustomerPagePolicy.Validate(query with { PageSize = 21 }));
        Assert.Throws<ContractOperationException>(() => CampaignCustomerPagePolicy.Validate(query with { Page = 0 }));
        var ids = Enumerable.Range(0, 21).Select(_ => Guid.NewGuid()).ToArray();
        Assert.Equal(20, CampaignCustomerPagePolicy.ValidateProbe(ids[..20]).Length);
        Assert.Throws<ContractOperationException>(() => CampaignCustomerPagePolicy.ValidateProbe(ids));
        Assert.Throws<ContractOperationException>(() => CampaignCustomerPagePolicy.ValidateProbe([ids[0], ids[0]]));
    }

    [Fact]
    public void Selected_page_counts_all_filtered_matches_even_after_visible_window_is_full()
    {
        var window = new CampaignCustomerSelectedPageWindow(2, 20);
        var ids = Enumerable.Range(1, 15000).Select(i => new Guid(i, 0, 0, new byte[8])).ToArray();
        foreach (var batch in ids.Chunk(200)) window.Accept(batch);
        Assert.Equal(15000, window.TotalCount);
        Assert.Equal(ids[20..40], window.Ids.ToArray());
    }

    [Fact]
    public void Empty_late_page_retains_exact_filtered_total()
    {
        var window = new CampaignCustomerSelectedPageWindow(4, 20);
        window.Accept(Enumerable.Range(1, 3).Select(i => new Guid(i, 0, 0, new byte[8])));
        Assert.Empty(window.Ids);
        Assert.Equal(3, window.TotalCount);
    }
}

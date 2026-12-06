using System.Runtime.CompilerServices;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerSelectionIntersectionTests
{
    [Fact]
    public void Tiny_selection_never_uses_global_scan_and_large_comparable_set_can_merge()
    {
        Assert.False(CampaignCustomerSelectionIntersection.UseMerge(20, 500000));
        Assert.False(CampaignCustomerSelectionIntersection.UseMerge(15000, 500000));
        Assert.True(CampaignCustomerSelectionIntersection.UseMerge(15000, 30000));
        Assert.True(CampaignCustomerSelectionIntersection.UseMerge(500000, 500000));
    }

    [Theory]
    [InlineData(15000)]
    [InlineData(500000)]
    public async Task Merge_keeps_only_twenty_visible_ids_and_exact_intersection_count(int total)
    {
        static Guid Id(int i) => new(i, 0, 0, new byte[8]);
        static async IAsyncEnumerable<Guid> Stream(int count, int stride, [EnumeratorCancellation] CancellationToken token = default)
        {
            await Task.CompletedTask;
            for (var i = 1; i <= count; i += stride)
            {
                token.ThrowIfCancellationRequested();
                yield return Id(i);
            }
        }
        var window = new CampaignCustomerSelectedPageWindow(2, 20);
        await foreach (var id in CampaignCustomerSelectionIntersection.MergeAsync(Stream(total, 1), Stream(total, 2), CancellationToken.None))
            window.Accept(id);
        Assert.Equal((total + 1) / 2, window.TotalCount);
        Assert.Equal(20, window.Ids.Count);
        Assert.Equal(Id(41), window.Ids[0]);
        Assert.Equal(Id(79), window.Ids[^1]);
    }
}

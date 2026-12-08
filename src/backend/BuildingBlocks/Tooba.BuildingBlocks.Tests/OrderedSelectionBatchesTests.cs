using System.Runtime.CompilerServices;
using Tooba.BuildingBlocks.Grid;
using Xunit;

namespace Tooba.BuildingBlocks.Tests;

public sealed class OrderedSelectionBatchesTests
{
    private static readonly byte[] Tail = new byte[8];
    private static Guid Id(int i) => new(i, 0, 0, Tail);
    private static Exception Conflict() => new InvalidOperationException("stream-conflict");

    private static async IAsyncEnumerable<Guid> Stream(IEnumerable<int> values,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.CompletedTask;
        foreach (var i in values)
        {
            token.ThrowIfCancellationRequested();
            yield return i == 0 ? Guid.Empty : Id(i);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(20, 1)]
    [InlineData(200, 1)]
    [InlineData(201, 2)]
    [InlineData(15000, 75)]
    [InlineData(500000, 2500)]
    public async Task Unknown_total_is_counted_without_unbounded_batches(int total, int batches)
    {
        var calls = 0;
        var seen = 0;
        var count = await OrderedSelectionBatches.ProcessAsync(Stream(Enumerable.Range(1, total)), null, (ids, _) =>
        {
            Assert.InRange(ids.Length, 1, 200);
            Assert.Equal(Id(seen + 1), ids[0]);
            seen += ids.Length;
            calls++;
            return Task.CompletedTask;
        }, Conflict, CancellationToken.None);
        Assert.Equal(total, count);
        Assert.Equal(total, seen);
        Assert.Equal(batches, calls);
    }

    [Fact]
    public async Task Rejects_duplicate_across_batch_boundary_and_wrong_order()
    {
        foreach (var items in new[] { Enumerable.Range(1, 200).Append(200), new[] { 2, 1 }.AsEnumerable(),
            new[] { 0 }.AsEnumerable() })
            await Assert.ThrowsAsync<InvalidOperationException>(() => OrderedSelectionBatches.ProcessAsync(
                Stream(items), null, (_, _) => Task.CompletedTask, Conflict, CancellationToken.None));
    }

    [Theory]
    [InlineData(199, 200)]
    [InlineData(201, 200)]
    public async Task Rejects_changed_expected_count_before_incomplete_flush(int actual, int expected)
    {
        var calls = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => OrderedSelectionBatches.ProcessAsync(
            Stream(Enumerable.Range(1, actual)), expected, (_, _) =>
            {
                calls++;
                return Task.CompletedTask;
            }, Conflict, CancellationToken.None));
        Assert.Equal(actual > expected ? 1 : 0, calls);
    }

    [Fact]
    public async Task Cancellation_after_a_full_batch_stops_processing()
    {
        using var cts = new CancellationTokenSource();
        var calls = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OrderedSelectionBatches.ProcessAsync(
            Stream(Enumerable.Range(1, 201)), null, (_, _) =>
            {
                calls++;
                cts.Cancel();
                return Task.CompletedTask;
            }, Conflict, cts.Token));
        Assert.Equal(1, calls);
    }
}

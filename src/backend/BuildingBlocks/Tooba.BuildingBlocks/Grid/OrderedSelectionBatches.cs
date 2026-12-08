namespace Tooba.BuildingBlocks.Grid;

/// <summary>پردازش مشترک جریان شناسه‌های مرتب و یکتا با حافظه محدود؛ مالک فراخوان مسئول تراکنش و مجوز است.</summary>
public static class OrderedSelectionBatches
{
    /// <summary>حد مشترک هر دسته پردازش شناسه.</summary>
    public const int BatchSize = 200;

    /// <summary>خواندن جریان صعودی، کنترل تکرار و شمار مورد انتظار؛ بدون انباشت همه شناسه‌ها.</summary>
    public static async Task<int> ProcessAsync(IAsyncEnumerable<Guid> matches, int? expectedCount,
        Func<Guid[], CancellationToken, Task> process, Func<Exception> streamConflict, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(process);
        ArgumentNullException.ThrowIfNull(streamConflict);
        if (expectedCount is < 0) throw new ArgumentOutOfRangeException(nameof(expectedCount));

        var batch = new List<Guid>(BatchSize);
        Guid? previous = null;
        var seen = 0;

        async Task FlushAsync()
        {
            if (batch.Count == 0) return;
            token.ThrowIfCancellationRequested();
            await process(batch.ToArray(), token);
            batch.Clear();
        }

        await foreach (var id in matches.WithCancellation(token))
        {
            token.ThrowIfCancellationRequested();
            if (id == Guid.Empty || (previous.HasValue && id.CompareTo(previous.Value) <= 0)
                || seen == int.MaxValue || seen == expectedCount)
                throw streamConflict();
            previous = id;
            seen++;
            batch.Add(id);
            if (batch.Count == BatchSize) await FlushAsync();
        }

        if (expectedCount.HasValue && seen != expectedCount.Value) throw streamConflict();
        await FlushAsync();
        token.ThrowIfCancellationRequested();
        return seen;
    }
}

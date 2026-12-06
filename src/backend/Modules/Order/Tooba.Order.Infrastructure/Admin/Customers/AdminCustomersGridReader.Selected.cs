using System.Data;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks.Grid;
using Tooba.Order.Contracts.Admin;

namespace Tooba.Order.Infrastructure.Admin.Customers;

internal sealed partial class AdminCustomersGridReader
{
    public async IAsyncEnumerable<Guid> ReadMatchingSelectedUserIdsAsync(GridQueryRequest request,
        AdminCustomerSelectionScope scope, IAsyncEnumerable<Guid[]> selectedBatches,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(selectedBatches);
        var normalized = PrepareMatchingQuery(request, scope).Query;
        await using var tx = await orders.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        Guid? previous = null;
        await foreach (var batch in selectedBatches.WithCancellation(cancellationToken))
        {
            if (batch is null || batch.Length is < 1 or > 200)
                throw new ArgumentException("Selected customer batch must contain 1 to 200 ordered IDs.");
            foreach (var id in batch)
            {
                if (id == Guid.Empty || (previous.HasValue && previous.Value.CompareTo(id) >= 0))
                    throw new ArgumentException("Selected customer IDs must be unique and ascending.");
                previous = id;
            }
            var matches = await BuildFilteredAggregates(normalized, scope, batch)
                .Select(x => x.UserId).ToArrayAsync(cancellationToken);
            var matched = matches.ToHashSet();
            foreach (var id in batch)
                if (matched.Contains(id)) yield return id;
        }
        await tx.CommitAsync(cancellationToken);
    }
}

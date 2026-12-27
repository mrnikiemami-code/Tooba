using System.Data;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks.Grid;
using Tooba.Order.Application.Admin.Customers;
using Tooba.Order.Application.Admin.Customers.Models;
using Tooba.Order.Application.Admin.Customers.Ports;
using Tooba.Order.Application.Storefront.Services;
using Tooba.Order.Contracts.Admin;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Order.Domain.Aggregates;
using Tooba.Persistence.Grid;

namespace Tooba.Order.Infrastructure.Admin.Customers;

/// <summary>
/// پرس‌وجوی DB-native مشتریان Admin بر پایهٔ PlacedByUserId.
/// فیلترها به‌صورت subquery در دیتابیس می‌مانند؛ مصرف انتخاب حجیم با stream و snapshot تراکنشی است.
/// </summary>
internal sealed partial class AdminCustomersGridReader(OrderDbContext orders)
    : IAdminCustomersGridReader, IAdminCustomerSelectionSource
{
    public async Task<IReadOnlyList<AdminCustomerListItem>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await orders.Checkouts.AsNoTracking()
            .Select(x => new
            {
                x.PlacedByUserId,
                x.RecipientName,
                x.RecipientFirstName,
                x.RecipientLastName,
                x.ContactMobile,
                x.SubmittedAt,
            })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(x => x.PlacedByUserId)
            .Select(group =>
            {
                var latest = group.OrderByDescending(x => x.SubmittedAt).First();
                return new AdminCustomerListItem(
                    group.Key,
                    StorefrontRecipientNames.DisplayOrFallback(
                        latest.RecipientFirstName,
                        latest.RecipientLastName,
                        latest.RecipientName),
                    string.IsNullOrWhiteSpace(latest.ContactMobile) ? null : latest.ContactMobile,
                    group.Count(),
                    latest.SubmittedAt,
                    "Active");
            })
            .OrderByDescending(x => x.LastOrderAt)
            .ToList();
    }

    public Task<GridPageResponse<AdminCustomerListItem>> QueryAsync(GridQueryRequest request, CancellationToken cancellationToken) =>
        QueryPageAsync(request, cancellationToken, null);

    private async Task<GridPageResponse<AdminCustomerListItem>> QueryPageAsync(
        GridQueryRequest request, CancellationToken cancellationToken, AdminCustomerSelectionScope? scope)
    {
        var aggregates = BuildFilteredAggregates(request, scope);
        var total = await aggregates.CountAsync(cancellationToken);
        if (total == 0)
        {
            return new GridPageResponse<AdminCustomerListItem>([], request.Page, request.PageSize, 0);
        }

        var sort = request.Sort.FirstOrDefault() ?? new GridSortRequest("activity", "desc");
        var ordered = Order(aggregates, sort);
        var pageAggs = await ordered
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        var items = await MaterializePageAsync(pageAggs, cancellationToken, scope);
        return new GridPageResponse<AdminCustomerListItem>(items, request.Page, request.PageSize, total);
    }

    /// <summary>
    /// Streams the complete matching identity set in stable UserId order.
    /// The repeatable-read transaction keeps the source population fixed for the whole enumeration.
    /// No customer IDs are materialized as an unbounded application collection.
    /// </summary>
    public async IAsyncEnumerable<Guid> ReadMatchingCustomerUserIdsAsync(
        GridQueryRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default, AdminCustomerSelectionScope? scope = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalized = PrepareMatchingQuery(request, scope).Query;

        await using var transaction = await orders.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken);
        var matchingIds = BuildMatchingIds(normalized, scope).OrderBy(x => x);

        await foreach (var userId in matchingIds
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return userId;
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<GridPageResponse<AdminCustomerSelectionCandidate>> ReadCandidatePageAsync(GridQueryRequest request,
        AdminCustomerSelectionScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(scope);
        if (request.Page < 1 || request.Page > int.MaxValue / 20 || request.PageSize is < 1 or > 20)
            throw new ArgumentException("Customer selection page must contain 1 to 20 rows.", nameof(request));
        var normalized = AdminCustomersGridPolicy.Normalize(request);
        await using var tx = await orders.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var page = await QueryPageAsync(normalized, cancellationToken, scope);
        await tx.CommitAsync(cancellationToken);
        return new GridPageResponse<AdminCustomerSelectionCandidate>(page.Items.Select(ToCandidate).ToArray(),
            page.Page, page.PageSize, page.TotalCount);
    }

    private static AdminCustomerSelectionCandidate ToCandidate(AdminCustomerListItem x) =>
        new(x.CustomerUserId, x.DisplayName, x.ContactMobile, x.OrderCount, x.LastOrderAt, x.Status);

    /// <summary>Uses the same normalized predicate as the matching stream.</summary>
    public AdminCustomerMatchingQuery PrepareMatchingQuery(GridQueryRequest request, AdminCustomerSelectionScope? scope = null) =>
        AdminCustomerMatchingQueryPolicy.Prepare(request, scope);

    public Task<int> CountMatchingAsync(GridQueryRequest request, CancellationToken cancellationToken, AdminCustomerSelectionScope? scope = null) =>
        BuildMatchingIds(PrepareMatchingQuery(request, scope).Query, scope).CountAsync(cancellationToken);

    // An unfiltered identity query needs only the distinct authorized checkout users.
    // Keep aggregate/search/advanced-filter semantics on the canonical filtered path.
    private IQueryable<Guid> BuildMatchingIds(GridQueryRequest normalized, AdminCustomerSelectionScope? scope,
        Guid[]? selectedIds = null)
    {
        if (string.IsNullOrWhiteSpace(normalized.Search) && normalized.Filters.Count == 0
            && normalized.AdvancedFilter?.Conditions is not { Count: > 0 })
        {
            var checkouts = ScopedCheckouts(scope);
            if (selectedIds is not null) checkouts = checkouts.Where(x => selectedIds.Contains(x.PlacedByUserId));
            return checkouts.Select(x => x.PlacedByUserId).Distinct();
        }
        return BuildFilteredAggregates(normalized, scope, selectedIds).Select(x => x.UserId);
    }

    public async Task<IReadOnlyList<Guid>> ReadAdmittedUserIdsAsync(IReadOnlyCollection<Guid> customerUserIds,
        AdminCustomerSelectionScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (customerUserIds is null || customerUserIds.Count is < 1 or > 200
            || customerUserIds.Any(x => x == Guid.Empty)
            || customerUserIds.Distinct().Count() != customerUserIds.Count)
            throw new ArgumentException("Customer admission accepts 1 to 200 unique user IDs.", nameof(customerUserIds));
        var ids = customerUserIds.ToArray();
        return await ScopedCheckouts(scope).Where(x => ids.Contains(x.PlacedByUserId))
            .Select(x => x.PlacedByUserId).Distinct().OrderBy(x => x).ToArrayAsync(cancellationToken);
    }

    /// <summary>Hydrates only a visible selected page; the cross-module contract is capped at 20 IDs.</summary>
    public async Task<IReadOnlyList<AdminCustomerSelectionCandidate>> ReadByUserIdsAsync(
        IReadOnlyCollection<Guid> customerUserIds,
        CancellationToken cancellationToken, AdminCustomerSelectionScope? scope = null)
    {
        if (customerUserIds is null || customerUserIds.Count is < 1 or > 20
            || customerUserIds.Any(x => x == Guid.Empty)
            || customerUserIds.Distinct().Count() != customerUserIds.Count)
        {
            throw new ArgumentException("Customer selection hydration accepts 1 to 20 unique user IDs.", nameof(customerUserIds));
        }

        var ids = customerUserIds.ToArray();
        var rows = await BuildBaseAggregates(ScopedCheckouts(scope))
            .Where(x => ids.Contains(x.UserId))
            .OrderBy(x => x.UserId)
            .ToListAsync(cancellationToken);
        var materialized = await MaterializePageAsync(rows, cancellationToken, scope);
        return materialized.Select(ToCandidate).ToArray();
    }

    private IQueryable<CheckoutGroup> ScopedCheckouts(AdminCustomerSelectionScope? scope) =>
        AdminCustomerSelectionPopulation.Restrict(orders.Checkouts.AsNoTracking(), scope);

    private IQueryable<CustomerAgg> BuildFilteredAggregates(GridQueryRequest request, AdminCustomerSelectionScope? scope = null,
        Guid[]? selectedIds = null)
    {
        var checkouts = ScopedCheckouts(scope);
        // Restrict before grouping, so even aggregate and advanced predicates see only selected identities.
        if (selectedIds is not null) checkouts = checkouts.Where(x => selectedIds.Contains(x.PlacedByUserId));
        var baseAggregates = BuildBaseAggregates(checkouts);
        var filtered = baseAggregates;

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var matchingUserIds = EfGridQuery.ApplySearchAny(
                    checkouts,
                    request.Search,
                    c => c.RecipientName,
                    c => c.RecipientFirstName,
                    c => c.RecipientLastName,
                    c => c.ContactMobile)
                .Select(c => c.PlacedByUserId)
                .Distinct();
            filtered = filtered.Where(a => matchingUserIds.Contains(a.UserId));
        }

        foreach (var filter in request.Filters)
        {
            filtered = ApplyFilter(filtered, filter, checkouts);
        }

        if (request.AdvancedFilter?.Conditions is { Count: > 0 } advanced)
        {
            IQueryable<Guid>? advancedIds = null;
            for (var index = 0; index < advanced.Count; index++)
            {
                var condition = advanced[index];
                var filter = new GridFilterRequest(
                    condition.Field,
                    condition.Operator,
                    condition.Value,
                    condition.ValueTo,
                    condition.Values);
                var conditionIds = ApplyFilter(baseAggregates, filter, checkouts).Select(x => x.UserId);
                if (advancedIds is null)
                {
                    advancedIds = conditionIds;
                    continue;
                }

                advancedIds = request.AdvancedFilter.Connectors[index - 1] == "and"
                    ? advancedIds.Intersect(conditionIds)
                    : advancedIds.Union(conditionIds);
            }

            if (advancedIds is not null)
            {
                filtered = filtered.Where(x => advancedIds.Contains(x.UserId));
            }
        }

        return filtered;
    }

    private static IQueryable<CustomerAgg> BuildBaseAggregates(IQueryable<CheckoutGroup> checkouts) =>
        checkouts
            .GroupBy(x => x.PlacedByUserId)
            .Select(g => new CustomerAgg
            {
                UserId = g.Key,
                OrderCount = g.Count(),
                LastOrderAt = g.Max(x => x.SubmittedAt),
            });

    private static IQueryable<CustomerAgg> ApplyFilter(
        IQueryable<CustomerAgg> source,
        GridFilterRequest filter, IQueryable<CheckoutGroup> checkouts)
    {
        switch (filter.Field)
        {
            case "name":
            case "contact":
            {
                var ids = ResolveUserIdsByCheckoutText(filter, checkouts);
                return source.Where(a => ids.Contains(a.UserId));
            }
            case "orders":
                return EfGridQuery.ApplyIntFilter(source, x => x.OrderCount, filter);
            case "activity":
                return EfGridQuery.ApplyDateFilter(source, x => x.LastOrderAt, filter);
            case "status":
                return IsActiveOnlyFilter(filter) ? source : source.Where(_ => false);
            default:
                return source;
        }
    }

    private static bool IsActiveOnlyFilter(GridFilterRequest filter)
    {
        var op = (filter.Operator ?? string.Empty).Trim();
        if (op is "blank")
        {
            return false;
        }

        if (op is "notBlank")
        {
            return true;
        }

        var values = (filter.Values ?? [])
            .Concat(string.IsNullOrWhiteSpace(filter.Value) ? [] : [filter.Value!])
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (values.Count == 0)
        {
            return true;
        }

        return op switch
        {
            "notEqual" or "notIn" => !values.Contains("Active"),
            _ => values.Contains("Active"),
        };
    }

    private static IQueryable<Guid> ResolveUserIdsByCheckoutText(GridFilterRequest filter, IQueryable<CheckoutGroup> query)
    {
        if (filter.Field != "name")
        {
            return EfGridQuery.ApplyTextFilter(query, x => x.ContactMobile, filter)
                .Select(x => x.PlacedByUserId).Distinct();
        }

        var op = (filter.Operator ?? string.Empty).Trim();
        var byName = EfGridQuery.ApplyTextFilter(query, x => x.RecipientName, filter)
            .Select(x => x.PlacedByUserId);
        var byFirst = EfGridQuery.ApplyTextFilter(query, x => x.RecipientFirstName, filter)
            .Select(x => x.PlacedByUserId);
        var byLast = EfGridQuery.ApplyTextFilter(query, x => x.RecipientLastName, filter)
            .Select(x => x.PlacedByUserId);
        if (op is "blank" or "notEqual" or "notContains")
        {
            return byName.Intersect(byFirst).Intersect(byLast);
        }

        return byName.Concat(byFirst).Concat(byLast).Distinct();
    }

    private static IQueryable<CustomerAgg> Order(IQueryable<CustomerAgg> source, GridSortRequest sort)
    {
        var asc = sort.Direction == "asc";
        return sort.Field switch
        {
            "orders" => asc
                ? source.OrderBy(x => x.OrderCount).ThenBy(x => x.UserId)
                : source.OrderByDescending(x => x.OrderCount).ThenBy(x => x.UserId),
            "status" => source.OrderBy(x => x.UserId),
            "name" or "contact" => asc
                ? source.OrderBy(x => x.UserId)
                : source.OrderByDescending(x => x.UserId),
            _ => asc
                ? source.OrderBy(x => x.LastOrderAt).ThenBy(x => x.UserId)
                : source.OrderByDescending(x => x.LastOrderAt).ThenBy(x => x.UserId),
        };
    }

    private async Task<IReadOnlyList<AdminCustomerListItem>> MaterializePageAsync(
        List<CustomerAgg> pageAggs,
        CancellationToken cancellationToken, AdminCustomerSelectionScope? scope = null)
    {
        if (pageAggs.Count == 0)
        {
            return [];
        }

        var userIds = pageAggs.Select(x => x.UserId).ToList();
        var latestRows = await ScopedCheckouts(scope)
            .Where(x => userIds.Contains(x.PlacedByUserId))
            .GroupBy(x => x.PlacedByUserId)
            .Select(g => g.OrderByDescending(x => x.SubmittedAt).ThenBy(x => x.CheckoutId)
                .Select(x => new
                {
                    x.PlacedByUserId,
                    x.RecipientName,
                    x.RecipientFirstName,
                    x.RecipientLastName,
                    x.ContactMobile,
                }).First())
            .ToListAsync(cancellationToken);
        var latestByUser = latestRows.ToDictionary(x => x.PlacedByUserId);

        return pageAggs.Select(agg =>
        {
            latestByUser.TryGetValue(agg.UserId, out var latest);
            return new AdminCustomerListItem(
                agg.UserId,
                latest is null
                    ? StorefrontRecipientNames.DisplayOrFallback(null, null, null)
                    : StorefrontRecipientNames.DisplayOrFallback(
                        latest.RecipientFirstName,
                        latest.RecipientLastName,
                        latest.RecipientName),
                latest is null || string.IsNullOrWhiteSpace(latest.ContactMobile)
                    ? null
                    : latest.ContactMobile,
                agg.OrderCount,
                agg.LastOrderAt,
                "Active");
        }).ToList();
    }

    private sealed class CustomerAgg
    {
        // EF Core 8 translates ordering and aggregate filters over this member-initialized projection.
        public Guid UserId { get; init; }

        public int OrderCount { get; init; }

        public DateTimeOffset LastOrderAt { get; init; }
    }
}

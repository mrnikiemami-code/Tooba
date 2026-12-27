using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Whitelist and bounded input for the shared server grid protocol, not AG Grid state.</summary>
public static class PromotionCampaignGridPolicy
{
    private static readonly IReadOnlyDictionary<string, HashSet<string>> Fields =
        new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
        {
            ["name"] = GridQueryOperators.Text,
            ["status"] = GridQueryOperators.Enum,
            ["validFrom"] = GridQueryOperators.Date,
            ["validTo"] = GridQueryOperators.Date,
            ["budget"] = GridQueryOperators.Number,
        };

    private static readonly HashSet<string> Statuses = ["draft", "scheduled", "active", "expired"];

    public static GridQueryRequest Normalize(GridQueryRequest query)
    {
        if (query is null || query.Page is < 1 or > 100000 || query.PageSize is < 1 or > 20 ||
            (query.Filters?.Count ?? 0) > 20 || (query.Sort?.Count ?? 0) > GridQueryPolicyBase.DefaultMaxSortCount ||
            (query.AdvancedFilter?.Conditions?.Count ?? 0) > 20)
            throw Invalid();

        var sorts = (query.Sort ?? []).Select(sort =>
        {
            if (sort is null || sort.Field is null || !Fields.ContainsKey(sort.Field) ||
                sort.Direction is not ("asc" or "desc")) throw Invalid();
            return sort;
        }).ToArray();
        if (sorts.Select(sort => sort.Field).Distinct().Count() != sorts.Length) throw Invalid();

        var filters = (query.Filters ?? []).Select(NormalizeFilter).ToArray();
        var advanced = query.AdvancedFilter;
        GridAdvancedFilterExpression? expression = null;
        if (advanced is not null)
        {
            var conditions = advanced.Conditions ?? [];
            if ((advanced.Connectors ?? []).Any(connector => connector is null)) throw Invalid();
            try { GridQueryPolicyBase.ValidateAdvancedConnectors(conditions.Count, advanced.Connectors); }
            catch (GridQueryValidationException) { throw Invalid(); }
            if (conditions.Count > 0)
            {
                expression = new GridAdvancedFilterExpression(conditions.Select(condition =>
                {
                    if (condition is null) throw Invalid();
                    var filter = NormalizeFilter(new GridFilterRequest(condition.Field, condition.Operator,
                        condition.Value, condition.ValueTo, condition.Values));
                    return new GridAdvancedFilterCondition(condition.Id, filter.Field, filter.Operator,
                        filter.Value, filter.ValueTo, filter.Values);
                }).ToArray(), (advanced.Connectors ?? []).Select(connector => connector.ToLowerInvariant()).ToArray());
            }
        }

        return new GridQueryRequest(query.Page, query.PageSize, GridQueryPolicyBase.NormalizeSearch(query.Search),
            sorts, filters, expression);
    }

    private static GridFilterRequest NormalizeFilter(GridFilterRequest filter)
    {
        if (filter is null || filter.Field is null || !Fields.TryGetValue(filter.Field, out var operators) ||
            filter.Operator is null || !operators.Contains(filter.Operator) ||
            (filter.Value?.Length ?? 0) > 256 || (filter.ValueTo?.Length ?? 0) > 256 ||
            (filter.Values?.Count ?? 0) > 20 || (filter.Values ?? []).Any(value => value is null || value.Length > 256))
            throw Invalid();
        var normalized = GridQueryPolicyBase.NormalizeFilter(filter);
        if (normalized.Operator is "blank" or "notBlank") return normalized;

        if (normalized.Field == "status")
        {
            var values = (normalized.Values ?? []).Concat(normalized.Value is null ? [] : [normalized.Value]).ToArray();
            if (values.Length == 0 || values.Any(value => !Statuses.Contains(value)) ||
                (normalized.Operator is "equals" or "notEqual") && values.Length != 1)
                throw Invalid();
        }
        else if (normalized.Field == "budget")
        {
            if (!TryMoney(normalized.Value, out var amount) ||
                normalized.Operator == "between" && (!TryMoney(normalized.ValueTo, out var to) || to < amount))
                throw Invalid();
        }
        else if (normalized.Field is "validFrom" or "validTo")
        {
            if (!TryDate(normalized.Value, out var day) ||
                normalized.Operator == "between" && (!TryDate(normalized.ValueTo, out var last) || last < day))
                throw Invalid();
        }
        else if (normalized.Value is null) throw Invalid();
        return normalized;
    }

    private static bool TryMoney(string? value, out long amount) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out amount) && amount >= 0;

    // The shared date picker emits an ISO calendar day, irrespective of its display calendar.
    private static bool TryDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date) &&
        date < DateOnly.MaxValue;

    private static ContractOperationException Invalid() => new(PromotionErrorCodes.CampaignValidation);
}

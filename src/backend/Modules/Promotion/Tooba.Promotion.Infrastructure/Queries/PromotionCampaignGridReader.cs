using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.Localization.Contracts.Ports;
using Tooba.Persistence.Grid;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Queries;

/// <summary>
/// A bounded, read-only Promotion projection. The fixed SQL is required for PostgreSQL JSONB
/// language fallback and latest-revision selection; all inputs are parameters, never SQL fragments.
/// There are no foreign schemas, materialized ID sets, or reads of campaign members.
/// </summary>
internal sealed class PromotionCampaignGridReader(PromotionDbContext db, ILanguageLookup languages)
    : IPromotionCampaignGridReader
{
    public async Task<PromotionCampaignDraftPage> QueryAsync(Guid? authorizedOwnerSellerId, bool sellerOwnedOnly,
        GridQueryRequest query, string culture, CancellationToken token)
    {
        var active = (await languages.ListAsync(token)).Where(row => row.IsActive == true)
            .OrderBy(row => row.SortOrder ?? int.MaxValue).ToArray();
        var selected = active.FirstOrDefault(row =>
            string.Equals(row.Culture, culture, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(row.Code, culture, StringComparison.OrdinalIgnoreCase))
            ?? throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var candidates = new[] { selected }.Concat(active.Where(row => row.IsDefault)).Concat(active)
            .DistinctBy(row => row.LanguageId).ToArray();
        var keys = candidates.Select(PrimaryKey).ToArray();
        var aliases = candidates.Select(row => row.UrlPrefix switch { "fa" => "lang-fa", "en" => "lang-en", _ => "" }).ToArray();
        var ownerId = authorizedOwnerSellerId ?? Guid.Empty;

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var source = db.Database.SqlQuery<CampaignGridProjection>($"""
            SELECT c.campaign_id, c.seller_party_id, c.name AS draft_name, c.effective_from AS draft_from,
                   c.effective_to AS draft_to, c.revision, c.created_at,
                   COALESCE(r.lifecycle, 'draft') AS lifecycle,
                   CASE COALESCE(r.lifecycle, 'draft')
                       WHEN 'draft' THEN 'draft' WHEN 'confirmed' THEN 'scheduled'
                       WHEN 'published' THEN 'scheduled' WHEN 'active' THEN 'active' ELSE 'expired'
                   END AS grid_status,
                   COALESCE(r.name, c.name) AS contract_name,
                   r.localized_names_json::text AS localized_names_json,
                   COALESCE(localized.display_name, r.name, c.name) AS display_name,
                   COALESCE(r.effective_from, c.effective_from) AS valid_from,
                   CASE WHEN r.revision_id IS NULL THEN c.effective_to ELSE r.effective_to END AS valid_to,
                   l.budget_mode, l.budget_cap_minor
            FROM promotion.commercial_campaigns c
            LEFT JOIN LATERAL (
                SELECT revision_id, seller_party_id, lifecycle, name, localized_names_json, effective_from, effective_to
                FROM promotion.campaign_contract_revisions
                WHERE campaign_id = c.campaign_id
                ORDER BY revision_number DESC
                LIMIT 1
            ) r ON TRUE
            LEFT JOIN promotion.campaign_limits l ON l.revision_id = r.revision_id
            LEFT JOIN LATERAL (
                SELECT COALESCE(r.localized_names_json ->> k.primary_key, r.localized_names_json ->> k.legacy_key) AS display_name
                FROM unnest({keys}, {aliases}) WITH ORDINALITY AS k(primary_key, legacy_key, position)
                WHERE btrim(COALESCE(r.localized_names_json ->> k.primary_key, r.localized_names_json ->> k.legacy_key, '')) <> ''
                ORDER BY k.position
                LIMIT 1
            ) localized ON TRUE
            WHERE (({sellerOwnedOnly} AND c.seller_party_id IS NOT NULL)
                OR (NOT {sellerOwnedOnly} AND c.seller_party_id IS NOT DISTINCT FROM NULLIF({ownerId}, '00000000-0000-0000-0000-000000000000'::uuid)))
              AND (r.revision_id IS NULL OR r.seller_party_id IS NOT DISTINCT FROM c.seller_party_id)
            """);

        IQueryable<CampaignGridProjection> filtered = source;
        if (query.Search is { Length: > 0 } search)
            filtered = EfGridQuery.ApplySearchAny(filtered, search, row => row.DisplayName);
        foreach (var filter in query.Filters)
            filtered = ApplyFilter(filtered, filter);

        // SQL UNION/INTERSECT preserve left-to-right AND/OR semantics within the already authorized scope.
        if (query.AdvancedFilter is { Conditions.Count: > 0 } advanced)
        {
            IQueryable<Guid>? matching = null;
            for (var index = 0; index < advanced.Conditions.Count; index++)
            {
                var term = advanced.Conditions[index];
                var ids = ApplyFilter(source, new GridFilterRequest(term.Field, term.Operator, term.Value,
                    term.ValueTo, term.Values)).Select(row => row.CampaignId);
                matching = matching is null ? ids : advanced.Connectors[index - 1] == "or"
                    ? matching.Union(ids) : matching.Intersect(ids);
            }
            var matchingIds = matching!;
            filtered = filtered.Where(row => matchingIds.Contains(row.CampaignId));
        }

        var total = await filtered.CountAsync(token);
        var page = await ApplySort(filtered, query.Sort).Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize).ToArrayAsync(token);
        var rows = page.Select(row => new PromotionCampaignDraft(row.CampaignId, row.SellerPartyId,
            row.DraftName, row.DraftFrom, row.DraftTo, row.Revision,
            new PromotionCampaignListSummary(row.Lifecycle, row.ContractName,
                PromotionCampaignDraftStore.ReadListNames(row.LocalizedNamesJson), row.ValidFrom, row.ValidTo,
                row.BudgetMode, row.BudgetCapMinor) { DisplayName = row.DisplayName })).ToArray();
        await tx.CommitAsync(token);
        return new(rows, total, query.Page, query.PageSize);
    }

    private static string PrimaryKey(LanguageLookupSnapshot row)
    {
        static bool Valid(string key) => Regex.IsMatch(key, "^[A-Za-z0-9_-]{1,32}$");
        var id = row.LanguageId.ToString("D");
        return Valid(id) ? id : Valid(row.Code) ? row.Code : row.Culture;
    }

    private static IQueryable<CampaignGridProjection> ApplyFilter(IQueryable<CampaignGridProjection> source, GridFilterRequest filter)
    {
        switch (filter.Field)
        {
            case "name":
                return EfGridQuery.ApplyTextFilter(source, row => row.DisplayName, filter);
            case "status":
                if (filter.Operator == "blank") return source.Where(_ => false);
                if (filter.Operator == "notBlank") return source;
                var values = (filter.Values ?? []).Concat(filter.Value is null ? [] : [filter.Value]).ToArray();
                return filter.Operator is "notEqual" or "notIn"
                    ? source.Where(row => !values.Contains(row.GridStatus))
                    : source.Where(row => values.Contains(row.GridStatus));
            case "validFrom":
                return EfGridQuery.ApplyDateFilter(source, row => row.ValidFrom, filter);
            case "validTo":
                if (filter.Operator == "blank") return source.Where(row => row.ValidTo == null);
                if (filter.Operator == "notBlank") return source.Where(row => row.ValidTo != null);
                return EfGridQuery.ApplyDateFilter(source.Where(row => row.ValidTo != null), row => row.ValidTo!.Value, filter);
            case "budget":
                if (filter.Operator == "blank") return source.Where(row => row.BudgetCapMinor == null);
                if (filter.Operator == "notBlank") return source.Where(row => row.BudgetCapMinor != null);
                return EfGridQuery.ApplyNumberFilter(source.Where(row => row.BudgetCapMinor != null),
                    row => (decimal)row.BudgetCapMinor!.Value, filter);
            default:
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        }
    }

    private static IOrderedQueryable<CampaignGridProjection> ApplySort(IQueryable<CampaignGridProjection> source,
        IReadOnlyList<GridSortRequest> sorts)
    {
        IOrderedQueryable<CampaignGridProjection>? ordered = null;
        foreach (var sort in sorts)
        {
            var asc = sort.Direction == "asc";
            ordered = sort.Field switch
            {
                "name" => Order(row => row.DisplayName, asc),
                "status" => Order(row => row.GridStatus, asc),
                "validFrom" => Order(row => row.ValidFrom, asc),
                "validTo" => Order(row => row.ValidTo, asc),
                "budget" => Order(row => row.BudgetCapMinor, asc),
                _ => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation)
            };
        }
        return (ordered ?? source.OrderByDescending(row => row.CreatedAt)).ThenBy(row => row.CampaignId);

        IOrderedQueryable<CampaignGridProjection> Order<TKey>(Expression<Func<CampaignGridProjection, TKey>> selector, bool asc) =>
            ordered is null ? (asc ? source.OrderBy(selector) : source.OrderByDescending(selector))
                : (asc ? ordered.ThenBy(selector) : ordered.ThenByDescending(selector));
    }
}

// EF8 unmapped scalar query result. Explicit column names keep SQL independent of naming conventions.
internal sealed class CampaignGridProjection
{
    [Column("campaign_id")] public Guid CampaignId { get; set; }
    [Column("seller_party_id")] public Guid? SellerPartyId { get; set; }
    [Column("draft_name")] public string DraftName { get; set; } = "";
    [Column("draft_from")] public DateTimeOffset DraftFrom { get; set; }
    [Column("draft_to")] public DateTimeOffset? DraftTo { get; set; }
    [Column("revision")] public long Revision { get; set; }
    [Column("created_at")] public DateTimeOffset CreatedAt { get; set; }
    [Column("lifecycle")] public string Lifecycle { get; set; } = "";
    [Column("grid_status")] public string GridStatus { get; set; } = "";
    [Column("contract_name")] public string ContractName { get; set; } = "";
    [Column("localized_names_json")] public string? LocalizedNamesJson { get; set; }
    [Column("display_name")] public string DisplayName { get; set; } = "";
    [Column("valid_from")] public DateTimeOffset ValidFrom { get; set; }
    [Column("valid_to")] public DateTimeOffset? ValidTo { get; set; }
    [Column("budget_mode")] public string? BudgetMode { get; set; }
    [Column("budget_cap_minor")] public long? BudgetCapMinor { get; set; }
}

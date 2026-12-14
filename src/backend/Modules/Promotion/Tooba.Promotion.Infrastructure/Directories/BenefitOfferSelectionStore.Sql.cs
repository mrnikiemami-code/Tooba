using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Server-side eligibility, effective-membership and idempotency SQL for benefit offer selections.</summary>
internal sealed partial class BenefitOfferSelectionStore : IBenefitOfferSelectionStore
{
    private readonly PromotionDbContext db;
    private readonly IClock clock;
    private readonly IIdGenerator ids;
    private readonly ICurrentStoreCommerceContext storeContext;
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(2);
    private const int MaxMembers = 500000;
    private const int MaxDelta = 200;

    public BenefitOfferSelectionStore(PromotionDbContext db, IClock clock, IIdGenerator ids, ICurrentStoreCommerceContext storeContext)
    {
        this.db = db;
        this.clock = clock;
        this.ids = ids;
        this.storeContext = storeContext;
    }

    private sealed record EligibilityParameters(Guid? Seller, string Currency, long SpecialPriceMinor, string Market,
        DateTimeOffset Now, IReadOnlyList<string> Terms, long? PriceMin, long? PriceMax);

    private string RequireMarket()
    {
        var market = storeContext.Current?.Market?.Trim();
        if (string.IsNullOrEmpty(market) || market.Length > 16)
            throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionMarketUnavailable);
        return market;
    }

    private async Task EnsureOpenAsync(CancellationToken token)
    {
        if (db.Database.GetDbConnection().State != ConnectionState.Open) await db.Database.OpenConnectionAsync(token);
    }

    private NpgsqlCommand Command(string sql)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        if (db.Database.CurrentTransaction is { } tx) command.Transaction = (NpgsqlTransaction)tx.GetDbTransaction();
        return command;
    }

    private static void AddParam(NpgsqlCommand command, string name, object? value, NpgsqlDbType? type = null)
    {
        var parameter = new NpgsqlParameter(name, value ?? DBNull.Value);
        if (type is { } known) parameter.NpgsqlDbType = known;
        command.Parameters.Add(parameter);
    }

    private static void AddIds(NpgsqlCommand command, string name, IReadOnlyCollection<Guid> values)
    {
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = values.ToArray() });
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string QueryCanonical(BenefitOfferSelectionQuery query) =>
        string.Join('', query.SearchTerms.Select(term => term.Trim().ToLowerInvariant())
            .Append((query.PriceMin?.ToString() ?? "-") + ":" + (query.PriceMax?.ToString() ?? "-")));

    private static string PredicateFingerprint(EligibilityParameters p, BenefitOfferSelectionQuery query) =>
        Hash(string.Join('|', p.Seller?.ToString() ?? "-", p.Currency, p.SpecialPriceMinor, p.Market, QueryCanonical(query)));

    /// <summary>Eligibility predicate on offer alias o: active, owner scope, valid effective price in the
    /// store market/offer channel/campaign currency strictly above the special price, plus SKU/price filters.</summary>
    private static string EligibilityWhere(EligibilityParameters p, BenefitOfferSelectionQuery query, string offerAlias = "o")
    {
        var sql = new StringBuilder();
        sql.Append($"{offerAlias}.status = 'Active' AND (@seller IS NULL OR {offerAlias}.seller_party_id = @seller)");
        sql.Append($" AND EXISTS (SELECT 1 FROM pricing.prices p WHERE p.offer_id = {offerAlias}.offer_id");
        sql.Append(" AND p.market = @market AND p.channel = ").Append(offerAlias).Append(".channel");
        sql.Append(" AND p.currency = @currency AND p.qualifier_kind = 'Base' AND p.status = 'Active'");
        sql.Append(" AND p.valid_from <= @now AND (p.valid_to IS NULL OR p.valid_to > @now)");
        sql.Append(" AND p.amount > @special");
        if (query.PriceMin is not null) sql.Append(" AND p.amount >= @price_min");
        if (query.PriceMax is not null) sql.Append(" AND p.amount <= @price_max");
        sql.Append(")");
        for (var index = 0; index < query.SearchTerms.Count; index += 1)
            sql.Append($" AND {offerAlias}.seller_sku IS NOT NULL AND strpos(lower({offerAlias}.seller_sku), lower(@term{index})) > 0");
        return sql.ToString();
    }

    private static void BindEligibility(NpgsqlCommand command, EligibilityParameters p, BenefitOfferSelectionQuery query)
    {
        AddParam(command, "seller", p.Seller, NpgsqlDbType.Uuid);
        AddParam(command, "currency", p.Currency);
        AddParam(command, "special", p.SpecialPriceMinor);
        AddParam(command, "market", p.Market);
        AddParam(command, "now", p.Now);
        AddParam(command, "price_min", query.PriceMin, NpgsqlDbType.Bigint);
        AddParam(command, "price_max", query.PriceMax, NpgsqlDbType.Bigint);
        for (var index = 0; index < query.SearchTerms.Count; index += 1) AddParam(command, $"term{index}", query.SearchTerms[index]);
    }

    /// <summary>Effective staged membership CTE (base minus removed overrides plus added overrides; cleared base ignored).</summary>
    private static string EffectiveCte(Guid sessionId, Guid setId, bool cleared) => cleared || setId == Guid.Empty
        ? """
          SELECT d.offer_id
          FROM promotion.promotion_benefit_offer_selection_session_members d
          WHERE d.session_id = @session AND d.is_selected = true
          """
        : """
          SELECT m.offer_id
          FROM promotion.promotion_benefit_offer_selection_members m
          WHERE m.selection_set_id = @set
            AND NOT EXISTS (SELECT 1 FROM promotion.promotion_benefit_offer_selection_session_members d
                            WHERE d.session_id = @session AND d.offer_id = m.offer_id AND d.is_selected = false)
          UNION
          SELECT d.offer_id
          FROM promotion.promotion_benefit_offer_selection_session_members d
          WHERE d.session_id = @session AND d.is_selected = true
          """;

    private async Task<int> EffectiveCountAsync(Guid sessionId, Guid? setId, bool cleared, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        await using var command = Command($"WITH effective AS ({EffectiveCte(sessionId, setId ?? Guid.Empty, cleared)}) SELECT count(*) FROM effective");
        AddParam(command, "session", sessionId);
        AddParam(command, "set", setId ?? Guid.Empty);
        return Convert.ToInt32(await command.ExecuteScalarAsync(token));
    }

    /// <summary>Classifies effective membership (or a committed set when <paramref name="sessionId"/> is null)
    /// against current offer/price facts and returns reason counts; no rows are modified.</summary>
    private async Task<(BenefitOfferSelectionReasonCounts Reasons, int Eligible)> ClassifyAsync(
        Guid? sessionId, Guid setId, bool cleared, EligibilityParameters p, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        var source = sessionId is { } session
            ? $"WITH effective AS ({EffectiveCte(session, setId, cleared)}) SELECT offer_id FROM effective"
            : "SELECT m.offer_id FROM promotion.promotion_benefit_offer_selection_members m WHERE m.selection_set_id = @set";
        var sql = $"""
            WITH members AS ({source}),
            probe AS (
                SELECT m.offer_id,
                       o.offer_id AS oid, o.status AS o_status, o.seller_party_id AS o_seller,
                       COALESCE(pr.has_market_price, false) AS has_market_price,
                       COALESCE(pr.has_currency_price, false) AS has_currency_price,
                       COALESCE(pr.has_eligible_price, false) AS has_eligible_price
                FROM members m
                LEFT JOIN offer.offers o ON o.offer_id = m.offer_id
                LEFT JOIN LATERAL (
                    SELECT bool_or(true) AS has_market_price,
                           bool_or(pp.currency = @currency) AS has_currency_price,
                           bool_or(pp.currency = @currency AND pp.amount > @special) AS has_eligible_price
                    FROM pricing.prices pp
                    WHERE pp.offer_id = o.offer_id AND pp.market = @market AND pp.channel = o.channel
                      AND pp.qualifier_kind = 'Base' AND pp.status = 'Active'
                      AND pp.valid_from <= @now AND (pp.valid_to IS NULL OR pp.valid_to > @now)
                ) pr ON true
            ),
            classified AS (
                SELECT CASE
                    WHEN oid IS NULL THEN 'missing'
                    WHEN o_status <> 'Active' THEN 'status'
                    WHEN @seller IS NOT NULL AND o_seller <> @seller THEN 'seller'
                    WHEN has_eligible_price THEN 'eligible'
                    WHEN has_currency_price THEN 'price_above'
                    WHEN has_market_price THEN 'currency'
                    ELSE 'price_missing' END AS reason
                FROM probe
            )
            SELECT count(*) FILTER (WHERE reason = 'missing') AS missing,
                   count(*) FILTER (WHERE reason = 'status') AS status_inactive,
                   count(*) FILTER (WHERE reason = 'seller') AS seller_scope,
                   count(*) FILTER (WHERE reason = 'currency') AS currency_mismatch,
                   count(*) FILTER (WHERE reason = 'price_missing') AS price_missing,
                   count(*) FILTER (WHERE reason = 'price_above') AS price_above,
                   count(*) FILTER (WHERE reason = 'eligible') AS eligible
            FROM classified
            """;
        await using var command = Command(sql);
        AddParam(command, "session", sessionId ?? Guid.Empty);
        AddParam(command, "set", setId == Guid.Empty ? null : setId, NpgsqlDbType.Uuid);
        AddParam(command, "currency", p.Currency);
        AddParam(command, "special", p.SpecialPriceMinor);
        AddParam(command, "market", p.Market);
        AddParam(command, "now", p.Now);
        AddParam(command, "seller", p.Seller, NpgsqlDbType.Uuid);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) Invalid();
        int Read(string name) => Convert.ToInt32(reader[name]);
        var reasons = new BenefitOfferSelectionReasonCounts(
            Read("missing"), Read("status_inactive"), Read("seller_scope"),
            Read("currency_mismatch"), Read("price_missing"), Read("price_above"));
        return (reasons, Read("eligible"));
    }

    private async Task<int> CountEligibleAddsAsync(IReadOnlyCollection<Guid> ids, EligibilityParameters p, string market, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        var sql = $"""
            SELECT count(*) FROM offer.offers o
            WHERE o.offer_id = ANY(@ids) AND {EligibilityWhere(p, new BenefitOfferSelectionQuery(1, 20, [], null, null))}
            """;
        await using var command = Command(sql);
        AddIds(command, "ids", ids);
        AddParam(command, "seller", p.Seller, NpgsqlDbType.Uuid);
        AddParam(command, "currency", p.Currency);
        AddParam(command, "special", p.SpecialPriceMinor);
        AddParam(command, "market", market);
        AddParam(command, "now", p.Now);
        return Convert.ToInt32(await command.ExecuteScalarAsync(token));
    }

    private async Task<(int Total, List<Guid> OfferIds)> ReadEligiblePageAsync(EligibilityParameters p,
        BenefitOfferSelectionQuery query, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        var where = EligibilityWhere(p, query);
        int total;
        await using (var countCommand = Command($"SELECT count(*) FROM offer.offers o WHERE {where}"))
        {
            BindEligibility(countCommand, p, query);
            total = Convert.ToInt32(await countCommand.ExecuteScalarAsync(token));
        }
        var ids = new List<Guid>();
        if (total == 0 || (query.Page - 1) * query.PageSize >= total) return (total, ids);
        await using var listCommand = Command($"SELECT o.offer_id FROM offer.offers o WHERE {where} ORDER BY o.offer_id LIMIT @take OFFSET @skip");
        BindEligibility(listCommand, p, query);
        AddParam(listCommand, "take", query.PageSize);
        AddParam(listCommand, "skip", (query.Page - 1) * query.PageSize);
        await using var reader = await listCommand.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) ids.Add(reader.GetGuid(0));
        return (total, ids);
    }

    private async Task<int> CountEligibleMatchingAsync(EligibilityParameters p, BenefitOfferSelectionQuery query, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        var where = EligibilityWhere(p, query);
        await using var command = Command($"SELECT count(*) FROM offer.offers o WHERE {where}");
        BindEligibility(command, p, query);
        return Convert.ToInt32(await command.ExecuteScalarAsync(token));
    }
}

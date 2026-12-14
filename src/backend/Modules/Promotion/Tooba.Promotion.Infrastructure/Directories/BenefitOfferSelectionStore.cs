using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Durable benefit-target offer selection: eligibility-filtered sessions, transactional confirm and idempotent receipts.</summary>
internal sealed partial class BenefitOfferSelectionStore : IBenefitOfferSelectionStore
{
    private const string SessionColumns =
        "session_id, selection_set_id, owner_seller_id, currency, special_price_minor, market, base_set_revision, revision, member_count, state, expires_at, closed_at, committed_set_revision, cleared_base";
    private const string SetColumns =
        "selection_set_id, owner_seller_id, currency, special_price_minor, market, member_count, revision, updated_at";

    private static Guid OwnerKey(Guid? seller) => seller ?? Guid.Empty;

    private static DateTimeOffset Time(DbDataReader reader, int ordinal)
    {
        var value = reader.GetFieldValue<DateTimeOffset>(ordinal);
        return value.ToUniversalTime();
    }

    private static Guid? NullableGuid(NpgsqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetGuid(ordinal);

    private static BenefitOfferSelectionSessionSnapshot ReadSession(DbDataReader r) =>
        new(r.GetGuid(0), r.IsDBNull(1) ? null : r.GetGuid(1), r.IsDBNull(2) ? null : r.GetGuid(2),
            r.GetString(3), r.GetInt64(4), r.GetString(5), r.GetInt64(6), r.GetInt64(7), r.GetInt32(8),
            r.GetString(9), r.GetFieldValue<DateTimeOffset>(10).ToUniversalTime(), r.IsDBNull(11) ? null : Time(r, 11),
            r.IsDBNull(12) ? null : r.GetInt64(12), r.GetBoolean(13));

    private static BenefitOfferSelectionSetSnapshot ReadSet(DbDataReader r) =>
        new(r.GetGuid(0), r.IsDBNull(1) ? null : r.GetGuid(1), r.GetString(2), r.GetInt64(3), r.GetString(4),
            r.GetInt32(5), r.GetInt64(6), r.GetFieldValue<DateTimeOffset>(7).ToUniversalTime());

    private async Task<BenefitOfferSelectionSessionSnapshot?> FindSessionAsync(BenefitOfferSelectionScope scope, Guid sessionId, bool forUpdate, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        await using var command = Command($"SELECT {SessionColumns} FROM promotion.promotion_benefit_offer_selection_sessions WHERE session_id = @id AND COALESCE(owner_seller_id, '00000000-0000-0000-0000-000000000000'::uuid) = @seller" + (forUpdate ? " FOR UPDATE" : ""));
        AddParam(command, "id", sessionId);
        AddParam(command, "seller", OwnerKey(scope.SellerPartyId));
        return await ReadSessionAsync(command, token);
    }

    private static async Task<BenefitOfferSelectionSessionSnapshot?> ReadSessionAsync(NpgsqlCommand command, CancellationToken token)
    {
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? ReadSession(reader) : null;
    }

    private async Task<BenefitOfferSelectionSetSnapshot?> FindSetAsync(BenefitOfferSelectionScope scope, Guid setId, bool forUpdate, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        await using var command = Command($"SELECT {SetColumns} FROM promotion.promotion_benefit_offer_selection_sets WHERE selection_set_id = @id AND COALESCE(owner_seller_id, '00000000-0000-0000-0000-000000000000'::uuid) = @seller" + (forUpdate ? " FOR UPDATE" : ""));
        AddParam(command, "id", setId);
        AddParam(command, "seller", OwnerKey(scope.SellerPartyId));
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? ReadSet(reader) : null;
    }

    private EligibilityParameters Parameters(Guid? seller, string currency, long special, string market, BenefitOfferSelectionQuery query) =>
        new(seller, currency, special, market, clock.UtcNow, query.SearchTerms, query.PriceMin, query.PriceMax);

    private static void ValidateQuery(BenefitOfferSelectionQuery query)
    {
        if (query.Page < 1 || query.Page > 100000 || query.PageSize < 1 || query.PageSize > 20 || query.SearchTerms.Count > 5
            || query.SearchTerms.Any(term => string.IsNullOrWhiteSpace(term) || term.Trim().Length > 64)
            || query.PriceMin is < 0 || query.PriceMax is < 0 || (query.PriceMin is not null && query.PriceMax is not null && query.PriceMin > query.PriceMax))
            Invalid();
    }

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);
    private static void Conflict() => throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);

    public async Task<BenefitOfferSelectionSessionSnapshot> BeginSessionAsync(BenefitOfferSelectionScope scope, Guid requestId,
        Guid? selectionSetId, long? expectedSetRevision, string currency, long specialPriceMinor, CancellationToken token)
    {
        if (requestId == Guid.Empty || specialPriceMinor <= 0 || specialPriceMinor > 9_000_000_000_000_000
            || currency is null || currency.Length != 3 || !currency.All(c => c is >= 'A' and <= 'Z')
            || (selectionSetId is not null && expectedSetRevision is null or < 1) || selectionSetId == Guid.Empty) Invalid();
        var market = RequireMarket();
        await EnsureOpenAsync(token);
        var existing = await FindByRequestAsync(scope, requestId, token);
        if (existing is not null)
        {
            if (existing.Currency != currency || existing.SpecialPriceMinor != specialPriceMinor
                || (selectionSetId is not null && existing.SelectionSetId != selectionSetId) || existing.Market != market) Conflict();
            return existing;
        }
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await using (var expire = Command("UPDATE promotion.promotion_benefit_offer_selection_sessions SET state = 'expired', closed_at = @now WHERE state = 'editing' AND expires_at <= @now"))
            {
                AddParam(expire, "now", clock.UtcNow);
                await expire.ExecuteNonQueryAsync(token);
            }
            BenefitOfferSelectionSetSnapshot? set = null;
            if (selectionSetId is { } setId)
            {
                set = await FindSetAsync(scope, setId, false, token)
                    ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
                if (set.Revision != expectedSetRevision || set.Currency != currency || set.Market != market) Conflict();
            }
            var now = clock.UtcNow;
            var sessionId = ids.NewId();
            var memberCount = set?.MemberCount ?? 0;
            await using (var insert = Command($"INSERT INTO promotion.promotion_benefit_offer_selection_sessions (session_id, request_id, selection_set_id, owner_seller_id, currency, special_price_minor, market, base_set_revision, revision, member_count, state, cleared_base, created_at, expires_at) VALUES (@id, @request, @set, @seller, @currency, @special, @market, @base, 1, @count, 'editing', false, @now, @expires)"))
            {
                AddParam(insert, "id", sessionId);
                AddParam(insert, "request", requestId);
                AddParam(insert, "set", set?.SelectionSetId, NpgsqlDbType.Uuid);
                AddParam(insert, "seller", scope.SellerPartyId, NpgsqlDbType.Uuid);
                AddParam(insert, "currency", currency);
                AddParam(insert, "special", specialPriceMinor);
                AddParam(insert, "market", market);
                AddParam(insert, "base", set?.Revision ?? 0);
                AddParam(insert, "count", memberCount);
                AddParam(insert, "now", now);
                AddParam(insert, "expires", now.Add(SessionLifetime));
                await insert.ExecuteNonQueryAsync(token);
            }
            await tx.CommitAsync(token);
            return await FindSessionAsync(scope, sessionId, false, token)
                ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await tx.RollbackAsync(token);
            return await FindByRequestAsync(scope, requestId, token) ?? throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
    }

    private async Task<BenefitOfferSelectionSessionSnapshot?> FindByRequestAsync(BenefitOfferSelectionScope scope, Guid requestId, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        await using var command = Command($"SELECT {SessionColumns} FROM promotion.promotion_benefit_offer_selection_sessions WHERE request_id = @request AND COALESCE(owner_seller_id, '00000000-0000-0000-0000-000000000000'::uuid) = @seller");
        AddParam(command, "request", requestId);
        AddParam(command, "seller", OwnerKey(scope.SellerPartyId));
        return await ReadSessionAsync(command, token);
    }

    public async Task<BenefitOfferSelectionSessionSnapshot> GetSessionAsync(BenefitOfferSelectionScope scope, Guid sessionId, CancellationToken token)
    {
        if (sessionId == Guid.Empty) Invalid();
        var session = await FindSessionAsync(scope, sessionId, false, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        return session;
    }

    public async Task<BenefitOfferSelectionSetSnapshot> GetSetAsync(BenefitOfferSelectionScope scope, Guid selectionSetId, CancellationToken token)
    {
        if (selectionSetId == Guid.Empty) Invalid();
        var set = await FindSetAsync(scope, selectionSetId, false, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
        if (set.Market != RequireMarket()) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
        return set;
    }

    private async Task<(BenefitOfferSelectionSessionSnapshot Session, BenefitOfferSelectionSetSnapshot? Set)> RequireEditingAsync(
        BenefitOfferSelectionScope scope, Guid sessionId, long expectedRevision, CancellationToken token)
    {
        if (expectedRevision < 1) Invalid();
        var session = await FindSessionAsync(scope, sessionId, false, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.State != "editing" || session.Revision != expectedRevision) Conflict();
        if (session.ExpiresAt <= clock.UtcNow) throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        var set = session.SelectionSetId is { } setId ? await FindSetAsync(scope, setId, false, token) : null;
        return (session, set);
    }

    public async Task<BenefitOfferSelectionPage> QueryCandidatesAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, BenefitOfferSelectionQuery query, CancellationToken token)
    {
        ValidateQuery(query);
        var (session, _) = await RequireEditingAsync(scope, sessionId, expectedRevision, token);
        var (total, ids) = await ReadEligiblePageAsync(Parameters(session.OwnerSellerId, session.Currency, session.SpecialPriceMinor, session.Market, query), query, token);
        return new(ids, total, session.Revision);
    }

    public async Task<BenefitOfferSelectionPage> QuerySelectedAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, BenefitOfferSelectionQuery query, CancellationToken token)
    {
        ValidateQuery(query);
        var (session, _) = await RequireEditingAsync(scope, sessionId, expectedRevision, token);
        await EnsureOpenAsync(token);
        var conditions = new List<string>();
        var parameters = new List<(string Name, object Value)>();
        for (var index = 0; index < query.SearchTerms.Count; index += 1)
        {
            conditions.Add($"o.seller_sku IS NOT NULL AND strpos(lower(o.seller_sku), lower(@term{index})) > 0");
            parameters.Add(($"term{index}", query.SearchTerms[index]));
        }
        var filter = conditions.Count == 0 ? "true" : string.Join(" AND ", conditions);
        var cte = $"WITH effective AS ({EffectiveCte(session.SessionId, session.SelectionSetId ?? Guid.Empty, false)}) ";
        var total = 0;
        await using (var countCommand = Command(cte + $"SELECT count(*) FROM effective e LEFT JOIN offer.offers o ON o.offer_id = e.offer_id WHERE {filter}"))
        {
            AddParam(countCommand, "session", session.SessionId);
            AddParam(countCommand, "set", session.SelectionSetId ?? Guid.Empty);
            foreach (var parameter in parameters) AddParam(countCommand, parameter.Name, parameter.Value);
            total = Convert.ToInt32(await countCommand.ExecuteScalarAsync(token));
        }
        var ids = new List<Guid>();
        if (total > 0 && (query.Page - 1) * query.PageSize < total)
        {
            await using var listCommand = Command(cte + $"SELECT e.offer_id FROM effective e LEFT JOIN offer.offers o ON o.offer_id = e.offer_id WHERE {filter} ORDER BY e.offer_id LIMIT @take OFFSET @skip");
            AddParam(listCommand, "session", session.SessionId);
            AddParam(listCommand, "set", session.SelectionSetId ?? Guid.Empty);
            foreach (var parameter in parameters) AddParam(listCommand, parameter.Name, parameter.Value);
            AddParam(listCommand, "take", query.PageSize);
            AddParam(listCommand, "skip", (query.Page - 1) * query.PageSize);
            await using var reader = await listCommand.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) ids.Add(reader.GetGuid(0));
        }
        return new(ids, total, session.Revision);
    }

    public async Task<IReadOnlyList<Guid>> ProbeAsync(BenefitOfferSelectionScope scope, Guid sessionId, long expectedRevision,
        IReadOnlyCollection<Guid> ids, CancellationToken token)
    {
        if (ids.Count > 20 || ids.Any(id => id == Guid.Empty)) Invalid();
        var (session, _) = await RequireEditingAsync(scope, sessionId, expectedRevision, token);
        if (ids.Count == 0) return [];
        await EnsureOpenAsync(token);
        var cte = $"WITH effective AS ({EffectiveCte(session.SessionId, session.SelectionSetId ?? Guid.Empty, false)}) ";
        await using var command = Command(cte + "SELECT e.offer_id FROM effective e WHERE e.offer_id = ANY(@ids) ORDER BY e.offer_id");
        AddParam(command, "session", session.SessionId);
        AddParam(command, "set", session.SelectionSetId ?? Guid.Empty);
        AddIds(command, "ids", ids);
        var present = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) present.Add(reader.GetGuid(0));
        return present;
    }

    public async Task<BenefitOfferSelectionMatching> PreviewMatchingAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, BenefitOfferSelectionQuery query, CancellationToken token)
    {
        ValidateQuery(query);
        var (session, _) = await RequireEditingAsync(scope, sessionId, expectedRevision, token);
        var parameters = Parameters(session.OwnerSellerId, session.Currency, session.SpecialPriceMinor, session.Market, query);
        var count = await CountEligibleMatchingAsync(parameters, query, token);
        return new(count, PredicateFingerprint(parameters, query));
    }

    private async Task<BenefitOfferSelectionOperation?> FindOperationAsync(Guid operationId, CancellationToken token)
    {
        await using var command = Command("SELECT scope_key, kind, fingerprint FROM promotion.promotion_benefit_offer_selection_operations WHERE operation_id = @op");
        AddParam(command, "op", operationId);
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? new BenefitOfferSelectionOperation { OperationId = operationId, ScopeKey = reader.GetString(0), Kind = reader.GetString(1), Fingerprint = reader.GetString(2) } : null;
    }

    private async Task RecordOperationAsync(Guid operationId, string scopeKey, string kind, string fingerprint,
        long revision, int memberCount, int added, int removed, CancellationToken token)
    {
        await using var command = Command("INSERT INTO promotion.promotion_benefit_offer_selection_operations (operation_id, scope_key, kind, fingerprint, result_revision, result_member_count, added, removed, created_at) VALUES (@op, @scope, @kind, @fp, @rev, @count, @added, @removed, @now)");
        AddParam(command, "op", operationId);
        AddParam(command, "scope", scopeKey);
        AddParam(command, "kind", kind);
        AddParam(command, "fp", fingerprint);
        AddParam(command, "rev", revision);
        AddParam(command, "count", memberCount);
        AddParam(command, "added", added);
        AddParam(command, "removed", removed);
        AddParam(command, "now", clock.UtcNow);
        await command.ExecuteNonQueryAsync(token);
    }

}

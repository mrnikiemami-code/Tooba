using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Durable generic direct item-scope selection (product/variant/offer) with server-owned membership.</summary>
internal sealed class ItemScopeSelectionStore : IPromotionItemScopeSelectionStore
{
    private readonly PromotionDbContext db;
    private readonly IClock clock;
    private readonly IIdGenerator ids;
    private readonly ICurrentStoreCommerceContext storeContext;
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(2);
    private const int MaxMembers = 500000;
    private const int MaxDelta = 200;
    private const string SessionColumns =
        "session_id, selection_set_id, owner_seller_id, kind, currency, market, base_set_revision, revision, member_count, state, expires_at, closed_at, committed_set_revision, cleared_base";
    private const string SetColumns =
        "selection_set_id, owner_seller_id, kind, currency, market, member_count, revision, updated_at";

    public ItemScopeSelectionStore(PromotionDbContext db, IClock clock, IIdGenerator ids, ICurrentStoreCommerceContext storeContext)
    {
        this.db = db;
        this.clock = clock;
        this.ids = ids;
        this.storeContext = storeContext;
    }

    private static Guid OwnerKey(Guid? seller) => seller ?? Guid.Empty;
    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);
    private static void Conflict() => throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
    private static void SessionMissing() => throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
    private static void SetMissing() => throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);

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

    private static void AddIds(NpgsqlCommand command, string name, IReadOnlyCollection<Guid> values) =>
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = values.ToArray() });

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static DateTimeOffset Time(DbDataReader reader, int ordinal) =>
        reader.GetFieldValue<DateTimeOffset>(ordinal).ToUniversalTime();

    private static PromotionItemScopeSessionSnapshot ReadSession(DbDataReader r) =>
        new(r.GetGuid(0), r.IsDBNull(1) ? null : r.GetGuid(1), r.IsDBNull(2) ? null : r.GetGuid(2),
            r.GetString(3), r.GetString(4), r.GetString(5), r.GetInt64(6), r.GetInt64(7), r.GetInt32(8),
            r.GetString(9), Time(r, 10), r.IsDBNull(11) ? null : Time(r, 11),
            r.IsDBNull(12) ? null : r.GetInt64(12), r.GetBoolean(13));

    private static PromotionItemScopeSelectionSetSnapshot ReadSet(DbDataReader r) =>
        new(r.GetGuid(0), r.IsDBNull(1) ? null : r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4),
            r.GetInt32(5), r.GetInt64(6), Time(r, 7));

    private static void ValidateKind(string kind)
    {
        if (kind is not ("offer" or "product" or "variant")) Invalid();
    }

    private static void ValidateCurrency(string currency)
    {
        if (currency is null || currency.Length != 3 || !currency.All(c => c is >= 'A' and <= 'Z')) Invalid();
    }

    private static void ValidateQuery(int page, int pageSize)
    {
        if (page < 1 || page > 100000 || pageSize < 1 || pageSize > 20) Invalid();
    }

    private static string EffectiveCte(Guid sessionId, Guid setId, bool cleared) => cleared || setId == Guid.Empty
        ? """
          SELECT d.member_id
          FROM promotion.promotion_item_scope_selection_session_members d
          WHERE d.session_id = @session AND d.is_selected = true
          """
        : """
          SELECT m.member_id
          FROM promotion.promotion_item_scope_selection_members m
          WHERE m.selection_set_id = @set
            AND NOT EXISTS (SELECT 1 FROM promotion.promotion_item_scope_selection_session_members d
                            WHERE d.session_id = @session AND d.member_id = m.member_id AND d.is_selected = false)
          UNION
          SELECT d.member_id
          FROM promotion.promotion_item_scope_selection_session_members d
          WHERE d.session_id = @session AND d.is_selected = true
          """;

    private async Task<PromotionItemScopeSessionSnapshot?> FindSessionAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId, bool forUpdate, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        await using var command = Command($"SELECT {SessionColumns} FROM promotion.promotion_item_scope_selection_sessions WHERE session_id = @id AND COALESCE(owner_seller_id, '00000000-0000-0000-0000-000000000000'::uuid) = @seller" + (forUpdate ? " FOR UPDATE" : ""));
        AddParam(command, "id", sessionId);
        AddParam(command, "seller", OwnerKey(owner.SellerPartyId));
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? ReadSession(reader) : null;
    }

    private async Task<PromotionItemScopeSessionSnapshot?> FindByRequestAsync(PromotionItemScopeSelectionOwner owner, Guid requestId, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        await using var command = Command($"SELECT {SessionColumns} FROM promotion.promotion_item_scope_selection_sessions WHERE request_id = @request AND COALESCE(owner_seller_id, '00000000-0000-0000-0000-000000000000'::uuid) = @seller");
        AddParam(command, "request", requestId);
        AddParam(command, "seller", OwnerKey(owner.SellerPartyId));
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? ReadSession(reader) : null;
    }

    private async Task<PromotionItemScopeSessionSnapshot> ReloadAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId, CancellationToken token) =>
        await FindSessionAsync(owner, sessionId, false, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);

    private async Task<PromotionItemScopeSelectionSetSnapshot?> FindSetAsync(PromotionItemScopeSelectionOwner owner, Guid setId, bool forUpdate, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        await using var command = Command($"SELECT {SetColumns} FROM promotion.promotion_item_scope_selection_sets WHERE selection_set_id = @id AND COALESCE(owner_seller_id, '00000000-0000-0000-0000-000000000000'::uuid) = @seller" + (forUpdate ? " FOR UPDATE" : ""));
        AddParam(command, "id", setId);
        AddParam(command, "seller", OwnerKey(owner.SellerPartyId));
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? ReadSet(reader) : null;
    }

    private async Task<(PromotionItemScopeSessionSnapshot Session, PromotionItemScopeSelectionSetSnapshot? Set)> RequireEditingAsync(
        PromotionItemScopeSelectionOwner owner, Guid sessionId, long expectedRevision, CancellationToken token)
    {
        if (expectedRevision < 1) Invalid();
        var session = await FindSessionAsync(owner, sessionId, false, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) SessionMissing();
        if (session.State != "editing" || session.Revision != expectedRevision) Conflict();
        if (session.ExpiresAt <= clock.UtcNow) Conflict();
        var set = session.SelectionSetId is { } setId ? await FindSetAsync(owner, setId, false, token) : null;
        return (session, set);
    }

    public async Task<PromotionItemScopeSessionSnapshot> BeginSessionAsync(PromotionItemScopeSelectionOwner owner, Guid requestId,
        Guid? selectionSetId, long? expectedSetRevision, string kind, string currency, CancellationToken token)
    {
        if (requestId == Guid.Empty || (selectionSetId is not null && (expectedSetRevision is null or < 1)) || selectionSetId == Guid.Empty) Invalid();
        ValidateKind(kind); ValidateCurrency(currency);
        var market = RequireMarket();
        await EnsureOpenAsync(token);
        var existing = await FindByRequestAsync(owner, requestId, token);
        if (existing is not null)
        {
            if (existing.Kind != kind || existing.Currency != currency || existing.Market != market
                || (selectionSetId is not null && existing.SelectionSetId != selectionSetId)) Conflict();
            return existing;
        }
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await using (var expire = Command("UPDATE promotion.promotion_item_scope_selection_sessions SET state = 'expired', closed_at = @now WHERE state = 'editing' AND expires_at <= @now"))
            {
                AddParam(expire, "now", clock.UtcNow);
                await expire.ExecuteNonQueryAsync(token);
            }
            PromotionItemScopeSelectionSetSnapshot? set = null;
            if (selectionSetId is { } setId)
            {
                set = await FindSetAsync(owner, setId, false, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
                if (set.Kind != kind || set.Revision != expectedSetRevision || set.Currency != currency || set.Market != market) Conflict();
            }
            var now = clock.UtcNow;
            var sessionId = ids.NewId();
            await using (var insert = Command("INSERT INTO promotion.promotion_item_scope_selection_sessions (session_id, request_id, selection_set_id, owner_seller_id, kind, currency, market, base_set_revision, revision, member_count, state, cleared_base, created_at, expires_at) VALUES (@id, @request, @set, @seller, @kind, @currency, @market, @base, 1, @count, 'editing', false, @now, @expires)"))
            {
                AddParam(insert, "id", sessionId);
                AddParam(insert, "request", requestId);
                AddParam(insert, "set", set?.SelectionSetId, NpgsqlDbType.Uuid);
                AddParam(insert, "seller", owner.SellerPartyId, NpgsqlDbType.Uuid);
                AddParam(insert, "kind", kind);
                AddParam(insert, "currency", currency);
                AddParam(insert, "market", market);
                AddParam(insert, "base", set?.Revision ?? 0);
                AddParam(insert, "count", set?.MemberCount ?? 0);
                AddParam(insert, "now", now);
                AddParam(insert, "expires", now.Add(SessionLifetime));
                await insert.ExecuteNonQueryAsync(token);
            }
            await tx.CommitAsync(token);
            return await FindSessionAsync(owner, sessionId, false, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await tx.RollbackAsync(token);
            return await FindByRequestAsync(owner, requestId, token) ?? throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
    }

    public async Task<PromotionItemScopeSessionSnapshot> GetSessionAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId, CancellationToken token)
    {
        if (sessionId == Guid.Empty) Invalid();
        var session = await FindSessionAsync(owner, sessionId, false, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) SessionMissing();
        return session;
    }

    public async Task<PromotionItemScopeSelectionSetSnapshot> GetSetAsync(PromotionItemScopeSelectionOwner owner, Guid selectionSetId, CancellationToken token)
    {
        if (selectionSetId == Guid.Empty) Invalid();
        var set = await FindSetAsync(owner, selectionSetId, false, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
        if (set.Market != RequireMarket()) SetMissing();
        return set;
    }

    private async Task<int> EffectiveCountAsync(Guid sessionId, Guid? setId, bool cleared, CancellationToken token)
    {
        await EnsureOpenAsync(token);
        await using var command = Command($"WITH effective AS ({EffectiveCte(sessionId, setId ?? Guid.Empty, cleared)}) SELECT count(*) FROM effective");
        AddParam(command, "session", sessionId);
        AddParam(command, "set", setId ?? Guid.Empty);
        return Convert.ToInt32(await command.ExecuteScalarAsync(token));
    }

    public async Task<PromotionItemScopeSelectionPage> QuerySelectedAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
        long expectedRevision, IReadOnlyCollection<Guid>? filterIds, int page, int pageSize, CancellationToken token)
    {
        ValidateQuery(page, pageSize);
        var (session, _) = await RequireEditingAsync(owner, sessionId, expectedRevision, token);
        if (filterIds is { Count: 0 }) return new PromotionItemScopeSelectionPage([], 0, session.Revision);
        var cte = $"WITH effective AS ({EffectiveCte(session.SessionId, session.SelectionSetId ?? Guid.Empty, session.ClearedBase)}) ";
        var filter = filterIds is null ? "true" : "member_id = ANY(@filter_ids)";
        await EnsureOpenAsync(token);
        int total;
        await using (var countCommand = Command(cte + $"SELECT count(*) FROM effective WHERE {filter}"))
        {
            AddParam(countCommand, "session", session.SessionId);
            AddParam(countCommand, "set", session.SelectionSetId ?? Guid.Empty);
            if (filterIds is not null) AddIds(countCommand, "filter_ids", filterIds);
            total = Convert.ToInt32(await countCommand.ExecuteScalarAsync(token));
        }
        var ids = new List<Guid>();
        if (total > 0 && (page - 1) * pageSize < total)
        {
            await using var listCommand = Command(cte + $"SELECT member_id FROM effective WHERE {filter} ORDER BY member_id LIMIT @take OFFSET @skip");
            AddParam(listCommand, "session", session.SessionId);
            AddParam(listCommand, "set", session.SelectionSetId ?? Guid.Empty);
            if (filterIds is not null) AddIds(listCommand, "filter_ids", filterIds);
            AddParam(listCommand, "take", pageSize);
            AddParam(listCommand, "skip", (page - 1) * pageSize);
            await using var reader = await listCommand.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) ids.Add(reader.GetGuid(0));
        }
        return new PromotionItemScopeSelectionPage(ids, total, session.Revision);
    }

    public async Task<IReadOnlyList<Guid>> ProbeAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId, long expectedRevision,
        IReadOnlyCollection<Guid> ids, CancellationToken token)
    {
        if (ids.Count > 20 || ids.Any(id => id == Guid.Empty)) Invalid();
        var (session, _) = await RequireEditingAsync(owner, sessionId, expectedRevision, token);
        if (ids.Count == 0) return [];
        await EnsureOpenAsync(token);
        var cte = $"WITH effective AS ({EffectiveCte(session.SessionId, session.SelectionSetId ?? Guid.Empty, session.ClearedBase)}) ";
        await using var command = Command(cte + "SELECT member_id FROM effective WHERE member_id = ANY(@ids) ORDER BY member_id");
        AddParam(command, "session", session.SessionId);
        AddParam(command, "set", session.SelectionSetId ?? Guid.Empty);
        AddIds(command, "ids", ids);
        var present = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) present.Add(reader.GetGuid(0));
        return present;
    }

    private async Task<bool> TryReplayOperationAsync(Guid operationId, string scopeKey, string kind, string fingerprint, CancellationToken token)
    {
        await using var command = Command("SELECT scope_key, kind, fingerprint FROM promotion.promotion_item_scope_selection_operations WHERE operation_id = @op");
        AddParam(command, "op", operationId);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return false;
        if (reader.GetString(0) != scopeKey || reader.GetString(1) != kind || reader.GetString(2) != fingerprint) Invalid();
        return true;
    }

    private async Task RecordOperationAsync(Guid operationId, string scopeKey, string kind, string fingerprint,
        long revision, int memberCount, int added, int removed, CancellationToken token)
    {
        await using var command = Command("INSERT INTO promotion.promotion_item_scope_selection_operations (operation_id, scope_key, kind, fingerprint, result_revision, result_member_count, added, removed, created_at) VALUES (@op, @scope, @kind, @fp, @rev, @count, @added, @removed, @now)");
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

    private async Task WriteSessionProgressAsync(Guid sessionId, long revision, int memberCount, bool cleared, string? state, long? committedSetRevision, CancellationToken token)
    {
        await using var command = Command("""
            UPDATE promotion.promotion_item_scope_selection_sessions
            SET revision = @rev, member_count = @count, cleared_base = @cleared,
                state = COALESCE(@state, state),
                closed_at = CASE WHEN @state IS NULL THEN closed_at ELSE @now END,
                committed_set_revision = COALESCE(@committed, committed_set_revision)
            WHERE session_id = @id
            """);
        AddParam(command, "id", sessionId);
        AddParam(command, "rev", revision);
        AddParam(command, "count", memberCount);
        AddParam(command, "cleared", cleared);
        AddParam(command, "state", state, NpgsqlDbType.Text);
        AddParam(command, "committed", committedSetRevision, NpgsqlDbType.Bigint);
        AddParam(command, "now", clock.UtcNow);
        await command.ExecuteNonQueryAsync(token);
    }

    private async Task SetOverrideAsync(Guid sessionId, Guid memberId, bool desired, bool baseline, bool hadOverride, CancellationToken token)
    {
        if (desired == baseline)
        {
            if (!hadOverride) return;
            await using var delete = Command("DELETE FROM promotion.promotion_item_scope_selection_session_members WHERE session_id = @session AND member_id = @member");
            AddParam(delete, "session", sessionId);
            AddParam(delete, "member", memberId);
            await delete.ExecuteNonQueryAsync(token);
            return;
        }
        await using var upsert = Command("INSERT INTO promotion.promotion_item_scope_selection_session_members (session_id, member_id, is_selected) VALUES (@session, @member, @selected) ON CONFLICT (session_id, member_id) DO UPDATE SET is_selected = EXCLUDED.is_selected");
        AddParam(upsert, "session", sessionId);
        AddParam(upsert, "member", memberId);
        AddParam(upsert, "selected", desired);
        await upsert.ExecuteNonQueryAsync(token);
    }

    public async Task<PromotionItemScopeSessionSnapshot> ApplyDeltaAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
        long expectedRevision, Guid operationId, IReadOnlyCollection<Guid> add, IReadOnlyCollection<Guid> remove, CancellationToken token)
    {
        if (operationId == Guid.Empty || expectedRevision < 1) Invalid();
        if (add.Any(id => id == Guid.Empty) || remove.Any(id => id == Guid.Empty)
            || add.Distinct().Count() != add.Count || remove.Distinct().Count() != remove.Count
            || add.Count > MaxDelta || remove.Count > MaxDelta || add.Count + remove.Count is < 1 or > MaxDelta
            || add.Intersect(remove).Any()) Invalid();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var session = await FindSessionAsync(owner, sessionId, true, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) SessionMissing();
        var fingerprint = Hash("delta|" + sessionId + "|" + expectedRevision + "|" + string.Join(',', add.OrderBy(x => x)) + "|" + string.Join(',', remove.OrderBy(x => x)));
        if (await TryReplayOperationAsync(operationId, "item-session:" + sessionId, "delta", fingerprint, token))
        {
            await tx.RollbackAsync(token);
            return await ReloadAsync(owner, sessionId, token);
        }
        if (session.State != "editing" || session.Revision != expectedRevision || session.ExpiresAt <= clock.UtcNow) Conflict();
        var keys = add.Concat(remove).ToArray();
        var baseSet = new HashSet<Guid>();
        if (session.SelectionSetId is { } setId && !session.ClearedBase)
        {
            await using var baseCommand = Command("SELECT member_id FROM promotion.promotion_item_scope_selection_members WHERE selection_set_id = @set AND member_id = ANY(@ids)");
            AddParam(baseCommand, "set", setId);
            AddIds(baseCommand, "ids", keys);
            await using var reader = await baseCommand.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) baseSet.Add(reader.GetGuid(0));
        }
        var overrides = new Dictionary<Guid, bool>();
        await using (var overrideCommand = Command("SELECT member_id, is_selected FROM promotion.promotion_item_scope_selection_session_members WHERE session_id = @session AND member_id = ANY(@ids)"))
        {
            AddParam(overrideCommand, "session", sessionId);
            AddIds(overrideCommand, "ids", keys);
            await using var reader = await overrideCommand.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) overrides[reader.GetGuid(0)] = reader.GetBoolean(1);
        }
        var addSet = add.ToHashSet();
        var added = 0; var removed = 0;
        foreach (var key in keys)
        {
            var baseline = baseSet.Contains(key);
            var hadOverride = overrides.TryGetValue(key, out var overrideValue);
            var current = hadOverride ? overrideValue : baseline;
            var desired = addSet.Contains(key);
            if (desired && !current) added += 1;
            if (!desired && current) removed += 1;
            await SetOverrideAsync(sessionId, key, desired, baseline, hadOverride, token);
        }
        var memberCount = await EffectiveCountAsync(sessionId, session.SelectionSetId, session.ClearedBase, token);
        if (memberCount > MaxMembers) Invalid();
        var newRevision = session.Revision + 1;
        await WriteSessionProgressAsync(sessionId, newRevision, memberCount, session.ClearedBase, null, null, token);
        await RecordOperationAsync(operationId, "item-session:" + sessionId, "delta", fingerprint, newRevision, memberCount, added, removed, token);
        await tx.CommitAsync(token);
        return await ReloadAsync(owner, sessionId, token);
    }

    public async Task<PromotionItemScopeSessionSnapshot> SelectAllMatchingAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
        long expectedRevision, Guid operationId, IReadOnlyCollection<Guid> matchingIds, CancellationToken token)
    {
        if (operationId == Guid.Empty || expectedRevision < 1) Invalid();
        if (matchingIds.Any(id => id == Guid.Empty)) Invalid();
        var distinctIds = matchingIds.Distinct().ToArray();
        if (distinctIds.Length > MaxMembers) Invalid();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var session = await FindSessionAsync(owner, sessionId, true, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) SessionMissing();
        var sortedKey = string.Join(',', distinctIds.Select(x => x.ToString("N")).OrderBy(x => x, StringComparer.Ordinal));
        var fingerprint = Hash("select-all|" + expectedRevision + "|" + Hash(sortedKey));
        if (await TryReplayOperationAsync(operationId, "item-session:" + sessionId, "select-all", fingerprint, token))
        {
            await tx.RollbackAsync(token);
            return await ReloadAsync(owner, sessionId, token);
        }
        if (session.State != "editing" || session.Revision != expectedRevision || session.ExpiresAt <= clock.UtcNow) Conflict();
        if (distinctIds.Length > 0)
        {
            await using var insert = Command("""
                INSERT INTO promotion.promotion_item_scope_selection_session_members (session_id, member_id, is_selected)
                SELECT @session, x, true FROM unnest(@ids) AS x
                ON CONFLICT (session_id, member_id) DO UPDATE SET is_selected = true
                """);
            AddParam(insert, "session", sessionId);
            AddIds(insert, "ids", distinctIds);
            await insert.ExecuteNonQueryAsync(token);
        }
        var memberCount = await EffectiveCountAsync(sessionId, session.SelectionSetId, session.ClearedBase, token);
        if (memberCount > MaxMembers) Invalid();
        var newRevision = session.Revision + 1;
        await WriteSessionProgressAsync(sessionId, newRevision, memberCount, session.ClearedBase, null, null, token);
        await RecordOperationAsync(operationId, "item-session:" + sessionId, "select-all", fingerprint, newRevision, memberCount, distinctIds.Length, 0, token);
        await tx.CommitAsync(token);
        return await ReloadAsync(owner, sessionId, token);
    }

    public async Task<PromotionItemScopeSessionSnapshot> ClearAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
        long expectedRevision, Guid operationId, CancellationToken token)
    {
        if (operationId == Guid.Empty || expectedRevision < 1) Invalid();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var session = await FindSessionAsync(owner, sessionId, true, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) SessionMissing();
        var fingerprint = Hash("clear|" + sessionId + "|" + expectedRevision);
        if (await TryReplayOperationAsync(operationId, "item-session:" + sessionId, "clear", fingerprint, token))
        {
            await tx.RollbackAsync(token);
            return await ReloadAsync(owner, sessionId, token);
        }
        if (session.State != "editing" || session.Revision != expectedRevision || session.ExpiresAt <= clock.UtcNow) Conflict();
        await using (var delete = Command("DELETE FROM promotion.promotion_item_scope_selection_session_members WHERE session_id = @session"))
        {
            AddParam(delete, "session", sessionId);
            await delete.ExecuteNonQueryAsync(token);
        }
        var newRevision = session.Revision + 1;
        await WriteSessionProgressAsync(sessionId, newRevision, 0, true, null, null, token);
        await RecordOperationAsync(operationId, "item-session:" + sessionId, "clear", fingerprint, newRevision, 0, 0, session.MemberCount, token);
        await tx.CommitAsync(token);
        return await ReloadAsync(owner, sessionId, token);
    }

    public async Task<PromotionItemScopeSessionSnapshot> ConfirmSessionAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
        long expectedRevision, CancellationToken token)
    {
        if (expectedRevision < 1) Invalid();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var session = await FindSessionAsync(owner, sessionId, true, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) SessionMissing();
        if (session.State == "confirmed" && session.Revision == expectedRevision)
        {
            await tx.RollbackAsync(token);
            return session;
        }
        if (session.State != "editing" || session.Revision != expectedRevision || session.ExpiresAt <= clock.UtcNow) Conflict();
        var count = await EffectiveCountAsync(sessionId, session.SelectionSetId, session.ClearedBase, token);
        if (session.SelectionSetId is null && count == 0) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionEmpty);
        if (count > MaxMembers) Invalid();
        long setRevision;
        Guid setId;
        if (session.SelectionSetId is { } existingSetId)
        {
            var set = await FindSetAsync(owner, existingSetId, true, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
            if (set.Revision != session.BaseSetRevision || set.Kind != session.Kind || set.Currency != session.Currency || set.Market != session.Market) Conflict();
            setId = existingSetId;
            setRevision = set.Revision + 1;
        }
        else
        {
            setId = ids.NewId();
            setRevision = 1;
            var now = clock.UtcNow;
            await using var insertSet = Command("""
                INSERT INTO promotion.promotion_item_scope_selection_sets
                    (selection_set_id, owner_seller_id, kind, currency, market, member_count, revision, created_at, updated_at)
                VALUES (@id, @seller, @kind, @currency, @market, @count, 1, @now, @now)
                """);
            AddParam(insertSet, "id", setId);
            AddParam(insertSet, "seller", owner.SellerPartyId, NpgsqlDbType.Uuid);
            AddParam(insertSet, "kind", session.Kind);
            AddParam(insertSet, "currency", session.Currency);
            AddParam(insertSet, "market", session.Market);
            AddParam(insertSet, "count", count);
            AddParam(insertSet, "now", now);
            await insertSet.ExecuteNonQueryAsync(token);
        }
        await using (var temp = Command("CREATE TEMP TABLE item_scope_effective_tmp (member_id uuid PRIMARY KEY) ON COMMIT DROP; INSERT INTO item_scope_effective_tmp (member_id) SELECT member_id FROM (" + EffectiveCte(sessionId, session.SelectionSetId ?? Guid.Empty, session.ClearedBase) + ") effective"))
        {
            AddParam(temp, "session", sessionId);
            AddParam(temp, "set", session.SelectionSetId ?? Guid.Empty);
            await temp.ExecuteNonQueryAsync(token);
        }
        if (session.SelectionSetId is not null)
        {
            await using var clearMembers = Command("DELETE FROM promotion.promotion_item_scope_selection_members WHERE selection_set_id = @set");
            AddParam(clearMembers, "set", setId);
            await clearMembers.ExecuteNonQueryAsync(token);
        }
        await using (var insertMembers = Command("INSERT INTO promotion.promotion_item_scope_selection_members (selection_set_id, member_id) SELECT @set, member_id FROM item_scope_effective_tmp"))
        {
            AddParam(insertMembers, "set", setId);
            await insertMembers.ExecuteNonQueryAsync(token);
        }
        await using (var updateSet = Command("UPDATE promotion.promotion_item_scope_selection_sets SET member_count = @count, revision = @rev, updated_at = @now WHERE selection_set_id = @set"))
        {
            AddParam(updateSet, "count", count);
            AddParam(updateSet, "rev", setRevision);
            AddParam(updateSet, "now", clock.UtcNow);
            AddParam(updateSet, "set", setId);
            await updateSet.ExecuteNonQueryAsync(token);
        }
        await using (var cleanup = Command("DELETE FROM promotion.promotion_item_scope_selection_session_members WHERE session_id = @session"))
        {
            AddParam(cleanup, "session", sessionId);
            await cleanup.ExecuteNonQueryAsync(token);
        }
        await using (var confirm = Command("UPDATE promotion.promotion_item_scope_selection_sessions SET selection_set_id = @set, state = 'confirmed', closed_at = @now, committed_set_revision = @rev, member_count = @count, cleared_base = false WHERE session_id = @id"))
        {
            AddParam(confirm, "set", setId);
            AddParam(confirm, "now", clock.UtcNow);
            AddParam(confirm, "rev", setRevision);
            AddParam(confirm, "count", count);
            AddParam(confirm, "id", sessionId);
            await confirm.ExecuteNonQueryAsync(token);
        }
        await tx.CommitAsync(token);
        return await ReloadAsync(owner, sessionId, token);
    }

    public async Task CancelSessionAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId, long expectedRevision, CancellationToken token)
    {
        if (expectedRevision < 1) Invalid();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var session = await FindSessionAsync(owner, sessionId, true, token) ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) SessionMissing();
        if (session.State == "cancelled") { await tx.RollbackAsync(token); return; }
        if (session.State != "editing" || session.Revision != expectedRevision) Conflict();
        await using (var cleanup = Command("DELETE FROM promotion.promotion_item_scope_selection_session_members WHERE session_id = @session"))
        {
            AddParam(cleanup, "session", sessionId);
            await cleanup.ExecuteNonQueryAsync(token);
        }
        await WriteSessionProgressAsync(sessionId, session.Revision, session.MemberCount, session.ClearedBase, "cancelled", null, token);
        await tx.CommitAsync(token);
    }

    public async Task<IReadOnlyList<Guid>> GetSetMemberIdsAsync(Guid? ownerSellerId, Guid selectionSetId, string kind, CancellationToken token)
    {
        if (selectionSetId == Guid.Empty) Invalid();
        ValidateKind(kind);
        await EnsureOpenAsync(token);
        var owner = new PromotionItemScopeSelectionOwner(ownerSellerId);
        var set = await FindSetAsync(owner, selectionSetId, false, token);
        if (set is null || set.Kind != kind) SetMissing();
        await using var command = Command("SELECT member_id FROM promotion.promotion_item_scope_selection_members WHERE selection_set_id = @set ORDER BY member_id");
        AddParam(command, "set", selectionSetId);
        var result = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) result.Add(reader.GetGuid(0));
        return result;
    }
}

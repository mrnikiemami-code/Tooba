using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Staged delta/select-all/clear/confirm/cancel and committed-set revalidation operations.</summary>
internal sealed partial class BenefitOfferSelectionStore
{
    private static void ValidateIds(IReadOnlyCollection<Guid> ids, bool allowEmpty = true)
    {
        if (ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Count || (!allowEmpty && ids.Count == 0) || ids.Count > MaxDelta) Invalid();
    }

    private async Task<bool> TryReplayOperationAsync(Guid operationId, string scopeKey, string kind, string fingerprint, CancellationToken token)
    {
        var existing = await FindOperationAsync(operationId, token);
        if (existing is null) return false;
        if (existing.ScopeKey != scopeKey || existing.Kind != kind || existing.Fingerprint != fingerprint) Invalid();
        return true;
    }

    private async Task SetOverrideAsync(Guid sessionId, Guid offerId, bool desired, bool baseline, bool hadOverride, CancellationToken token)
    {
        if (desired == baseline)
        {
            if (!hadOverride) return;
            await using var delete = Command("DELETE FROM promotion.promotion_benefit_offer_selection_session_members WHERE session_id = @session AND offer_id = @offer");
            AddParam(delete, "session", sessionId);
            AddParam(delete, "offer", offerId);
            await delete.ExecuteNonQueryAsync(token);
            return;
        }
        await using var upsert = Command("INSERT INTO promotion.promotion_benefit_offer_selection_session_members (session_id, offer_id, is_selected) VALUES (@session, @offer, @selected) ON CONFLICT (session_id, offer_id) DO UPDATE SET is_selected = EXCLUDED.is_selected");
        AddParam(upsert, "session", sessionId);
        AddParam(upsert, "offer", offerId);
        AddParam(upsert, "selected", desired);
        await upsert.ExecuteNonQueryAsync(token);
    }

    private async Task WriteSessionProgressAsync(Guid sessionId, long revision, int memberCount, bool cleared, string? state, long? committedSetRevision, CancellationToken token)
    {
        await using var command = Command("""
            UPDATE promotion.promotion_benefit_offer_selection_sessions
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

    private async Task<BenefitOfferSelectionSessionSnapshot> ReloadAsync(BenefitOfferSelectionScope scope, Guid sessionId, CancellationToken token) =>
        await FindSessionAsync(scope, sessionId, false, token)
        ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);

    public async Task<BenefitOfferSelectionSessionSnapshot> ApplyDeltaAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, Guid operationId, IReadOnlyCollection<Guid> add, IReadOnlyCollection<Guid> remove, CancellationToken token)
    {
        if (operationId == Guid.Empty || expectedRevision < 1) Invalid();
        ValidateIds(add); ValidateIds(remove);
        if (add.Count + remove.Count is < 1 or > MaxDelta || add.Intersect(remove).Any()) Invalid();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var session = await FindSessionAsync(scope, sessionId, true, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        var fingerprint = Hash("delta|" + sessionId + "|" + expectedRevision + "|" + string.Join(',', add.OrderBy(x => x)) + "|" + string.Join(',', remove.OrderBy(x => x)));
        if (await TryReplayOperationAsync(operationId, "session:" + sessionId, "delta", fingerprint, token))
        {
            await tx.RollbackAsync(token);
            return await ReloadAsync(scope, sessionId, token);
        }
        if (session.State != "editing" || session.Revision != expectedRevision || session.ExpiresAt <= clock.UtcNow) Conflict();
        var parameters = Parameters(session.OwnerSellerId, session.Currency, session.SpecialPriceMinor, session.Market,
            new BenefitOfferSelectionQuery(1, 20, [], null, null));
        if (add.Count > 0 && await CountEligibleAddsAsync(add, parameters, session.Market, token) != add.Count)
            throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionOfferIneligible);
        var keys = add.Concat(remove).ToArray();
        var baseSet = new HashSet<Guid>();
        if (session.SelectionSetId is { } setId && !session.ClearedBase)
        {
            await using var baseCommand = Command("SELECT offer_id FROM promotion.promotion_benefit_offer_selection_members WHERE selection_set_id = @set AND offer_id = ANY(@ids)");
            AddParam(baseCommand, "set", setId);
            AddIds(baseCommand, "ids", keys);
            await using var reader = await baseCommand.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) baseSet.Add(reader.GetGuid(0));
        }
        var overrides = new Dictionary<Guid, bool>();
        await using (var overrideCommand = Command("SELECT offer_id, is_selected FROM promotion.promotion_benefit_offer_selection_session_members WHERE session_id = @session AND offer_id = ANY(@ids)"))
        {
            AddParam(overrideCommand, "session", sessionId);
            AddIds(overrideCommand, "ids", keys);
            await using var reader = await overrideCommand.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) overrides[reader.GetGuid(0)] = reader.GetBoolean(1);
        }
        var addSet = add.ToHashSet();
        var added = 0;
        var removed = 0;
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
        if (memberCount > MaxMembers) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);
        var newRevision = session.Revision + 1;
        await WriteSessionProgressAsync(sessionId, newRevision, memberCount, session.ClearedBase, null, null, token);
        await RecordOperationAsync(operationId, "session:" + sessionId, "delta", fingerprint, newRevision, memberCount, added, removed, token);
        await tx.CommitAsync(token);
        return await ReloadAsync(scope, sessionId, token);
    }

    public async Task<BenefitOfferSelectionSessionSnapshot> SelectAllMatchingAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, Guid operationId, BenefitOfferSelectionQuery query, int expectedMatchingCount,
        string confirmedFingerprint, CancellationToken token)
    {
        ValidateQuery(query);
        if (operationId == Guid.Empty || expectedRevision < 1 || expectedMatchingCount < 0 || confirmedFingerprint.Length != 64) Invalid();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var session = await FindSessionAsync(scope, sessionId, true, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        var parameters = Parameters(session.OwnerSellerId, session.Currency, session.SpecialPriceMinor, session.Market, query);
        var predicateFingerprint = PredicateFingerprint(parameters, query);
        var fingerprint = Hash("select-all|" + predicateFingerprint + "|" + expectedMatchingCount + "|" + confirmedFingerprint);
        if (await TryReplayOperationAsync(operationId, "session:" + sessionId, "select-all", fingerprint, token))
        {
            await tx.RollbackAsync(token);
            return await ReloadAsync(scope, sessionId, token);
        }
        if (session.State != "editing" || session.Revision != expectedRevision || session.ExpiresAt <= clock.UtcNow) Conflict();
        if (predicateFingerprint != confirmedFingerprint || await CountEligibleMatchingAsync(parameters, query, token) != expectedMatchingCount)
            throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionMatchingChanged);
        var where = EligibilityWhere(parameters, query);
        var sql = $"""
            INSERT INTO promotion.promotion_benefit_offer_selection_session_members (session_id, offer_id, is_selected)
            SELECT @session, o.offer_id, true FROM offer.offers o WHERE {where}
            ON CONFLICT (session_id, offer_id) DO UPDATE SET is_selected = true
            """;
        int affected;
        await using (var insert = Command(sql))
        {
            BindEligibility(insert, parameters, query);
            AddParam(insert, "session", sessionId);
            affected = await insert.ExecuteNonQueryAsync(token);
        }
        var memberCount = await EffectiveCountAsync(sessionId, session.SelectionSetId, session.ClearedBase, token);
        if (memberCount > MaxMembers) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);
        var newRevision = session.Revision + 1;
        await WriteSessionProgressAsync(sessionId, newRevision, memberCount, session.ClearedBase, null, null, token);
        await RecordOperationAsync(operationId, "session:" + sessionId, "select-all", fingerprint, newRevision, memberCount, affected, 0, token);
        await tx.CommitAsync(token);
        return await ReloadAsync(scope, sessionId, token);
    }

    public async Task<BenefitOfferSelectionSessionSnapshot> ClearAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, Guid operationId, CancellationToken token)
    {
        if (operationId == Guid.Empty || expectedRevision < 1) Invalid();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var session = await FindSessionAsync(scope, sessionId, true, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        var fingerprint = Hash("clear|" + sessionId + "|" + expectedRevision);
        if (await TryReplayOperationAsync(operationId, "session:" + sessionId, "clear", fingerprint, token))
        {
            await tx.RollbackAsync(token);
            return await ReloadAsync(scope, sessionId, token);
        }
        if (session.State != "editing" || session.Revision != expectedRevision || session.ExpiresAt <= clock.UtcNow) Conflict();
        await using (var delete = Command("DELETE FROM promotion.promotion_benefit_offer_selection_session_members WHERE session_id = @session"))
        {
            AddParam(delete, "session", sessionId);
            await delete.ExecuteNonQueryAsync(token);
        }
        var newRevision = session.Revision + 1;
        await WriteSessionProgressAsync(sessionId, newRevision, 0, true, null, null, token);
        await RecordOperationAsync(operationId, "session:" + sessionId, "clear", fingerprint, newRevision, 0, 0, session.MemberCount, token);
        await tx.CommitAsync(token);
        return await ReloadAsync(scope, sessionId, token);
    }

    public async Task<BenefitOfferSelectionSessionSnapshot> ConfirmSessionAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, CancellationToken token)
    {
        if (expectedRevision < 1) Invalid();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var session = await FindSessionAsync(scope, sessionId, true, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.State == "confirmed" && session.Revision == expectedRevision)
        {
            await tx.RollbackAsync(token);
            return session;
        }
        if (session.State != "editing" || session.Revision != expectedRevision || session.ExpiresAt <= clock.UtcNow) Conflict();
        var count = await EffectiveCountAsync(sessionId, session.SelectionSetId, session.ClearedBase, token);
        if (session.SelectionSetId is null && count == 0) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionEmpty);
        var parameters = Parameters(session.OwnerSellerId, session.Currency, session.SpecialPriceMinor, session.Market,
            new BenefitOfferSelectionQuery(1, 20, [], null, null));
        var (reasons, _) = await ClassifyAsync(sessionId, session.SelectionSetId ?? Guid.Empty, session.ClearedBase, parameters, token);
        if (reasons.Total > 0) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSelectionStale);
        long setRevision;
        Guid setId;
        if (session.SelectionSetId is { } existingSetId)
        {
            var set = await FindSetAsync(scope, existingSetId, true, token)
                ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
            if (set.Revision != session.BaseSetRevision || set.Currency != session.Currency || set.Market != session.Market) Conflict();
            setId = existingSetId;
            setRevision = set.Revision + 1;
        }
        else
        {
            setId = ids.NewId();
            setRevision = 1;
            var now = clock.UtcNow;
            await using var insertSet = Command("""
                INSERT INTO promotion.promotion_benefit_offer_selection_sets
                    (selection_set_id, owner_seller_id, currency, special_price_minor, market, member_count, revision, created_at, updated_at)
                VALUES (@id, @seller, @currency, @special, @market, @count, 1, @now, @now)
                """);
            AddParam(insertSet, "id", setId);
            AddParam(insertSet, "seller", scope.SellerPartyId, NpgsqlDbType.Uuid);
            AddParam(insertSet, "currency", session.Currency);
            AddParam(insertSet, "special", session.SpecialPriceMinor);
            AddParam(insertSet, "market", session.Market);
            AddParam(insertSet, "count", count);
            AddParam(insertSet, "now", now);
            await insertSet.ExecuteNonQueryAsync(token);
        }
        await using (var temp = Command($"CREATE TEMP TABLE benefit_effective_tmp (offer_id uuid PRIMARY KEY) ON COMMIT DROP; INSERT INTO benefit_effective_tmp (offer_id) SELECT offer_id FROM ({EffectiveCte(sessionId, session.SelectionSetId ?? Guid.Empty, session.ClearedBase)}) effective"))
        {
            AddParam(temp, "session", sessionId);
            AddParam(temp, "set", session.SelectionSetId ?? Guid.Empty);
            await temp.ExecuteNonQueryAsync(token);
        }
        if (session.SelectionSetId is not null)
        {
            await using var clearMembers = Command("DELETE FROM promotion.promotion_benefit_offer_selection_members WHERE selection_set_id = @set");
            AddParam(clearMembers, "set", setId);
            await clearMembers.ExecuteNonQueryAsync(token);
        }
        await using (var insertMembers = Command("INSERT INTO promotion.promotion_benefit_offer_selection_members (selection_set_id, offer_id) SELECT @set, offer_id FROM benefit_effective_tmp"))
        {
            AddParam(insertMembers, "set", setId);
            await insertMembers.ExecuteNonQueryAsync(token);
        }
        await using (var updateSet = Command("UPDATE promotion.promotion_benefit_offer_selection_sets SET member_count = @count, revision = @rev, special_price_minor = @special, updated_at = @now WHERE selection_set_id = @set"))
        {
            AddParam(updateSet, "count", count);
            AddParam(updateSet, "rev", setRevision);
            AddParam(updateSet, "special", session.SpecialPriceMinor);
            AddParam(updateSet, "now", clock.UtcNow);
            AddParam(updateSet, "set", setId);
            await updateSet.ExecuteNonQueryAsync(token);
        }
        await using (var cleanup = Command("DELETE FROM promotion.promotion_benefit_offer_selection_session_members WHERE session_id = @session"))
        {
            AddParam(cleanup, "session", sessionId);
            await cleanup.ExecuteNonQueryAsync(token);
        }
        await using (var confirm = Command("UPDATE promotion.promotion_benefit_offer_selection_sessions SET selection_set_id = @set, state = 'confirmed', closed_at = @now, committed_set_revision = @rev, member_count = @count, cleared_base = false WHERE session_id = @id"))
        {
            AddParam(confirm, "set", setId);
            AddParam(confirm, "now", clock.UtcNow);
            AddParam(confirm, "rev", setRevision);
            AddParam(confirm, "count", count);
            AddParam(confirm, "id", sessionId);
            await confirm.ExecuteNonQueryAsync(token);
        }
        await tx.CommitAsync(token);
        return await ReloadAsync(scope, sessionId, token);
    }

    public async Task CancelSessionAsync(BenefitOfferSelectionScope scope, Guid sessionId, long expectedRevision, CancellationToken token)
    {
        if (expectedRevision < 1) Invalid();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var session = await FindSessionAsync(scope, sessionId, true, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.Market != RequireMarket()) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSessionMissing);
        if (session.State is "cancelled" or "expired") { await tx.RollbackAsync(token); return; }
        if (session.State != "editing" || session.Revision != expectedRevision) Conflict();
        await using (var cleanup = Command("DELETE FROM promotion.promotion_benefit_offer_selection_session_members WHERE session_id = @session"))
        {
            AddParam(cleanup, "session", sessionId);
            await cleanup.ExecuteNonQueryAsync(token);
        }
        await using (var cancel = Command("UPDATE promotion.promotion_benefit_offer_selection_sessions SET state = 'cancelled', closed_at = @now, cleared_base = false WHERE session_id = @id"))
        {
            AddParam(cancel, "now", clock.UtcNow);
            AddParam(cancel, "id", sessionId);
            await cancel.ExecuteNonQueryAsync(token);
        }
        await tx.CommitAsync(token);
    }

    public async Task<BenefitOfferSelectionRevalidation> RevalidateSetAsync(BenefitOfferSelectionScope scope, Guid selectionSetId,
        long expectedSetRevision, long specialPriceMinor, CancellationToken token)
    {
        if (specialPriceMinor <= 0 || expectedSetRevision < 1) Invalid();
        var market = RequireMarket();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var set = await FindSetAsync(scope, selectionSetId, true, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
        if (set.Market != market) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
        if (set.Revision != expectedSetRevision) Conflict();
        var parameters = new EligibilityParameters(set.OwnerSellerId, set.Currency, specialPriceMinor, set.Market,
            clock.UtcNow, [], null, null);
        var (reasons, _) = await ClassifyAsync(null, selectionSetId, false, parameters, token);
        if (reasons.Total > 0)
        {
            await tx.RollbackAsync(token);
            return new(false, reasons.Total, reasons, set);
        }
        if (set.SpecialPriceMinor == specialPriceMinor)
        {
            await tx.RollbackAsync(token);
            return new(true, 0, reasons, set);
        }
        await using (var update = Command("UPDATE promotion.promotion_benefit_offer_selection_sets SET special_price_minor = @special, revision = @rev, updated_at = @now WHERE selection_set_id = @set"))
        {
            AddParam(update, "special", specialPriceMinor);
            AddParam(update, "rev", set.Revision + 1);
            AddParam(update, "now", clock.UtcNow);
            AddParam(update, "set", selectionSetId);
            await update.ExecuteNonQueryAsync(token);
        }
        await tx.CommitAsync(token);
        var updated = await FindSetAsync(scope, selectionSetId, false, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
        return new(true, 0, reasons, updated);
    }

    public async Task<BenefitOfferSelectionSetSnapshot> RemoveInvalidAsync(BenefitOfferSelectionScope scope, Guid selectionSetId,
        long expectedSetRevision, long specialPriceMinor, Guid operationId, CancellationToken token)
    {
        if (specialPriceMinor <= 0 || expectedSetRevision < 1 || operationId == Guid.Empty) Invalid();
        var market = RequireMarket();
        await EnsureOpenAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var set = await FindSetAsync(scope, selectionSetId, true, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
        if (set.Market != market) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
        var fingerprint = Hash("remove-invalid|" + selectionSetId + "|" + expectedSetRevision + "|" + specialPriceMinor);
        if (await TryReplayOperationAsync(operationId, "set:" + selectionSetId, "remove-invalid", fingerprint, token))
        {
            await tx.RollbackAsync(token);
            return await FindSetAsync(scope, selectionSetId, false, token)
                ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
        }
        if (set.Revision != expectedSetRevision) Conflict();
        var probe = $"""
            SELECT m.offer_id, o.offer_id AS oid, o.status AS o_status, o.seller_party_id AS o_seller,
                   COALESCE(pr.has_market_price, false) AS has_market_price,
                   COALESCE(pr.has_currency_price, false) AS has_currency_price,
                   COALESCE(pr.has_eligible_price, false) AS has_eligible_price
            FROM promotion.promotion_benefit_offer_selection_members m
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
            WHERE m.selection_set_id = @set
            """;
        var deleteSql = $"""
            WITH probe AS ({probe}),
            classified AS (
                SELECT offer_id, CASE
                    WHEN oid IS NULL THEN 'missing'
                    WHEN o_status <> 'Active' THEN 'status'
                    WHEN @seller IS NOT NULL AND o_seller <> @seller THEN 'seller'
                    WHEN has_eligible_price THEN 'eligible'
                    WHEN has_currency_price THEN 'price_above'
                    WHEN has_market_price THEN 'currency'
                    ELSE 'price_missing' END AS reason
                FROM probe
            ),
            bad AS (SELECT offer_id FROM classified WHERE reason <> 'eligible')
            DELETE FROM promotion.promotion_benefit_offer_selection_members m
            USING bad WHERE m.selection_set_id = @set AND m.offer_id = bad.offer_id
            """;
        int removed;
        await using (var delete = Command(deleteSql))
        {
            AddParam(delete, "set", selectionSetId);
            AddParam(delete, "currency", set.Currency);
            AddParam(delete, "special", specialPriceMinor);
            AddParam(delete, "market", set.Market);
            AddParam(delete, "now", clock.UtcNow);
            AddParam(delete, "seller", set.OwnerSellerId, NpgsqlDbType.Uuid);
            removed = await delete.ExecuteNonQueryAsync(token);
        }
        var newCount = await CountSetMembersAsync(selectionSetId, token);
        var newRevision = set.Revision + 1;
        await using (var update = Command("UPDATE promotion.promotion_benefit_offer_selection_sets SET special_price_minor = @special, member_count = @count, revision = @rev, updated_at = @now WHERE selection_set_id = @set"))
        {
            AddParam(update, "special", specialPriceMinor);
            AddParam(update, "count", newCount);
            AddParam(update, "rev", newRevision);
            AddParam(update, "now", clock.UtcNow);
            AddParam(update, "set", selectionSetId);
            await update.ExecuteNonQueryAsync(token);
        }
        await RecordOperationAsync(operationId, "set:" + selectionSetId, "remove-invalid", fingerprint, newRevision, newCount, 0, removed, token);
        await tx.CommitAsync(token);
        return await FindSetAsync(scope, selectionSetId, false, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionSetMissing);
    }

    private async Task<int> CountSetMembersAsync(Guid selectionSetId, CancellationToken token)
    {
        await using var command = Command("SELECT count(*) FROM promotion.promotion_benefit_offer_selection_members WHERE selection_set_id = @set");
        AddParam(command, "set", selectionSetId);
        return Convert.ToInt32(await command.ExecuteScalarAsync(token));
    }
}

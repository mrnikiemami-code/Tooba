using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Application.Ports;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.Localization.Contracts.Ports;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>خواندن و نوشتن مراجع در محدوده دقیق، بدون دسترسی به جداول خارجی.</summary>
public sealed class AudienceMasterDirectory(CustomerAudienceDbContext db, ILanguageLookup languages, IClock clock, IIdGenerator ids, AudienceScopeGuard guard)
    : IAudienceMasterStore, ICustomerAudienceDirectory
{
    /// <inheritdoc />
    public async Task<AudienceReference> CreateAsync(AudienceScope scope, AudienceReferenceKind kind, string code,
        IReadOnlyList<AudienceLabelValue> labels, CancellationToken token)
    {
        guard.Require(scope, kind);
        await RequireLabelsAsync(labels, token);
        var master = AudienceMaster.Create(ids.NewId(), scope, kind, code, labels, clock.UtcNow);
        db.Masters.Add(master);
        await SaveAsync(token);
        return master.ToReference();
    }

    /// <inheritdoc />
    public async Task<AudienceReference> RenameAsync(AudienceScope scope, AudienceReferenceKind kind, Guid id,
        long expectedRevision, IReadOnlyList<AudienceLabelValue> labels, CancellationToken token)
    {
        var master = await RequireAsync(scope, kind, id, token);
        await RequireLabelsAsync(labels, token);
        master.Rename(expectedRevision, labels, clock.UtcNow);
        await SaveAsync(token);
        return master.ToReference();
    }

    /// <inheritdoc />
    public async Task<AudienceReference> RetireAsync(AudienceScope scope, AudienceReferenceKind kind, Guid id,
        long expectedRevision, CancellationToken token)
    {
        var master = await RequireAsync(scope, kind, id, token);
        master.Retire(expectedRevision, clock.UtcNow);
        await SaveAsync(token);
        return master.ToReference();
    }

    /// <inheritdoc />
    public async Task<AudienceReference> ReactivateAsync(AudienceScope scope, AudienceReferenceKind kind, Guid id,
        long expectedRevision, CancellationToken token)
    {
        var master = await RequireAsync(scope, kind, id, token);
        master.Reactivate(expectedRevision, clock.UtcNow);
        await SaveAsync(token);
        return master.ToReference();
    }

    /// <inheritdoc />
    public async Task<AudienceReferencePage> ListAsync(AudienceScope scope, AudienceReferenceKind kind, bool activeOnly,
        string? search, int page, int pageSize, CancellationToken token)
    {
        if (page is < 1 or > 100000 || pageSize is < 1 or > 20 || search?.Length > 128) Invalid();
        var query = Scoped(scope, kind).AsNoTracking();
        if (activeOnly) query = query.Where(x => x.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var literal = search.Trim();
            var code = literal.ToUpperInvariant();
            query = query.Where(x => x.Code.Contains(code) || x.Labels.Any(l => l.Text.Contains(literal)));
        }
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var total = await query.CountAsync(token);
        var rows = await query.OrderBy(x => x.Code).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Include(x => x.Labels).ToArrayAsync(token);
        await tx.CommitAsync(token);
        return new(rows.Select(x => x.ToReference()).ToArray(), total, page, pageSize);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AudienceReference>> ResolveAsync(AudienceScope scope, AudienceReferenceKind kind,
        IReadOnlyList<Guid> ids, bool activeOnly, CancellationToken token)
    {
        var query = Scoped(scope, kind).AsNoTracking();
        if (ids is null || ids.Count > 200 || ids.Any(x => x == Guid.Empty) || ids.Distinct().Count() != ids.Count) Invalid();
        var requested = ids!.ToArray();
        if (requested.Length == 0) return [];
        var rows = await query.Where(x => requested.Contains(x.Id)).Include(x => x.Labels).ToArrayAsync(token);
        if (rows.Length != requested.Length) throw new ContractOperationException(CustomerAudienceErrorCodes.Missing);
        if (activeOnly && rows.Any(x => !x.IsActive)) throw new ContractOperationException(CustomerAudienceErrorCodes.Retired);
        var byId = rows.ToDictionary(x => x.Id);
        return requested.Select(id => byId[id].ToReference()).ToArray();
    }

    private IQueryable<AudienceMaster> Scoped(AudienceScope scope, AudienceReferenceKind kind)
    {
        guard.Require(scope, kind);
        var tenant = scope.TenantId ?? "";
        var seller = scope.SellerPartyId ?? Guid.Empty;
        return db.Masters.Where(x => x.TenantKey == tenant && x.Market == scope.Market && x.SellerKey == seller && x.Kind == kind);
    }

    private async Task<AudienceMaster> RequireAsync(AudienceScope scope, AudienceReferenceKind kind, Guid id, CancellationToken token)
    {
        if (id == Guid.Empty) Invalid();
        return await Scoped(scope, kind).Include(x => x.Labels).SingleOrDefaultAsync(x => x.Id == id, token)
            ?? throw new ContractOperationException(CustomerAudienceErrorCodes.Missing);
    }

    private async Task RequireLabelsAsync(IReadOnlyList<AudienceLabelValue> labels, CancellationToken token)
    {
        if (labels is null || labels.Count is < 1 or > 200 || labels.Any(x => x is null)) Invalid();
        var known = await languages.ListAsync(token);
        var registered = known.Select(x => x.LanguageId).ToHashSet();
        var defaults = known.Where(x => x.IsDefault && x.IsActive == true).Select(x => x.LanguageId).ToArray();
        if (defaults.Length != 1 || !labels!.Any(x => x.LanguageId == defaults[0])
            || labels!.Any(x => !registered.Contains(x.LanguageId)))
            throw new ContractOperationException(CustomerAudienceErrorCodes.LanguageInvalid);
    }

    private async Task SaveAsync(CancellationToken token)
    {
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); throw new ContractOperationException(CustomerAudienceErrorCodes.Conflict); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { db.ChangeTracker.Clear(); throw new ContractOperationException(CustomerAudienceErrorCodes.Conflict); }
    }

    private static void Invalid() => throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);
}

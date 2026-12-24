using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Infrastructure.Persistence;

/// <summary>Owns the only commit boundary for a workspace save, on the module's existing scoped context.</summary>
internal sealed class CampaignWorkspaceTransaction(PromotionDbContext db) : ICampaignWorkspaceTransaction
{
    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken token)
    {
        if (db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
            db.ActiveCampaignWorkspaceTransaction = tx;
            var result = await work(token);
            if (db.ChangeTracker.HasChanges())
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            await tx.CommitAsync(token);
            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.DeadlockDetected })
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected)
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            db.ActiveCampaignWorkspaceTransaction = null;
            db.ChangeTracker.Clear();
        }
    }
}

/// <summary>Standalone store calls retain their original transaction. Only a registered workspace
/// transaction may be borrowed; a borrowed store call cannot commit or dispose the outer boundary.</summary>
internal sealed class CampaignWorkspaceStoreTransaction(IDbContextTransaction? owned) : IAsyncDisposable
{
    internal static async Task<CampaignWorkspaceStoreTransaction> BeginAsync(
        PromotionDbContext db, IsolationLevel isolation, CancellationToken token)
    {
        if (db.ActiveCampaignWorkspaceTransaction is { } workspace)
        {
            if (!ReferenceEquals(workspace, db.Database.CurrentTransaction))
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            return new(null);
        }
        return new(await db.Database.BeginTransactionAsync(isolation, token));
    }

    internal Task CommitAsync(CancellationToken token) => owned?.CommitAsync(token) ?? Task.CompletedTask;

    public ValueTask DisposeAsync() => owned?.DisposeAsync() ?? ValueTask.CompletedTask;
}

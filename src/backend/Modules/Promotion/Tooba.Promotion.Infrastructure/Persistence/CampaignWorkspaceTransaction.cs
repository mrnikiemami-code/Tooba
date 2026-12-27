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
/// transaction may be borrowed; a borrowed store call cannot commit or dispose the outer boundary.
/// Operations that can return a normal rejection after writes may protect that work with a savepoint.</summary>
internal sealed class CampaignWorkspaceStoreTransaction(
    IDbContextTransaction? owned, IDbContextTransaction? borrowed = null, string? savepoint = null) : IAsyncDisposable
{
    private bool completed;

    internal static async Task<CampaignWorkspaceStoreTransaction> BeginAsync(
        PromotionDbContext db, IsolationLevel isolation, CancellationToken token, IIdGenerator? protectBorrowedWritesWith = null)
    {
        if (db.ActiveCampaignWorkspaceTransaction is { } workspace)
        {
            if (!ReferenceEquals(workspace, db.Database.CurrentTransaction))
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            if (protectBorrowedWritesWith is null) return new(null);

            // A registered outer transaction must be at least the exact isolation promised by
            // these lifecycle/recovery operations. Do not silently downgrade it or skip rollback.
            if (!db.Database.IsRelational() || !workspace.SupportsSavepoints
                || workspace.GetDbTransaction().IsolationLevel != isolation)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            var name = "campaign_store_" + protectBorrowedWritesWith.NewId().ToString("N");
            await workspace.CreateSavepointAsync(name, token);
            return new(null, workspace, name);
        }
        return new(await db.Database.BeginTransactionAsync(isolation, token));
    }

    internal async Task CommitAsync(CancellationToken token)
    {
        if (owned is not null) await owned.CommitAsync(token);
        else if (borrowed is not null && savepoint is not null)
            await borrowed.ReleaseSavepointAsync(savepoint, token);
        completed = true;
    }

    public async ValueTask DisposeAsync()
    {
        if (owned is not null)
        {
            await owned.DisposeAsync();
            return;
        }
        if (completed || borrowed is null || savepoint is null) return;

        // Cancellation of the operation is not permission to retain partial writes.
        // If rollback itself fails, propagate the failure to the owning transaction.
        await borrowed.RollbackToSavepointAsync(savepoint, CancellationToken.None);
        await borrowed.ReleaseSavepointAsync(savepoint, CancellationToken.None);
    }
}

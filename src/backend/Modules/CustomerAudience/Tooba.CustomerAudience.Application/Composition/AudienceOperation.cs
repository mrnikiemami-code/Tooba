using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;

namespace Tooba.CustomerAudience.Application.Composition;

internal static class AudienceOperation
{
    internal static async Task<Result<T>> ExecuteAsync<T>(Func<Task<T>> action)
    {
        try { return Result.Success(await action()); }
        catch (ContractOperationException ex) { return Result.Failure<T>(new SemanticError(ex.Code)); }
    }
}

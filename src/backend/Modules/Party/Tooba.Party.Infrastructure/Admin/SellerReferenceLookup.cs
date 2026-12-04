using MediatR;
using Tooba.BuildingBlocks;
using Tooba.Party.Contracts.Errors;
using Tooba.BuildingBlocks.Results;
using Tooba.Party.Application.Admin.Sellers.Queries;
using Tooba.Party.Contracts.Ports;

namespace Tooba.Party.Infrastructure.Admin;

/// <summary>Uses the Party-owned seller capability CQRS query.</summary>
internal sealed class SellerReferenceLookup(ISender sender) : ISellerReferenceLookup
{
    public async Task<Result<IReadOnlyList<Guid>>> ResolveAsync(Guid[] ids, CancellationToken token)
    {
        if (ids is null || ids.Length is < 1 or > 20 || ids.Any(id => id == Guid.Empty)
            || ids.Distinct().Count() != ids.Length)
            return Result.Failure<IReadOnlyList<Guid>>(new SemanticError(PartyErrorCodes.ReferenceRequestInvalid));
        var result = await sender.Send(new QuerySellerReferences(null, 1, 20, ids), token);
        return result.Match(
            page => Result.Success<IReadOnlyList<Guid>>(page.Items.Select(x => x.Id).ToArray()),
            errors => Result.Failure<IReadOnlyList<Guid>>(errors));
    }
}

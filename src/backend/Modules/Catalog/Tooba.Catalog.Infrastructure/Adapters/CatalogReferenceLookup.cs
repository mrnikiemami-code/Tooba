using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Application.References;
using Tooba.Catalog.Contracts.Ports;

namespace Tooba.Catalog.Infrastructure.Adapters;

/// <summary>Uses the same owner CQRS query as the admin reference picker.</summary>
internal sealed class CatalogReferenceLookup(ISender sender) : ICatalogReferenceLookup
{
    public async Task<Result<IReadOnlyList<Guid>>> ResolveAsync(string kind, string locale, Guid[] ids, CancellationToken token)
    {
        var result = await sender.Send(new CatalogReferenceQuery(kind, locale, null, 1, 20, ids), token);
        return result.Match(
            page => Result.Success<IReadOnlyList<Guid>>(page.Items.Select(x => x.Id).ToArray()),
            errors => Result.Failure<IReadOnlyList<Guid>>(errors));
    }
}

using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Party.Contracts.Errors;

#pragma warning disable CS1591
namespace Tooba.Party.Application.Admin.Sellers.Queries;

public sealed record SellerReferenceRow(Guid Id, string Label);
public sealed record SellerReferencePage(IReadOnlyList<SellerReferenceRow> Items, int TotalCount);
public sealed record QuerySellerReferences(string? Search, int Page, int PageSize, Guid[]? IncludeIds)
    : IRequest<Result<SellerReferencePage>>;
public interface ISellerReferenceReader
{
    Task<SellerReferencePage> QueryAsync(QuerySellerReferences request, CancellationToken token);
}
public sealed class QuerySellerReferencesHandler(ISellerReferenceReader reader)
    : IRequestHandler<QuerySellerReferences, Result<SellerReferencePage>>
{
    public async Task<Result<SellerReferencePage>> Handle(QuerySellerReferences request, CancellationToken token)
    {
        if (request.Page is < 1 or > 100000 || request.PageSize is < 1 or > 20 || request.Search?.Length > 200
            || request.IncludeIds is { Length: > 20 } || request.IncludeIds?.Any(id => id == Guid.Empty) == true
            || (request.IncludeIds is not null && (request.Page != 1 || request.IncludeIds.Length > request.PageSize || !string.IsNullOrWhiteSpace(request.Search))))
            return Result.Failure<SellerReferencePage>(new SemanticError(PartyErrorCodes.ReferenceRequestInvalid));
        return Result.Success(await reader.QueryAsync(request, token));
    }
}

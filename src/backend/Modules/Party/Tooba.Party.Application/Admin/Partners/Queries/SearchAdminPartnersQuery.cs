using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Party.Contracts.Errors;
using Tooba.Party.Contracts.Ports;

#pragma warning disable CS1591
namespace Tooba.Party.Application.Admin.Partners.Queries;

public sealed record AdminPartnerReferenceRow(
    Guid PartyId,
    string DisplayName,
    string PartyKind,
    string PartyStatus,
    bool IsEligible,
    string? Code);

public sealed record AdminPartnerReferencePage(
    IReadOnlyList<AdminPartnerReferenceRow> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record SearchAdminPartnersQuery(string? Search, int Page, int PageSize, Guid[]? IncludeIds)
    : IRequest<Result<AdminPartnerReferencePage>>;

public sealed class SearchAdminPartnersQueryHandler(ICommercialPartnerRegistry registry)
    : IRequestHandler<SearchAdminPartnersQuery, Result<AdminPartnerReferencePage>>
{
    public async Task<Result<AdminPartnerReferencePage>> Handle(
        SearchAdminPartnersQuery request,
        CancellationToken token)
    {
        if (request.Page is < 1 or > 100000 || request.PageSize is < 1 or > 20 || request.Search?.Length > 200
            || request.IncludeIds is { Length: > 20 } || request.IncludeIds?.Any(id => id == Guid.Empty) == true
            || (request.IncludeIds is not null
                && (request.Page != 1 || request.IncludeIds.Length > request.PageSize
                    || !string.IsNullOrWhiteSpace(request.Search))))
            return Result.Failure<AdminPartnerReferencePage>(new SemanticError(PartyErrorCodes.ReferenceRequestInvalid));

        if (request.IncludeIds is { Length: > 0 } include)
        {
            var resolved = await registry.ResolveEligibleAsync(include, token);
            var items = resolved.Values
                .OrderBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.PartyId)
                .Select(Map)
                .ToArray();
            return Result.Success(new AdminPartnerReferencePage(items, 1, request.PageSize, items.Length));
        }

        var page = await registry.SearchEligibleAsync(
            new PartnerRegistrySearch(request.Search, request.Page, request.PageSize), token);
        var rows = page.Items.Select(Map).ToArray();
        return Result.Success(new AdminPartnerReferencePage(rows, page.Page, page.PageSize, page.TotalCount));
    }

    private static AdminPartnerReferenceRow Map(CommercialPartnerReference reference) =>
        new(reference.PartyId, reference.DisplayName, reference.PartyKind, reference.PartyStatus,
            reference.IsEligible, reference.Code);
}

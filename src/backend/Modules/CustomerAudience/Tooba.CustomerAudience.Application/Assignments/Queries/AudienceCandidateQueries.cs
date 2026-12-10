using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Assignments.Ports;
using Tooba.CustomerAudience.Application.Composition;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.Order.Contracts.Admin;

namespace Tooba.CustomerAudience.Application.Assignments.Queries;

/// <summary>One candidate page over the authorized Order-owned population.</summary>
public sealed record ReadAudienceCandidatePageQuery(AudienceScope Scope, GridQueryRequest? Query)
    : IRequest<Result<GridPageResponse<AdminCustomerSelectionCandidate>>>;

public sealed class ReadAudienceCandidatePageQueryHandler(IAudienceCandidateDirectory directory)
    : IRequestHandler<ReadAudienceCandidatePageQuery, Result<GridPageResponse<AdminCustomerSelectionCandidate>>>
{
    public async Task<Result<GridPageResponse<AdminCustomerSelectionCandidate>>> Handle(
        ReadAudienceCandidatePageQuery request, CancellationToken token)
    {
        // Keep the existing invalid-request code and Order's authoritative query normalization.
        if (request.Query is not { Page: >= 1, PageSize: >= 1 and <= 20 } query
            || query.Page > int.MaxValue / 20)
            return Result.Failure<GridPageResponse<AdminCustomerSelectionCandidate>>(new SemanticError(CustomerAudienceErrorCodes.Invalid));
        var scope = new AdminCustomerSelectionScope(request.Scope.SellerPartyId, request.Scope.Market);
        try
        {
            return await AudienceOperation.ExecuteAsync(() => directory.ReadCandidatePageAsync(query, scope, token));
        }
        catch (ArgumentException)
        {
            return Result.Failure<GridPageResponse<AdminCustomerSelectionCandidate>>(new SemanticError(CustomerAudienceErrorCodes.Invalid));
        }
    }
}

/// <summary>Hydrates only one bounded page of distinct customer identities.</summary>
public sealed record HydrateAudienceCandidatesQuery(AudienceScope Scope, IReadOnlyList<Guid>? CustomerUserIds)
    : IRequest<Result<IReadOnlyList<AdminCustomerSelectionCandidate>>>;

public sealed class HydrateAudienceCandidatesQueryHandler(IAudienceCandidateDirectory directory)
    : IRequestHandler<HydrateAudienceCandidatesQuery, Result<IReadOnlyList<AdminCustomerSelectionCandidate>>>
{
    public async Task<Result<IReadOnlyList<AdminCustomerSelectionCandidate>>> Handle(
        HydrateAudienceCandidatesQuery request, CancellationToken token)
    {
        if (request.CustomerUserIds is not { Count: >= 1 and <= 20 } ids || ids.Any(x => x == Guid.Empty)
            || ids.Distinct().Count() != ids.Count)
            return Result.Failure<IReadOnlyList<AdminCustomerSelectionCandidate>>(new SemanticError(CustomerAudienceErrorCodes.Invalid));
        var scope = new AdminCustomerSelectionScope(request.Scope.SellerPartyId, request.Scope.Market);
        try
        {
            return await AudienceOperation.ExecuteAsync(() => directory.ReadByUserIdsAsync(ids, scope, token));
        }
        catch (ArgumentException)
        {
            return Result.Failure<IReadOnlyList<AdminCustomerSelectionCandidate>>(new SemanticError(CustomerAudienceErrorCodes.Invalid));
        }
    }
}

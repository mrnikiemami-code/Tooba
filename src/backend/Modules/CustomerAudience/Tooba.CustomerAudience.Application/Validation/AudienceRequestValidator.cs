using FluentValidation;
using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Validation;

/// <summary>Transport shape only; the owning store still checks authority, scope and domain invariants.</summary>
public abstract class AudienceRequestValidator<T> : AbstractValidator<T>
{
    protected const string InvalidInput = "customer-audience.validation.invalid";

    protected static bool ValidScope(AudienceScope? scope) => scope is not null
        && scope.SellerPartyId != Guid.Empty
        && (scope.TenantId is null || (!string.IsNullOrWhiteSpace(scope.TenantId) && scope.TenantId.Length <= 128 && scope.TenantId == scope.TenantId.Trim()))
        && !string.IsNullOrWhiteSpace(scope.Market) && scope.Market.Length <= 16 && scope.Market == scope.Market.Trim();

    protected static bool ValidKind(AudienceReferenceKind kind) =>
        kind is AudienceReferenceKind.MembershipLevel or AudienceReferenceKind.CustomerGroup;

    protected static bool ValidLabels(IReadOnlyList<AudienceLabelValue>? labels) =>
        labels is { Count: >= 1 and <= 200 }
        && labels.All(x => x is not null && x.LanguageId != Guid.Empty && !string.IsNullOrWhiteSpace(x.Text) && x.Text.Trim().Length <= 128)
        && labels.Select(x => x.LanguageId).Distinct().Count() == labels.Count;
}

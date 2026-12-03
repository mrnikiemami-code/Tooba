using Tooba.Payment.Domain.Aggregates;
using Tooba.Payment.Application.Ports;
using Tooba.BuildingBlocks;
using Tooba.Localization.Contracts.Ports;
using Tooba.Payment.Contracts.Errors;

namespace Tooba.Payment.Application.Admin.Models;

/// <summary>Localized name write/read shape.</summary>
public sealed record PaymentMethodTranslationInput(Guid LanguageId, string Name);

/// <summary>Admin-facing centralized payment method.</summary>
public sealed record PaymentMethodAdminDto(
    Guid Id,
    string Code,
    string Name,
    string? AccountingCode,
    bool IsActive,
    int SortOrder,
    bool CanDelete,
    IReadOnlyList<PaymentMethodTranslationInput> Translations,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static PaymentMethodAdminDto FromDomain(PaymentMethod method, bool canDelete) => new(
        method.PaymentMethodId,
        method.Code,
        method.Name,
        method.AccountingCode,
        method.IsActive,
        method.SortOrder,
        canDelete,
        method.Translations
            .Select(x => new PaymentMethodTranslationInput(x.LanguageId, x.Name))
            .OrderBy(x => x.LanguageId)
            .ToList(),
        method.CreatedAt,
        method.UpdatedAt);
}

/// <summary>Reference integrity uses the Localization owner contract, never a foreign schema or a feature-local registry.</summary>
public static class PaymentMethodTranslationPolicy
{
    public static async Task EnsureKnownAsync(ILanguageLookup languages, IReadOnlyList<PaymentMethodTranslationInput> translations, CancellationToken cancellationToken)
    {
        if (translations.Count == 0) return;
        var known = (await languages.ListAsync(cancellationToken)).Select(row => row.LanguageId).ToHashSet();
        if (translations.Any(row => !known.Contains(row.LanguageId)))
            throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodTranslationInvalid));
    }
}



/// <summary>One advisory deletion capability for every administrative projection; the delete command still rechecks dependencies.</summary>
internal static class PaymentMethodDeletionPolicy
{
    public static async Task<bool> CanDeleteAsync(IPaymentMethodStore store, PaymentMethod method, CancellationToken cancellationToken) =>
        !PaymentMethod.IsSystemCode(method.Code)
        && !await store.HasDependenciesAsync(method.Code, cancellationToken).ConfigureAwait(false);
}

using Tooba.Payment.Domain.Aggregates;
using Tooba.Payment.Domain.ValueObjects;

namespace Tooba.Payment.Application.Admin.Models;

/// <summary>Localized name write/read shape.</summary>
public sealed record PaymentMethodTranslationInput(Guid LanguageId, string Name);

/// <summary>Admin-facing centralized payment method.</summary>
public sealed record PaymentMethodAdminDto(
    Guid Id,
    string Code,
    string Name,
    string? AccountingCode,
    string MethodType,
    bool IsActive,
    int SortOrder,
    IReadOnlyList<PaymentMethodTranslationInput> Translations,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static PaymentMethodAdminDto FromDomain(PaymentMethod method) => new(
        method.PaymentMethodId,
        method.Code,
        method.Name,
        method.AccountingCode,
        method.MethodType.ToString(),
        method.IsActive,
        method.SortOrder,
        method.Translations
            .Select(x => new PaymentMethodTranslationInput(x.LanguageId, x.Name))
            .OrderBy(x => x.LanguageId)
            .ToList(),
        method.CreatedAt,
        method.UpdatedAt);
}

/// <summary>Stable supported execution type parser shared by admin commands.</summary>
public static class PaymentMethodTypeParser
{
    public static PaymentMethodType Parse(string? value)
    {
        if (!Enum.TryParse<PaymentMethodType>(value?.Trim(), ignoreCase: true, out var parsed)
            || !Enum.IsDefined(parsed))
        {
            throw new Tooba.BuildingBlocks.SemanticException(
                new Tooba.BuildingBlocks.SemanticError(
                    Tooba.Payment.Contracts.Errors.PaymentErrorCodes.MethodTypeInvalid));
        }

        return parsed;
    }
}


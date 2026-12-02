using Tooba.BuildingBlocks;
using Tooba.Payment.Contracts.Errors;

namespace Tooba.Payment.Domain.Aggregates;

/// <summary>
/// Localized display name for one payment method. Language identity is owned by Localization;
/// this row stores only the scalar LanguageId and never joins another module's schema.
/// </summary>
public sealed class PaymentMethodTranslation
{
    /// <summary>Maximum localized name length.</summary>
    public const int NameMaxLength = 128;

    private PaymentMethodTranslation()
    {
    }

    /// <summary>Stable translation row identifier.</summary>
    public Guid TranslationId { get; init; }

    /// <summary>Owning payment-method identifier.</summary>
    public Guid PaymentMethodId { get; private set; }

    /// <summary>Localization-owned language identifier.</summary>
    public Guid LanguageId { get; private set; }

    /// <summary>Localized display name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>UTC creation instant.</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>UTC last-change instant.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Change a localized label while retaining its identity and creation audit.</summary>
    internal void Rename(string name, DateTimeOffset now)
    {
        var normalized = name?.Trim() ?? string.Empty;
        if (normalized.Length == 0 || normalized.Length > NameMaxLength)
            throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodTranslationInvalid));
        if (Name == normalized) return;
        Name = normalized;
        UpdatedAt = now;
    }

    /// <summary>Creates a translation row owned by the supplied method.</summary>
    public static PaymentMethodTranslation Create(
        Guid paymentMethodId,
        Guid languageId,
        string name,
        DateTimeOffset now,
        Guid translationId)
    {
        if (paymentMethodId == Guid.Empty || languageId == Guid.Empty)
        {
            throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodTranslationInvalid));
        }

        var normalized = name?.Trim() ?? string.Empty;
        if (normalized.Length == 0 || normalized.Length > NameMaxLength)
        {
            throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodTranslationInvalid));
        }

        return new PaymentMethodTranslation
        {
            TranslationId = translationId != Guid.Empty ? translationId : throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodTranslationInvalid)),
            PaymentMethodId = paymentMethodId,
            LanguageId = languageId,
            Name = normalized,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }
}



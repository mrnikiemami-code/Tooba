using Tooba.BuildingBlocks;
using Tooba.Payment.Contracts.Errors;
using Tooba.Payment.Domain.ValueObjects;

namespace Tooba.Payment.Domain.Aggregates;

/// <summary>
/// Central payment-method reference. The stable <see cref="Code"/> identifies the method for
/// selection/history; it never replaces the executable provider adapter. A row can be created
/// without granting any new execution capability.
/// </summary>
public sealed class PaymentMethod
{
    /// <summary>Maximum stable system-code length.</summary>
    public const int CodeMaxLength = 64;

    /// <summary>Maximum fallback display-name length.</summary>
    public const int NameMaxLength = 128;

    /// <summary>Maximum optional accounting-code length.</summary>
    public const int AccountingCodeMaxLength = 64;

    private PaymentMethod()
    {
    }

    /// <summary>Stable identifier.</summary>
    public Guid PaymentMethodId { get; init; }

    /// <summary>Stable immutable system code.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Fallback display name used when a requested translation is absent.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Optional accounting ledger code; never required.</summary>
    public string? AccountingCode { get; private set; }

    /// <summary>Supported execution family.</summary>
    public PaymentMethodType MethodType { get; private set; }

    /// <summary>Whether the method may be selected for new operations.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Ascending display order.</summary>
    public int SortOrder { get; private set; }

    /// <summary>UTC creation instant.</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>UTC last-change instant.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Localized names owned by this method.</summary>
    private readonly List<PaymentMethodTranslation> _translations = [];

    /// <summary>Read-only localized names owned by this method.</summary>
    public IReadOnlyList<PaymentMethodTranslation> Translations => _translations.AsReadOnly();

    /// <summary>True for the built-in gateway/manual/wallet identities that must remain resolvable.</summary>
    public static bool IsSystemCode(string? code) =>
        code?.Trim().ToLowerInvariant() is "gateway" or "manual" or "wallet";

    /// <summary>Creates a new reference row. The code is immutable after creation.</summary>
    public static PaymentMethod Create(
        string code,
        string name,
        string? accountingCode,
        PaymentMethodType methodType,
        bool isActive,
        int sortOrder,
        IReadOnlyList<(Guid TranslationId, Guid LanguageId, string Name)> translations,
        DateTimeOffset now,
        Guid paymentMethodId)
    {
        now = NormalizeInstant(now);
        var method = new PaymentMethod
        {
            PaymentMethodId = paymentMethodId != Guid.Empty ? paymentMethodId : throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodNotFound)),
            Code = NormalizeCode(code),
            Name = NormalizeName(name),
            AccountingCode = NormalizeAccountingCode(accountingCode),
            MethodType = RequireType(methodType),
            IsActive = isActive,
            SortOrder = RequireSortOrder(sortOrder),
            CreatedAt = now,
            UpdatedAt = now,
        };
        method.ReplaceTranslations(translations, now);
        return method;
    }

    /// <summary>Updates mutable reference data. The code cannot be changed.</summary>
    public void Update(
        string name,
        string? accountingCode,
        PaymentMethodType methodType,
        bool isActive,
        int sortOrder,
        IReadOnlyList<(Guid TranslationId, Guid LanguageId, string Name)> translations,
        DateTimeOffset now)
    {
        if (methodType != MethodType)
            throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodTypeInvalid));
        var normalizedName = NormalizeName(name);
        var normalizedAccounting = NormalizeAccountingCode(accountingCode);
        var normalizedSort = RequireSortOrder(sortOrder);
        now = NextInstant(now);
        // All proposed data is validated before changing the aggregate.
        ReplaceTranslations(translations, now);
        Name = normalizedName;
        AccountingCode = normalizedAccounting;
        IsActive = isActive;
        SortOrder = normalizedSort;
        UpdatedAt = now;
    }

    /// <summary>Deactivates the method without destroying history.</summary>
    public void Deactivate(DateTimeOffset now)
    {
        IsActive = false;
        UpdatedAt = NextInstant(now);
    }

    private static DateTimeOffset NormalizeInstant(DateTimeOffset value) =>
        new(value.UtcTicks - value.UtcTicks % 10, TimeSpan.Zero);

    private DateTimeOffset NextInstant(DateTimeOffset value)
    {
        var normalized = NormalizeInstant(value);
        return normalized > UpdatedAt ? normalized : UpdatedAt.AddTicks(10);
    }

    private void ReplaceTranslations(IReadOnlyList<(Guid TranslationId, Guid LanguageId, string Name)> translations, DateTimeOffset now)
    {
        var seen = new HashSet<Guid>();
        var next = new List<PaymentMethodTranslation>(translations.Count);
        foreach (var (translationId, languageId, translationName) in translations)
        {
            if (!seen.Add(languageId))
            {
                throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodTranslationInvalid));
            }

            next.Add(PaymentMethodTranslation.Create(PaymentMethodId, languageId, translationName, now, translationId));
        }

        // Preserve existing per-language identities. Validate the entire proposed set first above.
        _translations.RemoveAll(row => !seen.Contains(row.LanguageId));
        foreach (var row in next)
        {
            var existing = _translations.Find(item => item.LanguageId == row.LanguageId);
            if (existing is null) _translations.Add(row);
            else existing.Rename(row.Name, now);
        }
    }

    private static string NormalizeCode(string code)
    {
        var normalized = code?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalized.Length == 0
            || normalized.Length > CodeMaxLength
            || !char.IsAsciiLetterLower(normalized[0])
            || normalized.Any(ch => !(char.IsAsciiLetterLower(ch) || char.IsAsciiDigit(ch) || ch is '-' or '_' or '.')))
        {
            throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodCodeInvalid));
        }

        return normalized;
    }

    private static string NormalizeName(string name)
    {
        var normalized = name?.Trim() ?? string.Empty;
        if (normalized.Length == 0 || normalized.Length > NameMaxLength)
        {
            throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodNameRequired));
        }

        return normalized;
    }

    private static string? NormalizeAccountingCode(string? accountingCode)
    {
        if (accountingCode is null)
        {
            return null;
        }

        var normalized = accountingCode.Trim();
        if (normalized.Length == 0)
        {
            return null;
        }

        if (normalized.Length > AccountingCodeMaxLength)
        {
            throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodNameRequired));
        }

        return normalized;
    }

    private static PaymentMethodType RequireType(PaymentMethodType methodType) =>
        Enum.IsDefined(methodType)
            ? methodType
            : throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodTypeInvalid));

    private static int RequireSortOrder(int sortOrder) =>
        sortOrder >= 0
            ? sortOrder
            : throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodTranslationInvalid));
}





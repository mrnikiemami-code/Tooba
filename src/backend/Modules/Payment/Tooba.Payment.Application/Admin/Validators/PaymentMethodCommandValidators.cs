using FluentValidation;
using Tooba.Payment.Application.Admin.Commands;
using Tooba.Payment.Application.Validators;
using Tooba.Payment.Domain.ValueObjects;

namespace Tooba.Payment.Application.Admin.Validators;

/// <summary>Transport-shape validation for creating a payment method.</summary>
public sealed class CreatePaymentMethodCommandValidator : AbstractValidator<CreatePaymentMethodCommand>
{
    public CreatePaymentMethodCommandValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithErrorCode(PaymentValidationCodes.MethodCodeShape)
            .MaximumLength(Domain.Aggregates.PaymentMethod.CodeMaxLength).WithErrorCode(PaymentValidationCodes.MethodCodeShape)
            .Matches("^[a-z][a-z0-9_.-]*$").WithErrorCode(PaymentValidationCodes.MethodCodeShape);
        PaymentMethodRules.Apply(this, x => x.Name, x => x.AccountingCode, x => x.MethodType, x => x.SortOrder, x => x.Translations);
    }
}

/// <summary>Transport-shape validation for updating a payment method.</summary>
public sealed class UpdatePaymentMethodCommandValidator : AbstractValidator<UpdatePaymentMethodCommand>
{
    public UpdatePaymentMethodCommandValidator()
    {
        PaymentFluentRules.RequireId(this, x => x.PaymentMethodId, PaymentValidationCodes.MethodIdRequired);
        PaymentMethodRules.Apply(this, x => x.Name, x => x.AccountingCode, x => x.MethodType, x => x.SortOrder, x => x.Translations);
    }
}

/// <summary>Transport-shape validation for deleting a payment method.</summary>
public sealed class DeletePaymentMethodCommandValidator : AbstractValidator<DeletePaymentMethodCommand>
{
    public DeletePaymentMethodCommandValidator()
    {
        PaymentFluentRules.RequireId(this, x => x.PaymentMethodId, PaymentValidationCodes.MethodIdRequired);
    }
}

internal static class PaymentMethodRules
{
    internal static void Apply<T>(
        AbstractValidator<T> validator,
        System.Linq.Expressions.Expression<Func<T, string>> name,
        System.Linq.Expressions.Expression<Func<T, string?>> accountingCode,
        System.Linq.Expressions.Expression<Func<T, string>> methodType,
        System.Linq.Expressions.Expression<Func<T, int>> sortOrder,
        System.Linq.Expressions.Expression<Func<T, IReadOnlyList<Admin.Models.PaymentMethodTranslationInput>>> translations)
    {
        validator.RuleFor(name)
            .Must(value => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= Domain.Aggregates.PaymentMethod.NameMaxLength)
            .WithErrorCode(PaymentValidationCodes.MethodNameShape);
        validator.RuleFor(accountingCode)
            .Must(value => value is null || value.Trim().Length <= Domain.Aggregates.PaymentMethod.AccountingCodeMaxLength)
            .WithErrorCode(PaymentValidationCodes.MethodAccountingCodeShape);
        validator.RuleFor(methodType)
            .Must(value => Enum.TryParse<PaymentMethodType>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
            .WithErrorCode(PaymentValidationCodes.MethodTypeShape);
        validator.RuleFor(sortOrder)
            .GreaterThanOrEqualTo(0).WithErrorCode(PaymentValidationCodes.MethodSortOrderMin);
        validator.RuleFor(translations)
            .NotNull()
            .Must(list => list.All(x => x.LanguageId != Guid.Empty && !string.IsNullOrWhiteSpace(x.Name) && x.Name.Trim().Length <= Domain.Aggregates.PaymentMethodTranslation.NameMaxLength))
            .Must(list => list.Select(x => x.LanguageId).Distinct().Count() == list.Count)
            .WithErrorCode(PaymentValidationCodes.MethodTranslationsShape);
    }
}

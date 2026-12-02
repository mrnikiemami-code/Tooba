using Tooba.BuildingBlocks;
using Tooba.Payment.Contracts.Errors;
using Tooba.Payment.Domain.Aggregates;
using Tooba.Payment.Domain.ValueObjects;
using Xunit;

namespace Tooba.Payment.Tests.Behavior;

public sealed class PaymentMethodReferenceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-02T10:00:00Z");
    private static readonly Guid MethodId = Guid.Parse("01900000-0000-7000-8000-000000000101");
    private static readonly Guid TranslationId = Guid.Parse("01900000-0000-7000-8000-000000000102");
    private static readonly Guid LanguageId = Guid.Parse("01900000-0000-7000-8000-000000000103");

    [Fact]
    public void Create_normalizes_code_name_and_optional_accounting_code()
    {
        var method = PaymentMethod.Create(
            "  Gateway.Main  ",
            "  درگاه اصلی  ",
            "  1201  ",
            PaymentMethodType.Gateway,
            true,
            10,
            [(TranslationId, LanguageId, "  درگاه اصلی  ")],
            Now,
            MethodId);

        Assert.Equal(MethodId, method.PaymentMethodId);
        Assert.Equal("gateway.main", method.Code);
        Assert.Equal("درگاه اصلی", method.Name);
        Assert.Equal("1201", method.AccountingCode);
        Assert.True(method.IsActive);
        Assert.Equal(10, method.SortOrder);
        Assert.Single(method.Translations);
        Assert.Equal("درگاه اصلی", method.Translations[0].Name);
    }

    [Fact]
    public void Accounting_code_is_optional_and_blank_becomes_null()
    {
        var method = PaymentMethod.Create(
            "manual", "کارت به کارت", "   ", PaymentMethodType.Manual, true, 20,
            [], Now, MethodId);
        Assert.Null(method.AccountingCode);
    }

    [Fact]
    public void Update_cannot_change_stable_code_and_replaces_mutable_data()
    {
        var method = PaymentMethod.Create(
            "gateway", "درگاه", null, PaymentMethodType.Gateway, true, 10,
            [(TranslationId, LanguageId, "درگاه")], Now, MethodId);
        var translationId = Guid.Parse("01900000-0000-7000-8000-000000000104");
        method.Update(
            "درگاه جدید",
            "99",
            PaymentMethodType.Gateway,
            false,
            30,
            [(translationId, LanguageId, "درگاه جدید")],
            Now.AddMinutes(1));
        Assert.Equal("gateway", method.Code);
        Assert.Equal("درگاه جدید", method.Name);
        Assert.Equal("99", method.AccountingCode);
        Assert.False(method.IsActive);
        Assert.Equal(30, method.SortOrder);
        Assert.Equal(TranslationId, method.Translations[0].TranslationId);
        Assert.Equal(Now, method.Translations[0].CreatedAt);
        Assert.Equal("درگاه جدید", method.Translations[0].Name);
    }

    [Fact]
    public void Method_execution_type_cannot_be_changed_after_creation()
    {
        var method = PaymentMethod.Create("gateway", "درگاه", null, PaymentMethodType.Gateway, true, 10, [], Now, MethodId);
        Assert.Equal(PaymentErrorCodes.MethodTypeInvalid, Assert.Throws<SemanticException>(() =>
            method.Update("درگاه", null, PaymentMethodType.Manual, true, 10, [], Now.AddMinutes(1))).Error.Code);
        Assert.Equal(PaymentMethodType.Gateway, method.MethodType);
    }

    [Fact]
    public void Duplicate_language_translation_is_rejected()
    {
        var exception = Assert.Throws<SemanticException>(() => PaymentMethod.Create(
            "gateway", "درگاه", null, PaymentMethodType.Gateway, true, 10,
            [(TranslationId, LanguageId, "یک"), (Guid.Parse("01900000-0000-7000-8000-000000000105"), LanguageId, "دو")],
            Now, MethodId));
        Assert.Equal(PaymentErrorCodes.MethodTranslationInvalid, exception.Error.Code);
    }

    [Fact]
    public void Invalid_code_type_and_sort_order_fail_closed()
    {
        Assert.Equal(PaymentErrorCodes.MethodCodeInvalid, Assert.Throws<SemanticException>(() => PaymentMethod.Create(
            "9 bad code", "نام", null, PaymentMethodType.Gateway, true, 10, [], Now, MethodId)).Error.Code);
        Assert.Equal(PaymentErrorCodes.MethodTypeInvalid, Assert.Throws<SemanticException>(() => PaymentMethod.Create(
            "gateway", "نام", null, (PaymentMethodType)99, true, 10, [], Now, MethodId)).Error.Code);
        Assert.Equal(PaymentErrorCodes.MethodTranslationInvalid, Assert.Throws<SemanticException>(() => PaymentMethod.Create(
            "gateway", "نام", null, PaymentMethodType.Gateway, true, -1, [], Now, MethodId)).Error.Code);
    }
}

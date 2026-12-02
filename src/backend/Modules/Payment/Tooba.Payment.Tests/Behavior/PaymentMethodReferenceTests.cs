using Tooba.BuildingBlocks;
using Tooba.Localization.Contracts.Ports;
using Tooba.Payment.Application.Admin.Queries;
using Tooba.Payment.Application.Admin.Commands;
using Tooba.Payment.Application.Ports;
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
    public void Rejected_update_keeps_the_entire_aggregate_unchanged()
    {
        var method = PaymentMethod.Create("custom", "Original", null, PaymentMethodType.Manual, true, 10,
            [(TranslationId, LanguageId, "Original")], Now, MethodId);
        Assert.Throws<SemanticException>(() => method.Update("Changed", "12", PaymentMethodType.Manual, false, 20,
            [(TranslationId, LanguageId, "One"), (Guid.NewGuid(), LanguageId, "Two")], Now.AddMinutes(1)));
        Assert.Equal("Original", method.Name);
        Assert.Null(method.AccountingCode);
        Assert.True(method.IsActive);
        Assert.Equal(10, method.SortOrder);
        Assert.Equal(Now, method.UpdatedAt);
        Assert.Equal("Original", Assert.Single(method.Translations).Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_handler_only_removes_dependency_free_custom_reference(bool hasDependency)
    {
        var method = PaymentMethod.Create("custom", "Custom", null, PaymentMethodType.Manual, true, 10, [], Now, MethodId);
        var store = new DeleteStore(method, hasDependency);
        var result = await new DeletePaymentMethodHandler(store).Handle(new DeletePaymentMethodCommand(MethodId, method.UpdatedAt), CancellationToken.None);
        Assert.Equal(!hasDependency, result.IsSuccess);
        Assert.Equal(!hasDependency, store.Removed);
        Assert.Equal(!hasDependency, store.Saved);
        if (hasDependency) Assert.Equal(PaymentErrorCodes.MethodHasDependencies, result.Errors[0].Code);
    }

    [Theory]
    [InlineData("gateway", false, false)]
    [InlineData("manual", false, false)]
    [InlineData("wallet", false, false)]
    [InlineData("custom", true, false)]
    [InlineData("custom", false, true)]
    public async Task Update_and_read_report_the_same_delete_capability(string code, bool dependent, bool expected)
    {
        var method = PaymentMethod.Create(code, "Original", null, PaymentMethodType.Manual, true, 10, [], Now, MethodId);
        var store = new DeleteStore(method, dependent);
        var result = await new UpdatePaymentMethodHandler(store, new FixedClock(Now.AddMinutes(1)), new FixedIdGenerator(), new EmptyLanguages())
            .Handle(new UpdatePaymentMethodCommand(MethodId, "Updated", null, "Manual", true, 10, [], method.UpdatedAt), CancellationToken.None);
        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value!.CanDelete);
        Assert.True(store.Saved);
        var reread = await new GetPaymentMethodHandler(store).Handle(new GetPaymentMethodQuery(MethodId), CancellationToken.None);
        Assert.True(reread.IsSuccess);
        Assert.Equal(expected, reread.Value!.CanDelete);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Create_reports_existing_historical_dependencies_for_the_same_code(bool dependent)
    {
        var method = PaymentMethod.Create("custom", "Original", null, PaymentMethodType.Manual, true, 10, [], Now, MethodId);
        var store = new DeleteStore(method, dependent);
        var result = await new CreatePaymentMethodHandler(store, new FixedClock(Now), new FixedIdGenerator(MethodId), new EmptyLanguages())
            .Handle(new CreatePaymentMethodCommand("custom", "New", null, "Manual", true, 10, []), CancellationToken.None);
        Assert.True(result.IsSuccess);
        Assert.Equal(!dependent, result.Value!.CanDelete);
        Assert.True(store.Saved);
    }

    private sealed class EmptyLanguages : ILanguageLookup
    {
        public Task<IReadOnlyList<LanguageLookupSnapshot>> ListAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<LanguageLookupSnapshot>>([]);
    }

    private sealed class DeleteStore(PaymentMethod method, bool dependent) : IPaymentMethodStore
    {
        public bool Removed { get; private set; }
        public bool Saved { get; private set; }
        public Task<PaymentMethod?> FindByIdAsync(Guid id, CancellationToken ct) => Task.FromResult<PaymentMethod?>(method);
        public Task<bool> HasDependenciesAsync(string code, CancellationToken ct) => Task.FromResult(dependent);
        public void Remove(PaymentMethod row) { Assert.Same(method, row); Removed = true; }
        public Task SaveAsync(CancellationToken ct) { Saved = true; return Task.CompletedTask; }
        public Task<IReadOnlyList<PaymentMethod>> ListAsync(bool activeOnly, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> CodeExistsAsync(string code, Guid? id, CancellationToken ct) => Task.FromResult(false);
        public void Add(PaymentMethod row) { Assert.Equal(method.Code, row.Code); }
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

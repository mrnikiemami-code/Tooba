using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Party.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Adapters;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionScalarReferenceAdmissionTests
{
    [Fact]
    public async Task Seller_scope_uses_actual_owner_and_trusted_edition()
    {
        var seller = Guid.NewGuid();
        var lookup = new Sellers(seller);
        var context = new Context(ToobaEdition.Marketplace);
        var gate = new PromotionScalarReferenceAdmission(context, lookup, new Currencies());
        var first = new PromotionScalarOperands("first_purchase", "exists", SellerId: seller);
        await Assert.ThrowsAsync<ContractOperationException>(() => gate.RequireEligibleAsync(first, Guid.NewGuid(), default));
        Assert.Equal(0, lookup.Calls);
        await gate.RequireEligibleAsync(first, seller, default);
        Assert.Equal(1, lookup.Calls);
        await Assert.ThrowsAsync<ContractOperationException>(() =>
            gate.RequireEligibleAsync(first with { SellerId = Guid.NewGuid() }, null, default));
        Assert.Equal(2, lookup.Calls);
        context.Current = MakeContext(ToobaEdition.SingleStore);
        await Assert.ThrowsAsync<ContractOperationException>(() => gate.RequireEligibleAsync(first, null, default));
        Assert.Equal(2, lookup.Calls);
        context.Current = null;
        await Assert.ThrowsAsync<ContractOperationException>(() =>
            gate.RequireEligibleAsync(first with { SellerId = null }, null, default));
    }

    [Fact]
    public async Task Money_uses_owner_precision_not_a_local_currency_table()
    {
        var currencies = new Currencies();
        var gate = new PromotionScalarReferenceAdmission(new Context(ToobaEdition.Marketplace),
            new Sellers(Guid.NewGuid()), currencies);
        await gate.RequireEligibleAsync(new("cart_amount", "eq", Value: 100m, Currency: "IRR"), null, default);
        await gate.RequireEligibleAsync(new("cart_amount", "between", Value: 1.25m, UpperValue: 2.50m, Currency: "USD"), null, default);
        await Assert.ThrowsAsync<ContractOperationException>(() =>
            gate.RequireEligibleAsync(new("cart_amount", "eq", Value: 1.1m, Currency: "IRR"), null, default));
        await Assert.ThrowsAsync<ContractOperationException>(() =>
            gate.RequireEligibleAsync(new("cart_amount", "eq", Value: 1m, Currency: "ZZZ"), null, default));
        Assert.Equal(4, currencies.Calls);
    }

    private static CommerceContext MakeContext(ToobaEdition edition) =>
        new(new(edition, "test"), null, new("test"), "test");

    private sealed class Context(ToobaEdition edition) : ICurrentCommerceContext
    {
        public CommerceContext? Current { get; set; } = MakeContext(edition);
    }

    private sealed class Sellers(Guid known) : ISellerReferenceLookup
    {
        public int Calls { get; private set; }
        public Task<Result<IReadOnlyList<Guid>>> ResolveAsync(Guid[] ids, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(Result.Success<IReadOnlyList<Guid>>(ids.Where(x => x == known).ToArray()));
        }
    }

    private sealed class Currencies : ICurrencyReferenceReader
    {
        public int Calls { get; private set; }
        public Task<IReadOnlyList<SystemCurrencyView>> ListActiveAsync(CancellationToken token)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<SystemCurrencyView>>(
                [new("IRR", "Rial", "Rial", 0, 1), new("USD", "Dollar", "Dollar", 2, 2)]);
        }

        public Task<bool> IsActiveAsync(string code, CancellationToken token) =>
            throw new NotSupportedException("The precision-bearing owner read is required.");
    }
}

using Microsoft.EntityFrameworkCore;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Infrastructure.Checkout.Persistence;
using Tooba.Order.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class AcceptedPromotionIntentStoreTests
{
    [Fact]
    public async Task Accepted_intent_is_persisted_and_recovered_by_exact_operation_and_checkout()
    {
        var options = new DbContextOptionsBuilder<OrderDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var intent = AcceptedPromotionIntent.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), 4, 1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "commerce-scope",
            "accepted-plan-v1", 9, """{"selectedGift":"accepted"}""", DateTimeOffset.UtcNow);

        await using (var db = new OrderDbContext(options))
        {
            var store = new AcceptedPromotionIntentStore(db);
            await store.AddAndSaveAsync(intent, CancellationToken.None);
        }

        await using (var db = new OrderDbContext(options))
        {
            var store = new AcceptedPromotionIntentStore(db);
            var byOperation = await store.FindByOperationIdAsync(intent.OperationId, CancellationToken.None);
            var byCheckout = await store.FindByCheckoutIdAsync(intent.CheckoutId, CancellationToken.None);

            Assert.NotNull(byOperation);
            Assert.NotNull(byCheckout);
            Assert.Equal(intent.IntentId, byOperation!.IntentId);
            Assert.Equal(intent.OperationId, byCheckout!.OperationId);
            Assert.Equal("Accepted", byOperation.Status);
        }
    }
}

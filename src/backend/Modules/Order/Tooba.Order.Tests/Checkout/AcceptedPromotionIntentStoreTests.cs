using Microsoft.EntityFrameworkCore;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Infrastructure.Checkout.Persistence;
using Tooba.Order.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class AcceptedPromotionIntentStoreTests
{
    [Fact]
    public void Persistence_port_exposes_only_the_scoped_primary_protocol()
    {
        Assert.Equal(new[] { "ReadOwnedAsync", "TryInsertAcceptedAsync", "TryTransitionAsync" },
            typeof(IAcceptedPromotionIntentStore).GetMethods().Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.DoesNotContain(typeof(AcceptedPromotionIntentStore).GetMethods(),
            m => m.Name is "FindByOperationIdAsync" or "FindByCheckoutIdAsync" or "AddAndSaveAsync" or "SaveChangesAsync");
    }

    [Fact]
    public async Task Accepted_intent_EF_mapping_round_trips_operation_and_checkout_identity()
    {
        var options = new DbContextOptionsBuilder<OrderDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var intent = AcceptedPromotionIntent.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), 4, 1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "commerce-scope",
            "accepted-plan-v1", 9, """{"selectedGift":"accepted"}""", DateTimeOffset.UtcNow);

        await using (var db = new OrderDbContext(options))
        {
            // Direct fixture setup tests EF mapping only; production writes go through scoped CAS.
            db.AcceptedPromotionIntents.Add(intent);
            await db.SaveChangesAsync();
        }

        await using (var db = new OrderDbContext(options))
        {
            var byOperation = await db.AcceptedPromotionIntents.AsNoTracking()
                .SingleOrDefaultAsync(x => x.OperationId == intent.OperationId);
            var byCheckout = await db.AcceptedPromotionIntents.AsNoTracking()
                .SingleOrDefaultAsync(x => x.CheckoutId == intent.CheckoutId);

            Assert.NotNull(byOperation);
            Assert.NotNull(byCheckout);
            Assert.Equal(intent.IntentId, byOperation!.IntentId);
            Assert.Equal(intent.OperationId, byCheckout!.OperationId);
            Assert.Equal("Accepted", byOperation.Status);

            // Even a known operation cannot be read or written using an unscoped store
            // or the non-primary InMemory provider.
            var store = new AcceptedPromotionIntentStore(db);
            Assert.Null(await store.ReadOwnedAsync(new(intent.OperationId, intent.IntentId, intent.ClaimId,
                intent.CheckoutId, intent.CartId), intent.ActorUserId, default));
            Assert.False(await store.TryInsertAcceptedAsync(intent, default));
        }
    }
}

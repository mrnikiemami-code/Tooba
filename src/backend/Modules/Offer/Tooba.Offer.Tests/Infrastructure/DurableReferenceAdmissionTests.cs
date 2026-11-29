using Microsoft.EntityFrameworkCore;
using Tooba.Persistence;
using Xunit;

namespace Tooba.Offer.Tests.Infrastructure;

/// <summary>Focused persistence boundary tests. The connected PostgreSQL/HTTP proof is separate.</summary>
public sealed class DurableReferenceAdmissionTests
{
    private sealed class Row
    {
        public Guid Id { get; set; }
        public Guid? OfferId { get; set; }
        public string Label { get; set; } = "";
    }

    private sealed class OwnerContext(DbContextOptions<OwnerContext> options) : DbContext(options)
    {
        public DbSet<Row> Rows => Set<Row>();
        protected override void OnModelCreating(ModelBuilder builder) => builder.Entity<Row>().HasKey(x => x.Id);
    }

    private static OwnerContext Create(Func<Guid, CancellationToken, Task<bool>> admit)
    {
        var interceptor = new DurableReferenceAdmissionInterceptor(admit,
            () => new InvalidOperationException("admission refused"),
            new ReferenceAdmissionField(typeof(Row), nameof(Row.OfferId)));
        return new OwnerContext(new DbContextOptionsBuilder<OwnerContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(interceptor).Options);
    }

    [Fact]
    public async Task New_reference_requires_admission_and_refusal_prevents_owner_write()
    {
        var id = Guid.NewGuid();
        var calls = new List<Guid>();
        await using var db = Create((value, _) => { calls.Add(value); return Task.FromResult(false); });
        db.Rows.Add(new Row { Id = Guid.NewGuid(), OfferId = id });
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Equal(new[] { id }, calls);
        Assert.Equal(0, await db.Rows.AsNoTracking().CountAsync());
    }

    [Fact]
    public async Task Same_reference_is_admitted_once_per_save_and_unchanged_reference_is_not_readmitted()
    {
        var id = Guid.NewGuid();
        var calls = new List<Guid>();
        await using var db = Create((value, _) => { calls.Add(value); return Task.FromResult(true); });
        var first = new Row { Id = Guid.NewGuid(), OfferId = id };
        db.Rows.AddRange(first, new Row { Id = Guid.NewGuid(), OfferId = id }, new Row { Id = Guid.NewGuid() });
        await db.SaveChangesAsync();
        first.Label = "changed without new dependency";
        await db.SaveChangesAsync();
        Assert.Equal(new[] { id }, calls);
        first.OfferId = Guid.NewGuid();
        await db.SaveChangesAsync();
        Assert.Equal(new[] { id, first.OfferId.Value }, calls);
    }

    [Fact]
    public void Sync_save_cannot_bypass_async_admission()
    {
        using var db = Create((_, _) => Task.FromResult(true));
        db.Rows.Add(new Row { Id = Guid.NewGuid(), OfferId = Guid.NewGuid() });
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Equal(0, db.Rows.AsNoTracking().Count());
    }
}

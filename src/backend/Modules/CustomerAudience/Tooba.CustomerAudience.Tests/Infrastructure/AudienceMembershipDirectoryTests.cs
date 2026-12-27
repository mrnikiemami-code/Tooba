using Tooba.CustomerAudience.Contracts.Ports;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Directories;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

/// <summary>
/// Promotion's runtime eligibility contract is a single-buyer membership proof inside one exact scope.
/// Retired and foreign masters are never proven a match; a level reference resolves to the current level
/// because ending the previous assignment period makes it inactive.
/// </summary>
public sealed class AudienceMembershipDirectoryTests
{
    private static readonly Guid Seller = Guid.NewGuid();
    private static readonly Guid Customer = Guid.NewGuid();
    private static readonly Guid Language = Guid.Parse("01a030d1-40cb-7000-0000-000000000001");

    [Fact]
    public async Task Single_buyer_current_membership_is_proven_only_inside_the_exact_scope()
    {
        var options = Options();
        var master = Guid.NewGuid();
        var missing = Guid.NewGuid();
        await using (var seed = new CustomerAudienceDbContext(options))
        {
            var scope = new AudienceScope(null, "IR", Seller);
            seed.Add(Master(master, scope, AudienceReferenceKind.CustomerGroup));
            seed.Add(Period(master, scope));
            await seed.SaveChangesAsync();
        }

        await using var db = new CustomerAudienceDbContext(options);
        var directory = new AudienceMembershipDirectory(db, Marketplace());
        var requested = new AudienceProbe(new(null, "IR", Seller), AudienceReferenceKind.CustomerGroup, master);
        var foreign = requested with { Scope = new(null, "IR", Guid.NewGuid()) };
        var absent = requested with { ReferenceId = missing };
        var batch = await directory.ProbeBatchAsync([requested, foreign, requested, absent], Customer, default);
        Assert.Equal(3, batch.Count);
        Assert.True(batch[requested]);
        Assert.Null(batch[foreign]);
        Assert.Null(batch[absent]);
        var nonmember = await directory.ProbeBatchAsync([requested], Guid.NewGuid(), default);
        Assert.False(nonmember[requested]);
        Assert.True(await directory.IsMemberAsync(new(null, "IR", Seller), AudienceReferenceKind.CustomerGroup, master, Customer, default));
        Assert.False(await directory.IsMemberAsync(new(null, "IR", Seller), AudienceReferenceKind.CustomerGroup, missing, Customer, default));
        Assert.Null(await directory.ProbeAsync(new(null, "IR", Seller), AudienceReferenceKind.CustomerGroup, missing, Customer, default));
        Assert.Equal(false, await directory.ProbeAsync(new(null, "IR", Seller), AudienceReferenceKind.CustomerGroup, master, Guid.NewGuid(), default));
        Assert.Equal(true, await directory.ProbeAsync(new(null, "IR", Seller), AudienceReferenceKind.CustomerGroup, master, Customer, default));
        Assert.False(await directory.IsMemberAsync(new(null, "IR", Seller), AudienceReferenceKind.MembershipLevel, master, Customer, default));
        await Assert.ThrowsAsync<ContractOperationException>(() => directory.IsMemberAsync(new(null, "US", Seller),
            AudienceReferenceKind.CustomerGroup, master, Customer, default));
        Assert.False(await directory.IsMemberAsync(new(null, "IR", Guid.NewGuid()), AudienceReferenceKind.CustomerGroup, master, Customer, default));
    }

    [Fact]
    public async Task Retired_master_and_other_buyer_are_not_members()
    {
        var options = Options();
        var master = Guid.NewGuid();
        await using (var seed = new CustomerAudienceDbContext(options))
        {
            var scope = new AudienceScope(null, "IR", Seller);
            var retired = Master(master, scope, AudienceReferenceKind.MembershipLevel);
            retired.Retire(1, DateTimeOffset.UtcNow);
            seed.Add(retired);
            seed.Add(Period(master, scope));
            await seed.SaveChangesAsync();
        }

        await using var db = new CustomerAudienceDbContext(options);
        var directory = new AudienceMembershipDirectory(db, Marketplace());
        Assert.False(await directory.IsMemberAsync(new(null, "IR", Seller), AudienceReferenceKind.MembershipLevel, master, Customer, default));
        Assert.False(await directory.IsMemberAsync(new(null, "IR", Seller), AudienceReferenceKind.MembershipLevel, master, Guid.NewGuid(), default));
    }

    [Fact]
    public async Task Ended_assignment_is_not_current_membership()
    {
        var options = Options();
        var master = Guid.NewGuid();
        await using (var seed = new CustomerAudienceDbContext(options))
        {
            var scope = new AudienceScope(null, "IR", Seller);
            seed.Add(Master(master, scope, AudienceReferenceKind.MembershipLevel));
            var period = Period(master, scope);
            period.End(Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(1));
            seed.Add(period);
            await seed.SaveChangesAsync();
        }

        await using var db = new CustomerAudienceDbContext(options);
        var directory = new AudienceMembershipDirectory(db, Marketplace());
        Assert.False(await directory.IsMemberAsync(new(null, "IR", Seller), AudienceReferenceKind.MembershipLevel, master, Customer, default));
    }

    [Fact]
    public async Task Single_store_scope_requires_active_tenant_and_rejects_seller_scope()
    {
        var options = Options();
        var master = Guid.NewGuid();
        await using (var seed = new CustomerAudienceDbContext(options))
        {
            var scope = new AudienceScope("tenant-alpha", "IR", null);
            seed.Add(Master(master, scope, AudienceReferenceKind.CustomerGroup));
            seed.Add(Period(master, scope));
            await seed.SaveChangesAsync();
        }

        await using var db = new CustomerAudienceDbContext(options);
        var guard = new AudienceScopeGuard(
            new Commerce(new CommerceContext(new(ToobaEdition.SingleStore, "fixture"),
                new TenantContext(new("tenant-alpha"), TenantStatus.Active, new ConnectionReference("fixture"), null, null, null, "fixture", null),
                new ConnectionReference("fixture"), "fixture")),
            new Store(new("IR", "IRR", "web")));
        var directory = new AudienceMembershipDirectory(db, guard);
        Assert.True(await directory.IsMemberAsync(new("tenant-alpha", "IR", null), AudienceReferenceKind.CustomerGroup, master, Customer, default));
        await Assert.ThrowsAsync<ContractOperationException>(() => directory.IsMemberAsync(new("tenant-alpha", "IR", Seller),
            AudienceReferenceKind.CustomerGroup, master, Customer, default));
        await Assert.ThrowsAsync<ContractOperationException>(() => directory.IsMemberAsync(new("other-tenant", "IR", null),
            AudienceReferenceKind.CustomerGroup, master, Customer, default));
    }

    private static DbContextOptions<CustomerAudienceDbContext> Options() =>
        new DbContextOptionsBuilder<CustomerAudienceDbContext>()
            .UseInMemoryDatabase("membership-" + Guid.NewGuid().ToString("N")).Options;

    private static AudienceScopeGuard Marketplace() =>
        new(new Commerce(new CommerceContext(new(ToobaEdition.Marketplace, "fixture"), null, new ConnectionReference("fixture"), "fixture")),
            new Store(new("IR", "IRR", "web")));

    private static AudienceMaster Master(Guid id, AudienceScope scope, AudienceReferenceKind kind) =>
        AudienceMaster.Create(id, scope, kind, "CODE-" + id.ToString("N")[..8],
            [new AudienceLabelValue(Language, "Label")], DateTimeOffset.UtcNow);

    private static AudienceAssignmentPeriod Period(Guid referenceId, AudienceScope scope) =>
        AudienceAssignmentPeriod.Start(Guid.NewGuid(), AudienceCustomerState.Create(scope, Customer),
            Master(referenceId, scope, AudienceReferenceKind.CustomerGroup), Guid.NewGuid(), DateTimeOffset.UtcNow);

    private sealed class Commerce(CommerceContext? current) : ICurrentCommerceContext
    {
        public CommerceContext? Current { get; } = current;
    }

    private sealed class Store(StoreCommerceContext current) : ICurrentStoreCommerceContext
    {
        public StoreCommerceContext? Current { get; } = current;
    }
}

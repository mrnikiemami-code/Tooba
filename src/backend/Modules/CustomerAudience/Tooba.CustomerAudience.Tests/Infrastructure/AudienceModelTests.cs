using Microsoft.EntityFrameworkCore;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

public sealed class AudienceModelTests
{
    [Fact]
    public void Model_has_private_schema_exact_scope_unique_key_and_revision_token()
    {
        using var db = new CustomerAudienceDbContext(new DbContextOptionsBuilder<CustomerAudienceDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused").Options);
        var entity = db.Model.FindEntityType(typeof(AudienceMaster))!;
        Assert.Equal(CustomerAudienceDbContext.Schema, entity.GetSchema());
        Assert.True(entity.FindProperty(nameof(AudienceMaster.Revision))!.IsConcurrencyToken);
        Assert.Contains(entity.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name)
            .SequenceEqual(new[] { "TenantKey", "Market", "SellerKey", "Kind", "Code" }));
        var label = db.Model.FindEntityType(typeof(AudienceMasterLabel))!;
        Assert.Single(label.GetForeignKeys());
        Assert.Equal(entity, label.GetForeignKeys().Single().PrincipalEntityType);
        var period = db.Model.FindEntityType(typeof(AudienceAssignmentPeriod))!;
        var currentLevel = period.GetIndexes().Single(i => i.GetDatabaseName() == "ux_audience_current_level");
        var currentGroup = period.GetIndexes().Single(i => i.GetDatabaseName() == "ux_audience_current_group");
        Assert.True(currentLevel.IsUnique);
        Assert.True(currentGroup.IsUnique);
        Assert.Contains("kind = 1", currentLevel.GetFilter()!);
        Assert.Contains("kind = 2", currentGroup.GetFilter()!);
        Assert.Contains(period.GetForeignKeys(), f => f.PrincipalEntityType == entity && f.Properties.Count == 5);
        var state = db.Model.FindEntityType(typeof(AudienceCustomerState))!;
        Assert.True(state.FindProperty(nameof(AudienceCustomerState.Revision))!.IsConcurrencyToken);
    }
}

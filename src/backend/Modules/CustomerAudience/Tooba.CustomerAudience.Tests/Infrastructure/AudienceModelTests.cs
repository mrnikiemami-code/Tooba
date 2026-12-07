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
    }
}

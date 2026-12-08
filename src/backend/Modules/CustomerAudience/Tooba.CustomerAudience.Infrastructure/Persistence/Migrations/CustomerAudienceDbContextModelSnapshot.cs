using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Tooba.CustomerAudience.Infrastructure.Persistence.Migrations;

/// <summary>Initial snapshot, checked against the actual current EF design model before any deployment.</summary>
[DbContext(typeof(CustomerAudienceDbContext))]
public sealed class CustomerAudienceDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => InitialCustomerAudienceModel.Build(modelBuilder);
}

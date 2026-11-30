using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Catalog.Application;
using Tooba.Catalog.Contracts.Errors;
using Tooba.Catalog.Domain;
using Tooba.Catalog.Infrastructure;
using Tooba.Catalog.Infrastructure.Directories;
using Tooba.Catalog.Infrastructure.Persistence;
using Tooba.Persistence;
using Xunit;

namespace Tooba.Host.Tests;

/// <summary>
/// Opt-in TB-297 residual regression against the existing owner-approved DEV database.
/// No Testcontainers, schema creation, migration, shared fixture mutation or committed writes.
/// </summary>
[Collection("PostgresSerial")]
public sealed class CatalogWorkspaceInactiveAxisDevTests
{
    [SkippableFact]
    public async Task Inactive_bound_axis_is_rejected_and_same_active_axis_is_accepted()
    {
        Skip.If(Environment.GetEnvironmentVariable("TOOBA_TB297_INACTIVE_DEV_VERIFIED") != "1",
            "Explicit verified DEV preflight required; not a PASS.");
        var cs = Environment.GetEnvironmentVariable("TOOBA_TB297_INACTIVE_DEV_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(cs), "Verified DEV connection required.");
        var target = new NpgsqlConnectionStringBuilder(cs!);
        Assert.True(target.Host is "127.0.0.1" or "localhost" or "::1", "Local PostgreSQL only.");
        Assert.Equal("tooba_alpha", target.Database);

        var commerce = new FixedCommerceContext();
        commerce.Assign(OutboxTestContextFactory.SingleStore("store-alpha", "tenant-alpha", "dev-singlestore"));
        var modules = new IOutboxModuleRegistration[] { new CatalogOutboxRegistration() };
        var serializer = new JsonIntegrationEventSerializer(modules);
        var interceptor = new OutboxSaveChangesInterceptor(commerce, modules, serializer);
        var options = new DbContextOptionsBuilder<CatalogDbContext>();
        ToobaNpgsql.ConfigureModuleContext(options, target.ConnectionString, CatalogDbContext.Schema, typeof(CatalogDbContext));
        options.AddInterceptors(interceptor);
        await using var db = new CatalogDbContext(options.Options);
        await db.Database.OpenConnectionAsync();
        await using (var command = db.Database.GetDbConnection().CreateCommand())
        {
            command.CommandText = "SELECT current_database(), system_identifier::text FROM pg_control_system()";
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("tooba_alpha", reader.GetString(0));
            Assert.Equal("7644592530349551654", reader.GetString(1));
        }

        var ct = CancellationToken.None;
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var prefix = "tb297-inactive-" + suffix;
        Dictionary<string, string> Names(string label) => new() { ["fa-IR"] = prefix + "-" + label };
        Guid rootId = default, midId = default, categoryId = default, definitionId = default,
            optionId = default, productId = default;
        // All module-owned fixture writes and the positive control are rolled back, even on assertion failure.
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            try
            {
                var guard = new OpenCatalogUseCaseGuard();
                var catalog = new CatalogDirectory(db, guard);
                var variants = new ProductVariantDirectory(db, guard);
                rootId = (await catalog.CreateCategoryAsync(null, Names("root"), ct)).CategoryId;
                midId = (await catalog.CreateCategoryAsync(rootId, Names("mid"), ct)).CategoryId;
                categoryId = (await catalog.CreateCategoryAsync(midId, Names("leaf"), ct)).CategoryId;
                definitionId = await catalog.CreateAttributeDefinitionAsync(
                    prefix, CatalogAttributeValueKind.Enumeration, true, Names("axis"), ct);
                optionId = await catalog.AddAttributeOptionAsync(definitionId, "value", Names("option"), ct);
                await catalog.BindCategoryAttributeAsync(categoryId, definitionId, 10,
                    new CategoryAttributeAssignmentFlags(false, true, true, false), ct);
                productId = (await catalog.CreateProductAsync(
                    CatalogProductKind.PhysicalGood, prefix, null, Names("product"), ct)).ProductId;
                await catalog.AssignCategoryAsync(productId, categoryId, ct);
                var axis = (definitionId, "ignored", (Guid?)optionId);
                await catalog.UpdateAttributeDefinitionAsync(definitionId, null, false, false, false,
                    false, 0, null, null, null, false, ct);
                db.ChangeTracker.Clear();
                var disabled = await db.AttributeDefinitions.AsNoTracking().SingleAsync(x => x.DefinitionId == definitionId, ct);
                Assert.False(disabled.IsActive);
                Assert.True(disabled.IsVariantAxis);
                Assert.True(await db.CategoryAttributeBindings.AsNoTracking()
                    .AnyAsync(x => x.CategoryId == categoryId && x.DefinitionId == definitionId && x.IsVariantAxis, ct));
                Assert.False(await db.Variants.AsNoTracking().AnyAsync(x => x.ProductId == productId, ct));

                var rejected = await variants.CreateWorkspaceVariantAsync(productId, prefix, [axis], ct);
                Assert.True(rejected.IsFailure);
                Assert.Equal(CatalogErrorCodes.WorkspaceVariantCreateRejected, rejected.FirstError.Code);
                Assert.False(await db.Variants.AsNoTracking().AnyAsync(x => x.ProductId == productId, ct));

                // Exact same input and binding: only the definition's active flag changes.
                await catalog.UpdateAttributeDefinitionAsync(definitionId, null, false, false, false,
                    false, 0, null, null, null, true, ct);
                db.ChangeTracker.Clear();
                var accepted = await variants.CreateWorkspaceVariantAsync(productId, prefix, [axis], ct);
                Assert.True(accepted.IsSuccess);
                db.ChangeTracker.Clear();
                var row = await db.Variants.AsNoTracking().SingleAsync(x => x.ProductId == productId, ct);
                Assert.Equal(CatalogPublicationStatus.Draft, row.Status);
                Assert.False(row.IsDefault);
            }
            finally
            {
                await transaction.RollbackAsync(ct);
            }
        }
        // Separate context, no transaction and no tracked entities: the test must leave no committed rows.
        await using var read = new CatalogDbContext(options.Options);
        Assert.False(await read.Products.AsNoTracking().AnyAsync(x => x.ProductId == productId, ct));
        Assert.False(await read.Variants.AsNoTracking().AnyAsync(x => x.ProductId == productId, ct));
        Assert.False(await read.AttributeDefinitions.AsNoTracking().AnyAsync(x => x.DefinitionId == definitionId, ct));
        Assert.False(await read.AttributeOptions.AsNoTracking().AnyAsync(x => x.OptionId == optionId, ct));
        Assert.False(await read.CategoryAttributeBindings.AsNoTracking().AnyAsync(x => x.DefinitionId == definitionId, ct));
        Assert.False(await read.Categories.AsNoTracking().AnyAsync(x =>
            x.CategoryId == rootId || x.CategoryId == midId || x.CategoryId == categoryId, ct));
    }
}

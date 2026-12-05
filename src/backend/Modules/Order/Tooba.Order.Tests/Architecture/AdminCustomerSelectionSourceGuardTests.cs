using Xunit;

namespace Tooba.Order.Tests.Architecture;

/// <summary>Protects the customer picker seam from unbounded identity materialization.</summary>
public sealed class AdminCustomerSelectionSourceGuardTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("repo root not found");
    }

    [Fact]
    public void Order_exposes_a_streaming_selection_contract_and_bounded_page_hydration()
    {
        var root = RepoRoot();
        var contract = File.ReadAllText(Path.Combine(root, "src", "backend", "Modules", "Order",
            "Tooba.Order.Contracts", "Admin", "IAdminCustomerSelectionSource.cs"));
        var reader = File.ReadAllText(Path.Combine(root, "src", "backend", "Modules", "Order",
            "Tooba.Order.Infrastructure", "Admin", "Customers", "AdminCustomersGridReader.cs"));
        var module = File.ReadAllText(Path.Combine(root, "src", "backend", "Modules", "Order",
            "Tooba.Order.Infrastructure", "OrderModule.cs"));

        Assert.Contains("IAsyncEnumerable<Guid> ReadMatchingCustomerUserIdsAsync", contract, StringComparison.Ordinal);
        Assert.Contains("ReadByUserIdsAsync", contract, StringComparison.Ordinal);
        Assert.Contains("IsolationLevel.RepeatableRead", reader, StringComparison.Ordinal);
        Assert.Contains(".AsAsyncEnumerable()", reader, StringComparison.Ordinal);
        Assert.Contains("customerUserIds.Count is < 1 or > 20", reader, StringComparison.Ordinal);
        Assert.Contains("IAdminCustomerSelectionSource", module, StringComparison.Ordinal);
        Assert.DoesNotContain("var matchingUserIds = await", reader, StringComparison.Ordinal);
        Assert.DoesNotContain("GridAdvancedFilterEvaluator.EvaluateLeftToRight", reader, StringComparison.Ordinal);
    }
}

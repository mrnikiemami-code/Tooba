using System.Text.RegularExpressions;
using Xunit;

namespace Tooba.Order.Tests.Architecture;

/// <summary>TB-TMAR-ORDER-POSTCLOSURE-STRUCTURE-002 — Infrastructure capability foldering + namespace guards.</summary>
public sealed class OrderInfrastructureOrganizationGuardTests
{
    private static readonly string[] ForbiddenRootCapabilityFiles =
    [
        "CheckoutDirectory.cs",
        "CheckoutProcessTracker.cs",
        "CheckoutSubmitHost.cs",
        "OpenOrderUseCaseGuard.cs",
        "OrderFulfillmentBridge.cs",
        "OrderGridEnrichmentBridge.cs",
        "OrderNotificationBridge.cs",
        "OrderOutboxRegistration.cs",
        "OrderPaymentBridge.cs",
        "OrderPaymentSucceededHandler.cs",
        "OrderPurchaseVerificationGateway.cs",
        "OrderReturnBridge.cs",
        "ReservationCycleCheckoutLineSource.cs",
        "ReservationCycleDirectory.cs",
        "SellerOrderAuthBridge.cs",
        "UnpaidOrderExpiryReconciler.cs",
    ];

    private static readonly string[] AllowedRootCsFiles =
    [
        "GlobalUsings.cs",
        "OrderModule.cs",
    ];

    private static readonly string[] ForbiddenTopLevelFolders =
    [
        "CheckoutAbuse",
        "Payments",
        "Fulfillment",
    ];

    private static readonly (string RelativePath, string Namespace)[] RequiredAlignments =
    [
        ("Checkout/Abuse/CheckoutAbuseGate.cs", "Tooba.Order.Infrastructure.Checkout.Abuse"),
        ("Checkout/Persistence/CheckoutDirectory.cs", "Tooba.Order.Infrastructure.Checkout.Persistence"),
        ("Checkout/Persistence/CheckoutSubmitHost.cs", "Tooba.Order.Infrastructure.Checkout.Persistence"),
        ("Checkout/Persistence/CheckoutProcessTracker.cs", "Tooba.Order.Infrastructure.Checkout.Persistence"),
        ("Checkout/Persistence/AcceptedPromotionIntentStore.cs", "Tooba.Order.Infrastructure.Checkout.Persistence"),
        ("Checkout/Persistence/OrderPromotionReserveIntentReader.cs", "Tooba.Order.Infrastructure.Checkout.Persistence"),
        ("Checkout/Persistence/OrderPromotionIntentScopeAuthority.cs", "Tooba.Order.Infrastructure.Checkout.Persistence"),
        ("Checkout/Persistence/OrderPromotionReserveGateway.cs", "Tooba.Order.Infrastructure.Checkout.Persistence"),
        ("ReservationCycle/ReservationCycleDirectory.cs", "Tooba.Order.Infrastructure.ReservationCycle"),
        ("ReservationCycle/ReservationCycleCheckoutLineSource.cs", "Tooba.Order.Infrastructure.ReservationCycle"),
        ("ReservationCycle/UnpaidOrderExpiryReconciler.cs", "Tooba.Order.Infrastructure.ReservationCycle"),
        ("Seller/SellerOrderAuthBridge.cs", "Tooba.Order.Infrastructure.Seller"),
        ("Seller/SellerOrderViewAccessReader.cs", "Tooba.Order.Infrastructure.Seller"),
        ("Customer/CustomerCheckoutOwnershipBridge.cs", "Tooba.Order.Infrastructure.Customer"),
        ("PurchaseVerification/OrderPurchaseVerificationGateway.cs", "Tooba.Order.Infrastructure.PurchaseVerification"),
        ("Integrations/Fulfillment/OrderFulfillmentBridge.cs", "Tooba.Order.Infrastructure.Integrations.Fulfillment"),
        ("Integrations/Payment/OrderPaymentBridge.cs", "Tooba.Order.Infrastructure.Integrations.Payment"),
        ("Integrations/Payment/CheckoutPaymentAccessBridge.cs", "Tooba.Order.Infrastructure.Integrations.Payment"),
        ("Integrations/Payment/PaymentAdminOrderEnrichmentBridge.cs", "Tooba.Order.Infrastructure.Integrations.Payment"),
        ("Integrations/Payment/OrderUnpaidRetrySupplyBridge.cs", "Tooba.Order.Infrastructure.Integrations.Payment"),
        ("Integrations/Returns/OrderReturnBridge.cs", "Tooba.Order.Infrastructure.Integrations.Returns"),
        ("Integrations/Notifications/OrderNotificationBridge.cs", "Tooba.Order.Infrastructure.Integrations.Notifications"),
        ("Integrations/GridEnrichment/OrderGridEnrichmentBridge.cs", "Tooba.Order.Infrastructure.Integrations.GridEnrichment"),
        ("Integrations/Shipping/OrderCommittedCarrierShipmentFactsReader.cs", "Tooba.Order.Infrastructure.Integrations.Shipping"),
        ("Admin/Fulfillment/AdminOrderFulfillmentOperations.cs", "Tooba.Order.Infrastructure.Admin.Fulfillment"),
        ("Events/Payment/OrderPaymentSucceededHandler.cs", "Tooba.Order.Infrastructure.Events.Payment"),
        ("Guards/OpenOrderUseCaseGuard.cs", "Tooba.Order.Infrastructure.Guards"),
        ("Messaging/OrderOutboxRegistration.cs", "Tooba.Order.Infrastructure.Messaging"),
        ("Persistence/OrderDbContext.cs", "Tooba.Order.Infrastructure.Persistence"),
    ];

    [Fact]
    public void Forbidden_capability_files_are_absent_from_infrastructure_root()
    {
        var root = InfrastructureRoot();
        foreach (var name in ForbiddenRootCapabilityFiles)
        {
            Assert.False(File.Exists(Path.Combine(root, name)), $"root still has {name}");
        }
    }

    [Fact]
    public void Remaining_root_cs_files_are_explicitly_allowlisted()
    {
        var rootFiles = Directory.GetFiles(InfrastructureRoot(), "*.cs", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName!)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(AllowedRootCsFiles, rootFiles);
    }

    [Fact]
    public void Redundant_top_level_folders_are_gone()
    {
        foreach (var folder in ForbiddenTopLevelFolders)
        {
            Assert.False(
                Directory.Exists(Path.Combine(InfrastructureRoot(), folder)),
                $"redundant top-level folder remains: {folder}");
        }
    }

    [Fact]
    public void Moved_files_path_and_namespace_align()
    {
        foreach (var (relative, expectedNs) in RequiredAlignments)
        {
            var path = Path.Combine(InfrastructureRoot(), relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(path), $"missing {relative}");
            var text = File.ReadAllText(path);
            Assert.Contains($"namespace {expectedNs};", text, StringComparison.Ordinal);
            Assert.DoesNotContain("namespace Tooba.Order.Infrastructure;", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Payment_and_fulfillment_bridge_locations_are_not_duplicated()
    {
        var root = InfrastructureRoot();
        Assert.True(File.Exists(Path.Combine(root, "Integrations", "Payment", "OrderPaymentBridge.cs")));
        Assert.True(File.Exists(Path.Combine(root, "Integrations", "Fulfillment", "OrderFulfillmentBridge.cs")));
        Assert.True(File.Exists(Path.Combine(root, "Admin", "Fulfillment", "AdminOrderFulfillmentOperations.cs")));
        Assert.False(Directory.Exists(Path.Combine(root, "Payments")));
        Assert.False(Directory.Exists(Path.Combine(root, "Fulfillment")));
    }

    [Fact]
    public void Persistence_migrations_path_unchanged()
    {
        var migrations = Path.Combine(InfrastructureRoot(), "Persistence", "Migrations");
        Assert.True(Directory.Exists(migrations));
        Assert.True(File.Exists(Path.Combine(InfrastructureRoot(), "Persistence", "OrderDbContext.cs")));
        Assert.Contains(
            Directory.GetFiles(migrations, "*.cs"),
            f => Path.GetFileName(f).Contains("OrderDbContextModelSnapshot", StringComparison.Ordinal));
    }

    [Fact]
    public void OrderModule_registers_key_services_once_and_stays_root()
    {
        var modulePath = Path.Combine(InfrastructureRoot(), "OrderModule.cs");
        Assert.True(File.Exists(modulePath));
        var module = File.ReadAllText(modulePath);
        Assert.Contains("namespace Tooba.Order.Infrastructure;", module, StringComparison.Ordinal);
        Assert.Equal(1, Regex.Matches(module, @"AddScoped<\s*ICheckoutDirectory\b").Count);
        Assert.Equal(1, Regex.Matches(module, @"AddScoped<\s*IOrderPaymentProjection\b").Count);
        Assert.Equal(1, Regex.Matches(module, @"AddScoped<\s*IAcceptedPromotionIntentStore\b").Count);
        Assert.Equal(1, Regex.Matches(module, @"AddScoped<\s*Tooba\.Order\.Contracts\.Storefront\.IOrderPromotionReserveIntentReader\b").Count);
        Assert.Equal(1, Regex.Matches(module, @"AddScoped<\s*IAdminOrderFulfillmentOperations\b").Count);
        Assert.Equal(1, Regex.Matches(module, @"AddSingleton<\s*IOutboxModuleRegistration\b").Count);
    }

    [Fact]
    public void No_infrastructure_namespace_alias_workaround()
    {
        foreach (var file in Directory.GetFiles(InfrastructureRoot(), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            Assert.False(
                Regex.IsMatch(text, @"using\s+\w+\s*=\s*Tooba\.Order\.Infrastructure\s*;"),
                $"namespace alias workaround in {Path.GetRelativePath(InfrastructureRoot(), file)}");
            Assert.DoesNotContain("Tooba.Host", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Accepted_promotion_intent_stays_inside_order_owned_capability_folders()
    {
        var repo = RepoRoot();
        var domain = Path.Combine(repo, "src", "backend", "Modules", "Order", "Tooba.Order.Domain", "Checkout", "AcceptedPromotionIntent.cs");
        var port = Path.Combine(repo, "src", "backend", "Modules", "Order", "Tooba.Order.Application", "Checkout", "Process", "IAcceptedPromotionIntentStore.cs");
        var store = Path.Combine(InfrastructureRoot(), "Checkout", "Persistence", "AcceptedPromotionIntentStore.cs");

        Assert.True(File.Exists(domain));
        Assert.True(File.Exists(port));
        Assert.True(File.Exists(store));
        Assert.Contains("namespace Tooba.Order.Domain.Checkout;", File.ReadAllText(domain), StringComparison.Ordinal);
        Assert.Contains("namespace Tooba.Order.Application.Checkout.Process;", File.ReadAllText(port), StringComparison.Ordinal);
        var storeText = File.ReadAllText(store);
        Assert.Contains("namespace Tooba.Order.Infrastructure.Checkout.Persistence;", storeText, StringComparison.Ordinal);
        Assert.DoesNotContain("Tooba.Promotion.Application", storeText, StringComparison.Ordinal);
        Assert.DoesNotContain("Tooba.Promotion.Infrastructure", storeText, StringComparison.Ordinal);
    }

    [Fact]
    public void Order_to_promotion_dependency_remains_contracts_only()
    {
        var project = File.ReadAllText(Path.Combine(InfrastructureRoot(), "Tooba.Order.Infrastructure.csproj"));
        Assert.Contains("Tooba.Promotion.Contracts.csproj", project, StringComparison.Ordinal);
        Assert.DoesNotContain("Tooba.Promotion.Application.csproj", project, StringComparison.Ordinal);
        Assert.DoesNotContain("Tooba.Promotion.Infrastructure.csproj", project, StringComparison.Ordinal);
        Assert.DoesNotContain("Tooba.Promotion.Domain.csproj", project, StringComparison.Ordinal);
    }

    [Fact]
    public void Accepted_promotion_intent_migrations_preserve_owner_identity_and_both_receipts()
    {
        var migrations = Path.Combine(InfrastructureRoot(), "Persistence", "Migrations");
        var create = File.ReadAllText(Path.Combine(migrations, "20261229100000_AddAcceptedPromotionIntents.cs"));
        var protectDelete = File.ReadAllText(Path.Combine(migrations, "20261229103000_ProtectAcceptedPromotionIntentDeletes.cs"));
        var snapshot = File.ReadAllText(Path.Combine(migrations, "OrderDbContextModelSnapshot.cs"));

        Assert.Contains("accepted_selections_json jsonb NOT NULL", create, StringComparison.Ordinal);
        Assert.Contains("intent_schema_version integer NOT NULL", create, StringComparison.Ordinal);
        Assert.Contains("actor_user_id uuid NOT NULL", create, StringComparison.Ordinal);
        Assert.Contains("actor_user_id <> '00000000-0000-0000-0000-000000000000'", create, StringComparison.Ordinal);
        Assert.Contains("promotion_reserve_receipt_json jsonb NULL", create, StringComparison.Ordinal);
        Assert.Contains("promotion_release_receipt_json jsonb NULL", create, StringComparison.Ordinal);
        Assert.Contains("ux_accepted_promotion_intents_operation", create, StringComparison.Ordinal);
        Assert.Contains("identity_immutable", create, StringComparison.Ordinal);
        Assert.Contains("transition_invalid", create, StringComparison.Ordinal);
        Assert.Contains("reserve_receipt_immutable", create, StringComparison.Ordinal);
        Assert.Contains("release_receipt_immutable", create, StringComparison.Ordinal);
        Assert.Contains("reject_accepted_promotion_intent_delete", protectDelete, StringComparison.Ordinal);
        Assert.Contains("DROP FUNCTION IF EXISTS", protectDelete, StringComparison.Ordinal);
        Assert.Contains("Tooba.Order.Domain.Checkout.AcceptedPromotionIntent", snapshot, StringComparison.Ordinal);
        Assert.Contains("promotion_reserve_receipt_json", snapshot, StringComparison.Ordinal);
        Assert.Contains("promotion_release_receipt_json", snapshot, StringComparison.Ordinal);
    }

    private static string InfrastructureRoot() =>
        Path.Combine(RepoRoot(), "src", "backend", "Modules", "Order", "Tooba.Order.Infrastructure");

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "backend", "Tooba.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("repo root not found");
    }
}

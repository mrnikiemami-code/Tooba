using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Tooba.Payment.Tests.Architecture;

public sealed class PaymentArchitectureGuardTests
{
    private static readonly string[] AllowedDomainFolders = ["Aggregates", "Entities", "ValueObjects", "Events", "Policies"];
    // W2 Structure: Application is capability-first. Technical axes (Commands/Queries/Validators/Models/
    // Orchestration) live UNDER a capability; the root keeps only shared structural folders.
    private static readonly string[] AllowedApplicationFolders =
        ["Admin", "Storefront", "Webhooks", "Reconciliation", "Composition", "Models", "Ports", "Validators"];
    private static readonly string[] AllowedApplicationCapabilityFolders = ["Admin", "Storefront", "Webhooks", "Reconciliation"];
    private static readonly string[] AllowedApplicationSharedFolders = ["Composition", "Models", "Ports", "Validators"];
    private static readonly string[] AllowedCapabilitySubFolders = ["Commands", "Queries", "Validators", "Models", "Orchestration"];
    private static readonly string[] AllowedContractsFolders = ["Admin", "Customer", "Events", "Dtos", "Errors", "Resources", "Hold", "Ports", "Returns", "Settlement", "Storefront", "Checkout"];
    private static readonly string[] AllowedInfrastructureFolders =
        ["Persistence", "Directories", "Adapters", "Providers", "Events", "Messaging", "DependencyInjection", "Gateways", "Migrations", "Workers"];
    private static readonly string[] AllowedEndpointsFolders = ["Storefront", "Admin", "Webhooks", "Errors", "Resources"];

    private static readonly HashSet<string> HostDbContextAllowlist = new(StringComparer.OrdinalIgnoreCase)
    {
        "MarketplaceDevelopmentBootstrap.cs",
        "ProductWorkspaceDevelopmentBootstrap.cs",
        "Program.cs",
        "ModuleMigrationRegistry.cs",
    };

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "docs", "ai", "TOOBA-PIPELINE-PROTOCOL.md"))
                || Directory.Exists(Path.Combine(dir.FullName, ".git")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("repo root not found");
    }

    private static string PaymentRoot() =>
        Path.Combine(RepoRoot(), "src", "backend", "Modules", "Payment");

    [Fact]
    public void Domain_csproj_has_no_application_infrastructure_or_endpoints_reference()
    {
        var refs = ProjectRefs("Tooba.Payment.Domain");
        Assert.DoesNotContain(refs, r => r.Contains("Application", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(refs, r => r.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(refs, r => r.Contains("Endpoints", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(refs, r => r.Contains("Wallet.", StringComparison.OrdinalIgnoreCase));

        // The only Contracts reference the Domain may hold is its own module Contracts (the canonical
        // Contracts/Errors stable-code home); any foreign module Contracts is a boundary violation.
        Assert.All(refs.Where(r => r.Contains("Contracts", StringComparison.OrdinalIgnoreCase)), r =>
            Assert.Contains("Tooba.Payment.Contracts", r, StringComparison.Ordinal));
    }

    [Fact]
    public void Payment_consumes_Wallet_only_through_Contracts()
    {
        foreach (var project in new[] { "Tooba.Payment.Domain", "Tooba.Payment.Application", "Tooba.Payment.Infrastructure", "Tooba.Payment.Endpoints" })
        {
            var refs = ProjectRefs(project);
            Assert.DoesNotContain(refs, r => r.Contains("Wallet.Application", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(refs, r => r.Contains("Wallet.Domain", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(refs, r => r.Contains("Wallet.Infrastructure", StringComparison.OrdinalIgnoreCase));
        }

        var appRefs = ProjectRefs("Tooba.Payment.Application");
        Assert.Contains(appRefs, r => r.Contains("Wallet.Contracts", StringComparison.Ordinal));
        var infraRefs = ProjectRefs("Tooba.Payment.Infrastructure");
        Assert.Contains(infraRefs, r => r.Contains("Wallet.Contracts", StringComparison.Ordinal));

        Assert.DoesNotContain(AllProductionSources(), x => x.Text.Contains("WalletDbContext", StringComparison.Ordinal));
        Assert.DoesNotContain(AllProductionSources(), x => x.Text.Contains("using Tooba.Wallet.Application", StringComparison.Ordinal));
        Assert.DoesNotContain(AllProductionSources(), x => x.Text.Contains("using Tooba.Wallet.Domain", StringComparison.Ordinal));
        Assert.DoesNotContain(AllProductionSources(), x => x.Text.Contains("using Tooba.Wallet.Infrastructure", StringComparison.Ordinal));
    }

    [Fact]
    public void Payment_golden_boundaries_and_physical_layout_remain_clean()
    {
        Assert.True(Directory.Exists(Path.Combine(PaymentRoot(), "Tooba.Payment.Contracts")));
        Assert.True(Directory.Exists(Path.Combine(PaymentRoot(), "Tooba.Payment.Endpoints")));
        Assert.DoesNotContain(AllProductionSources(), x => x.Text.Contains("TypeForwardedTo", StringComparison.Ordinal));

        var directory = File.ReadAllText(Path.Combine(PaymentRoot(), "Tooba.Payment.Infrastructure", "Directories", "PaymentDirectory.cs"));
        Assert.Contains("IClock", directory, StringComparison.Ordinal);
        Assert.Contains("IIdGenerator", directory, StringComparison.Ordinal);
        Assert.DoesNotContain("?? new SystemUtcClock()", directory, StringComparison.Ordinal);
        Assert.DoesNotContain("?? new UuidV7IdGenerator()", directory, StringComparison.Ordinal);

        var walletGateway = File.ReadAllText(Path.Combine(PaymentRoot(), "Tooba.Payment.Infrastructure", "Providers", "WalletPaymentGateway.cs"));
        Assert.Contains("IWalletOrderPaymentPort", walletGateway, StringComparison.Ordinal);
        Assert.Contains("IModuleCallTracer", walletGateway, StringComparison.Ordinal);
        Assert.Contains("IClock", walletGateway, StringComparison.Ordinal);

        AssertNoRootDump("Tooba.Payment.Domain", AllowedDomainFolders);
        AssertNoRootDump("Tooba.Payment.Application", AllowedApplicationFolders);
        AssertNoRootDump("Tooba.Payment.Contracts", AllowedContractsFolders);
        AssertNoRootDump("Tooba.Payment.Infrastructure", AllowedInfrastructureFolders);
        AssertNoRootDump("Tooba.Payment.Endpoints", AllowedEndpointsFolders);
        AssertExactPathNamespaceAlignment("Tooba.Payment.Domain", "Tooba.Payment.Domain");
        AssertExactPathNamespaceAlignment("Tooba.Payment.Application", "Tooba.Payment.Application");
        AssertExactPathNamespaceAlignment("Tooba.Payment.Contracts", "Tooba.Payment.Contracts");
        AssertExactPathNamespaceAlignment("Tooba.Payment.Infrastructure", "Tooba.Payment.Infrastructure");
        AssertExactPathNamespaceAlignment("Tooba.Payment.Endpoints", "Tooba.Payment.Endpoints");

        var hostRoot = Path.Combine(RepoRoot(), "src", "backend", "Host", "Tooba.Host");
        var hostHits = Directory.EnumerateFiles(hostRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(path => File.ReadAllText(path).Contains("PaymentDbContext", StringComparison.Ordinal))
            .Where(path => !HostDbContextAllowlist.Contains(Path.GetFileName(path)))
            .ToList();
        Assert.True(hostHits.Count == 0, "Host PaymentDbContext production authority: " + string.Join("; ", hostHits));

        var bypass = AllProductionSources()
            .Where(x => x.Text.Contains("DateTimeOffset.UtcNow", StringComparison.Ordinal)
                        || x.Text.Contains("DateTime.UtcNow", StringComparison.Ordinal)
                        || x.Text.Contains("Guid.NewGuid()", StringComparison.Ordinal)
                        || x.Text.Contains("UuidV7.New()", StringComparison.Ordinal)
                        || x.Text.Contains("StartActivity(", StringComparison.Ordinal)
                        || x.Text.Contains("PlatformHttpException", StringComparison.Ordinal)
                        || x.Text.Contains("?? new SystemUtcClock()", StringComparison.Ordinal)
                        || x.Text.Contains("?? new UuidV7IdGenerator()", StringComparison.Ordinal)
                        || x.Text.Contains("?? new ModuleCallTracer()", StringComparison.Ordinal))
            .Select(x => x.Path)
            .ToList();
        Assert.True(bypass.Count == 0, string.Join("; ", bypass));

        var silentCatch = AllProductionSources()
            .Where(x => Regex.IsMatch(x.Text, @"catch\s*\(\s*Exception\s*\)\s*\{|catch\s*\{\s*\}|catch\s*\([^)]+\)\s*\{\s*\}", RegexOptions.Multiline))
            .Select(x => x.Path)
            .ToList();
        Assert.True(silentCatch.Count == 0, "silent/empty catch: " + string.Join("; ", silentCatch));

        var localized = AllProductionSources()
            .SelectMany(x => Regex.Matches(x.Text, @"throw new \w+Exception\(\s*""([^""]*)""\s*\)")
                .Select(m => (x.Path, Msg: m.Groups[1].Value)))
            .Where(x => Regex.IsMatch(x.Msg, @"[\u0600-\u06FF]") || x.Msg.Contains(' ', StringComparison.Ordinal))
            .Where(x => !x.Msg.StartsWith("payment.", StringComparison.Ordinal)
                        && !x.Msg.StartsWith("admin.payment.", StringComparison.Ordinal)
                        && !x.Msg.StartsWith("inventory.", StringComparison.Ordinal)
                        && !x.Msg.StartsWith("domain.", StringComparison.Ordinal)
                        && !x.Msg.StartsWith("checkout.", StringComparison.Ordinal))
            .Select(x => $"{x.Path}:{x.Msg}")
            .ToList();
        Assert.True(localized.Count == 0, "localized exception prose: " + string.Join("; ", localized));
    }

    [Fact]
    public void Payment_endpoints_cqrs_and_host_ownership_are_enforced()
    {
        Assert.True(Directory.Exists(Path.Combine(PaymentRoot(), "Tooba.Payment.Endpoints")));
        Assert.True(File.Exists(Path.Combine(PaymentRoot(), "Tooba.Payment.Endpoints", "Tooba.Payment.Endpoints.csproj")));

        var storefront = File.ReadAllText(Path.Combine(PaymentRoot(), "Tooba.Payment.Endpoints", "Storefront", "PaymentStorefrontEndpoints.cs"));
        var admin = File.ReadAllText(Path.Combine(PaymentRoot(), "Tooba.Payment.Endpoints", "Admin", "PaymentAdminEndpoints.cs"));
        var webhook = File.ReadAllText(Path.Combine(PaymentRoot(), "Tooba.Payment.Endpoints", "Webhooks", "PaymentWebhookEndpoints.cs"));
        var module = File.ReadAllText(Path.Combine(PaymentRoot(), "Tooba.Payment.Endpoints", "PaymentEndpointModule.cs"));

        var methodAdmin = File.ReadAllText(Path.Combine(PaymentRoot(), "Tooba.Payment.Endpoints", "Admin", "PaymentMethodAdminEndpoints.cs"));
        foreach (var endpoint in new[] { storefront, admin, methodAdmin, webhook })
        {
            Assert.Contains("ISender sender", endpoint, StringComparison.Ordinal);
            Assert.Contains("ApiResponseFactory", endpoint, StringComparison.Ordinal);
            Assert.DoesNotContain("IPaymentDirectory", endpoint, StringComparison.Ordinal);
            Assert.DoesNotContain("IPaymentAdminDirectory", endpoint, StringComparison.Ordinal);
            Assert.DoesNotContain("ex.Message", endpoint, StringComparison.Ordinal);
            Assert.DoesNotContain("exception.Message", endpoint, StringComparison.Ordinal);
            Assert.DoesNotContain("PaymentDbContext", endpoint, StringComparison.Ordinal);
            Assert.DoesNotContain("catch (InvalidOperationException", endpoint, StringComparison.Ordinal);
            Assert.DoesNotContain("Guid.NewGuid()", endpoint, StringComparison.Ordinal);
            Assert.DoesNotContain("DateTimeOffset.UtcNow", endpoint, StringComparison.Ordinal);
        }

        Assert.Contains("MapGroup(\"/v1/storefront\")", storefront, StringComparison.Ordinal);
        Assert.Contains("/payment-methods", storefront, StringComparison.Ordinal);
        Assert.Contains("InitiateStorefrontPaymentCommand", storefront, StringComparison.Ordinal);
        Assert.Contains("MapGroup(\"/v1/admin\")", admin, StringComparison.Ordinal);
        Assert.Contains("/payments/", admin, StringComparison.Ordinal);
        Assert.Contains("QueryAdminPaymentsGridQuery", admin, StringComparison.Ordinal);
        Assert.Contains("/v1/payments/webhooks/", webhook, StringComparison.Ordinal);
        Assert.Contains("ProcessPaymentWebhookCommand", webhook, StringComparison.Ordinal);
        Assert.Contains("MapPaymentEndpoints", module, StringComparison.Ordinal);

        var endpointRefs = ProjectRefs("Tooba.Payment.Endpoints");
        Assert.Contains(endpointRefs, r => r.Contains("Payment.Application", StringComparison.Ordinal));
        Assert.DoesNotContain(endpointRefs, r => r.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(endpointRefs, r => r.Contains("Host", StringComparison.OrdinalIgnoreCase));

        var application = Sources("Tooba.Payment.Application").ToList();
        Assert.Contains(application, x => x.Text.Contains("InitiateStorefrontPaymentCommand", StringComparison.Ordinal));
        Assert.Contains(application, x => x.Text.Contains("ProcessPaymentWebhookCommand", StringComparison.Ordinal));
        Assert.Contains(application, x => x.Text.Contains("ReconcileStalePaymentsCommand", StringComparison.Ordinal));
        Assert.Contains(application, x => x.Text.Contains("QueryAdminPaymentsGridQuery", StringComparison.Ordinal));
        Assert.Contains(application, x => x.Text.Contains("IRequestHandler<", StringComparison.Ordinal));
        Assert.Contains(application, x => x.Text.Contains("using MediatR", StringComparison.Ordinal));
        Assert.Contains(application, x => x.Text.Contains("PaymentOperation", StringComparison.Ordinal));
        Assert.DoesNotContain(application, x => x.Text.Contains("PaymentExceptionMapper", StringComparison.Ordinal));
        Assert.DoesNotContain(application, x => x.Text.Contains("using Tooba.Payment.Application.Errors", StringComparison.Ordinal));
        Assert.DoesNotContain(application, x => x.Text.Contains("catch (InvalidOperationException ex) when (ex.Message", StringComparison.Ordinal));

        var hostRoot = Path.Combine(RepoRoot(), "src", "backend", "Host", "Tooba.Host");
        Assert.False(File.Exists(Path.Combine(hostRoot, "Payments", "PaymentWebhookEndpoints.cs")));
        Assert.False(File.Exists(Path.Combine(hostRoot, "Storefront", "StorefrontPaymentComposer.cs")));
        Assert.False(File.Exists(Path.Combine(hostRoot, "Grid", "AdminPaymentsGridQueryEngine.cs")));
        Assert.False(File.Exists(Path.Combine(hostRoot, "Admin", "HostPaymentAdminOrderEnrichmentAdapter.cs")));
        Assert.False(File.Exists(Path.Combine(hostRoot, "Storefront", "HostPaymentUnpaidRetrySupplyAdapter.cs")));
        Assert.False(File.Exists(Path.Combine(hostRoot, "Storefront", "HostPaymentProofMediaAdapter.cs")));
        Assert.False(File.Exists(Path.Combine(hostRoot, "Storefront", "HostStorefrontCheckoutPaymentAccessAdapter.cs")));
        Assert.True(File.Exists(Path.Combine(hostRoot, "Security", "Payment", "HostPaymentStorefrontAuthorizer.cs")));
        Assert.False(File.Exists(Path.Combine(hostRoot, "Storefront", "HostPaymentStorefrontAuthorizer.cs")));
        Assert.True(File.Exists(Path.Combine(hostRoot, "Admin", "Access", "Authorizers", "HostPaymentAdminAuthorizer.cs")));
        Assert.False(File.Exists(Path.Combine(hostRoot, "Admin", "HostPaymentAdminAuthorizer.cs")));

        Assert.False(Directory.Exists(Path.Combine(hostRoot, "Storefront")));

        var adminPanelPath = Path.Combine(hostRoot, "Admin", "AdminPanelEndpoints.cs");
        if (File.Exists(adminPanelPath))
        {
            var adminHost = File.ReadAllText(adminPanelPath);
            Assert.DoesNotContain("MapGet(\"/payments/{paymentId:guid}\"", adminHost, StringComparison.Ordinal);
            Assert.DoesNotContain("MapPost(\"/payments/query\"", adminHost, StringComparison.Ordinal);
        }

        var programCs = File.ReadAllText(Path.Combine(hostRoot, "Program.cs"));
        Assert.Contains("MapPaymentEndpoints()", programCs, StringComparison.Ordinal);
        Assert.Contains("AddPaymentEndpointPresentation()", programCs, StringComparison.Ordinal);
        Assert.Contains("HostPaymentStorefrontAuthorizer", programCs, StringComparison.Ordinal);
        Assert.Contains("HostPaymentAdminAuthorizer", programCs, StringComparison.Ordinal);
        Assert.Contains("InitiateStorefrontPaymentCommand", programCs, StringComparison.Ordinal);
        var pending = File.ReadAllText(Path.Combine(RepoRoot(), "src", "backend", "Modules", "Order", "Tooba.Order.Application", "Storefront", "Services", "StorefrontPendingPaymentService.cs"));
        Assert.DoesNotContain("Tooba.Payment.Application.Ports", pending, StringComparison.Ordinal);
        Assert.Contains("Tooba.Payment.Contracts.Storefront", pending, StringComparison.Ordinal);
        var forbiddenHostIdentifiers = new[]
        {
            "IPaymentDirectory", "IPaymentAdminDirectory", "IPaymentQueryDirectory",
            "IPaymentExpiryDirectory", "IOrderPaymentProjection", "IPaymentHoldSettingsDirectory",
        };
        var hostBoundaryViolations = Directory.EnumerateFiles(hostRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}Tests{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => Path.GetFileName(path) is not "HostCheckoutActorPolicyAdapter.cs" and not "Program.cs")
            .Select(path => (Path: path, Text: File.ReadAllText(path)))
            .Where(x => x.Text.Contains("using Tooba.Payment.Application.Ports", StringComparison.Ordinal)
                || forbiddenHostIdentifiers.Any(identifier =>
                    Regex.IsMatch(x.Text, $@"\b{Regex.Escape(identifier)}\b")))
            .Select(x => Path.GetRelativePath(hostRoot, x.Path))
            .ToArray();
        Assert.True(hostBoundaryViolations.Length == 0,
            "Host Payment.Application.Ports boundary violations: " + string.Join(", ", hostBoundaryViolations));
        // W2 Structure: storefront orchestration lives under the Storefront capability.
        Assert.True(Directory.Exists(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Application", "Storefront", "Orchestration")));
        Assert.False(File.Exists(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Application", "Orchestration", "StorefrontPaymentOrchestrator.cs")),
            "technical-axis-first Application/Orchestration must not return");
        Assert.False(File.Exists(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Application", "Models", "StorefrontPaymentOrchestrator.cs")));

        foreach (var project in new[] { "Tooba.Payment.Application", "Tooba.Payment.Infrastructure" })
        {
            var refs = ProjectRefs(project);
            foreach (var foreign in new[] { "Order", "Media", "Inventory" })
                Assert.DoesNotContain(refs, r => r.Contains($"Tooba.{foreign}.Application", StringComparison.Ordinal)
                    || r.Contains($"Tooba.{foreign}.Infrastructure", StringComparison.Ordinal)
                    || r.Contains($"Tooba.{foreign}.Domain", StringComparison.Ordinal));
        }

        var worker = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Infrastructure", "Workers", "PaymentReconciliationWorker.cs"));
        Assert.Contains("ReconcileStalePaymentsCommand", worker, StringComparison.Ordinal);
        Assert.Contains("ISender", worker, StringComparison.Ordinal);
        Assert.Contains("IOutboxPollTargetSource", worker, StringComparison.Ordinal);
        Assert.Contains("IWorkerCommerceContextFactory", worker, StringComparison.Ordinal);
        Assert.Contains("ICommerceContextAssigner", worker, StringComparison.Ordinal);
        Assert.Contains("PaymentGatewayInstrumentation", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("Tooba.Host", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("ConfiguredOutboxPollTargetSource", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("WorkerStoreCommerceContextFactory", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("ControlPlaneRegistry", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("Guid.NewGuid()", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("DateTimeOffset.UtcNow", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("StartActivity(", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("IPaymentReconciliationDirectory", worker, StringComparison.Ordinal);

        var options = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Infrastructure", "Workers", "PaymentReconciliationOptions.cs"));
        Assert.Contains("Tooba:PaymentReconciliation", options, StringComparison.Ordinal);

        var infraModule = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Infrastructure", "DependencyInjection", "PaymentModule.cs"));
        Assert.Contains("AddHostedService<PaymentReconciliationWorker>", infraModule, StringComparison.Ordinal);
        Assert.Contains("Configure<PaymentReconciliationOptions>", infraModule, StringComparison.Ordinal);
        Assert.DoesNotContain("PaymentHostContractBridge, PaymentHostContractBridge", infraModule, StringComparison.Ordinal);
    }

    [Fact]
    public void Host_owns_no_Payment_runtime_or_grid_residue()
    {
        var hostRoot = Path.Combine(RepoRoot(), "src", "backend", "Host", "Tooba.Host");

        // Host must not carry Payment reconciliation worker/options or the admin grid normalizer.
        Assert.False(File.Exists(Path.Combine(hostRoot, "PaymentReconciliationHostedService.cs")));
        Assert.False(File.Exists(Path.Combine(hostRoot, "PaymentReconciliationHostOptions.cs")));
        Assert.False(File.Exists(Path.Combine(hostRoot, "Admin", "HostPaymentAdminGridQueryNormalizer.cs")));

        var programCs = File.ReadAllText(Path.Combine(hostRoot, "Program.cs"));
        Assert.DoesNotContain("PaymentReconciliationHostedService", programCs, StringComparison.Ordinal);
        Assert.DoesNotContain("PaymentReconciliationHostOptions", programCs, StringComparison.Ordinal);
        Assert.DoesNotContain("HostPaymentAdminGridQueryNormalizer", programCs, StringComparison.Ordinal);
        Assert.Contains("HostPaymentAdminAuthorizer", programCs, StringComparison.Ordinal);
        Assert.Contains("HostPaymentStorefrontAuthorizer", programCs, StringComparison.Ordinal);

        // Host Grid evacuated — Payment owns admin payments grid normalizer; no Host policy residue.
        Assert.False(Directory.Exists(Path.Combine(hostRoot, "Grid")));
        Assert.False(File.Exists(Path.Combine(hostRoot, "Grid", "AdminListGridPolicies.cs")));

        // Only the two approved thin Payment security adapters remain in Host.
        var paymentNamedHostFiles = Directory
            .EnumerateFiles(hostRoot, "*Payment*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Select(p => Path.GetFileName(p)!)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "HostPaymentAdminAuthorizer.cs", "HostPaymentStorefrontAuthorizer.cs" }, paymentNamedHostFiles);
    }

    [Fact]
    public void Payment_owns_admin_grid_normalizer_without_host_grid_engine()
    {
        var endpointsRoot = Path.Combine(PaymentRoot(), "Tooba.Payment.Endpoints");

        var normalizer = File.ReadAllText(Path.Combine(endpointsRoot, "Admin", "PaymentAdminGridQueryNormalizer.cs"));
        Assert.Contains("IPaymentAdminGridQueryNormalizer", normalizer, StringComparison.Ordinal);
        Assert.Contains("Tooba.BuildingBlocks.Grid", normalizer, StringComparison.Ordinal);
        Assert.Contains("GridQueryPolicyBase", normalizer, StringComparison.Ordinal);
        Assert.DoesNotContain("Tooba.Host", normalizer, StringComparison.Ordinal);
        Assert.DoesNotContain("AdminListGridPolicies", normalizer, StringComparison.Ordinal);
        Assert.DoesNotContain("AdminReceiptListItem", normalizer, StringComparison.Ordinal);
        Assert.DoesNotContain("AdminListGridQueryPolicy", normalizer, StringComparison.Ordinal);
        Assert.DoesNotContain("PlatformHttpException", normalizer, StringComparison.Ordinal);
        Assert.DoesNotContain("ex.Message", normalizer, StringComparison.Ordinal);
        Assert.DoesNotContain("exception.Message", normalizer, StringComparison.Ordinal);

        // Exhaustive boundary: GridQueryValidationException is caught once and rethrown as SemanticException
        // so no connector/field/operator validation can escape as an unmapped 500.
        Assert.Contains("catch (GridQueryValidationException ex)", normalizer, StringComparison.Ordinal);
        Assert.Contains("throw new SemanticException(new SemanticError(ex.ErrorCode))", normalizer, StringComparison.Ordinal);
        Assert.DoesNotContain("GridQueryValidationException.ConnectorCount().ErrorCode", normalizer, StringComparison.Ordinal);
        Assert.DoesNotContain("GridQueryValidationException.ConnectorInvalid().ErrorCode", normalizer, StringComparison.Ordinal);

        var module = File.ReadAllText(Path.Combine(endpointsRoot, "PaymentEndpointModule.cs"));
        Assert.Contains("IPaymentAdminGridQueryNormalizer, PaymentAdminGridQueryNormalizer", module, StringComparison.Ordinal);
        Assert.Contains("AddPaymentEndpointPresentation", module, StringComparison.Ordinal);

        // Payment.Infrastructure must not reference Tooba.Host and the worker seam uses generic interfaces only.
        var infraRefs = ProjectRefs("Tooba.Payment.Infrastructure");
        Assert.DoesNotContain(infraRefs, r => r.Contains("Tooba.Host", StringComparison.Ordinal));
        Assert.Contains(infraRefs, r => r.Contains("Tooba.Persistence", StringComparison.Ordinal));
    }

    [Fact]
    public void Payment_reconciliation_cadence_preserves_fifteen_second_minimum()
    {
        var options = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Infrastructure", "Workers", "PaymentReconciliationOptions.cs"));
        Assert.Contains("PollIntervalSeconds < 15 ? 15 : PollIntervalSeconds", options, StringComparison.Ordinal);
        Assert.DoesNotContain("PollIntervalSeconds < 5 ? 5", options, StringComparison.Ordinal);

        var instance = new Tooba.Payment.Infrastructure.Workers.PaymentReconciliationOptions
        {
            PollIntervalSeconds = 1,
        };
        Assert.Equal(TimeSpan.FromSeconds(15), instance.NormalizedPollInterval);

        instance.PollIntervalSeconds = 60;
        Assert.Equal(TimeSpan.FromSeconds(60), instance.NormalizedPollInterval);

        instance.PendingAgeMinutes = 0;
        Assert.Equal(TimeSpan.FromMinutes(1), instance.NormalizedPendingAge);

        instance.BatchSize = 0;
        Assert.Equal(20, instance.NormalizedBatchSize);
    }

    [Fact]
    public void Payment_precert_hygiene_removes_dead_ports_and_legacy_bridge_name()
    {
        var ports = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Application", "Ports", "PaymentStorefrontBoundaryPorts.cs"));
        Assert.DoesNotContain("StorefrontCheckoutPaymentAccessDto", ports, StringComparison.Ordinal);
        Assert.DoesNotContain("IStorefrontCheckoutPaymentAccessPort", ports, StringComparison.Ordinal);
        Assert.DoesNotContain("IPaymentProofMediaPort", ports, StringComparison.Ordinal);
        Assert.DoesNotContain("IPaymentUnpaidRetrySupplyPort", ports, StringComparison.Ordinal);
        Assert.DoesNotContain("IPaymentAdminOrderEnrichmentPort", ports, StringComparison.Ordinal);
        Assert.DoesNotContain("AdminPaymentOrderEnrichmentDto", ports, StringComparison.Ordinal);
        Assert.DoesNotContain("ICheckoutActorPolicyPort", ports, StringComparison.Ordinal);
        Assert.Contains("IPaymentGatewayCatalogPort", ports, StringComparison.Ordinal);
        Assert.Contains("IPaymentWebhookSignatureVerifier", ports, StringComparison.Ordinal);

        var checkoutActorPort = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Contracts", "Ports", "ICheckoutActorPolicyPort.cs"));
        Assert.Contains("interface ICheckoutActorPolicyPort", checkoutActorPort, StringComparison.Ordinal);
        Assert.Contains("namespace Tooba.Payment.Contracts.Ports", checkoutActorPort, StringComparison.Ordinal);

        var adapters = Path.Combine(PaymentRoot(), "Tooba.Payment.Infrastructure", "Adapters");
        Assert.False(File.Exists(Path.Combine(adapters, "PaymentHostContractBridge.cs")));
        Assert.True(File.Exists(Path.Combine(adapters, "PaymentContractBridge.cs")));

        var bridge = File.ReadAllText(Path.Combine(adapters, "PaymentContractBridge.cs"));
        Assert.Contains("public sealed class PaymentContractBridge", bridge, StringComparison.Ordinal);
        Assert.DoesNotContain("PaymentHostContractBridge", bridge, StringComparison.Ordinal);
        Assert.Contains("IPaymentAdminGateway", bridge, StringComparison.Ordinal);
        Assert.Contains("IPaymentCustomerGateway", bridge, StringComparison.Ordinal);
        Assert.Contains("IPaymentHoldSettingsGateway", bridge, StringComparison.Ordinal);

        Assert.DoesNotContain(AllProductionSources(), x => x.Text.Contains("PaymentHostContractBridge", StringComparison.Ordinal));

        var infraModule = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Infrastructure", "DependencyInjection", "PaymentModule.cs"));
        Assert.Contains("AddScoped<PaymentContractBridge>()", infraModule, StringComparison.Ordinal);
        Assert.DoesNotContain("PaymentHostContractBridge", infraModule, StringComparison.Ordinal);
        Assert.DoesNotContain("PaymentHostContractBridge, PaymentHostContractBridge", infraModule, StringComparison.Ordinal);
    }

    [Fact]
    public void Payment_expected_faults_use_typed_codes_not_message_classification()
    {
        var refundGateway = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Infrastructure", "Providers", "FakePaymentRefundGateway.cs"));
        Assert.Contains("throw new ContractOperationException(\"payment.refund.gateway.unconfigured\")", refundGateway, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException(\"payment.refund", refundGateway, StringComparison.Ordinal);

        var admin = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Infrastructure", "Directories", "PaymentAdminDirectory.cs"));
        Assert.Contains("catch (ContractOperationException ex) when (ex.Code == \"payment.refund.gateway.unconfigured\")", admin, StringComparison.Ordinal);
        Assert.Contains("payment.MarkRefundFailed(ex.Code, clock.UtcNow)", admin, StringComparison.Ordinal);
        Assert.DoesNotContain("ex.Message", admin, StringComparison.Ordinal);
        Assert.DoesNotContain("catch (InvalidOperationException ex) when (ex.Message", admin, StringComparison.Ordinal);

        var directory = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Infrastructure", "Directories", "PaymentDirectory.cs"));
        Assert.DoesNotContain("ex.Message", directory, StringComparison.Ordinal);
        Assert.DoesNotContain("catch (InvalidOperationException ex) when (ex.Message", directory, StringComparison.Ordinal);

        var walletGateway = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Infrastructure", "Providers", "WalletPaymentGateway.cs"));
        Assert.Contains("catch (ContractOperationException)", walletGateway, StringComparison.Ordinal);
        Assert.Contains("WALLET_SPEND_REJECTED", walletGateway, StringComparison.Ordinal);
        Assert.DoesNotContain("ex.Message", walletGateway, StringComparison.Ordinal);
        Assert.DoesNotContain(".Message.Contains(", walletGateway, StringComparison.Ordinal);
        Assert.DoesNotContain(".Message.StartsWith(", walletGateway, StringComparison.Ordinal);
        Assert.DoesNotContain("catch (InvalidOperationException", walletGateway, StringComparison.Ordinal);

        foreach (var (path, text) in AllProductionSources())
        {
            Assert.False(text.Contains(".Message.Contains(", StringComparison.Ordinal), path);
            Assert.False(text.Contains(".Message.StartsWith(", StringComparison.Ordinal), path);
            Assert.False(text.Contains(".Message ==", StringComparison.Ordinal), path);
        }
    }

    [Fact]
    public void Payment_application_admin_grid_has_no_localized_presentation_fallback()
    {
        var gridQuery = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Application", "Admin", "Queries", "QueryAdminPaymentsGridQuery.cs"));
        Assert.Contains("order?.CustomerDisplayName ?? string.Empty", gridQuery, StringComparison.Ordinal);
        Assert.Contains("order?.ReservationLabel ?? string.Empty", gridQuery, StringComparison.Ordinal);
        Assert.Contains("order?.ReservationLabelEn ?? string.Empty", gridQuery, StringComparison.Ordinal);
        Assert.DoesNotContain("مشتری", gridQuery, StringComparison.Ordinal);
        Assert.False(Regex.IsMatch(gridQuery, @"[\u0600-\u06FF]"), "Persian literal in admin grid query");

        var dtos = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Application", "Storefront", "Models", "StorefrontPaymentDtos.cs"));
        Assert.DoesNotContain("ReservationLabel = \"—\"", dtos, StringComparison.Ordinal);
        Assert.DoesNotContain("مشتری", dtos, StringComparison.Ordinal);

        // W2 Structure: the admin grid read models live on the admin capability, not the storefront bundle.
        var adminDtos = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Application", "Admin", "Models", "AdminPaymentGridDtos.cs"));
        Assert.Contains("ReservationLabel = \"\"", adminDtos, StringComparison.Ordinal);
        Assert.DoesNotContain("ReservationLabel = \"—\"", adminDtos, StringComparison.Ordinal);
        Assert.DoesNotContain("مشتری", adminDtos, StringComparison.Ordinal);
    }

    [Fact]
    public void PaymentDirectory_does_not_expand_beyond_accepted_baseline()
    {
        var path = Path.Combine(
            PaymentRoot(), "Tooba.Payment.Infrastructure", "Directories", "PaymentDirectory.cs");
        var lines = File.ReadAllText(path).Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).Length;
        Assert.True(lines < 700, $"PaymentDirectory.cs grew to {lines} lines (task limit <700).");
    }

    [Fact]
    public void Payment_directories_are_focused_one_port_each()
    {
        const string ns = "namespace Tooba.Payment.Infrastructure.Directories;";
        var directories = Path.Combine(PaymentRoot(), "Tooba.Payment.Infrastructure", "Directories");

        var expected = new (string File, string Type, string Port)[]
        {
            ("PaymentDirectory.cs", "PaymentDirectory", "IPaymentDirectory"),
            ("PaymentReconciliationDirectory.cs", "PaymentReconciliationDirectory", "IPaymentReconciliationDirectory"),
            ("PaymentAdminDirectory.cs", "PaymentAdminDirectory", "IPaymentAdminDirectory"),
            ("PaymentExpiryDirectory.cs", "PaymentExpiryDirectory", "IPaymentExpiryDirectory"),
        };

        var portInterfaces = new[]
        {
            "IPaymentDirectory", "IPaymentReconciliationDirectory", "IPaymentAdminDirectory", "IPaymentExpiryDirectory",
        };

        foreach (var (file, type, port) in expected)
        {
            var path = Path.Combine(directories, file);
            Assert.True(File.Exists(path), path);
            var text = File.ReadAllText(path);
            Assert.Contains(ns, text, StringComparison.Ordinal);
            var declarationStart = text.IndexOf($"public sealed class {type}", StringComparison.Ordinal);
            Assert.True(declarationStart >= 0, $"{file} missing class {type}");
            var body = text.IndexOf('{', declarationStart);
            var declaration = text[declarationStart..body];
            Assert.Contains($": {port}", declaration, StringComparison.Ordinal);
            foreach (var other in portInterfaces.Where(x => x != port))
            {
                Assert.DoesNotContain($", {other}", declaration, StringComparison.Ordinal);
                Assert.DoesNotContain($" : {other}", declaration, StringComparison.Ordinal);
            }
        }

        // No production class implements more than one of the four directory ports.
        var multiPort = AllProductionSources()
            .Select(x => (x.Path, Text: Regex.Match(x.Text, @"class\s+(\w+)\s*:\s*([^\{]+)").Groups[2].Value))
            .Where(x => x.Text.Length > 0)
            .Where(x => portInterfaces.Count(p => Regex.IsMatch(x.Text, $@"\b{p}\b")) > 1)
            .Select(x => x.Path)
            .ToArray();
        Assert.True(multiPort.Length == 0, "multi-port directory: " + string.Join("; ", multiPort));

        var module = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Infrastructure", "DependencyInjection", "PaymentModule.cs"));
        Assert.Contains("new PaymentDirectory(", module, StringComparison.Ordinal);
        Assert.Contains("new PaymentReconciliationDirectory(", module, StringComparison.Ordinal);
        Assert.Contains("new PaymentAdminDirectory(", module, StringComparison.Ordinal);
        Assert.Contains("new PaymentExpiryDirectory(", module, StringComparison.Ordinal);
        Assert.DoesNotContain("(PaymentDirectory)sp.GetRequiredService<IPaymentDirectory>()", module, StringComparison.Ordinal);
    }

    [Fact]
    public void Payment_directories_have_no_dumping_ground_and_stay_under_size_limit()
    {
        var directories = Path.Combine(PaymentRoot(), "Tooba.Payment.Infrastructure", "Directories");
        foreach (var banned in new[] { "Common", "Helpers", "Utils", "Manager" })
        {
            Assert.False(Directory.Exists(Path.Combine(directories, banned)), banned);
        }

        var sharedFiles = Directory.Exists(Path.Combine(directories, "Shared"))
            ? Directory.GetFiles(Path.Combine(directories, "Shared"), "*.cs").Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray()
            : [];
        Assert.Equal(new[] { "PaymentActorAccess.cs", "PaymentUnpaidTimeoutAssigner.cs" }, sharedFiles);

        foreach (var file in Directory.GetFiles(directories, "*.cs", SearchOption.AllDirectories))
        {
            var lines = File.ReadAllText(file).Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).Length;
            Assert.True(lines < 800, $"{Path.GetFileName(file)} has {lines} lines");
        }
    }

    [Fact]
    public void Payment_application_is_capability_first_with_no_technical_axis_root()
    {
        var applicationRoot = Path.Combine(PaymentRoot(), "Tooba.Payment.Application");
        var rootFolders = Directory.GetDirectories(applicationRoot)
            .Select(Path.GetFileName!)
            .Where(name => name is not ("bin" or "obj" or "artifacts") && !name.StartsWith('.'))
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(AllowedApplicationFolders.OrderBy(x => x, StringComparer.Ordinal).ToArray(), rootFolders);

        // The technical request axes must never be the PRIMARY organization of the Application tree.
        foreach (var banned in new[] { "Commands", "Queries", "Orchestration" })
        {
            Assert.False(Directory.Exists(Path.Combine(applicationRoot, banned)),
                $"technical-axis-first Application/{banned} must not return");
        }

        // Capabilities are capability-first: each capability folder holds its own technical axes.
        foreach (var capability in AllowedApplicationCapabilityFolders)
        {
            var capabilityRoot = Path.Combine(applicationRoot, capability);
            Assert.True(Directory.Exists(capabilityRoot), capability);
            var subFolders = Directory.GetDirectories(capabilityRoot)
                .Select(Path.GetFileName!)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray();
            Assert.NotEmpty(subFolders);
            foreach (var sub in subFolders)
            {
                Assert.Contains(sub, AllowedCapabilitySubFolders);
            }
        }

        // Shared structural folders at the Application root carry cross-capability collaborators only.
        foreach (var shared in AllowedApplicationSharedFolders)
        {
            Assert.True(Directory.Exists(Path.Combine(applicationRoot, shared)), shared);
        }
    }

    [Fact]
    public void Payment_has_no_single_file_use_case_leaf_folders()
    {
        // Hard rule: a folder that exists only to wrap ONE production source file and is named after a
        // single Command/Query/UseCase is OVER_FOLDERED. Count source files, not declared types.
        var applicationRoot = Path.Combine(PaymentRoot(), "Tooba.Payment.Application");
        var offenders = new List<string>();
        foreach (var dir in Directory.EnumerateDirectories(applicationRoot, "*", SearchOption.AllDirectories))
        {
            var normalized = dir.Replace('\\', '/');
            if (normalized.Contains("/bin/", StringComparison.Ordinal)
                || normalized.Contains("/obj/", StringComparison.Ordinal)
                || normalized.Contains("/artifacts/", StringComparison.Ordinal))
            {
                continue;
            }

            var files = Directory.GetFiles(dir, "*.cs", SearchOption.TopDirectoryOnly);
            if (files.Length != 1)
            {
                continue;
            }

            var folderName = Path.GetFileName(dir);
            var fileName = Path.GetFileNameWithoutExtension(files[0]);
            // A use-case-named folder wrapping exactly one request source file is the defect.
            if (string.Equals(folderName, fileName, StringComparison.Ordinal))
            {
                offenders.Add(Path.GetRelativePath(applicationRoot, dir).Replace('\\', '/'));
            }
        }

        Assert.True(offenders.Count == 0,
            "single-file use-case leaf folders (OVER_FOLDERED): " + string.Join(", ", offenders));
    }

    [Fact]
    public void Payment_application_request_sources_are_colocated_on_capability_axes()
    {
        var applicationRoot = Path.Combine(PaymentRoot(), "Tooba.Payment.Application");

        var expected = new (string Capability, string Axis, string[] Files)[]
        {
            ("Admin", "Commands", [
                "ConfirmAdminDepositCommand.cs", "CreatePaymentMethodCommand.cs", "ReconcileAdminPaymentCommand.cs",
                "RejectAdminDepositCommand.cs", "UpdatePaymentMethodCommand.cs"]),
            ("Admin", "Models", ["AdminPaymentGridDtos.cs", "PaymentMethodAdminDtos.cs"]),
            ("Admin", "Queries", ["GetAdminPaymentQuery.cs", "ListPaymentMethodsQuery.cs", "QueryAdminPaymentsGridQuery.cs"]),
            ("Admin", "Validators", [
                "ConfirmAdminDepositCommandValidator.cs", "GetAdminPaymentQueryValidator.cs",
                "PaymentMethodCommandValidators.cs", "QueryAdminPaymentsGridQueryValidator.cs", "ReconcileAdminPaymentCommandValidator.cs",
                "RejectAdminDepositCommandValidator.cs"]),
            ("Storefront", "Commands", [
                "CompleteSandboxPaymentCommand.cs", "InitiateStorefrontPaymentCommand.cs",
                "RetryManualPaymentCommand.cs", "RetryUnpaidPaymentCommand.cs",
                "SubmitManualPaymentEvidenceCommand.cs", "UploadManualPaymentProofCommand.cs"]),
            ("Storefront", "Queries", [
                "GetStorefrontPaymentQuery.cs", "GetStorefrontPaymentSandboxContextQuery.cs",
                "GetStorefrontWalletQuoteQuery.cs", "ListStorefrontPaymentMethodsQuery.cs"]),
            ("Storefront", "Validators", [
                "CompleteSandboxPaymentCommandValidator.cs", "GetStorefrontPaymentQueryValidator.cs",
                "GetStorefrontPaymentSandboxContextQueryValidator.cs", "GetStorefrontWalletQuoteQueryValidator.cs",
                "InitiateStorefrontPaymentCommandValidator.cs", "RetryManualPaymentCommandValidator.cs",
                "RetryUnpaidPaymentCommandValidator.cs", "SubmitManualPaymentEvidenceCommandValidator.cs",
                "UploadManualPaymentProofCommandValidator.cs"]),
            ("Storefront", "Models", ["StorefrontPaymentDtos.cs"]),
            ("Storefront", "Orchestration", ["GlobalUsings.cs", "PaymentMethodAvailability.cs", "StorefrontPaymentOrchestrator.cs"]),
            ("Webhooks", "Commands", ["ProcessPaymentWebhookCommand.cs"]),
            ("Webhooks", "Validators", ["ProcessPaymentWebhookCommandValidator.cs"]),
            ("Reconciliation", "Commands", ["ReconcileStalePaymentsCommand.cs"]),
        };

        foreach (var (capability, axis, files) in expected)
        {
            var axisRoot = Path.Combine(applicationRoot, capability, axis);
            Assert.True(Directory.Exists(axisRoot), $"{capability}/{axis}");
            var actual = Directory.GetFiles(axisRoot, "*.cs")
                .Select(Path.GetFileName!)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(files.OrderBy(x => x, StringComparer.Ordinal).ToArray(), actual);
            // Requests are colocated directly on the axis — no per-use-case child folder remains.
            Assert.Empty(Directory.GetDirectories(axisRoot));
        }

        var shared = new (string Folder, string[] Files)[]
        {
            ("Composition", ["PaymentOperation.cs"]),
            ("Models", ["PaymentGatewayActorContext.cs", "PaymentGatewayOutcomes.cs"]),
            ("Ports", [
                "CommerceHoldPolicyPorts.cs", "PaymentDirectoryPorts.cs", "PaymentMethodPorts.cs", "PaymentQueryPorts.cs",
                "PaymentStorefrontBoundaryPorts.cs", "PaymentWebhookPorts.cs"]),
            ("Validators", ["PaymentFluentRules.cs", "PaymentValidationCodes.cs"]),
        };
        foreach (var (folder, files) in shared)
        {
            var actual = Directory.GetFiles(Path.Combine(applicationRoot, folder), "*.cs")
                .Select(Path.GetFileName!)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(files.OrderBy(x => x, StringComparer.Ordinal).ToArray(), actual);
        }
    }

    private static void AssertNoRootDump(string project, string[] allowedFolders)
    {
        var root = Path.Combine(PaymentRoot(), project);
        var rootCs = Directory.EnumerateFiles(root, "*.cs", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .Where(name => name is not null
                           && !name.EndsWith("EndpointModule.cs", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        Assert.True(rootCs.Length == 0, $"{project} root dumping-ground: " + string.Join(", ", rootCs));
        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            var name = Path.GetFileName(dir);
            if (name is "bin" or "obj" or "artifacts" || name.StartsWith('.')) continue;
            Assert.Contains(name, allowedFolders);
        }
    }

    [Fact]
    public void Payment_root_allowlists_and_forbidden_root_files_are_enforced()
    {
        // W1: stable Payment codes moved to the Contracts error home (single source of truth).
        Assert.True(File.Exists(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Contracts", "Errors", "PaymentErrorCodes.cs")));
        Assert.True(File.Exists(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Contracts", "Errors", "PaymentErrorResourceSet.cs")));
        Assert.False(File.Exists(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Application", "Errors", "PaymentErrorCodes.cs")),
            "Application/Errors/PaymentErrorCodes.cs duplicate home must not resurrect");
        Assert.False(File.Exists(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Application", "Errors", "PaymentExceptionMapper.cs")),
            "legacy PaymentExceptionMapper must not resurrect");

        var expected = new (string Project, string[] Allowlist, string[] Forbidden)[]
        {
            ("Tooba.Payment.Application", [], [
                "PaymentContracts.cs", "PaymentHandlers.cs", "PaymentRequests.cs",
                "PaymentQueries.cs", "PaymentQueryHandlers.cs", "StorefrontPaymentOrchestrator.cs",
                "PaymentErrorCodes.cs",
            ]),
            ("Tooba.Payment.Endpoints", ["PaymentEndpointModule.cs"], [
                "PaymentStorefrontEndpoints.cs", "PaymentAdminEndpoints.cs", "PaymentWebhookEndpoints.cs",
                "IPaymentStorefrontAuthorizer.cs", "IPaymentAdminAuthorizer.cs",
                "IPaymentAdminGridQueryNormalizer.cs", "PaymentErrorCatalogContributor.cs",
                "PaymentErrorResources.cs", "PaymentEndpointLocalizer.cs",
            ]),
            ("Tooba.Payment.Infrastructure", [], [
                "PaymentModule.cs", "PaymentDbContext.cs", "PaymentDirectory.cs",
                "PaymentAdminDirectory.cs", "PaymentReconciliationDirectory.cs",
                "PaymentExpiryDirectory.cs", "PaymentEvents.cs", "PaymentOutboxRegistration.cs",
                "PaymentReconciliationWorker.cs", "PaymentReconciliationOptions.cs",
                "PaymentGatewayRegistry.cs",
            ]),
        };

        foreach (var (project, allowlist, forbidden) in expected)
        {
            var root = Path.Combine(PaymentRoot(), project);
            var actual = Directory.GetFiles(root, "*.cs", SearchOption.TopDirectoryOnly)
                .Select(Path.GetFileName!)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(allowlist.OrderBy(x => x, StringComparer.Ordinal).ToArray(), actual);

            foreach (var file in forbidden)
            {
                Assert.False(File.Exists(Path.Combine(root, file)), $"{project} forbidden root file {file}");
            }
        }
    }

    [Fact]
    public void Payment_rejects_namespace_alias_workarounds_and_foreign_global_aliases()
    {
        // Only the narrowly justified Orchestration self-namespace import may exist as a global using;
        // any other/foreign global alias, or a type-forwarding/compat shim, must fail.
        var globalUsingsFiles = Directory.EnumerateFiles(PaymentRoot(), "GlobalUsings*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(p => Path.GetRelativePath(RepoRoot(), p).Replace('\\', '/'))
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new[] { "src/backend/Modules/Payment/Tooba.Payment.Application/Storefront/Orchestration/GlobalUsings.cs" },
            globalUsingsFiles);

        var globalUsings = File.ReadAllText(Path.Combine(
            PaymentRoot(), "Tooba.Payment.Application", "Storefront", "Orchestration", "GlobalUsings.cs"));
        var aliases = Regex.Matches(globalUsings, @"global\s+using\s+([\w.]+)\s*;")
            .Select(m => m.Groups[1].Value)
            .ToArray();
        Assert.Equal(new[] { "Tooba.Payment.Application.Storefront.Orchestration" }, aliases);
        Assert.DoesNotContain("=", globalUsings, StringComparison.Ordinal);
        Assert.DoesNotContain("Tooba.Payment.Infrastructure", globalUsings, StringComparison.Ordinal);
        Assert.DoesNotContain("Tooba.Host", globalUsings, StringComparison.Ordinal);

        // No production type-forwarding/compatibility shim may preserve an old Payment path.
        Assert.DoesNotContain(AllProductionSources(), x => x.Text.Contains("TypeForwardedTo", StringComparison.Ordinal));
        Assert.DoesNotContain(
            AllProductionSources(),
            x => x.Text.Contains("namespace Tooba.Payment.Application;\n", StringComparison.Ordinal)
                && x.Path.Contains("Orchestration", StringComparison.Ordinal));

        // A foreign-module global alias anywhere in Payment production must fail.
        var foreignGlobalAlias = AllProductionSources()
            .Where(x => Regex.IsMatch(x.Text, @"global\s+using\s+Tooba\.(Order|Media|Inventory|Wallet|Cart|Offer)\.[\w.]*(Application|Infrastructure|Domain)"))
            .Select(x => x.Path)
            .ToArray();
        Assert.True(foreignGlobalAlias.Length == 0, "foreign global alias: " + string.Join("; ", foreignGlobalAlias));
    }

    private static void AssertExactPathNamespaceAlignment(string projectFolder, string nsPrefix)
    {
        var root = Path.Combine(PaymentRoot(), projectFolder);
        var rootFull = Path.GetFullPath(root);
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var normalized = file.Replace('\\', '/');
            if (normalized.Contains("/bin/", StringComparison.Ordinal) || normalized.Contains("/obj/", StringComparison.Ordinal))
            {
                continue;
            }

            // EF generated migrations/model snapshot keep their legitimate migrations namespace exemption.
            if (normalized.Contains("/Migrations/", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("ModelSnapshot.cs", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var relative = Path.GetRelativePath(rootFull, file).Replace('\\', '/');
            var fileName = Path.GetFileName(relative);

            // Global using files aggregate imports and declare no namespace by design; they are
            // allowed only as the narrow Orchestration self-namespace import (see the alias guard).
            if (fileName.StartsWith("GlobalUsings", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dir = Path.GetDirectoryName(relative)?.Replace('\\', '/');
            var expected = string.IsNullOrEmpty(dir)
                ? nsPrefix
                : nsPrefix + "." + dir.Replace('/', '.');
            var text = File.ReadAllText(file);
            var match = Regex.Match(text, @"^namespace\s+([\w.]+)", RegexOptions.Multiline);
            if (!match.Success)
            {
                violations.Add($"{relative}: no namespace");
                continue;
            }

            // Exact equality only: a name that merely starts with the expected prefix is a violation.
            if (!string.Equals(match.Groups[1].Value, expected, StringComparison.Ordinal))
            {
                violations.Add($"{relative}: ns={match.Groups[1].Value} expected={expected}");
            }
        }

        Assert.True(violations.Count == 0, string.Join("\n", violations));
    }

    private static IEnumerable<(string Path, string Text)> AllProductionSources() =>
        Sources("Tooba.Payment.Domain")
            .Concat(Sources("Tooba.Payment.Application"))
            .Concat(Sources("Tooba.Payment.Contracts"))
            .Concat(Sources("Tooba.Payment.Infrastructure"))
            .Concat(Sources("Tooba.Payment.Endpoints"));

    private static IEnumerable<(string Path, string Text)> Sources(string projectFolder)
    {
        var root = Path.Combine(PaymentRoot(), projectFolder);
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var n = file.Replace('\\', '/');
            if (n.Contains("/bin/", StringComparison.Ordinal) || n.Contains("/obj/", StringComparison.Ordinal))
                continue;
            if (n.Contains("/Migrations/", StringComparison.OrdinalIgnoreCase) || n.EndsWith("ModelSnapshot.cs", StringComparison.OrdinalIgnoreCase))
                continue;
            yield return (Path.GetRelativePath(RepoRoot(), file), File.ReadAllText(file));
        }
    }

    private static IReadOnlyList<string> ProjectRefs(string projectFolder)
    {
        var csproj = Path.Combine(PaymentRoot(), projectFolder, projectFolder + ".csproj");
        var doc = XDocument.Load(csproj);
        return doc.Descendants("ProjectReference")
            .Select(x => (string?)x.Attribute("Include") ?? string.Empty)
            .Where(x => x.Length > 0)
            .ToArray();
    }
}


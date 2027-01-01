using Tooba.Pricing.Contracts;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Infrastructure.CustomerAudience;
using Tooba.Promotion.Infrastructure.Messaging;
using Tooba.Promotion.Infrastructure.Adapters;
using Tooba.Promotion.Infrastructure.Queries;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Merchandising;
using Tooba.Promotion.Contracts.Merchandising;
using Tooba.Promotion.Contracts.Checkout;
using Tooba.Promotion.Application.Checkout;
using Tooba.Promotion.Application.Merchandising.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tooba.BuildingBlocks;
using Tooba.ModuleContracts;
using Tooba.Persistence;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.DependencyInjection;

/// <summary>
/// ماژول Promotion: تعریف و ارزیابی تخفیف جدا از Pricing و Tax.
/// </summary>
public sealed class PromotionModule : IToobaModule
{
    /// <inheritdoc />
    public string Name => "Promotion";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        services.AddSingleton<IOutboxModuleRegistration, PromotionOutboxRegistration>();
        services.AddScoped<IPromotionUseCaseGuard, OpenPromotionUseCaseGuard>();
        services.AddScoped<IPromotionRedemptionLedger, DeferredPromotionRedemptionLedger>();
        services.AddScoped<IPromotionDirectory, PromotionDirectory>();
        services.AddScoped<IPromotionAuthoringDraftStore, PromotionAuthoringDraftStore>();
        services.AddScoped<IPromotionCampaignDraftStore, PromotionCampaignDraftStore>();
        services.AddScoped<IPromotionCampaignGridReader, PromotionCampaignGridReader>();
        services.AddScoped<ICampaignParticipationStore, CampaignParticipationStore>();
        services.AddScoped<ICampaignParticipationRosterDirectory, CampaignParticipationRosterDirectory>();
        services.AddScoped<CampaignContractStore>();
        services.AddScoped<ICampaignContractStore>(sp => sp.GetRequiredService<CampaignContractStore>());
        services.AddScoped<ICampaignEligibilityRecovery>(sp => sp.GetRequiredService<CampaignContractStore>());
        services.AddScoped<ICampaignWorkspaceTransaction, CampaignWorkspaceTransaction>();
        services.AddScoped<ICampaignCustomerEditStore, CampaignCustomerEditStore>();
        services.AddScoped<ICampaignCustomerMatchingSource, CampaignCustomerMatchingSource>();
        services.AddScoped<IPromotionConditionTreeStore, PromotionConditionTreeStore>();
        services.AddScoped<IPromotionConditionMembershipStore, PromotionConditionMembershipStore>();
        services.AddScoped<IBenefitOfferSelectionStore, BenefitOfferSelectionStore>();
        services.AddScoped<IPromotionItemScopeSelectionStore, ItemScopeSelectionStore>();
        services.AddScoped<IPromotionItemScopeResolver, ItemScopeResolver>();
        services.AddScoped<IPromotionDirectReferenceAdmission, PromotionDirectReferenceAdmission>();
        services.AddScoped<IPromotionScalarReferenceAdmission, PromotionScalarReferenceAdmission>();
        services.AddScoped<IPromotionReferenceSetAdmission, PromotionReferenceSetAdmission>();
        services.AddScoped<IPromotionCandidateSource, ScopedPromotionCandidateSource>();
        services.AddSingleton<CampaignEligibilityLoadCoordinator>(_ => new CampaignEligibilityLoadCoordinator());
        services.AddScoped<CampaignEligibilitySnapshotReader>();
        services.AddScoped<CampaignEconomicPublicationReader>();
        services.AddScoped<CampaignEconomicPolicyRevocationStore>();
        services.AddScoped<IEligibilityContextFactSource, CampaignHistoryFactSource>();
        services.AddScoped<IEligibilityContextFactSource, CampaignSelectionFactSource>();
        services.AddScoped<IEligibilityContextFactSource, CampaignTimeFactSource>();
        services.AddScoped<CampaignPurchaseFactReader>();
        services.AddScoped<CampaignBundlePurchaseFactReader>();
        services.AddScoped<CampaignCartEligibilityReader>();
        services.AddScoped<ICampaignCartEligibilityReader>(sp => sp.GetRequiredService<CampaignCartEligibilityReader>());
        services.AddScoped<ICampaignCardAssessmentReader>(sp => sp.GetRequiredService<CampaignCartEligibilityReader>());
        services.AddSingleton<CampaignRewardLoadCoordinator>(_ => new CampaignRewardLoadCoordinator());
        services.AddSingleton(CampaignRewardEvaluationSettings.FromConfiguration(configuration));
        services.AddScoped<CampaignRewardSnapshotReader>();
        services.AddScoped<CampaignRewardGiftTermsReader>();
        services.AddScoped<CampaignRewardSupplyReader>();
        services.AddScoped<CampaignRewardPartnerReader>();
        services.AddScoped<CampaignRewardFactsReader>();
        services.AddScoped<CampaignRewardSetPriceProofReader>();
        services.AddScoped<CampaignRewardEconomicBundleProofReader>();
        services.AddScoped<CampaignRewardBatchReader>();
        services.AddScoped<ICampaignRewardBatchReader>(sp => sp.GetRequiredService<CampaignRewardBatchReader>());
        services.AddScoped<ICampaignFullRewardBatchReader>(sp => sp.GetRequiredService<CampaignRewardBatchReader>());
        services.AddScoped<ICampaignRewardGiftChoiceBatchReader>(sp => sp.GetRequiredService<CampaignRewardBatchReader>());
        services.AddScoped<CampaignCustomerMembershipDirectory>();
        services.AddScoped<ICampaignCustomerMembershipAdmission>(sp => sp.GetRequiredService<CampaignCustomerMembershipDirectory>());
        services.AddScoped<ICampaignCustomerTargetingSource>(sp => sp.GetRequiredService<CampaignCustomerMembershipDirectory>());
        services.AddScoped<ICampaignCustomerEligibilityFactory>(sp => sp.GetRequiredService<CampaignCustomerMembershipDirectory>());
        services.AddScoped<IPromotionEvaluator>(sp => sp.GetRequiredService<IPromotionDirectory>());
        services.AddScoped<ICheckoutPromotionPort, CheckoutPromotionAdapter>();
        services.AddScoped<Tooba.Promotion.Contracts.Checkout.V2.IPromotionEvaluationV2, PromotionEvaluationV2Adapter>();
        services.AddScoped<IPromotionQuoteReader, PromotionQuoteReader>();
        services.AddScoped<ICampaignHypotheticalScenarioReader, PromotionHypotheticalScenarioReader>();
        services.AddScoped<Tooba.Promotion.Contracts.Checkout.V2.IPromotionQuoteV2, PromotionQuoteV2Adapter>();
        services.AddScoped<IPromotionCheckoutOwnershipReader, PromotionCheckoutOwnershipReader>();
        services.AddScoped<IPromotionClaimAuthorizer, OrderPromotionClaimAuthorizer>();
        // Internal handoff; no new hold without exactly one genuine full owner facts producer.
        services.AddScoped<PromotionReserveExecutor>();
        services.AddScoped<PromotionTerminalOwnerAuthority>();
        services.AddScoped<PromotionTerminalExecutor>();
        services.AddScoped<PromotionTerminalClaimUseCases>();
        services.AddScoped<IPromotionTerminalClaimOperations>(sp => sp.GetRequiredService<PromotionTerminalClaimUseCases>());
        services.AddScoped<IPromotionReserveClaimOperation, PromotionClaimReserveUseCase>();
        services.AddScoped<Tooba.Promotion.Contracts.Checkout.V2.IPromotionClaimsV2, PromotionClaimsV2Adapter>();
        services.AddScoped<Tooba.Promotion.Contracts.Checkout.V2.IPromotionClaimAllocationsV2, PromotionClaimAllocationsV2Reader>();
        // Internal protected operations deny without exactly one authorized owner/rate/key provider.
        services.AddScoped<CampaignAuthenticatedCartFence>();
        services.AddScoped<ICampaignAcceptedPlanFactsReader, CampaignAcceptedPlanFactsReader>();
        services.AddScoped<ICampaignAcceptedOwnerFactsAssembler, PromotionOwnerAcceptedFactsAssembler>();
        services.AddScoped<IPromotionCouponAttemptRateBoundary, PromotionCouponAttemptRateBoundary>();
        services.AddScoped<IPromotionCouponKeyAuthority, PromotionCouponMountedKeyAuthority>();
        services.AddScoped<PromotionProtectedCouponUseCase>();
        services.AddScoped<IPromotionCouponApplyOperation, PromotionCouponApplyOperation>();
        services.AddScoped<IPromotionCouponReferenceReader, PromotionCouponReferenceReader>();
        services.AddScoped<PromotionOwnerApprovalProjection>();
        services.AddScoped<PromotionOwnerPolicyCatalog>();
        services.AddScoped<PromotionOwnerGateCatalog>();
        services.AddScoped<PromotionFinancialSubjectAuthority>();
        services.AddScoped<PromotionCouponNetworkPartition>();
        services.AddScoped<IPromotionCouponAccessAuthority, PromotionOwnerCouponAccessAuthority>();
        services.AddScoped<IPromotionCouponAdministrationAuthority, PromotionOwnerCouponAdministrationAuthority>();
        services.AddScoped<PromotionCouponAdministratorPermission>();
        services.AddScoped<PromotionCouponAdministration>();
        services.AddScoped<PromotionClaimRecoveryReader>();
        services.AddScoped<PromotionExpiryScanner>();
        services.AddScoped<PromotionExpiryWorkerAuthority>();
        services.AddScoped<Tooba.Order.Contracts.Storefront.IOrderPromotionExpiryWorkerAuthority>(sp => sp.GetRequiredService<PromotionExpiryWorkerAuthority>());
        services.AddScoped<PromotionExpiryReaper>();
        services.AddScoped<PromotionReconciliationStopStore>();
        services.AddScoped<PromotionReconciliationReader>();
        services.AddScoped<PromotionReconciliationRunner>();
        services.AddScoped<PromotionAcceptedReserveV2Adapter>();
        services.AddScoped<Tooba.Promotion.Contracts.Checkout.V2.IPromotionAcceptedReserveV2>(
            sp => sp.GetRequiredService<PromotionAcceptedReserveV2Adapter>());
        services.AddScoped<IPromotionShadowComparisonReader>(sp => sp.GetRequiredService<PromotionAcceptedReserveV2Adapter>());
        services.AddScoped<Tooba.Promotion.Contracts.Checkout.V2.IPromotionShadowComparisonV2, PromotionShadowComparisonV2Adapter>();
        services.AddScoped<IMerchandisingCampaignDirectory, MerchandisingCampaignDirectory>();
        services.AddScoped<IMerchandisingCampaignQuery, MerchandisingCampaignQuery>();
        services.AddScoped<IMerchandisingStoreScope, MerchandisingStoreScope>();
        services.AddScoped<IMerchandisingCampaignAdminComposer, MerchandisingCampaignAdminComposer>();
        services.AddScoped<CampaignCartPriceAuthority>();
        services.AddScoped<ICampaignCartPriceAuthority>(sp => sp.GetRequiredService<CampaignCartPriceAuthority>());
        services.AddScoped<IPromotionSchemaMigrator, Adapters.PromotionSchemaMigrator>();
        services.AddScoped<Tooba.Promotion.Contracts.Checkout.IOfferPromotionReferenceReader, Tooba.Promotion.Infrastructure.Adapters.OfferPromotionReferenceReader>();
        services.AddModuleSchemaMigrator("Promotion", ModuleSchemaMigrationOrder.Promotion, (sp, ct) => sp.GetRequiredService<IPromotionSchemaMigrator>().MigrateAsync(ct));
        services.AddModuleSchemaMigrationStep(
            "Promotion",
            ModuleSchemaMigrationOrder.Promotion,
            static (sp, ct) => PromotionDevelopmentSeed.EnsureAsync(sp, ct));
        services.AddDbContext<PromotionDbContext>((sp, options) =>
        {
            var connectionString = ToobaNpgsql.ResolveForContext(
                sp.GetRequiredService<ICurrentCommerceContext>(),
                sp.GetRequiredService<IDatabaseConnectionResolver>());
            ToobaNpgsql.ConfigureModuleContext(
                options,
                connectionString,
                PromotionDbContext.Schema,
                typeof(PromotionDbContext));
            // Admit every new Offer reference through its owning authority before local persistence.
            // Resolve lazily: configuring this module's DbContext must not open a foreign context.
            options.AddInterceptors(new DurableReferenceAdmissionInterceptor(
                (id, ct) => sp.GetRequiredService<Tooba.Offer.Contracts.Ports.IOfferReferenceProtection>().ProtectAsync(id, ct),
                () => new SemanticException(new SemanticError(Tooba.Offer.Contracts.Errors.OfferErrorCodes.NotFound)),
                new ReferenceAdmissionField(typeof(Tooba.Promotion.Domain.Aggregates.PromotionDefinition), nameof(Tooba.Promotion.Domain.Aggregates.PromotionDefinition.OfferId)),
                new ReferenceAdmissionField(typeof(Tooba.Promotion.Domain.Merchandising.MerchandisingCampaignOffer), nameof(Tooba.Promotion.Domain.Merchandising.MerchandisingCampaignOffer.SellerOfferId))));
            options.AddInterceptors(sp.GetRequiredService<OutboxSaveChangesInterceptor>());
        });
    }
}

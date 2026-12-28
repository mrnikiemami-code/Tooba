namespace Tooba.Promotion.Infrastructure.Directories;

// Internal fault diagnostics for trusted-context and source integrity violations.
// These are not HTTP/domain outcome codes: retain InvalidOperationException and
// the original fail-closed error boundary, never surface a technical diagnostic to users.
internal static class EligibilityInvariantDiagnostics
{
    internal const string BundleCommerceChanged = "promotion.bundle.commerce_changed";
    internal const string BundleCommerceScopeInvalid = "promotion.bundle.commerce_scope_invalid";
    internal const string BundleCommerceUnresolved = "promotion.bundle.commerce_unresolved";
    internal const string CartCommerceChangedCards = "promotion.cart.commerce_changed_cards";
    internal const string CartCommerceChangedEvaluation = "promotion.cart.commerce_changed_evaluation";
    internal const string CartCommerceChangedVerification = "promotion.cart.commerce_changed_verification";
    internal const string CartCommerceUnresolved = "promotion.cart.commerce_unresolved";
    internal const string EligibilityCommerceChangedDiscovery = "promotion.eligibility.commerce_changed_discovery";
    internal const string EligibilityCommerceChangedEvaluation = "promotion.eligibility.commerce_changed_evaluation";
    internal const string EligibilityCommerceChangedVerification = "promotion.eligibility.commerce_changed_verification";
    internal const string EligibilityCommerceContextUnresolved = "promotion.eligibility.commerce_context_unresolved";
    internal const string HistoryCommerceUnresolved = "promotion.history.commerce_unresolved";
    internal const string PurchaseCatalogIdentityInvalid = "promotion.purchase.catalog_identity_invalid";
    internal const string PurchaseCommerceChangedCardReads = "promotion.purchase.commerce_changed_card_reads";
    internal const string PurchaseCommerceChangedPurchaseFacts = "promotion.purchase.commerce_changed_purchase_facts";
    internal const string PurchaseCommerceScopeInvalid = "promotion.purchase.commerce_scope_invalid";
    internal const string PurchaseCommerceUnresolved = "promotion.purchase.commerce_unresolved";
    internal const string PurchaseCurrencyUnresolved = "promotion.purchase.currency_unresolved";
    internal const string PurchaseEffectiveQuantityInvalid = "promotion.purchase.effective_quantity_invalid";
    internal const string PurchaseMarketUnresolved = "promotion.purchase.market_unresolved";
    internal const string PurchaseOfferIdentityInvalid = "promotion.purchase.offer_identity_invalid";
    internal const string RecoveryCommerceChanged = "promotion.recovery.commerce_changed";
    internal const string RecoveryCommerceUnresolved = "promotion.recovery.commerce_unresolved";
    internal const string SelectionCommerceChanged = "promotion.selection.commerce_changed";
    internal const string SelectionCommerceUnresolved = "promotion.selection.commerce_unresolved";
    internal const string TimeCommerceChanged = "promotion.time.commerce_changed";
    internal const string TimeCommerceUnresolved = "promotion.time.commerce_unresolved";
    internal const string RewardFinalFenceMissingIdentity = "promotion.reward.final_fence_missing_identity";
    internal const string RewardFinalFenceRequiresRelationalSnapshot = "promotion.reward.final_fence_requires_relational_snapshot";
    internal const string RewardFinalFenceExistingTransaction = "promotion.reward.final_fence_existing_transaction";
    internal const string RewardGiftContextChanged = "promotion.reward.gift_context_changed";
    internal const string RewardSnapshotContextUnresolved = "promotion.reward.snapshot_context_unresolved";
    internal const string RewardSnapshotContextChanged = "promotion.reward.snapshot_context_changed";
    internal const string RewardResourceSettingInvalidPrefix = "promotion.reward.resource_setting_invalid:";
}

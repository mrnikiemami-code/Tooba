/**
 * Public boundary for admin promotions supervision capability.
 */
export { AdminPromotionsScreen } from "./components/promotions-screen.tsx";
export {
  loadAdminPromotions,
  deactivateAdminPromotion,
  mapAdminPromotions,
  type AdminPromotionRow,
} from "./api/promotions-api.ts";

export { loadPromotionReferencePage, mapPromotionReferencePage, PROMOTION_REFERENCE_PAGE_SIZE, type PromotionReferencePage, type PromotionPagedReferenceKind, type PromotionReferenceRequest, type PromotionReferenceRow } from "./api/condition-reference-api.ts";
export { CampaignCatalogReferencePicker, type CampaignCatalogReferencePickerProps } from "./components/campaign-catalog-reference-picker.tsx";
export { giftSides, useReplacementTitles, type GiftTitle } from "./approved/use-replacement-titles.ts";

export { CampaignCustomerMultiSelect, type CampaignCustomerMultiSelectProps } from "./components/campaign-customer-multi-select.tsx";
export { CampaignCustomerSelectionReview } from "./components/campaign-customer-selection-review.tsx";
export { createCampaignCustomerSelectionApi, campaignCustomerPath, type CampaignCustomerScope, type CampaignCustomerCommitted } from "./api/campaign-customer-selection-api.ts";
export { createAdminCampaignCustomerRequest, createScopedCampaignCustomerRequest } from "./api/campaign-customer-request.ts";
export type { CampaignCustomerSelectionCommit } from "./api/campaign-customer-selection-adapter.ts";

export { createCampaignCustomerTreeApi, type CampaignCustomerTreeDefinition, type CampaignCustomerTreeNode, type CampaignCustomerTreeReceipt, type CampaignCustomerTreeSnapshot } from "./api/campaign-customer-tree-api.ts";
export type { CampaignCustomerTreeScope } from "./api/campaign-customer-selection-api.ts";

export { CampaignCustomerTreeEditor, type CampaignCustomerTreeEditorProps } from "./components/campaign-customer-tree-editor.tsx";
export { CampaignCustomerTreeReview } from "./components/campaign-customer-tree-review.tsx";

export { CommercialCampaignWorkspace, type CommercialCampaignWorkspaceProps } from "./components/commercial-campaign-workspace.tsx";
export { CommercialCampaignAdminReview } from "./components/commercial-campaign-admin-review.tsx";
export { createCommercialCampaignApi, type CommercialCampaignDraft, type CommercialCampaignPage, type CommercialCampaignCreate } from "./api/commercial-campaign-api.ts";
export { createCampaignContractApi, campaignContractLifecycles, type CampaignContractLifecycle, type CampaignContractSnapshot, type CampaignContractDocument, type CampaignContractBenefitInput, type CampaignContractFundingPlanInput, type CampaignContractLimitsInput, type CampaignContractSaveInput, type CampaignContractTransitionInput, type CampaignContractTransitionResult } from "./api/campaign-contract-api.ts";
export { CampaignContractEditor, type CampaignContractEditorProps } from "./components/campaign-contract-editor.tsx";
export { CampaignContractWorkspace, type CampaignContractWorkspaceProps } from "./components/campaign-contract-workspace.tsx";
export { CampaignContractAdminScreen } from "./components/campaign-contract-admin-screen.tsx";
export { PartnerSearchSelect, type PartnerSearchSelectProps } from "./components/partner-search-select.tsx";
export { createPartnerReferenceApi, partnerReferenceLabel, partnerResolveBatches, PARTNER_REFERENCE_PAGE_SIZE, type PartnerReferenceRow, type PartnerReferencePage } from "./api/partner-reference-api.ts";
export { contractBudgetModes, contractClaimPolicies, contractFixedModes, contractFunderKinds, contractPartyTypes, contractPeriods, contractPlanModes, createContractDraftFromSnapshot, defaultContractAllocations, defaultContractDocument, defaultContractLimits, isEditableSingleBenefit, newContractBenefit, nextCampaignContractStatuses, normalizeContractDocumentForSave, validateContractDraftInput, type ContractDraft } from "./api/contract-draft.ts";

/** Typed selection ports for promotion authoring clients. */
export { ItemScopeRequestError, createItemScopeSelectionApi, queryItemScopeMatched, queryItemScopeSellerRoster, queryItemScopeBundlePrices, type ItemScopeBundlePriceRow, isItemScopeGuid, resolveItemScope, type ItemScopeProduct, type ItemScopeMatchedResult, type ItemScopeSellerRosterRow, type ItemScopeSellerRosterResult, type ItemScopeResolveResult, type ItemScopeSelectorPayload, type ItemScopeSpecPayload } from "./api/item-scope-api.ts";
export { createItemScopeSelectionAdapter, type ItemScopeSelectionCommit } from "./api/item-scope-adapter.ts";
export { BenefitOfferSelectionApiError, createBenefitOfferSelectionApi, type BenefitOfferSelectionRevalidation, type BenefitOfferSelectionScope } from "./api/benefit-offer-selection-api.ts";
export { createBenefitOfferSelectionAdapter, type BenefitOfferSelectionCommit } from "./api/benefit-offer-selection-adapter.ts";
export { resolvePreviewSelectionScope } from "./api/benefit-offer-selection-scope.ts";

export { OperationalPromotionWorkspace } from "./components/operational-promotion-workspace.tsx";
export { PromotionDesignPreviewScreen } from "./approved/design-preview-screen.tsx";
export type { PromotionWorkspaceController, WorkspaceListStatus, WorkspaceOpenResult, WorkspaceOpenStatus } from "./approved/workspace-controller.ts";
export { loadOperationalCatalog, type OperationalCatalogRuntime } from "./operational/operational-catalog.ts";
export { createPromotionWorkspaceController, loadOperationalCampaign, listOperationalCampaigns, createOperationalCampaign, saveOperationalCampaign, OperationalMappingError, type OperationalRuntime } from "./operational/operational-controller.ts";

export { ApprovedCatalogContext } from "./approved/catalog-context.tsx";
export { createApprovedCatalogSnapshot, catalogForScope, type ApprovedCatalogSnapshot, type CatalogLoad } from "./approved/catalog-snapshot.ts";
export type { PreviewOwnerContext } from "./approved/preview-basic.tsx";
export { PromotionPartnerRuntimeContext, usePromotionPartnerRuntime, operationalLane, type PromotionPartnerLane, type PartnerRuntime } from "./approved/partner-runtime-context.tsx";
export { loadSellerOfferCurrencies, loadSellerReferencePage, type SellerReferenceOptions } from "./api/seller-promotion-reference-api.ts";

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

export { loadPromotionReferencePage, mapPromotionReferencePage, PROMOTION_REFERENCE_PAGE_SIZE, type PromotionReferencePage, type PromotionPagedReferenceKind } from "./api/condition-reference-api.ts";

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

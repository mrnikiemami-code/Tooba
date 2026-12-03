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

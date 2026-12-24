/**
 * TOOBA-PROMOTION-P0 — barrel دادهٔ نمونهٔ پیش‌نمایش «مدیریت کمپین تخفیف».
 *
 * پیاده‌سازی به ماژول‌های هم‌بسته شکسته شده و همهٔ خروجی‌های عمومی قبلی از همین
 * مسیر دوباره صادر می‌شوند تا مصرف‌کننده‌های UI تغییری نبینند. این barrel تنها
 * جای اتصال دادهٔ نمونه به ارائهٔ مشترک تأییدشده است؛ مسیر عملیاتی آن را import نمی‌کند.
 */
import { configureApprovedCatalog, type ApprovedCatalogConfig } from "../../../../features/admin-promotions/approved/catalog.ts";
import {
  PREVIEW_BRANDS,
  PREVIEW_CATEGORIES,
  PREVIEW_CUSTOMER_GROUPS,
  PREVIEW_FIELD_OPTIONS,
  PREVIEW_MEMBERSHIP_LEVELS,
  PREVIEW_OFFERS,
  PREVIEW_ORGANIZATIONS,
  PREVIEW_SELLERS,
  previewFieldOptions,
  previewOffer,
  previewOfferChoicePage,
  previewSearchChoicePage,
} from "./preview-fixtures-catalog.ts";
import { PREVIEW_CARTS, previewCart } from "./preview-fixtures-carts.ts";
import { PREVIEW_CAMPAIGNS } from "./preview-fixtures-campaigns.ts";
import { PREVIEW_TEMPLATE_CONFIGS, previewEmptyCondition, previewTemplateSeed } from "./preview-fixtures-templates.ts";
import { PREVIEW_PATTERN_DEPENDENCIES, previewPatternDependency } from "./preview-fixtures-dependencies.ts";
import { previewOfferRows, previewOfferSelectorOptions } from "./preview-owner-offer-fixtures.ts";
import { createGiftDesignSampleAdapter } from "./preview-gift-design-samples.ts";

export const previewCatalogConfig: ApprovedCatalogConfig = {
  sellers: PREVIEW_SELLERS,
  membershipLevels: PREVIEW_MEMBERSHIP_LEVELS,
  customerGroups: PREVIEW_CUSTOMER_GROUPS,
  categories: PREVIEW_CATEGORIES,
  brands: PREVIEW_BRANDS,
  offers: PREVIEW_OFFERS,
  organizations: PREVIEW_ORGANIZATIONS,
  fieldOptions: PREVIEW_FIELD_OPTIONS,
  campaigns: PREVIEW_CAMPAIGNS,
  templateConfigs: PREVIEW_TEMPLATE_CONFIGS,
  patternDependency: previewPatternDependency,
  templateSeed: previewTemplateSeed,
  carts: PREVIEW_CARTS,
  cart: previewCart,
  offerRows: previewOfferRows,
  offerSelectorOptions: previewOfferSelectorOptions,
  giftDesignSampleAdapter: createGiftDesignSampleAdapter,
  operational: false,
};
// Preserve the legacy preview-only model/test API; mounted screens use their own snapshot.
configureApprovedCatalog(previewCatalogConfig);

export {
  PREVIEW_BRANDS,
  PREVIEW_CATEGORIES,
  PREVIEW_CUSTOMER_GROUPS,
  PREVIEW_FIELD_OPTIONS,
  PREVIEW_MEMBERSHIP_LEVELS,
  PREVIEW_OFFERS,
  PREVIEW_ORGANIZATIONS,
  PREVIEW_SELLERS,
  previewFieldOptions,
  previewOffer,
  previewOfferChoicePage,
  previewSearchChoicePage,
  PREVIEW_CARTS,
  previewCart,
  PREVIEW_CAMPAIGNS,
  PREVIEW_TEMPLATE_CONFIGS,
  previewEmptyCondition,
  previewTemplateSeed,
  PREVIEW_PATTERN_DEPENDENCIES,
  previewPatternDependency,
  previewOfferRows,
  previewOfferSelectorOptions,
  createGiftDesignSampleAdapter,
};
export * from "./preview-fixtures-catalog.ts";
export * from "./preview-fixtures-carts.ts";
export * from "./preview-fixtures-campaigns.ts";
export * from "./preview-fixtures-templates.ts";
export * from "./preview-fixtures-dependencies.ts";

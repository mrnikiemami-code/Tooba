/** Workspace-owned reference snapshot. Operational readers never mutate the preview catalog. */
import type { ApprovedCatalogConfig } from "./catalog.ts";
import type { PreviewCartFixture } from "./preview-model-cart.ts";

export function createApprovedCatalogSnapshot(config: ApprovedCatalogConfig) {
  const fieldOptions: NonNullable<ApprovedCatalogConfig["fieldOptions"]> = config.fieldOptions ?? {};
  const offers = config.offers ?? [];
  const carts = config.carts ?? [];
  const emptyCart: PreviewCartFixture = {
    id: "", titles: {}, lines: [], shippingCostMinor: 0, shippingMethod: "", paymentMethod: "",
    market: "", salesChannel: "", customerSegment: "", membershipTier: "", firstPurchase: false,
    lifetimeOrderCount: 0, lifetimeSpendMinor: 0, dayOfWeek: "", organizationPartyIds: [], couponCode: null,
  };
  const offerRows = config.offerRows ?? (() => []);
  return Object.freeze({
    operational: config.operational === true,
    PREVIEW_SELLERS: config.sellers ?? [],
    PREVIEW_MEMBERSHIP_LEVELS: config.membershipLevels ?? [],
    PREVIEW_CUSTOMER_GROUPS: config.customerGroups ?? [],
    PREVIEW_CATEGORIES: config.categories ?? [],
    PREVIEW_BRANDS: config.brands ?? [],
    PREVIEW_OFFERS: offers,
    PREVIEW_ORGANIZATIONS: config.organizations ?? [],
    PREVIEW_FIELD_OPTIONS: fieldOptions,
    PREVIEW_CAMPAIGNS: config.campaigns ?? [],
    PREVIEW_TEMPLATE_CONFIGS: config.templateConfigs ?? {},
    previewFieldOptions: (field: keyof typeof fieldOptions) => fieldOptions[field] ?? [],
    previewOffer: (id: string) => offers.find(row => row.id === id),
    previewPatternDependency: config.patternDependency ?? (() => null),
    previewTemplateSeed: config.templateSeed ?? (() => null),
    previewCart: config.cart ?? ((id: string) => carts.find(cart => cart.id === id) ?? emptyCart),
    previewOfferRows: offerRows,
    queryOfferRows: config.queryOfferRows ?? (async (search: string, page: number, locale: string) => {
      const term = search.trim().toLocaleLowerCase();
      const rows = offerRows(locale).filter(row => [row.productTitle, row.variantLabel, row.sellerName, row.sellerSku, row.marketLabel, row.priceLabel].some(value => value.toLocaleLowerCase().includes(term)));
      return { rows: rows.slice((page - 1) * 20, page * 20), total: rows.length };
    }),
    previewOfferSelectorOptions: config.offerSelectorOptions ?? (() => []),
    giftSelectionAdapter: config.giftSelectionAdapter?.() ?? null,
  });
}
export type ApprovedCatalogSnapshot = ReturnType<typeof createApprovedCatalogSnapshot>;

export type CatalogLoad<T> = {
  runtime: T;
  campaignId: string | null;
  catalog: ApprovedCatalogSnapshot | null;
  failed: boolean;
};

/** No previous runtime may render; campaign-scoped audience is hidden until that campaign's read resolves. */
export function catalogForScope<T>(loaded: CatalogLoad<T> | null, runtime: T | null, campaignId: string | null): ApprovedCatalogSnapshot | null {
  if (!runtime || !loaded || loaded.runtime !== runtime || !loaded.catalog) return null;
  const catalog = loaded.catalog;
  if (loaded.campaignId === campaignId) return catalog;
  return {
    ...catalog,
    PREVIEW_MEMBERSHIP_LEVELS: [], PREVIEW_CUSTOMER_GROUPS: [],
    PREVIEW_FIELD_OPTIONS: { ...catalog.PREVIEW_FIELD_OPTIONS, membershipTier: [] },
    previewFieldOptions: field => field === "membershipTier" ? [] : catalog.previewFieldOptions(field),
  };
}

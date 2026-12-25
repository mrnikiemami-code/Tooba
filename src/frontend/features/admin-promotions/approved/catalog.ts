/**
 * Injected catalog/reference provider for the approved promotion presentation.
 *
 * The approved presentation is pure: it never reads fixtures or transport directly. The preview
 * route configures this module with design samples; the operational workspace configures it with
 * authoritative reference rows and server-loaded campaigns.
 */
import { createApprovedCatalogSnapshot, type ApprovedCatalogSnapshot } from "./catalog-snapshot.ts";
import type { PreviewLocalizedText } from "./preview-model-base.ts";
import type { PreviewFactField } from "./preview-model-conditions.ts";
import type { PreviewTemplateConfig } from "./preview-model-templates.ts";
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import type { PreviewCartFixture } from "./preview-model-cart.ts";
import type { OwnerRef, SelectorField } from "./preview-owner-conditions.ts";
import type { createGiftHarnessSelectionAdapter, PreviewGiftSelectionAdapter } from "./preview-gift-candidates-base.ts";

export type ApprovedCatalogEntry = { id: string; labels: PreviewLocalizedText };
export type ApprovedOfferEntry = ApprovedCatalogEntry & {
  categoryId: string;
  brandId: string;
  sellerPartyId: string;
  unitPriceMinor: number;
};
export type ApprovedPatternDependency = { code: string; labels: PreviewLocalizedText };
export type ApprovedOfferRow = OwnerRef & {
  productTitle: string;
  variantLabel: string;
  sellerName: string;
  sellerSku: string;
  marketLabel: string;
  priceLabel: string;
  statusLabel: string;
};
export type ApprovedGiftAdapter = ReturnType<typeof createGiftHarnessSelectionAdapter>;

export type ApprovedCatalogConfig = Partial<{
  sellers: readonly ApprovedCatalogEntry[];
  membershipLevels: readonly ApprovedCatalogEntry[];
  customerGroups: readonly ApprovedCatalogEntry[];
  categories: readonly ApprovedCatalogEntry[];
  brands: readonly ApprovedCatalogEntry[];
  offers: readonly ApprovedOfferEntry[];
  organizations: readonly ApprovedCatalogEntry[];
  fieldOptions: Partial<Record<PreviewFactField, readonly ApprovedCatalogEntry[]>>;
  campaigns: readonly PreviewCampaign[];
  templateConfigs: Readonly<Record<string, PreviewTemplateConfig>>;
  patternDependency: (patternId: string) => ApprovedPatternDependency | null;
  templateSeed: (patternId: string, campaignId: string) => PreviewCampaign | null;
  carts: readonly PreviewCartFixture[];
  cart: (cartId: string) => PreviewCartFixture;
  offerRows: (locale: string) => ApprovedOfferRow[];
  queryOfferRows: (search: string, page: number, locale: string) => Promise<{ rows: ApprovedOfferRow[]; total: number }>;
  offerSelectorOptions: (field: SelectorField, locale: string) => OwnerRef[];
  giftDesignSampleAdapter: (culture: string) => ApprovedGiftAdapter;
  giftSelectionAdapter: () => PreviewGiftSelectionAdapter;
  partnerSearchRequest: (path: string, init: RequestInit) => Promise<Response>;
  operational: boolean;
}>;

const EMPTY_ENTRIES: readonly ApprovedCatalogEntry[] = [];
const EMPTY_OFFERS: readonly ApprovedOfferEntry[] = [];
const EMPTY_CAMPAIGNS: readonly PreviewCampaign[] = [];
const EMPTY_TEMPLATE_CONFIGS: Readonly<Record<string, PreviewTemplateConfig>> = {};
const EMPTY_CARTS: readonly PreviewCartFixture[] = [];

let sellers: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
let membershipLevels: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
let customerGroups: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
let categories: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
let brands: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
let offers: readonly ApprovedOfferEntry[] = EMPTY_OFFERS;
let organizations: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
let fieldOptions: Partial<Record<PreviewFactField, readonly ApprovedCatalogEntry[]>> = {};
let campaigns: readonly PreviewCampaign[] = EMPTY_CAMPAIGNS;
let templateConfigs: Readonly<Record<string, PreviewTemplateConfig>> = EMPTY_TEMPLATE_CONFIGS;
let patternDependencyProvider: (patternId: string) => ApprovedPatternDependency | null = () => null;
let templateSeedProvider: (patternId: string, campaignId: string) => PreviewCampaign | null = () => null;
let carts: readonly PreviewCartFixture[] = EMPTY_CARTS;
let cartProvider: (cartId: string) => PreviewCartFixture = () => EMPTY_CART;
let offerRowsProvider: (locale: string) => ApprovedOfferRow[] = () => [];
const defaultOfferRowsQuery = async (search: string, page: number, locale: string): Promise<{ rows: ApprovedOfferRow[]; total: number }> => {
  const term = search.trim().toLocaleLowerCase();
  const matches = offerRowsProvider(locale).filter((row) => [
    row.productTitle, row.variantLabel, row.sellerName, row.sellerSku, row.marketLabel, row.priceLabel,
  ].some((item) => item.toLocaleLowerCase().includes(term)));
  const start = (page - 1) * 20;
  return { rows: matches.slice(start, start + 20), total: matches.length };
};
let offerRowsQueryProvider = defaultOfferRowsQuery;
let offerSelectorOptionsProvider: (field: SelectorField, locale: string) => OwnerRef[] = () => [];
let giftAdapterProvider: (culture: string) => ApprovedGiftAdapter = () => {
  throw new Error("gift-sample-unavailable");
};
let giftSelectionAdapterInstance: PreviewGiftSelectionAdapter | null = null;
// Server transport for the real partner registry. Null in the design preview, where partner
// identity comes from the sample directory and a live lookup must never be attempted.
let partnerSearchRequestInstance: ((path: string, init: RequestInit) => Promise<Response>) | null = null;
let operationalCatalog = false;
let legacySnapshot: ApprovedCatalogSnapshot | undefined;

function emptyCart(): PreviewCartFixture {
  return {
    id: "",
    titles: {},
    lines: [],
    shippingCostMinor: 0,
    shippingMethod: "",
    paymentMethod: "",
    market: "",
    salesChannel: "",
    customerSegment: "",
    membershipTier: "",
    firstPurchase: false,
    lifetimeOrderCount: 0,
    lifetimeSpendMinor: 0,
    dayOfWeek: "",
    organizationPartyIds: [],
    couponCode: null,
  };
}
const EMPTY_CART: PreviewCartFixture = emptyCart();

export let PREVIEW_SELLERS: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
export let PREVIEW_MEMBERSHIP_LEVELS: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
export let PREVIEW_CUSTOMER_GROUPS: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
export let PREVIEW_CATEGORIES: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
export let PREVIEW_BRANDS: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
export let PREVIEW_OFFERS: readonly ApprovedOfferEntry[] = EMPTY_OFFERS;
export let PREVIEW_ORGANIZATIONS: readonly ApprovedCatalogEntry[] = EMPTY_ENTRIES;
export let PREVIEW_FIELD_OPTIONS: Partial<Record<PreviewFactField, readonly ApprovedCatalogEntry[]>> = {};
/** Live campaign list used by the preview screen default state and reset action. */
export let PREVIEW_CAMPAIGNS: readonly PreviewCampaign[] = EMPTY_CAMPAIGNS;
export let PREVIEW_TEMPLATE_CONFIGS: Readonly<Record<string, PreviewTemplateConfig>> = EMPTY_TEMPLATE_CONFIGS;

export function previewFieldOptions(field: PreviewFactField): readonly ApprovedCatalogEntry[] {
  return fieldOptions[field] ?? [];
}

export function previewOffer(offerId: string): ApprovedOfferEntry | undefined {
  return offers.find((offer) => offer.id === offerId);
}

export function previewPatternDependency(patternId: string): ApprovedPatternDependency | null {
  return patternDependencyProvider(patternId);
}

export function previewTemplateSeed(patternId: string, campaignId: string): PreviewCampaign | null {
  return templateSeedProvider(patternId, campaignId);
}

export function previewCart(cartId: string): PreviewCartFixture {
  try {
    return cartProvider(cartId);
  } catch {
    return carts.find((cart) => cart.id === cartId) ?? EMPTY_CART;
  }
}

export function previewOfferRows(locale: string): ApprovedOfferRow[] {
  return offerRowsProvider(locale);
}

export function previewOfferSelectorOptions(field: SelectorField, locale: string): OwnerRef[] {
  return offerSelectorOptionsProvider(field, locale);
}

export function queryOfferRows(search: string, page: number, locale: string): Promise<{ rows: ApprovedOfferRow[]; total: number }> {
  return offerRowsQueryProvider(search, page, locale);
}

export function isOperationalCatalog(): boolean {
  return operationalCatalog;
}

export function createGiftDesignSampleAdapter(culture: string): ApprovedGiftAdapter {
  return giftAdapterProvider(culture);
}

/** Server-backed gift candidate adapter in the operational workspace; null in the design preview. */
export function operationalGiftSelectionAdapter(): PreviewGiftSelectionAdapter | null {
  return giftSelectionAdapterInstance;
}

/**
 * Server transport for the real partner registry and, in the operational workspace, the signal that
 * partner identity must resolve against the authoritative server directory rather than the sample
 * one. Null in the design preview, which keeps the sample directory and never performs a live lookup.
 */
export function operationalPartnerSearchRequest(): ((path: string, init: RequestInit) => Promise<Response>) | null {
  return partnerSearchRequestInstance;
}

export function configureApprovedCatalog(config: ApprovedCatalogConfig): void {
  legacySnapshot = undefined;
  // Server-authoritative configuration must never inherit preview samples left in this module by a
  // prior preview configuration. Reset every preview-only slot before applying, so operational and
  // preview routes cannot share mutable fixture state; an operational config that genuinely supplies
  // one of these still overrides it below.
  if (config.operational === true) {
    PREVIEW_SELLERS = sellers = EMPTY_ENTRIES;
    PREVIEW_MEMBERSHIP_LEVELS = membershipLevels = EMPTY_ENTRIES;
    PREVIEW_CUSTOMER_GROUPS = customerGroups = EMPTY_ENTRIES;
    PREVIEW_CATEGORIES = categories = EMPTY_ENTRIES;
    PREVIEW_BRANDS = brands = EMPTY_ENTRIES;
    PREVIEW_OFFERS = offers = EMPTY_OFFERS;
    PREVIEW_FIELD_OPTIONS = fieldOptions = {};
    offerRowsProvider = () => [];
    offerRowsQueryProvider = async () => { throw new Error("reference-unavailable"); };
    partnerSearchRequestInstance = null;
    PREVIEW_ORGANIZATIONS = organizations = EMPTY_ENTRIES;
    PREVIEW_TEMPLATE_CONFIGS = templateConfigs = EMPTY_TEMPLATE_CONFIGS;
    // Sample campaigns configured by the design preview must not become the operational default
    // resolution when the controller list is briefly empty; the operational route supplies campaigns
    // only through its own controller, so clear any preview-injected ones here.
    PREVIEW_CAMPAIGNS = campaigns = EMPTY_CAMPAIGNS;
    patternDependencyProvider = () => null;
    templateSeedProvider = () => null;
    carts = EMPTY_CARTS;
    cartProvider = () => EMPTY_CART;
    offerSelectorOptionsProvider = () => [];
    giftAdapterProvider = () => { throw new Error("gift-sample-unavailable"); };
    giftSelectionAdapterInstance = null;
  }
  if (config.sellers) PREVIEW_SELLERS = sellers = config.sellers;
  if (config.membershipLevels) PREVIEW_MEMBERSHIP_LEVELS = membershipLevels = config.membershipLevels;
  if (config.customerGroups) PREVIEW_CUSTOMER_GROUPS = customerGroups = config.customerGroups;
  if (config.categories) PREVIEW_CATEGORIES = categories = config.categories;
  if (config.brands) PREVIEW_BRANDS = brands = config.brands;
  if (config.offers) PREVIEW_OFFERS = offers = config.offers;
  if (config.organizations) PREVIEW_ORGANIZATIONS = organizations = config.organizations;
  if (config.fieldOptions) PREVIEW_FIELD_OPTIONS = fieldOptions = config.fieldOptions;
  const operational = config.operational ?? (config.giftDesignSampleAdapter ? false : operationalCatalog);
  if (!operational && config.campaigns) PREVIEW_CAMPAIGNS = campaigns = config.campaigns;
  if (!operational && config.templateConfigs) PREVIEW_TEMPLATE_CONFIGS = templateConfigs = config.templateConfigs;
  if (!operational && config.patternDependency) patternDependencyProvider = config.patternDependency;
  if (!operational && config.templateSeed) templateSeedProvider = config.templateSeed;
  if (!operational && config.carts) carts = config.carts;
  if (!operational && config.cart) cartProvider = config.cart;
  if (config.offerRows) offerRowsProvider = config.offerRows;
  if (config.queryOfferRows) offerRowsQueryProvider = config.queryOfferRows;
  else if (!operational) offerRowsQueryProvider = defaultOfferRowsQuery;
  if (!operational && config.offerSelectorOptions) offerSelectorOptionsProvider = config.offerSelectorOptions;
  if (!operational && config.giftDesignSampleAdapter) giftAdapterProvider = config.giftDesignSampleAdapter;
  if (typeof config.operational === "boolean") operationalCatalog = config.operational;
  else if (config.giftDesignSampleAdapter) operationalCatalog = false;
  if (config.giftSelectionAdapter) {
    const adapter = config.giftSelectionAdapter();
    giftSelectionAdapterInstance = operational && adapter.labelledFixture ? null : adapter;
  }
  else if (config.giftDesignSampleAdapter) giftSelectionAdapterInstance = null;
  if (config.partnerSearchRequest) partnerSearchRequestInstance = config.partnerSearchRequest;
  else if (config.giftDesignSampleAdapter || config.operational === false) partnerSearchRequestInstance = null;
}

/** Operational reset between server reads; keeps providers intact. */
export function configureApprovedCampaigns(next: readonly PreviewCampaign[]): void {
  legacySnapshot = undefined;
  PREVIEW_CAMPAIGNS = campaigns = next;
}

/** Legacy design-preview/test fallback. Never used by a mounted operational workspace. */
export function legacyApprovedCatalog(): ApprovedCatalogSnapshot {
  return legacySnapshot ??= createApprovedCatalogSnapshot({
    operational: operationalCatalog, sellers, membershipLevels, customerGroups, categories, brands,
    offers, organizations, fieldOptions, campaigns, templateConfigs, patternDependency: patternDependencyProvider,
    templateSeed: templateSeedProvider, carts, cart: previewCart, offerRows: offerRowsProvider,
    queryOfferRows: offerRowsQueryProvider, offerSelectorOptions: offerSelectorOptionsProvider,
    ...(giftSelectionAdapterInstance ? { giftSelectionAdapter: () => giftSelectionAdapterInstance! } : {}),
  });
}

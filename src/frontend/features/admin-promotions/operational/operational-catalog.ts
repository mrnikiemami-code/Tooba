/**
 * Server-authoritative reference catalog for the operational promotion workspace.
 * Populates the approved presentation provider from owning module APIs; no fixture data.
 */
import { createApprovedCatalogSnapshot, type ApprovedCatalogSnapshot } from "../approved/catalog-snapshot.ts";
import {
  type ApprovedCatalogEntry,
  type ApprovedOfferEntry,
  type ApprovedOfferRow,
} from "../approved/catalog.ts";
import type { PreviewFactField } from "../approved/preview-model-conditions.ts";
import {
  PROMOTION_REFERENCE_PAGE_SIZE,
  loadPromotionReferencePage,
  type PromotionOfferPurpose,
  type PromotionPagedReferenceKind,
  type PromotionReferencePage,
  type PromotionReferenceRow,
} from "../api/condition-reference-api.ts";
import { loadSellerOfferCurrencies, loadSellerReferencePage } from "../api/seller-promotion-reference-api.ts";
import { createCampaignAudienceReferenceApi } from "../api/campaign-audience-reference-api.ts";
import type { CampaignCustomerOwner } from "../api/campaign-customer-selection-api.ts";
import { promotionCurrencyReferenceLabel, promotionWeekdayReferences } from "../../../lib/i18n/promotion-resource-resolver.ts";
import { loadAdminOfferCurrencies } from "../../../app/admin/offers/admin-offer-api";
import { loadOneLevelCatalog } from "../../../app/admin/shipping-services/flat-method-catalog-api.ts";
import { loadPaymentMethods } from "../../admin-payment-methods";
import { createOperationalGiftSelectionAdapter } from "./operational-gift-adapter.ts";

export type OperationalCatalogRuntime = {
  owner: CampaignCustomerOwner;
  request: (path: string, init: RequestInit) => Promise<Response>;
  locale: string;
  languageId?: string;
  campaignId?: string;
  /** Owner lane: seller lane reads only server-authenticated seller routes. */
  lane?: "admin" | "seller";
  /** Authenticated seller identity (from the existing seller server scope), used for seller-lane labels. */
  sellerId?: string;
  /** Cancellation guard: when it returns true the run was superseded and must not mutate the provider. */
  isCancelled?: () => boolean;
};

const BOUNDED_PAGES = 3;

function labelsOf(text: string): Readonly<Record<string, string>> {
  return { "lang-fa": text, "lang-en": text, "lang-ru": text };
}

function entryOf(row: PromotionReferenceRow): ApprovedCatalogEntry {
  return { id: row.id, labels: labelsOf(row.label || row.id) };
}

function offerEntryOf(row: PromotionReferenceRow): ApprovedOfferEntry {
  return {
    id: row.id,
    labels: labelsOf(row.label || row.id),
    categoryId: "",
    brandId: "",
    sellerPartyId: row.price?.sellerId ?? "",
    unitPriceMinor: row.price?.amount ?? 0,
  };
}

function offerRowOf(row: PromotionReferenceRow, locale: string): ApprovedOfferRow {
  const meta = row.offer ?? {};
  const price = row.price;
  const priceLabel = price && typeof price.amount === "number"
    ? `${price.amount.toLocaleString(locale)} ${price.currency}`
    : "—";
  return {
    id: row.id,
    label: row.label || row.id,
    source: row.source === "reference" ? "reference" : "unavailable",
    productTitle: meta.productTitle ?? row.label,
    variantLabel: meta.variantLabel ?? "—",
    sellerName: meta.sellerLabel ?? "—",
    sellerSku: meta.sellerSku ?? "—",
    marketLabel: "—",
    priceLabel,
    statusLabel: meta.status ?? "—",
  };
}

async function boundedPages(
  loadPage: (kind: PromotionPagedReferenceKind, search: string, page: number,
    ids: readonly string[] | undefined, purpose?: PromotionOfferPurpose) => Promise<PromotionReferencePage>,
  kind: PromotionPagedReferenceKind, purpose?: PromotionOfferPurpose,
): Promise<PromotionReferenceRow[]> {
  const results = await Promise.all(
    Array.from({ length: BOUNDED_PAGES }, (_, index) =>
      loadPage(kind, "", index + 1, undefined, purpose).then((page) => page.rows).catch(() => [] as PromotionReferenceRow[])),
  );
  const byId = new Map<string, PromotionReferenceRow>();
  results.forEach((batch) => batch.forEach((row) => { if (!byId.has(row.id)) byId.set(row.id, row); }));
  return [...byId.values()];
}

async function loadOfferRows(
  loadPage: (kind: PromotionPagedReferenceKind, search: string, page: number,
    ids: readonly string[] | undefined, purpose?: PromotionOfferPurpose) => Promise<PromotionReferencePage>,
  search: string, page: number, locale: string,
): Promise<{ rows: ApprovedOfferRow[]; total: number }> {
  try {
    const result = await loadPage("offer", search, page, undefined, "sale");
    return { rows: result.rows.map((row) => offerRowOf(row, locale)), total: result.total };
  } catch {
    return { rows: [], total: 0 };
  }
}

export async function loadOperationalCatalog(runtime: OperationalCatalogRuntime): Promise<ApprovedCatalogSnapshot | null> {
  const lane = runtime.lane ?? (runtime.owner.kind === "seller" ? "seller" : "admin");
  const loadPage = (kind: PromotionPagedReferenceKind, search: string, page: number,
    ids: readonly string[] | undefined, purpose?: PromotionOfferPurpose): Promise<PromotionReferencePage> =>
    lane === "seller"
      ? loadSellerReferencePage(kind, search, page, ids, purpose ?? "gift", runtime.request,
          { sellerId: runtime.sellerId, locale: runtime.locale })
      : loadPromotionReferencePage(kind, search, page, ids, purpose, runtime.request);
  const [sellerRows, categoryRows, brandRows, marketRows, variantRows, saleOfferRows, giftOfferRows] = await Promise.all([
    boundedPages(loadPage, "seller"),
    boundedPages(loadPage, "category"),
    boundedPages(loadPage, "brand"),
    boundedPages(loadPage, "market"),
    boundedPages(loadPage, "variant"),
    boundedPages(loadPage, "offer", "sale"),
    boundedPages(loadPage, "offer", "gift"),
  ]);

  const sellerEntries = sellerRows.map(entryOf);
  const categoryEntries = categoryRows.map(entryOf);
  const brandEntries = brandRows.map(entryOf);
  const marketEntries = marketRows.map(entryOf);
  const variantEntries = variantRows.map(entryOf);

  const offerRowsById = new Map<string, PromotionReferenceRow>();
  [...saleOfferRows, ...giftOfferRows].forEach((row) => { if (!offerRowsById.has(row.id)) offerRowsById.set(row.id, row); });
  const offerEntries = [...offerRowsById.values()].map(offerEntryOf);
  const firstSaleOfferRows = saleOfferRows.map((row) => offerRowOf(row, runtime.locale));

  const currencies = (lane === "seller"
    ? await loadSellerOfferCurrencies(runtime.request).catch(() => [])
    : await loadAdminOfferCurrencies().catch(() => []));
  const currencyEntries: ApprovedCatalogEntry[] = currencies.map((row) => ({
    id: row.code,
    labels: labelsOf(promotionCurrencyReferenceLabel(runtime.locale, row) + " · " + row.code),
  }));

  let shippingEntries: ApprovedCatalogEntry[] = [];
  if (lane !== "seller") {
    try {
      const catalog = await loadOneLevelCatalog();
      if (catalog.state === "ok" && catalog.data) {
        const fallbackLanguage = catalog.data.activeLanguageId;
        shippingEntries = catalog.data.methods.filter((method) => method.isActive).flatMap((method) => {
          const name = method.translations.find((t) => t.languageId === (runtime.languageId ?? fallbackLanguage))?.name
            ?? method.translations.find((t) => t.languageId === fallbackLanguage)?.name;
          return name ? [{ id: method.methodCode, labels: labelsOf(name + " · " + method.methodCode) }] : [];
        });
      }
    } catch {
      shippingEntries = [];
    }
  }

  let paymentEntries: ApprovedCatalogEntry[] = [];
  if (lane !== "seller") {
    const paymentResult = await loadPaymentMethods(false).catch(() => null);
    paymentEntries = paymentResult && paymentResult.ok
      ? paymentResult.data.filter((row) => row.isActive).map((row) => ({
          id: row.id,
          labels: labelsOf((row.translations.find((t) => t.languageId === runtime.languageId)?.name ?? row.name) + " · " + row.code),
        }))
      : [];
  }

  const weekdayEntries: ApprovedCatalogEntry[] = promotionWeekdayReferences(runtime.locale).map((row) => ({
    id: row.id,
    labels: labelsOf(row.label),
  }));

  let membershipLevels: ApprovedCatalogEntry[] = [];
  let customerGroups: ApprovedCatalogEntry[] = [];
  if (runtime.campaignId) {
    try {
      const audience = createCampaignAudienceReferenceApi(
        { campaignId: runtime.campaignId, owner: runtime.owner },
        runtime.request,
        runtime.languageId,
      );
      const [levels, groups] = await Promise.all([
        audience.page("membership_level", 1),
        audience.page("customer_group", 1),
      ]);
      membershipLevels = levels.rows.map((row) => ({ id: row.id, labels: labelsOf(row.label) }));
      customerGroups = groups.rows.map((row) => ({ id: row.id, labels: labelsOf(row.label) }));
    } catch {
      membershipLevels = [];
      customerGroups = [];
    }
  }

  const fieldOptions: Partial<Record<PreviewFactField, readonly ApprovedCatalogEntry[]>> = {
    offerId: offerEntries,
    variantId: variantEntries,
    categoryId: categoryEntries,
    brandId: brandEntries,
    sellerPartyId: sellerEntries,
    market: marketEntries,
    currency: currencyEntries,
    shippingMethod: shippingEntries,
    paymentMethod: paymentEntries,
    dayOfWeek: weekdayEntries,
    membershipTier: membershipLevels,
  };

  // A superseded run (newer runtime or campaign already applied) must not overwrite the provider
  // with stale server rows; the workspace rerender guard alone cannot prevent this mutation.
  if (runtime.isCancelled?.()) return null;

  return createApprovedCatalogSnapshot({
    operational: true,
    sellers: sellerEntries,
    categories: categoryEntries,
    brands: brandEntries,
    offers: offerEntries,
    membershipLevels,
    customerGroups,
    fieldOptions,
    offerRows: () => firstSaleOfferRows,
    queryOfferRows: (search, page, locale) => loadOfferRows(loadPage, search, page, locale),
    giftSelectionAdapter: () => createOperationalGiftSelectionAdapter(runtime.request, { lane, sellerId: runtime.sellerId }),
    partnerSearchRequest: runtime.request,
  });
}

export const OPERATIONAL_REFERENCE_PAGE_SIZE = PROMOTION_REFERENCE_PAGE_SIZE;

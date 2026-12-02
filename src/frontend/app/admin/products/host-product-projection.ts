import type { ProductWorkspaceView } from "../workspace-model.ts";
import { mapPublishReadiness } from "../product-publishing-panel-model.ts";

/**
 * ردیف فهرست Admin. قیمت و موجودی روی هویت Product نیستند.
 */
export interface AdminProductListRow {
  id: string;
  title: string;
  status: string;
  variantCount: number;
  offerCount: number;
  /** سازگاری قدیمی — نام برگ‌ها، نه مسیر کامل. */
  categorySummary: string;
  /** نام برگ دستهٔ اصلی. */
  primaryCategoryName: string | null;
  /** نام‌های برگ دسته‌های نمایشی (ترتیب پایدار). */
  additionalCategoryNames: string[];
  additionalCategoryCount: number;
  brandName: string;
  offerAmountRange: string;
  sellableUnits: number;
  locationCount: number;
  updatedAt: string;
  primaryMediaAssetId: string | null;
  primaryCategoryId: string | null;
}

export function readProp(record: Record<string, unknown>, camel: string, pascal: string): unknown {
  return record[camel] ?? record[pascal];
}

export function asString(value: unknown, fallback = ""): string {
  if (value == null) {
    return fallback;
  }
  return String(value);
}

export function asNumber(value: unknown, fallback = 0): number {
  if (typeof value === "number" && Number.isFinite(value)) {
    return value;
  }
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : fallback;
}

export function asBoolean(value: unknown, fallback = false): boolean {
  return typeof value === "boolean" ? value : fallback;
}

export function asRecordArray(value: unknown): Record<string, unknown>[] {
  return Array.isArray(value) ? value.filter((item): item is Record<string, unknown> => !!item && typeof item === "object") : [];
}


/**
 * ردیف فهرست را از JSON ترکیب Host می‌خواند. فیلد Price روی Product وجود ندارد.
 */
export function mapAdminProductList(payload: unknown): AdminProductListRow[] {
  const items = Array.isArray(payload) ? payload : [];
  return items
    .filter((item): item is Record<string, unknown> => !!item && typeof item === "object")
    .map((item) => {
      const productId = asString(readProp(item, "productId", "ProductId"));
      return {
        id: productId,
        title: asString(readProp(item, "title", "Title"), productId),
        status: asString(readProp(item, "status", "Status")),
        variantCount: asNumber(readProp(item, "variantCount", "VariantCount")),
        offerCount: asNumber(readProp(item, "offerCount", "OfferCount")),
        categorySummary: asString(readProp(item, "categorySummary", "CategorySummary"), "بدون دسته"),
        primaryCategoryName: (() => {
          const raw = readProp(item, "primaryCategoryName", "PrimaryCategoryName");
          const text = asString(raw).trim();
          return text.length > 0 ? text : null;
        })(),
        additionalCategoryNames: (() => {
          const raw = readProp(item, "additionalCategoryNames", "AdditionalCategoryNames");
          if (!Array.isArray(raw)) return [];
          return raw
            .map((entry) => asString(entry).trim())
            .filter((entry) => entry.length > 0);
        })(),
        additionalCategoryCount: asNumber(readProp(item, "additionalCategoryCount", "AdditionalCategoryCount")),
        brandName: asString(readProp(item, "brandName", "BrandName"), "بدون برند"),
        offerAmountRange: asString(readProp(item, "offerAmountRange", "OfferAmountRange"), "بدون مبلغ"),
        sellableUnits: asNumber(readProp(item, "sellableUnits", "SellableUnits")),
        locationCount: asNumber(readProp(item, "locationCount", "LocationCount")),
        updatedAt: asString(readProp(item, "updatedAt", "UpdatedAt")),
        primaryMediaAssetId: (() => {
          const raw = readProp(item, "primaryMediaAssetId", "PrimaryMediaAssetId");
          const text = asString(raw);
          return text.length > 0 ? text : null;
        })(),
        primaryCategoryId: (() => {
          const raw = readProp(item, "primaryCategoryId", "PrimaryCategoryId");
          const text = asString(raw);
          return text.length > 0 ? text : null;
        })(),
      };
    })
    .filter((row) => row.id.length > 0);
}

/**
 * مدل نمایش Workspace را از DTO ترکیب Host می‌سازد. مبلغ متعلق به Price است نه Product.
 */
export function mapProductWorkspaceView(payload: unknown): ProductWorkspaceView | null {
  if (!payload || typeof payload !== "object") {
    return null;
  }
  const item = payload as Record<string, unknown>;
  const productId = asString(readProp(item, "productId", "ProductId"));
  if (!productId) {
    return null;
  }
  const permissionsRaw = (readProp(item, "permissions", "Permissions") ?? {}) as Record<string, unknown>;
  const seoRaw = (readProp(item, "seo", "Seo") ?? {}) as Record<string, unknown>;
  const publicationRaw = (readProp(item, "publication", "Publication") ?? {}) as Record<string, unknown>;
  const primaryCategoryRaw = readProp(item, "primaryCategoryId", "PrimaryCategoryId");
  const primaryCategoryText = asString(primaryCategoryRaw);
  const categoryPathRaw = readProp(item, "categoryPath", "CategoryPath");
  const isAssignableRaw = readProp(item, "isPrimaryCategoryAssignable", "IsPrimaryCategoryAssignable");
  const slugRaw = readProp(item, "slug", "Slug");
  const shortDescriptionRaw = readProp(item, "shortDescription", "ShortDescription");
  return {
    productId,
    title: asString(readProp(item, "title", "Title"), "untitled"),
    status: asString(readProp(item, "status", "Status")),
    kind: asString(readProp(item, "kind", "Kind")),
    brandName: readProp(item, "brandName", "BrandName") == null ? null : asString(readProp(item, "brandName", "BrandName")),
    brandId: (() => {
      const raw = readProp(item, "brandId", "BrandId");
      const text = asString(raw);
      return text.length > 0 ? text : null;
    })(),
    categoryNames: Array.isArray(readProp(item, "categoryNames", "CategoryNames"))
      ? (readProp(item, "categoryNames", "CategoryNames") as unknown[]).map((name) => asString(name))
      : [],
    primaryCategoryId: primaryCategoryText.length > 0 ? primaryCategoryText : null,
    categoryPath: categoryPathRaw == null || asString(categoryPathRaw).length === 0 ? null : asString(categoryPathRaw),
    isPrimaryCategoryAssignable: Boolean(isAssignableRaw),
    categoryAssignments: asRecordArray(readProp(item, "categoryAssignments", "CategoryAssignments")).map((row) => ({
      categoryId: asString(readProp(row, "categoryId", "CategoryId")),
      categoryPath: asString(readProp(row, "categoryPath", "CategoryPath")),
      role: asString(readProp(row, "role", "Role"), "Additional"),
    })),
    slug: slugRaw == null || asString(slugRaw).length === 0 ? null : asString(slugRaw),
    shortDescription:
      shortDescriptionRaw == null || asString(shortDescriptionRaw).length === 0
        ? null
        : asString(shortDescriptionRaw),
    translations: asRecordArray(readProp(item, "translations", "Translations")).map((row) => ({
      locale: asString(readProp(row, "locale", "Locale")),
      name: asString(readProp(row, "name", "Name")),
      slug: (() => {
        const raw = readProp(row, "slug", "Slug");
        const text = asString(raw);
        return text.length > 0 ? text : null;
      })(),
      shortDescription: (() => {
        const raw = readProp(row, "shortDescription", "ShortDescription");
        return raw == null ? null : asString(raw);
      })(),
      description: (() => {
        const raw = readProp(row, "description", "Description");
        return raw == null ? null : asString(raw);
      })(),
      seoTitle: (() => {
        const raw = readProp(row, "seoTitle", "SeoTitle");
        return raw == null ? null : asString(raw);
      })(),
      seoDescription: (() => {
        const raw = readProp(row, "seoDescription", "SeoDescription");
        return raw == null ? null : asString(raw);
      })(),
    })),
    variants: asRecordArray(readProp(item, "variants", "Variants")).map((variant) => ({
      variantId: asString(readProp(variant, "variantId", "VariantId")),
      fingerprint: asString(readProp(variant, "fingerprint", "Fingerprint")),
      status: asString(readProp(variant, "status", "Status")),
      catalogCodeSeam: (() => {
        const raw = readProp(variant, "catalogCodeSeam", "CatalogCodeSeam");
        const text = asString(raw);
        return text.length > 0 ? text : null;
      })(),
      offerCount: asNumber(readProp(variant, "offerCount", "OfferCount")),
    })),
    media: asRecordArray(readProp(item, "media", "Media")).map((media) => ({
      mediaAssetId: asString(readProp(media, "mediaAssetId", "MediaAssetId")),
      primary: asBoolean(readProp(media, "primary", "Primary")),
      displayOrder: asNumber(readProp(media, "displayOrder", "DisplayOrder")),
      altText: (() => {
        const raw = readProp(media, "altText", "AltText");
        return raw == null ? null : asString(raw);
      })(),
    })),
    offers: asRecordArray(readProp(item, "offers", "Offers")).map((offer) => ({
      offerId: asString(readProp(offer, "offerId", "OfferId")),
      catalogVariantId: asString(readProp(offer, "catalogVariantId", "CatalogVariantId")),
      sellerPartyId: asString(readProp(offer, "sellerPartyId", "SellerPartyId")),
      sellerDisplayName: asString(readProp(offer, "sellerDisplayName", "SellerDisplayName"), "فروشنده"),
      status: asString(readProp(offer, "status", "Status")),
      channel: asString(readProp(offer, "channel", "Channel")),
      sellerSku: readProp(offer, "sellerSku", "SellerSku") == null ? null : asString(readProp(offer, "sellerSku", "SellerSku")),
    })),
    prices: asRecordArray(readProp(item, "prices", "Prices")).map((price) => ({
      priceId: asString(readProp(price, "priceId", "PriceId")),
      offerId: asString(readProp(price, "offerId", "OfferId")),
      market: asString(readProp(price, "market", "Market")),
      currency: asString(readProp(price, "currency", "Currency")),
      amountExclusiveOfTax: asNumber(readProp(price, "amountExclusiveOfTax", "AmountExclusiveOfTax")),
      status: asString(readProp(price, "status", "Status")),
    })),
    taxClassifications: asRecordArray(readProp(item, "taxClassifications", "TaxClassifications")).map((row) => ({
      offerId: asString(readProp(row, "offerId", "OfferId")),
      categoryCode: asString(readProp(row, "categoryCode", "CategoryCode")),
      displayName: asString(readProp(row, "displayName", "DisplayName")),
    })),
    stock: asRecordArray(readProp(item, "stock", "Stock")).map((row) => ({
      offerId: asString(readProp(row, "offerId", "OfferId")),
      locationId: asString(readProp(row, "locationId", "LocationId")),
      locationCode: asString(readProp(row, "locationCode", "LocationCode")),
      locationName: asString(readProp(row, "locationName", "LocationName"), asString(readProp(row, "locationCode", "LocationCode"))),
      onHand: asNumber(readProp(row, "onHand", "OnHand")),
      reserved: asNumber(readProp(row, "reserved", "Reserved")),
      available: asNumber(readProp(row, "available", "Available")),
    })),
    seo: {
      slugSeam: readProp(seoRaw, "slugSeam", "SlugSeam") == null ? null : asString(readProp(seoRaw, "slugSeam", "SlugSeam")),
      seoTitleSeam:
        readProp(seoRaw, "seoTitleSeam", "SeoTitleSeam") == null ? null : asString(readProp(seoRaw, "seoTitleSeam", "SeoTitleSeam")),
      semanticNote: asString(readProp(seoRaw, "semanticNote", "SemanticNote"), "Semantic Content != Page Composition"),
    },
    publication: {
      catalogStatus: asString(readProp(publicationRaw, "catalogStatus", "CatalogStatus")),
      purchasableHint: asBoolean(readProp(publicationRaw, "purchasableHint", "PurchasableHint")),
      checks: Array.isArray(readProp(publicationRaw, "checks", "Checks"))
        ? (readProp(publicationRaw, "checks", "Checks") as unknown[]).map((check) => asString(check))
        : [],
      statusUpdatedAt: readProp(publicationRaw, "statusUpdatedAt", "StatusUpdatedAt") == null
        ? null
        : asString(readProp(publicationRaw, "statusUpdatedAt", "StatusUpdatedAt")),
      aggregateReadiness: mapPublishReadiness(readProp(publicationRaw, "aggregateReadiness", "AggregateReadiness")),
    },
    activity: asRecordArray(readProp(item, "activity", "Activity")).map((row, index) => ({
      kind: asString(readProp(row, "kind", "Kind")),
      summary: asString(readProp(row, "summary", "Summary")),
      at: asString(readProp(row, "at", "At")),
      actor: readProp(row, "actor", "Actor") == null ? undefined : asString(readProp(row, "actor", "Actor")),
      section: readProp(row, "section", "Section") == null ? undefined : asString(readProp(row, "section", "Section")),
      beforeSummary:
        readProp(row, "beforeSummary", "BeforeSummary") == null
          ? undefined
          : asString(readProp(row, "beforeSummary", "BeforeSummary")),
      afterSummary:
        readProp(row, "afterSummary", "AfterSummary") == null
          ? undefined
          : asString(readProp(row, "afterSummary", "AfterSummary")),
      historyId:
        readProp(row, "historyId", "HistoryId") == null
          ? `activity-${index}-${asString(readProp(row, "at", "At"))}`
          : asString(readProp(row, "historyId", "HistoryId")),
    })),
    audit: asRecordArray(readProp(item, "audit", "Audit")).map((row, index) => ({
      kind: asString(readProp(row, "kind", "Kind")),
      summary: asString(readProp(row, "summary", "Summary")),
      at: asString(readProp(row, "at", "At")),
      actor: readProp(row, "actor", "Actor") == null ? undefined : asString(readProp(row, "actor", "Actor")),
      section: readProp(row, "section", "Section") == null ? undefined : asString(readProp(row, "section", "Section")),
      beforeSummary:
        readProp(row, "beforeSummary", "BeforeSummary") == null
          ? undefined
          : asString(readProp(row, "beforeSummary", "BeforeSummary")),
      afterSummary:
        readProp(row, "afterSummary", "AfterSummary") == null
          ? undefined
          : asString(readProp(row, "afterSummary", "AfterSummary")),
      historyId:
        readProp(row, "historyId", "HistoryId") == null
          ? `audit-${index}-${asString(readProp(row, "at", "At"))}`
          : asString(readProp(row, "historyId", "HistoryId")),
    })),
    permissions: {
      canView: asBoolean(readProp(permissionsRaw, "canView", "CanView"), true),
      canEditCatalog: asBoolean(readProp(permissionsRaw, "canEditCatalog", "CanEditCatalog")),
      canEditCommercial: asBoolean(readProp(permissionsRaw, "canEditCommercial", "CanEditCommercial")),
      canEditInventory: asBoolean(readProp(permissionsRaw, "canEditInventory", "CanEditInventory")),
      canPublish: asBoolean(readProp(permissionsRaw, "canPublish", "CanPublish")),
    },
    catalogUpdatedAt: asString(readProp(item, "catalogUpdatedAt", "CatalogUpdatedAt")),
    readinessWarnings: Array.isArray(readProp(item, "readinessWarnings", "ReadinessWarnings"))
      ? (readProp(item, "readinessWarnings", "ReadinessWarnings") as unknown[]).map((warning) => asString(warning))
      : [],
    unsupportedMutations: Array.isArray(readProp(item, "unsupportedMutations", "UnsupportedMutations"))
      ? (readProp(item, "unsupportedMutations", "UnsupportedMutations") as unknown[]).map((name) => asString(name))
      : [],
    unitOfMeasureId: (() => {
      const text = asString(readProp(item, "unitOfMeasureId", "UnitOfMeasureId"));
      return text.length > 0 ? text : null;
    })(),
    quantityDecimalPlaces: asNumber(readProp(item, "quantityDecimalPlaces", "QuantityDecimalPlaces")),
    quantityStep: (() => {
      const raw = readProp(item, "quantityStep", "QuantityStep");
      return raw == null || raw === "" ? null : asNumber(raw);
    })(),
    unitCode: (() => {
      const text = asString(readProp(item, "unitCode", "UnitCode"));
      return text.length > 0 ? text : null;
    })(),
    unitDisplayName: (() => {
      const text = asString(readProp(item, "unitDisplayName", "UnitDisplayName"));
      return text.length > 0 ? text : null;
    })(),
    units: asRecordArray(readProp(item, "units", "Units")).map((row) => ({
      unitOfMeasureId: asString(readProp(row, "unitOfMeasureId", "UnitOfMeasureId")),
      code: asString(readProp(row, "code", "Code")),
      name: asString(readProp(row, "name", "Name")),
      shortName: asString(readProp(row, "shortName", "ShortName")),
    })),
    weightGrams: (() => {
      const raw = readProp(item, "weightGrams", "WeightGrams");
      return raw == null || raw === "" ? null : asNumber(raw);
    })(),
    lengthCentimeters: (() => {
      const raw = readProp(item, "lengthCentimeters", "LengthCentimeters");
      return raw == null || raw === "" ? null : asNumber(raw);
    })(),
    widthCentimeters: (() => {
      const raw = readProp(item, "widthCentimeters", "WidthCentimeters");
      return raw == null || raw === "" ? null : asNumber(raw);
    })(),
    heightCentimeters: (() => {
      const raw = readProp(item, "heightCentimeters", "HeightCentimeters");
      return raw == null || raw === "" ? null : asNumber(raw);
    })(),
  };
}

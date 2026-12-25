/** Typed, read-only reference transport for promotion authoring; data ownership stays in Catalog/Party/Offer. */
import { ADMIN_ACTOR_STORAGE_KEY, ADMIN_DEV_ACTOR_HEADER, adminRequestHeaders } from "../../../lib/admin/admin-result.ts";

export const PROMOTION_REFERENCE_PAGE_SIZE = 20;
export type PromotionPagedReferenceKind = "seller" | "brand" | "category" | "product" | "variant" | "market" | "offer" | "bundle";
export type PromotionOfferPurpose = "gift" | "sale";
export type PromotionReferencePrice = { amount: number | null; currency: string; sellerId: string };
export type PromotionReferenceOfferMeta = {
  productTitle?: string;
  variantLabel?: string;
  sellerLabel?: string;
  sellerSku?: string;
  status?: string;
  giftCapable?: boolean;
  saleCapable?: boolean;
  quantityPrecision?: number;
  quantityStep?: number | null;
  giftAvailableQuantity?: number | null;
};
export type PromotionReferenceBundleComponent = { offerId: string; quantity: number; sellerPartyId: string };
export type PromotionReferenceBundleMeta = {
  bundleRevision?: number;
  compositionMode?: string;
  sellerPartyId?: string;
  currency?: string;
  sellerLabel?: string;
  isPublishable?: boolean;
  components?: PromotionReferenceBundleComponent[];
};
export type PromotionReferenceRow = {
  id: string;
  label: string;
  source: "reference" | "unavailable";
  /** Offer-owned price snapshot; never inferred by the promotion preview. */
  price?: PromotionReferencePrice;
  offer?: PromotionReferenceOfferMeta;
  bundle?: PromotionReferenceBundleMeta;
};
export type PromotionReferencePage = { rows: PromotionReferenceRow[]; total: number; source: "reference" };

const optionalText = (value: unknown): string | undefined =>
  typeof value === "string" && value.trim() ? value.trim() : undefined;

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value)) throw new Error("reference-unavailable");
  return value as Record<string, unknown>;
}

export type PromotionReferenceRequest = (path: string, init: RequestInit) => Promise<Response>;

function actorValue(): string {
  return typeof window === "undefined" ? "" : window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY) ?? "";
}

const defaultReferenceRequest: PromotionReferenceRequest = (path, init) => {
  const headers = new Headers(adminRequestHeaders({ [ADMIN_DEV_ACTOR_HEADER]: actorValue() }));
  new Headers(init.headers).forEach((value, key) => headers.set(key, value));
  return fetch(path, { ...init, headers, cache: "no-store" });
};

function mapBundleComponents(raw: unknown): PromotionReferenceBundleComponent[] | undefined {
  if (raw === undefined || raw === null) return undefined;
  if (!Array.isArray(raw)) throw new Error("reference-unavailable");
  const components = raw.map(entry => {
    const component = record(entry);
    const offerId = optionalText(component.offerId);
    const sellerPartyId = optionalText(component.sellerPartyId);
    const quantity = component.quantity;
    if (!offerId || !sellerPartyId || typeof quantity !== "number" || !Number.isFinite(quantity) || quantity <= 0) {
      throw new Error("reference-unavailable");
    }
    return { offerId, quantity, sellerPartyId };
  });
  return components;
}

export function mapPromotionReferencePage(payload: unknown, offer = false, exactBundle = false): PromotionReferencePage {
  const obj = record(payload);
  if (!Array.isArray(obj.items) || obj.items.length > PROMOTION_REFERENCE_PAGE_SIZE
      || typeof obj.totalCount !== "number" || !Number.isSafeInteger(obj.totalCount)
      || obj.totalCount < obj.items.length) throw new Error("reference-unavailable");
  const rows: PromotionReferenceRow[] = obj.items.map(raw => {
    const row = record(raw), id = offer ? row.offerId : row.id;
    const label = offer
      ? [row.productTitle, row.variantLabel, row.sellerDisplayName, row.sellerSku]
          .filter(x => typeof x === "string" && x.trim()).join(" · ")
      : row.label;
    if (typeof id !== "string" || !id.trim() || typeof label !== "string") throw new Error("reference-unavailable");
    if (!offer) {
      const bundle: PromotionReferenceBundleMeta = {};
      if (typeof row.bundleRevision === "number" && Number.isSafeInteger(row.bundleRevision) && row.bundleRevision >= 1) bundle.bundleRevision = row.bundleRevision;
      const compositionMode = optionalText(row.compositionMode);
      if (compositionMode) bundle.compositionMode = compositionMode;
      const sellerPartyId = optionalText(row.sellerPartyId);
      if (sellerPartyId) bundle.sellerPartyId = sellerPartyId;
      const currency = optionalText(row.currency);
      if (currency && /^[A-Z]{3}$/.test(currency)) bundle.currency = currency;
      if (typeof row.isPublishable === "boolean") bundle.isPublishable = row.isPublishable;
      const components = mapBundleComponents(row.components);
      if (components) bundle.components = components;
      return {
        id, label: label.trim(), source: label.trim() ? "reference" as const : "unavailable" as const,
        ...(Object.keys(bundle).length > 0 ? { bundle } : {}),
      };
    }
    const amount = typeof row.amount === "number" && Number.isFinite(row.amount) ? row.amount : null;
    const currency = typeof row.currency === "string" ? row.currency.trim() : "";
    const sellerId = typeof row.sellerPartyId === "string" ? row.sellerPartyId.trim() : "";
    const offerMeta: PromotionReferenceOfferMeta = {};
    const productTitle = optionalText(row.productTitle), variantLabel = optionalText(row.variantLabel),
      sellerLabel = optionalText(row.sellerDisplayName), sellerSku = optionalText(row.sellerSku),
      status = optionalText(row.status);
    if (productTitle) offerMeta.productTitle = productTitle;
    if (variantLabel) offerMeta.variantLabel = variantLabel;
    if (sellerLabel) offerMeta.sellerLabel = sellerLabel;
    if (sellerSku) offerMeta.sellerSku = sellerSku;
    if (status) offerMeta.status = status;
    if (typeof row.giftCapable === "boolean") offerMeta.giftCapable = row.giftCapable;
    if (typeof row.saleCapable === "boolean") offerMeta.saleCapable = row.saleCapable;
    if (typeof row.giftAvailableQuantity === "number" && Number.isFinite(row.giftAvailableQuantity) && row.giftAvailableQuantity >= 0)
      offerMeta.giftAvailableQuantity = row.giftAvailableQuantity;
    if (row.unitQuantityMetadataAvailable === true && typeof row.unitQuantityDecimalPlaces === "number"
      && Number.isSafeInteger(row.unitQuantityDecimalPlaces) && row.unitQuantityDecimalPlaces >= 0 && row.unitQuantityDecimalPlaces <= 6
      && (row.unitQuantityStep == null || (typeof row.unitQuantityStep === "number" && Number.isFinite(row.unitQuantityStep) && row.unitQuantityStep > 0))) {
      offerMeta.quantityPrecision = row.unitQuantityDecimalPlaces;
      offerMeta.quantityStep = typeof row.unitQuantityStep === "number" ? row.unitQuantityStep : null;
    }
    return {
      id, label: label.trim(), source: label.trim() ? "reference" as const : "unavailable" as const,
      price: { amount, currency, sellerId }, offer: offerMeta,
    };
  });
  const keys = rows.map(row => exactBundle ? bundleReferenceIdentity(row.id, row.bundle?.bundleRevision) : row.id.toLowerCase());
  if (keys.some(key => !key) || new Set(keys).size !== rows.length) throw new Error("reference-unavailable");
  return { rows, total: obj.totalCount, source: "reference" };
}

async function enrichBundleSellerLabels(page: PromotionReferencePage, request: PromotionReferenceRequest): Promise<PromotionReferencePage> {
  const sellerIds = [...new Set(page.rows
    .map(row => row.bundle?.sellerPartyId?.toLowerCase())
    .filter((id): id is string => Boolean(id)))];
  if (sellerIds.length === 0) return page;
  try {
    const labels = new Map<string, string>();
    for (let index = 0; index < sellerIds.length; index += PROMOTION_REFERENCE_PAGE_SIZE) {
      const params = new URLSearchParams();
      sellerIds.slice(index, index + PROMOTION_REFERENCE_PAGE_SIZE)
        .forEach(id => params.append("includeId", id));
      const response = await request("/v1/admin/sellers/references?" + params, { cache: "no-store" });
      if (!response.ok) return page;
      const payload = record(await response.json());
      if (!Array.isArray(payload.items)) return page;
      payload.items.forEach((raw: unknown) => {
        const row = record(raw);
        const id = optionalText(row.id), label = optionalText(row.label);
        if (id && label) labels.set(id.toLowerCase(), label);
      });
    }
    return {
      ...page,
      rows: page.rows.map(row => {
        const sellerId = row.bundle?.sellerPartyId?.toLowerCase();
        const sellerLabel = sellerId ? labels.get(sellerId) : undefined;
        return sellerLabel ? { ...row, bundle: { ...row.bundle, sellerLabel } } : row;
      }),
    };
  } catch {
    return page;
  }
}

async function loadOfferSearchPage(search: string, page: number, purpose: PromotionOfferPurpose, request: PromotionReferenceRequest): Promise<PromotionReferencePage> {
  const response = await request("/v1/admin/offers/query", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      page,
      pageSize: PROMOTION_REFERENCE_PAGE_SIZE,
      search: search.trim() || undefined,
      sort: [],
      filters: [{ field: "capability", operator: "equals", value: purpose }],
    }),
    cache: "no-store",
  });
  if (!response.ok) throw new Error("reference-unavailable");
  return mapPromotionReferencePage(await response.json(), true);
}

/** Offer search uses its existing public admin grid contract; exact-ID rereads keep the references path. */
export async function loadPromotionReferencePage(kind: PromotionPagedReferenceKind, search: string, page: number,
    ids?: readonly string[], purpose: PromotionOfferPurpose = "gift", request: PromotionReferenceRequest = defaultReferenceRequest): Promise<PromotionReferencePage> {
  if (!Number.isSafeInteger(page) || page < 1 || page > 100000 || search.trim().length > 200
      || (purpose !== "gift" && purpose !== "sale")
      || (ids && (ids.length < 1 || ids.length > PROMOTION_REFERENCE_PAGE_SIZE || page !== 1
          || search.trim() || new Set(ids).size !== ids.length || ids.some(id => !id.trim())))) {
    throw new Error("reference-unavailable");
  }
  if (kind === "offer" && !ids) return loadOfferSearchPage(search, page, purpose, request);
  const path = kind === "seller" ? "/v1/admin/sellers/references"
    : kind === "market" ? "/v1/admin/offers/market-references"
    : kind === "offer" ? "/v1/admin/offers/references"
    : kind === "bundle" ? "/v1/admin/catalog/bundles/references"
    : "/v1/admin/catalog/references/" + kind;
  const params = kind === "offer" ? new URLSearchParams()
    : new URLSearchParams({ page: String(page), pageSize: String(PROMOTION_REFERENCE_PAGE_SIZE) });
  if (search.trim()) params.set("search", search.trim());
  ids?.forEach(id => params.append(kind === "market" ? "includeCode" : "includeId", id));
  const response = await request(path + "?" + params, { cache: "no-store" });
  if (!response.ok) throw new Error(kind === "market" && response.status === 409 ? "market-reference-unavailable" : "reference-unavailable");
  const result = mapPromotionReferencePage(await response.json(), kind === "offer");
  return kind === "bundle" ? enrichBundleSellerLabels(result, request) : result;
}

/** Immutable bundle reference key, independent of the mutable latest revision. */
export function bundleReferenceIdentity(id: string | null | undefined, revision: number | null | undefined): string {
  return id && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(id)
    && typeof revision === "number" && Number.isSafeInteger(revision) && revision > 0
    ? id.toLowerCase() + "@" + revision : "";
}

/** Bounded historical lookup across authorized owner routes; never substitutes latest. */
export async function loadBundleReferenceRevisions(keys: readonly string[], request: PromotionReferenceRequest | null | undefined,
  lane: "admin" | "seller" = "admin", sellerId?: string): Promise<PromotionReferenceRow[]> {
  if (request === null || (lane === "seller" && !request)) throw new Error("reference-unavailable");
  const read = request ?? defaultReferenceRequest;
  const normalized = [...new Set(keys.map(key => key.toLowerCase()))];
  for (const key of normalized) {
    const [id, rev, extra] = key.split("@");
    if (extra !== undefined || bundleReferenceIdentity(id, Number(rev)) !== key) throw new Error("reference-unavailable");
  }
  const result: PromotionReferenceRow[] = [];
  for (let index = 0; index < normalized.length; index += PROMOTION_REFERENCE_PAGE_SIZE) {
    const chunk = normalized.slice(index, index + PROMOTION_REFERENCE_PAGE_SIZE);
    const params = new URLSearchParams({ page: "1", pageSize: String(PROMOTION_REFERENCE_PAGE_SIZE) });
    chunk.forEach(key => params.append("includeRevision", key));
    const response = await read("/v1/" + lane + "/catalog/bundles/references?" + params, { cache: "no-store" });
    if (!response.ok) throw new Error("reference-unavailable");
    const page = mapPromotionReferencePage(await response.json(), false, true);
    const allowed = new Set(chunk);
    if (page.total !== page.rows.length || page.rows.some(row =>
      !allowed.has(bundleReferenceIdentity(row.id, row.bundle?.bundleRevision)) || !row.bundle?.sellerPartyId
      || (lane === "seller" && sellerId && row.bundle.sellerPartyId.toLowerCase() !== sellerId.toLowerCase())))
      throw new Error("reference-unavailable");
    const enriched = lane === "admin" ? await enrichBundleSellerLabels(page, read) : page;
    result.push(...enriched.rows);
  }
  return result;
}

"use client";

import { useCallback, useMemo, useRef, useState } from "react";
import type { GridServerQuery } from "../../../design-system/data-grid/types.ts";
import { AppGridSelectionDialog, Button } from "../../../design-system";
import type { GridColumnDef } from "../../../design-system/data-grid/types.ts";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import { partnerReferenceMessagesFor } from "../../../lib/i18n/partner-reference-messages.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { catalogComponentName, catalogReferenceLabel, catalogReferenceNumber } from "./catalog-reference-display.ts";
import {
  loadPromotionReferencePage, PROMOTION_REFERENCE_PAGE_SIZE,
  type PromotionOfferPurpose, type PromotionPagedReferenceKind, type PromotionReferenceRow, type PromotionReferenceRequest,
} from "../api/condition-reference-api.ts";
import { loadSellerReferencePage } from "../api/seller-promotion-reference-api.ts";
import { admittedOfferSelection, componentReferenceKey, enrichBundleComponentNames, readExactOfferReferences, referenceOfferEligible, supportedGiftBundle, uniqueReferenceIds, type BundleReferencePresentationRow } from "../api/campaign-reference-admission.ts";

export type CampaignCatalogReferencePickerProps = {
  kind: PromotionPagedReferenceKind;
  title?: string;
  single?: boolean;
  maximum?: number;
  existingIds?: ReadonlySet<string>;
  disabled?: boolean;
  offerPurpose?: PromotionOfferPurpose;
  requiredCurrency?: string;
  requiredSellerId?: string;
  /** Explicit null is an unavailable actor-scoped transport, not permission to use legacy credentials. */
  request?: PromotionReferenceRequest | null;
  lane?: "admin" | "seller";
  sellerId?: string;
  /** Restricts Offer selection to this bounded candidate set (bundle member Offers). */
  includeIds?: readonly string[];
  /** Preselects a previously committed row so the dialog shows it when reopened. */
  initialSelected?: readonly PromotionReferenceRow[];
  onConfirm: (rows: PromotionReferenceRow[]) => void;
  onClose: () => void;
};

/** Central AppGridSelectionDialog adapter over the real Catalog/Party/Offer reference APIs. */
export function CampaignCatalogReferencePicker(props: CampaignCatalogReferencePickerProps) {
  const { kind, title, single = false, maximum = single ? 1 : 20, existingIds, disabled = false,
    offerPurpose = "gift", requiredCurrency, requiredSellerId, request, lane = "admin", sellerId, includeIds, initialSelected, onConfirm, onClose } = props;
  const { locale } = useRegistryLocale();
  const m = promotionReferenceMessagesFor(locale.culture);
  const copy = partnerReferenceMessagesFor(locale.culture);
  const restricted = kind === "offer" && includeIds !== undefined;
  const includeKey = restricted ? JSON.stringify([lane, sellerId, offerPurpose, uniqueReferenceIds(includeIds ?? []), requiredCurrency, requiredSellerId]) : "";
  const queryKey = JSON.stringify([lane, sellerId, kind, offerPurpose, includeKey, requiredCurrency, requiredSellerId]);
  const [failure, setFailure] = useState<{ key: string; request: PromotionReferenceRequest | null | undefined } | null>(null);
  const failed = failure !== null && failure.key === queryKey && failure.request === request;
  const includedRef = useRef<{ key: string; request: PromotionReferenceRequest | null | undefined; promise: Promise<PromotionReferenceRow[]>; rows: PromotionReferenceRow[] | null } | null>(null);
  const loadIncluded = useCallback(async (): Promise<PromotionReferenceRow[]> => {
    const cached = includedRef.current;
    if (cached?.key === includeKey && cached.request === request) return cached.promise;
    const entry = {
      key: includeKey, request, rows: null as PromotionReferenceRow[] | null,
      promise: readExactOfferReferences(includeIds ?? [], offerPurpose, request, lane, sellerId),
    };
    includedRef.current = entry;
    void entry.promise.then(rows => { entry.rows = rows; }, () => {
      if (includedRef.current === entry) includedRef.current = null;
    });
    return entry.promise;
  }, [includeIds, includeKey, offerPurpose, request, lane, sellerId]);
  const queryAdapter = useCallback(async (q: GridServerQuery) => {
    if (!Number.isSafeInteger(q.page) || q.page < 1 || q.page > 100000 || (q.search ?? "").trim().length > 200
        || q.pageSize !== PROMOTION_REFERENCE_PAGE_SIZE || Object.keys(q.filters ?? {}).length
        || q.advancedFilter?.conditions.length) throw new Error(m.refInvalidPage);
    try {
      setFailure(null);
      if (request === null || (lane === "seller" && !request)) throw new Error(m.refLoadFailed);
      if (restricted) {
        const all = (await loadIncluded()).filter(row => referenceOfferEligible(row, {
          purpose: offerPurpose, includeIds, currency: requiredCurrency, sellerId: requiredSellerId, allowPendingValuation: offerPurpose === "gift",
        }));
        const term = (q.search ?? "").trim().toLowerCase();
        const filtered = term ? all.filter(row => row.label.toLowerCase().includes(term)) : all;
        const start = (q.page - 1) * PROMOTION_REFERENCE_PAGE_SIZE;
        return { rows: filtered.slice(start, start + PROMOTION_REFERENCE_PAGE_SIZE), total: filtered.length };
      }
      const page = lane === "seller"
        ? await loadSellerReferencePage(kind, q.search ?? "", q.page, undefined, offerPurpose, request!, { sellerId })
        : await loadPromotionReferencePage(kind, q.search ?? "", q.page, undefined, offerPurpose, request ?? undefined);
      return kind === "bundle" ? { ...page, rows: await enrichBundleComponentNames(page.rows, offerPurpose, request, lane, sellerId) } : page;
    } catch (error) {
      setFailure({ key: queryKey, request });
      throw error;
    }
  }, [restricted, kind, loadIncluded, m.refInvalidPage, m.refLoadFailed, offerPurpose, request, queryKey, includeIds, requiredCurrency, requiredSellerId, lane, sellerId]);
  const columns = useMemo<GridColumnDef<BundleReferencePresentationRow>[]>(() => {
    const base = { sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false } as const;
    if (kind === "offer") return [
      { ...base, id: "label", header: m.refNameColumn, width: 300, minWidth: 160,
        accessor: row => catalogReferenceLabel([row.offer?.productTitle, row.offer?.variantLabel].filter(Boolean).join(" · ") || row.label, row.id, copy.contractReferenceUnavailable) },
      { ...base, id: "seller", header: m.refSellerColumn, width: 200, minWidth: 120,
        accessor: row => catalogReferenceLabel(row.offer?.sellerLabel, row.price?.sellerId, copy.contractReferenceUnavailable) },
      { ...base, id: "price", header: m.refPriceColumn, width: 140, minWidth: 90,
        accessor: row => offerPurpose === "gift" ? copy.contractReferenceUnavailable : catalogReferenceNumber(row.price?.amount, locale.culture, m.refDash) },
      { ...base, id: "currency", header: m.refCurrencyColumn, width: 100, minWidth: 70,
        accessor: row => offerPurpose === "gift" ? m.refDash : row.price?.currency || m.refDash },
    ];
    if (kind === "bundle") return [
      { ...base, id: "label", header: m.refNameColumn, width: 320, minWidth: 160, accessor: row => catalogReferenceLabel(row.compositionLabel ?? row.id, row.id, copy.contractReferenceUnavailable) },
      { ...base, id: "seller", header: m.refSellerColumn, width: 200, minWidth: 120,
        accessor: row => catalogReferenceLabel(row.bundle?.sellerLabel, row.bundle?.sellerPartyId, copy.contractReferenceUnavailable) },
      { ...base, id: "currency", header: m.refCurrencyColumn, width: 100, minWidth: 70,
        accessor: row => row.bundle?.currency ?? m.refDash },
      { ...base, id: "components", header: m.refComponentsColumn, width: 220, minWidth: 120,
        accessor: row => (row.bundle?.components ?? []).map(c => catalogComponentName(row.componentNames?.get(componentReferenceKey(c.offerId, c.sellerPartyId)), c.offerId, copy.contractReferenceUnavailable) + " × " + catalogReferenceNumber(c.quantity, locale.culture, m.refDash)).join(" · ") || m.refDash },
    ];
    return [{ ...base, id: "label", header: m.refColumn, accessor: row => row.label, width: 440, minWidth: 160 }];
  }, [kind, m, copy, locale.culture, offerPurpose]);
  const offerRestriction = { purpose: offerPurpose, includeIds: restricted ? includeIds : undefined, currency: requiredCurrency, sellerId: requiredSellerId, allowPendingValuation: offerPurpose === "gift" };
  const offerValid = (row: PromotionReferenceRow) => referenceOfferEligible(row, offerRestriction);
  const initialRows = useMemo(() => restricted ? initialSelected?.filter(row => referenceOfferEligible(row, {
    purpose: offerPurpose, includeIds, currency: requiredCurrency, sellerId: requiredSellerId, allowPendingValuation: offerPurpose === "gift",
  })) : initialSelected, [restricted, initialSelected, offerPurpose, includeIds, requiredCurrency, requiredSellerId]);
  const admitted = (rows: readonly PromotionReferenceRow[]): PromotionReferenceRow[] | null => {
    if (!restricted) return [...rows];
    const current = includedRef.current;
    return current?.key === includeKey && current.request === request
      ? admittedOfferSelection(rows, current.rows, offerRestriction) : null;
  };
  const bundleValid = (row: PromotionReferenceRow) => {
    const bundle = row.bundle;
    if (row.source !== "reference" || !bundle) return false;
    return typeof bundle.bundleRevision === "number" && bundle.bundleRevision >= 1
      && typeof bundle.currency === "string" && /^[A-Z]{3}$/.test(bundle.currency)
      && (!requiredCurrency || bundle.currency === requiredCurrency)
      && Boolean(bundle.sellerPartyId)
      && (lane !== "seller" || !sellerId || bundle.sellerPartyId?.toLowerCase() === sellerId.toLowerCase())
      && Array.isArray(bundle.components) && bundle.components.length > 0
      && (!requiredSellerId || bundle.sellerPartyId?.toLowerCase() === requiredSellerId.toLowerCase())
      && (offerPurpose !== "gift" && offerPurpose !== "sale" || supportedGiftBundle(row));
  };
  const rowValid = (row: PromotionReferenceRow) => kind === "offer" ? offerValid(row)
    : kind === "bundle" ? bundleValid(row) : true;
  const invalidMessage = kind === "offer" ? (offerPurpose === "gift" ? m.refOfferInvalid : m.refSaleInvalid)
    : kind === "bundle" ? m.refBundleInvalid : m.refFix;
  const allowed = (ids: readonly string[]) => ids.length > 0 && ids.length <= maximum
    && new Set(ids).size === ids.length && ids.every(id => !existingIds?.has(id.toLowerCase()));
  const validateSelection = (rows: readonly PromotionReferenceRow[]) => {
    const current = admitted(rows);
    return request !== null && (lane !== "seller" || !!request) && current && allowed(current.map(row => row.id.toLowerCase())) && current.every(rowValid) ? null : invalidMessage;
  };
  const confirm = (rows: readonly PromotionReferenceRow[]) => {
    if (disabled || validateSelection(rows) !== null) return;
    const current = admitted(rows);
    if (current) onConfirm(current.map((row: BundleReferencePresentationRow) => {
      const { componentNames: _display, compositionLabel: _composition, ...reference } = row;
      return reference;
    }));
  };
  const titleText = title ?? (kind === "offer" ? copy.contractOfferPickerTitle
    : kind === "bundle" ? copy.contractBundlePickerTitle : copy.contractProductPickerTitle);
  if (failed) return <div role="alert" className="space-y-2"><p>{m.refLoadFailed}</p>
    <Button type="button" tone="ghost" onClick={onClose}>{m.refCancel}</Button></div>;
  return <div className="min-w-0 space-y-2" data-testid={"catalog-reference-picker-" + kind}>
    <AppGridSelectionDialog<BundleReferencePresentationRow>
      open={!disabled}
      onClose={onClose}
      onConfirm={rows => confirm(rows)}
      title={titleText}
      description={copy.contractReferencePickerDescription}
      columns={columns}
      queryAdapter={queryAdapter}
      initialSelected={initialRows}
      direction={locale.direction}
      culture={locale.culture}
      locale={locale.languageId === "fa" ? "fa" : "en"}
      gridId={kind === "offer" ? "promotion.catalog-reference.offer." + offerPurpose : "promotion.catalog-reference." + kind}
      testId={"catalog-reference-grid-" + kind}
      allLabel={m.refAll}
      selectedLabel={m.refSelected}
      confirmLabel={m.refConfirm}
      cancelLabel={m.refCancel}
      emptyLabel={m.refEmpty}
      clearLabel={m.refClear}
      rowNoun={{ fa: m.refRowNoun, en: m.refRowNoun }}
      pickerOptions={{ pageSize: PROMOTION_REFERENCE_PAGE_SIZE, single, searchDebounceMs: 300 }}
      validateSelection={rows => validateSelection(rows)}
      boundedMatching={maximum > 1 && !restricted ? {
        maximum,
        label: copy.contractReferenceSelectAllMatching,
        limitLabel: m.refRefineSearch,
        errorLabel: m.refLoadFailed,
        read: async (query, total) => {
          const collected: PromotionReferenceRow[] = [];
          for (let page = 1; page <= Math.ceil(total / PROMOTION_REFERENCE_PAGE_SIZE); page++) {
            const result = await queryAdapter({ ...query, page, pageSize: PROMOTION_REFERENCE_PAGE_SIZE });
            if (result.total !== total) throw new Error("reference-count-changed");
            collected.push(...result.rows);
          }
          if (collected.length !== total || new Set(collected.map(row => row.id)).size !== total) {
            throw new Error("reference-count-changed");
          }
          return collected.filter(row => !existingIds?.has(row.id.toLowerCase()) && rowValid(row));
        },
      } : undefined}
    />
  </div>;
}

"use client";

/**
 * TOOBA-S11-A — unified gift editor shared by the all-gifts («هدیه») and customer-choice
 * («هدیه انتخابی») benefits. Products (Offer identity) and authoritative Bundles are equivalent
 * typed candidates selected through the existing central AppGridSelectionDialog; no shared
 * modal/grid/pager/CSS changes. The production adapter fails closed until real Offer/Bundle/
 * inventory contracts exist.
 */
import { useMemo, useState } from "react";
import { Trash2 } from "lucide-react";
import { AppGridSelectionDialog, Button, Field, Input, MessageBox } from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid/types";
import { legacyResourceLocaleForCulture } from "../../../lib/i18n/locale.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { partnerReferenceMessagesFor } from "../../../lib/i18n/partner-reference-messages.ts";
import { CampaignCatalogReferencePicker } from "../components/campaign-catalog-reference-picker.tsx";
import { useReferenceRows, offerName } from "../components/campaign-gift-rows-field.tsx";
import { catalogReferenceLabel } from "../components/catalog-reference-display.ts";
import { exactBundleReferenceConstraint, referenceOfferEligible } from "../api/campaign-reference-admission.ts";
import { bundleReferenceIdentity, type PromotionReferenceRequest, type PromotionReferenceRow } from "../api/condition-reference-api.ts";
import { giftReferenceRowEditable, type GiftReferenceEditAccess } from "./preview-gift-reference-authority.ts";
import { usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";
import {
  PREVIEW_GIFT_CANDIDATE_PAGE_SIZE,
  PREVIEW_GIFT_HARNESS_LABEL,
  PREVIEW_GIFT_ITEMS_VERSION,
  PREVIEW_GIFT_MAX_ITEMS,
  createGiftSelectionAdapter,
  previewGiftCandidateFromItem,
  previewGiftIsV2,
  previewGiftMergeSelection,
  previewGiftQuantityIssues,
  previewGiftRemoveItem,
  previewGiftSelectedPageCount,
  previewGiftSelectedPageOf,
  previewGiftSetQuantity,
  previewGiftSelectionValidate,
  type PreviewGiftCandidate,
  type PreviewGiftItem,
  type PreviewGiftSource,
} from "./preview-gift-candidates.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { createGiftDesignSampleAdapter } from "./preview-gift-design-samples.ts";
import { useApprovedCatalog } from "./catalog-context.tsx";
import { parsePreviewGiftQuantity } from "./preview-numeric-input.ts";

type GiftReward = Extract<PreviewReward, { kind: "gift-line" }>;
type GiftPickerRow = PreviewGiftCandidate & { id: string };

function precisionOf(item: PreviewGiftItem): number {
  const precision = item.quantityPrecision;
  return typeof precision === "number" && Number.isSafeInteger(precision) && precision >= 0 && precision <= 6 ? precision : 0;
}

function GiftQuantityInput({ item, culture, label, testId, raw, disabled, onChange, onBlur }: {
  item: PreviewGiftItem; culture: string; label: string; testId: string; raw?: string; disabled?: boolean;
  onChange: (text: string, quantity: number) => void; onBlur: () => void;
}) {
  const precision = precisionOf(item);
  const format = useMemo(() => new Intl.NumberFormat(culture, { useGrouping: false, maximumFractionDigits: 6 }), [culture]);
  const invalid = previewGiftQuantityIssues(item).length > 0;
  return (
    <Input type="text" inputMode={precision > 0 ? "decimal" : "numeric"} dir="ltr" className="!w-20 !min-h-8 !text-center tabular-nums"
      disabled={disabled} aria-label={label} aria-invalid={invalid ? true : undefined} data-testid={testId}
      value={raw ?? format.format(item.quantity)}
      onChange={(event) => {
        const text = event.target.value;
        const value = parsePreviewGiftQuantity(text, culture);
        const valid = value !== null && previewGiftQuantityIssues({ ...item, quantity: value }).length === 0;
        // Invalid raw text remains visible across pages and makes the draft invalid, rather than retaining a hidden valid quantity.
        onChange(text, valid && value !== null ? value : 0);
      }}
      onBlur={() => { if (!invalid) onBlur(); }} />
  );
}

function GiftCountInput({ id, label, value, culture, placeholder, testId, onChange }: {
  id: string; label: string; value: number | null; culture: string; placeholder?: string; testId: string; onChange: (value: number | null) => void;
}) {
  const format = useMemo(() => new Intl.NumberFormat(culture, { useGrouping: false }), [culture]);
  const [raw, setRaw] = useState<string | null>(null);
  return (
    <Field id={id} label={label}>
      <Input type="text" inputMode="numeric" dir="ltr" className="!text-center tabular-nums" data-testid={testId} placeholder={placeholder}
        value={raw ?? (value === null ? "" : format.format(value))}
        onChange={(event) => {
          const text = event.target.value;
          setRaw(text);
          if (text.trim() === "") { onChange(null); return; }
          const parsed = parsePreviewGiftQuantity(text, culture);
          if (parsed !== null && Number.isSafeInteger(parsed) && parsed >= 1) onChange(parsed);
        }}
        onBlur={() => setRaw(null)} />
    </Field>
  );
}

function mergeErrorMessage(code: string, m: ReturnType<typeof promotionPreviewMessagesFor>): string {
  switch (code) {
    case "gift-items-limit": return m.giftModalLimitReached;
    case "gift-duplicate-item": return m.giftModalInvalidSelection;
    case "gift-candidate-unauthorized": return m.giftAuthorizationError;
    case "gift-candidate-pending": return m.giftAuthorizationError;
    case "gift-fixture-not-allowed": return m.giftModalInvalidSelection;
    default: return m.giftModalInvalidSelection;
  }
}

export function PreviewUnifiedGiftFields({ reward, mode, currency = "", giftEditAccess = "none", tierMode = false, onChange }: {
  reward: GiftReward;
  mode: "all" | "choice";
  currency?: string;
  giftEditAccess?: GiftReferenceEditAccess;
  /** Tier reward controls repetition; share only the gift selection, quantity and reference fields. */
  tierMode?: boolean;
  onChange: (reward: PreviewReward) => void;
}) {
  const registry = useRegistryLocale();
  const culture = registry.locale.culture;
  const m = promotionPreviewMessagesFor(culture);
  const fmtInt = useMemo(() => new Intl.NumberFormat(culture, { useGrouping: false }), [culture]);
  const catalog = useApprovedCatalog();
  const runtime = usePromotionPartnerRuntime();
  const operationalAdapter = catalog.giftSelectionAdapter;
  const realAdapter = useMemo(() => operationalAdapter ?? createGiftSelectionAdapter(), [operationalAdapter]);
  const items = reward.design?.giftItems ?? [];
  const sampleMode = !catalog.operational && operationalAdapter === null && realAdapter.contractStatus.status === "blocked" && items.every(item => item.fixtureLabel === PREVIEW_GIFT_HARNESS_LABEL);
  // The design sample adapter is built only for the explicitly sample-mode preview. In the operational
  // workspace it is never instantiated, so the throw-only operational provider cannot fire on mount and
  // no fixture candidate set can leak into a real authoring flow.
  const sampleAdapter = useMemo(
    () => (sampleMode ? createGiftDesignSampleAdapter(culture) : null),
    [sampleMode, culture],
  );
  const adapter = sampleMode && sampleAdapter ? sampleAdapter : realAdapter;
  const [page, setPage] = useState(1);
  const [quantityRaw, setQuantityRaw] = useState<Record<string, string>>({});
  const [source, setSource] = useState<PreviewGiftSource>("offer");
  const [modalSource, setModalSource] = useState<PreviewGiftSource | null>(null);
  const [modalError, setModalError] = useState<string | null>(null);
  const referenceRequest: PromotionReferenceRequest | null | undefined = catalog.operational
    ? runtime.kind === "operational" ? runtime.request : null
    : sampleMode ? null : undefined;
  const referenceLane = runtime.kind === "operational" ? runtime.lane ?? "admin" : "admin";
  const referenceSellerId = runtime.kind === "operational" ? runtime.sellerId ?? undefined : undefined;
  const mayEdit = (supplierId: string) => !catalog.operational || giftReferenceRowEditable(giftEditAccess, referenceSellerId, supplierId);
  const maySelect = !catalog.operational || (giftEditAccess !== "none" && items.every(item => mayEdit(item.sellerId)));
  const [referencePick, setReferencePick] = useState<{ key: string; request: PromotionReferenceRequest | null | undefined } | null>(null);
  const copy = partnerReferenceMessagesFor(culture);
  const referenceRows = useReferenceRows(
    items.map(item => item.referenceOfferId ?? ""),
    items.map(item => item.kind === "bundle" ? bundleReferenceIdentity(item.bundleId, item.bundleRevision) : ""),
    referenceRequest, referenceLane, referenceSellerId);
  const referenceConstraintFor = (item: PreviewGiftItem) =>
    referenceRequest !== null && item.kind === "bundle" && item.bundleId && item.components?.length
      ? exactBundleReferenceConstraint(referenceRows[bundleReferenceIdentity(item.bundleId, item.bundleRevision)], {
        bundleId: item.bundleId, revision: item.bundleRevision, currency, sellerId: item.sellerId, components: item.components,
      }) : null;
  const referenceItem = referencePick && referencePick.request === referenceRequest
    ? items.find(item => item.key === referencePick.key && item.kind === "bundle") : undefined;
  const referenceConstraint = referenceItem ? referenceConstraintFor(referenceItem) : null;
  const pageState = previewGiftSelectedPageOf(items, page);
  const repeatEnabled = mode === "all" && reward.design?.repeatEnabled === true;

  const commit = (patch: { giftItems?: PreviewGiftItem[]; repeatEnabled?: boolean; repeatStep?: number | null; repeatCap?: number | null }) => {
    const nextDesign = {
      ...reward.design,
      giftVersion: PREVIEW_GIFT_ITEMS_VERSION,
      giftItems: patch.giftItems ?? items,
      ...(patch.repeatEnabled !== undefined ? { repeatEnabled: patch.repeatEnabled } : {}),
      ...(patch.repeatStep !== undefined ? { repeatStep: patch.repeatStep ?? undefined } : {}),
      ...(patch.repeatCap !== undefined ? { repeatCap: patch.repeatCap } : {}),
    };
    onChange({
      ...reward,
      giftMode: mode === "choice" ? "choice" : "different",
      ...(mode === "choice" ? { chooseCount: 1 } : {}),
      design: nextDesign,
    } as PreviewReward);
  };

  const updateItems = (nextItems: PreviewGiftItem[]) => {
    const keys = new Set(nextItems.map(item => item.key));
    setQuantityRaw(old => Object.fromEntries(Object.entries(old).filter(([key]) => keys.has(key))));
    const nextPageCount = previewGiftSelectedPageCount(nextItems.length);
    if (page > nextPageCount) setPage(nextPageCount);
    commit({ giftItems: nextItems });
  };

  const setBundleReferenceOffer = (key: string, picked: PromotionReferenceRow) => {
    const item = items.find(row => row.key === key && row.kind === "bundle");
    const constraint = item ? referenceConstraintFor(item) : null;
    if (!item || !mayEdit(item.sellerId) || !constraint || !referenceOfferEligible(picked, { purpose: "gift", currency, sellerId: constraint.sellerId, includeIds: constraint.includeIds, allowPendingValuation: true })) return;
    updateItems(items.map(row => row.key === key && row.kind === "bundle" ? { ...row, referenceOfferId: picked.id } : row));
    setReferencePick(null);
  };

  const initialSelected = useMemo<GiftPickerRow[]>(
    () => items.filter(item => item.kind === modalSource).map((item) => ({ ...previewGiftCandidateFromItem(item), id: item.key })),
    [reward.design?.giftItems, modalSource],
  );

  const columns = useMemo<GridColumnDef<GiftPickerRow>[]>(() => [
    { id: "product", header: m.giftColItem, accessor: (row) => catalogReferenceLabel(row.productTitle, row.kind === "offer" ? row.offerId : row.bundleId, copy.contractReferenceUnavailable), width: 260, minWidth: 150, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "type", header: m.giftColTypeLabel, accessor: (row) => row.kind === "bundle" ? m.giftTypeBundle : m.giftTypeOffer, width: 110, minWidth: 80, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "variant", header: m.giftColVariant, accessor: (row) => row.variantLabel || m.dash, width: 170, minWidth: 110, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "seller", header: m.giftColSeller, accessor: (row) => catalogReferenceLabel(row.sellerName, row.sellerId, copy.contractReferenceUnavailable), width: 170, minWidth: 110, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "stock", header: m.giftStockColumn, accessor: row => row.availability === "available" ? m.giftStockAvailable : row.availability === "unavailable" ? m.giftStockUnavailable : m.giftStockUnknown, width: 120, minWidth: 100, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "capability", header: m.giftCapabilityColumn, accessor: (row) => row.capability === "gift-only" ? m.tierGiftCapabilityGiftOnly : m.tierGiftCapabilityBoth, width: 150, minWidth: 110, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
  ], [m, copy]);

  const queryAdapter = useMemo(() => async (query: GridServerQuery) => {
    if (!modalSource) return { rows: [], total: 0 };
    const result = await adapter.readPage({ source: modalSource, search: query.search ?? "", page: query.page, pageSize: query.pageSize });
    const rows: GiftPickerRow[] = result.rows
      .filter((candidate) => sampleMode ? candidate.fixtureLabel === PREVIEW_GIFT_HARNESS_LABEL : !candidate.fixtureLabel)
      .map((candidate) => ({ ...candidate, id: candidate.key }));
    return { rows, total: result.total };
  }, [adapter, modalSource, sampleMode]);

  const validateSelection = (rows: readonly GiftPickerRow[]): string | null => {
    if (!maySelect || rows.some(row => !mayEdit(row.sellerId))) return m.giftAuthorizationError;
    if (rows.length + items.filter(item => item.kind !== modalSource).length > PREVIEW_GIFT_MAX_ITEMS) return m.giftModalLimitReached;
    const candidates = rows.map(({ id: _id, ...candidate }) => candidate);
    const validation = previewGiftSelectionValidate(candidates, { fixtureAllowed: sampleMode });
    if (!validation.ok) return mergeErrorMessage(validation.code, m);
    return null;
  };

  const confirmModal = (rows: readonly GiftPickerRow[]) => {
    if (!maySelect || rows.some(row => !mayEdit(row.sellerId))) { setModalError(m.giftAuthorizationError); return; }
    const candidates = [...items.filter(item => item.kind !== modalSource).map(item => previewGiftCandidateFromItem(item)), ...rows.map(({ id: _id, ...candidate }) => candidate)];
    const result = previewGiftMergeSelection(items, candidates, { mode, fixtureAllowed: sampleMode });
    if (!result.ok) {
      setModalError(mergeErrorMessage(result.code, m));
      return;
    }
    setModalError(null);
    setModalSource(null);
    updateItems(result.items);
  };

  const removeItem = (key: string) => { const item = items.find(row => row.key === key); if (item && mayEdit(item.sellerId)) updateItems(previewGiftRemoveItem(items, key)); };
  const setQuantity = (key: string, text: string, quantity: number) => {
    const item = items.find(row => row.key === key);
    if (!item || !mayEdit(item.sellerId)) return;
    setQuantityRaw(old => ({ ...old, [key]: text }));
    commit({ giftItems: previewGiftSetQuantity(items, key, quantity) });
  };
  const clearQuantityRaw = (key: string) => setQuantityRaw(old => { const next = { ...old }; delete next[key]; return next; });

  const selectedCount = promotionPreviewText(m.giftSelectedCount, { count: fmtInt.format(items.length), limit: fmtInt.format(PREVIEW_GIFT_MAX_ITEMS) });

  return (
    <div className="space-y-3 text-start" data-testid="promotion-unified-gift">
      <div className="flex flex-wrap items-center justify-between gap-2" data-testid="gift-selected-header">
        <div className="flex min-w-0 flex-wrap items-center gap-2">
          <span className="text-sm font-bold text-foreground">{m.giftHeader}</span>
          <span className="text-[11px] text-muted tabular-nums" data-testid="gift-selected-count">{selectedCount}</span>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <div className="grid grid-cols-2 rounded-xl border border-border bg-secondary/40 p-0.5" role="radiogroup" aria-label={m.giftSourceLabel}>
            {(["offer", "bundle"] as const).map((entry) => (
              <label key={entry} className={`relative flex min-h-8 min-w-16 cursor-pointer items-center justify-center rounded-lg px-2 py-1 text-xs transition-colors focus-within:ring-2 focus-within:ring-primary ${source === entry ? "bg-surface text-primary font-semibold shadow-sm" : "text-muted hover:text-foreground"}`}>
                <input className="sr-only" type="radio" name={`${reward.id}-gift-source`} value={entry} data-testid={`gift-source-${entry}`}
                  checked={source === entry} onChange={() => setSource(entry)} />
                {entry === "offer" ? m.giftSourceOffer : m.giftSourceBundle}
              </label>
            ))}
          </div>
          <Button type="button" tone="secondary" className="min-h-8 px-3 text-xs" data-testid={tierMode ? "tier-add-gift" : "gift-select-open"} disabled={!maySelect}
            onClick={() => { setModalError(null); setModalSource(source); }}>
            {m.giftSelectButton}
          </Button>
        </div>
      </div>

      <p className="text-xs text-muted">{m.giftValuationPerGiftHint}</p>
      {!maySelect ? <p role="note" className="text-xs text-warning">{m.giftAuthorizationError}</p> : null}
      <div className="flex flex-wrap items-center justify-between gap-2" data-testid="gift-pending-note">
        <p role="note" className="min-w-0 flex-1 text-xs text-warning">{sampleMode ? m.giftDesignSampleNote : operationalAdapter ? m.giftStockReadNote : ((source === "bundle" ? m.giftModalPendingBundle : m.giftModalPendingOffer) + " " + m.giftPendingInventoryNote)}</p>
      </div>

      <div className="overflow-x-auto rounded-lg border border-border" data-testid="gift-selected-table-wrap">
        <table className="w-full min-w-[560px] border-collapse text-start text-xs" data-testid="gift-selected-table">
          <thead>
            <tr className="bg-secondary/40 text-[11px] text-muted">
              <th scope="col" className="px-2 py-1.5 text-start font-bold">{m.giftColItem}</th>
              <th scope="col" className="px-2 py-1.5 text-start font-bold">{m.giftColTypeLabel}</th>
              <th scope="col" className="px-2 py-1.5 text-start font-bold">{m.giftColVariant}</th>
              <th scope="col" className="px-2 py-1.5 text-start font-bold">{m.giftColSeller}</th>
              {mode === "all" ? <th scope="col" className="px-2 py-1.5 text-start font-bold">{m.giftColQuantity}</th> : null}
              <th scope="col" className="px-2 py-1.5 text-start font-bold">{m.giftColAction}</th>
            </tr>
          </thead>
          <tbody>
            {pageState.rows.length === 0 ? (
              <tr data-testid="gift-selected-empty">
                <td colSpan={mode === "all" ? 6 : 5} className="px-2 py-3 text-center text-[11px] text-muted">{m.giftSelectedEmpty}</td>
              </tr>
            ) : pageState.rows.map((item, rowIndex) => {
              const index = (pageState.page - 1) * 8 + rowIndex;
              const constraint = item.kind === "bundle" ? referenceConstraintFor(item) : null;
              const variant = item.kind === "bundle"
                ? (item.variantLabel ? item.variantLabel : `${m.spVersion} ${fmtInt.format(item.bundleRevision ?? 0)}`)
                : (item.variantLabel || m.dash);
              return (
                <tr key={item.key} className="border-t border-border align-middle" data-testid={`gift-selected-row-${index}`} data-gift-key={item.key} data-gift-kind={item.kind}>
                  <td className="break-words px-2 py-1.5 font-medium">
                    <span>{catalogReferenceLabel(item.productTitle, item.kind === "offer" ? item.offerId : item.bundleId, copy.contractReferenceUnavailable)}</span>
                    {item.kind === "bundle" ? (
                      <span className="mt-1 block">
                        <span className="text-[10px] text-muted">{copy.contractReferenceOfferPick}</span>
                        <span className="block break-words text-[11px]">
                          {item.referenceOfferId
                            ? catalogReferenceLabel(offerName(referenceRows[item.referenceOfferId.toLowerCase()]), item.referenceOfferId, copy.contractReferenceUnavailable)
                            : m.dash}
                        </span>
                        <Button type="button" tone="secondary" className="mt-1 min-h-7 px-2 text-[11px]"
                          data-testid={`gift-reference-offer-${index}`} disabled={!constraint || !mayEdit(item.sellerId)}
                          onClick={() => setReferencePick({ key: item.key, request: referenceRequest })}>
                          {item.referenceOfferId ? copy.contractChange : copy.contractReferenceOfferPick}
                        </Button>
                        {!constraint ? <span className="block text-xs text-muted">{copy.contractReferenceUnavailable}</span> : null}
                      </span>
                    ) : null}
                  </td>
                  <td className="whitespace-nowrap px-2 py-1.5">{item.kind === "bundle" ? m.giftTypeBundle : m.giftTypeOffer}</td>
                  <td className="break-words px-2 py-1.5">{variant}</td>
                  <td className="break-words px-2 py-1.5">{catalogReferenceLabel(item.sellerName, item.sellerId, copy.contractReferenceUnavailable)}</td>
                  {mode === "all" ? (
                    <td className="px-2 py-1.5">
                      <GiftQuantityInput item={item} culture={culture} label={m.giftColQuantity} testId={`gift-quantity-${index}`}
                        raw={quantityRaw[item.key]} disabled={!mayEdit(item.sellerId)} onChange={(text, quantity) => setQuantity(item.key, text, quantity)} onBlur={() => clearQuantityRaw(item.key)} />
                    </td>
                  ) : null}
                  <td className="px-2 py-1.5">
                    <Button type="button" tone="ghost" className="!h-8 !min-h-8 !w-8 !p-0 text-muted hover:!text-danger hover:!bg-danger/10" data-testid={`gift-remove-${index}`}
                      disabled={!mayEdit(item.sellerId)} aria-label={`${m.giftRemoveAction} ${item.productTitle}`} title={m.giftRemoveAction} onClick={() => removeItem(item.key)}>
                      <Trash2 className="h-4 w-4" aria-hidden="true" />
                    </Button>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      {pageState.showPager ? (
        <div className="flex flex-wrap items-center justify-between gap-2 text-[11px]" data-testid="gift-selected-pager">
          <span className="text-muted tabular-nums" data-testid="gift-page-status">
            {promotionPreviewText(m.giftPageStatus, { page: fmtInt.format(pageState.page), pages: fmtInt.format(pageState.pageCount) })}
          </span>
          <div className="flex items-center gap-1.5">
            <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" disabled={!pageState.hasPrev}
              data-testid="gift-page-prev" onClick={() => setPage(Math.max(1, pageState.page - 1))}>{m.giftPagePrev}</Button>
            <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" disabled={!pageState.hasNext}
              data-testid="gift-page-next" onClick={() => setPage(Math.min(pageState.pageCount, pageState.page + 1))}>{m.giftPageNext}</Button>
          </div>
        </div>
      ) : null}

      {tierMode ? null : mode === "choice" ? (
        <p role="note" className="text-[11px] text-muted" data-testid="gift-choice-fixed-note">{m.giftChoiceFixedNote}</p>
      ) : (
        <div className="space-y-2" data-testid="gift-repeat-section">
          <fieldset className="min-w-0">
            <legend className="mb-1 text-[11px] font-bold text-muted">{m.giftRepeatLabel2}</legend>
            <div className="grid max-w-xs grid-cols-2 rounded-xl border border-border bg-secondary/40 p-1" role="radiogroup" aria-label={m.giftRepeatLabel2}>
              {([
                { value: false, key: "once", label: m.giftRepeatOnce2 },
                { value: true, key: "repeating", label: m.giftRepeatRepeating2 },
              ] as const).map((option) => (
                <label key={option.key} className={`relative flex min-h-8 min-w-0 cursor-pointer items-center justify-center rounded-lg px-2 py-1.5 text-center text-xs transition-colors focus-within:ring-2 focus-within:ring-primary ${repeatEnabled === option.value ? "bg-surface text-primary font-semibold shadow-sm" : "text-muted hover:text-foreground"}`}>
                  <input className="sr-only" type="radio" name={`${reward.id}-gift-repeat`} value={option.key} data-testid={`gift-repeat-${option.key}`}
                    checked={repeatEnabled === option.value}
                    onChange={() => commit({
                      repeatEnabled: option.value,
                      ...(option.value ? { repeatStep: typeof reward.design?.repeatStep === "number" && reward.design.repeatStep > 0 ? reward.design.repeatStep : 30 } : {}),
                    })} />
                  {option.label}
                </label>
              ))}
            </div>
          </fieldset>
          {repeatEnabled ? (
            <div className="grid gap-2 sm:grid-cols-2">
              <GiftCountInput id={`${reward.id}-gift-repeat-step`} label={m.giftRepeatStepLabel} culture={culture}
                value={reward.design?.repeatStep ?? null} testId="gift-repeat-step-input"
                onChange={(value) => { if (value !== null) commit({ repeatStep: value }); }} />
              <GiftCountInput id={`${reward.id}-gift-repeat-cap`} label={m.giftRepeatCapLabel} culture={culture}
                value={reward.design?.repeatCap ?? null} placeholder={m.limitsNone} testId="gift-repeat-cap-input"
                onChange={(value) => commit({ repeatCap: value })} />
            </div>
          ) : null}
          <p className="text-[11px] text-muted" data-testid="gift-repeat-note">{m.giftRepeatNote}</p>
        </div>
      )}

      {modalError ? <p role="alert" className="text-[11px] font-semibold text-danger" data-testid="gift-modal-error">{modalError}</p> : null}

      {modalSource !== null && maySelect ? (
        <AppGridSelectionDialog<GiftPickerRow>
          open
          onClose={() => { setModalSource(null); setModalError(null); }}
          onConfirm={confirmModal}
          title={modalSource === "bundle" ? m.giftModalTitleBundle : m.giftModalTitleOffer}
          description={sampleMode ? m.giftDesignSampleNote : (modalSource === "bundle" ? m.giftModalPendingBundle : m.giftModalPendingOffer)}
          columns={columns}
          queryAdapter={queryAdapter}
          initialSelected={initialSelected}
          locale={legacyResourceLocaleForCulture(culture)}
          culture={culture}
          direction={registry.locale.direction}
          gridId="promotion-gift-item-selector"
          testId={tierMode ? "tier-gift-picker" : "promotion-gift-selection-dialog"}
          allLabel={m.giftHeader}
          selectedLabel={m.giftModalSelectedLabel}
          confirmLabel={m.giftModalConfirm}
          cancelLabel={m.giftModalCancel}
          emptyLabel={sampleMode ? m.giftSelectedEmpty : (modalSource === "bundle" ? m.giftModalEmptyBundle : m.giftModalEmptyOffer)}
          clearLabel={m.giftModalClear}
          rowNoun={{ fa: m.giftModalRowNoun, en: m.giftModalRowNoun }}
          pickerOptions={{ pageSize: PREVIEW_GIFT_CANDIDATE_PAGE_SIZE, searchDebounceMs: 300 }}
          validateSelection={validateSelection}
        />
      ) : null}

      {referenceItem && referenceConstraint && mayEdit(referenceItem.sellerId) ? (
        <CampaignCatalogReferencePicker
          kind="offer" single offerPurpose="gift" requiredCurrency={currency} requiredSellerId={referenceConstraint.sellerId}
          request={referenceRequest} lane={referenceLane} sellerId={referenceSellerId}
          title={copy.contractReferenceOfferPick}
          includeIds={referenceConstraint.includeIds}
          initialSelected={referenceRows[referenceItem.referenceOfferId?.toLowerCase() ?? ""]
            ? [referenceRows[referenceItem.referenceOfferId!.toLowerCase()]!]
            : undefined}
          onConfirm={selected => { const picked = selected[0]; if (picked) setBundleReferenceOffer(referenceItem.key, picked); }}
          onClose={() => setReferencePick(null)} />
      ) : null}
    </div>
  );
}

/** Historical gift records stay readable and unchanged until an explicit conversion is confirmed. */
export function PreviewLegacyGiftReadonly({ reward, mode, onChange }: {
  reward: GiftReward;
  mode: "all" | "choice";
  onChange: (reward: PreviewReward) => void;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const [confirm, setConfirm] = useState(false);
  const repair = () => {
    onChange({
      ...reward,
      giftMode: mode === "choice" ? "choice" : "different",
      ...(mode === "choice" ? { chooseCount: 1 } : {}),
      design: {
        ...reward.design,
        giftVersion: PREVIEW_GIFT_ITEMS_VERSION,
        giftItems: [],
        repeatEnabled: false,
        repeatStep: undefined,
        repeatCap: undefined,
      },
    } as PreviewReward);
    setConfirm(false);
  };
  return (
    <div className="space-y-2" data-testid="gift-legacy-readonly">
      {reward.giftMode === "same" ? <p role="alert" className="rounded-lg border border-danger/40 bg-danger/5 px-2 py-1 text-[11px] text-danger">{m.giftLegacyInvalid}</p> : null}
      <p role="note" className="rounded-lg border border-warning/40 bg-warning/5 p-2 text-[11px] text-warning">{m.giftLegacyNote}</p>
      <Button type="button" tone="secondary" className="min-h-9 px-3 text-xs" data-testid="gift-legacy-repair-open" onClick={() => setConfirm(true)}>
        {m.giftLegacyRepair}
      </Button>
      <MessageBox tone="warning" open={confirm} title={m.giftLegacyRepairTitle} text={m.giftLegacyRepairText} testId="gift-legacy-repair-confirmation"
        onClose={() => setConfirm(false)}
        actions={<>
          <Button type="button" tone="secondary" data-testid="gift-legacy-repair-cancel" onClick={() => setConfirm(false)}>{m.giftLegacyRepairCancel}</Button>
          <Button type="button" tone="primary" data-testid="gift-legacy-repair-confirm" onClick={repair}>{m.giftLegacyRepairConfirm}</Button>
        </>} />
    </div>
  );
}

export function previewUnifiedGiftIsLegacy(reward: GiftReward): boolean {
  return !previewGiftIsV2(reward.design);
}

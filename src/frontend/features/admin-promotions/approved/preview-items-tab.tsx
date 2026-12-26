"use client";

/**
 * S11-A ITEM-SCOPE-UAT-01 — simplified Items tab with exactly three explicit modes
 * (all authorized goods / direct selection / dynamic selection), real server-side counts
 * from the single item-scope resolver, shared server-owned selection dialogs and one
 * read-only matched-items viewer.
 */
import { legacyResourceLocaleForCulture } from "../../../lib/i18n/locale.ts";
import { useEffect, useMemo, useState } from "react";
import { Button, MessageBox, type AppGridServerSelectionAdapter, type AppGridServerSelectionCommit, type AppGridServerSelectionLabels } from "../../../design-system";
import { AppGridSelectionDialog } from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid/types";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { useApprovedCatalog } from "./catalog-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../lib/i18n/registry-locale-model.ts";
import { PREVIEW_SET_PRICE_BUNDLES, previewBundleSupported } from "./preview-model-set-price.ts";
import { PreviewPaidBundlesSelection } from "./preview-paid-bundles-selection.tsx";
import { scopedHasOrdinarySelection } from "./preview-scoped-price-model.ts";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import type { PreviewCampaign, PreviewLocale } from "./preview-model.ts";
import { previewActiveRule, previewIsLegacyRuleModel } from "./preview-model-rules.ts";
import { previewEmptyItemScope, type PreviewItemScope, type PreviewItemScopeSelectionRef } from "./preview-model-item-scope.ts";
import { OwnerDynamicSelector } from "./preview-owner-dynamic-selector.tsx";
import { PreviewCampaignCurrencyContext } from "./preview-currency-context.tsx";
import {
  ItemScopeRequestError, createItemScopeSelectionApi, queryItemScopeMatched, type ItemScopeMatchedResult,
} from "../index.ts";
import { createItemScopeSelectionAdapter, type ItemScopeSelectionCommit } from "../index.ts";
import { resolvePreviewSelectionScope } from "../index.ts";
import { loadPromotionReferencePage } from "../index.ts";
import type { PromotionReferenceRequest } from "../api/condition-reference-api.ts";
import { loadSellerReferencePage } from "../api/seller-promotion-reference-api.ts";
import type { OwnerRef } from "./preview-owner-conditions.ts";
import { itemScopeSpecFor, type ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import { operationalLane, usePromotionPartnerRuntime, type PromotionPartnerLane } from "./partner-runtime-context.tsx";

type SelectionKind = "offer" | "product" | "variant";
type BundlePickerRow = { id: string; label: string };
type Central = ReturnType<typeof promotionPreviewMessagesFor>;
type RefMessages = ReturnType<typeof promotionReferenceMessagesFor>;

function formatCount(value: number, culture: string): string {
  return new Intl.NumberFormat(culture).format(value);
}

function rowLabel(page: { rows: OwnerRef[] }, ids: readonly string[]): OwnerRef[] {
  const byId = new Map(page.rows.map(row => [row.id, row]));
  return ids.map(id => byId.get(id)).filter((row): row is OwnerRef => Boolean(row));
}

async function resolveSelectionRows(kind: SelectionKind, ids: readonly string[], request?: PromotionReferenceRequest | null,
  lane: PromotionPartnerLane = "admin", sellerId?: string): Promise<OwnerRef[]> {
  if (ids.length === 0) return [];
  if (request === null || (lane === "seller" && !request)) return ids.map(id => ({ id, label: id, source: "unavailable" as const }));
  try {
    const page = lane === "seller"
      ? await loadSellerReferencePage(kind, "", 1, [...ids], "gift", request as PromotionReferenceRequest, { sellerId })
      : await loadPromotionReferencePage(kind, "", 1, [...ids], "gift", request);
    const found = rowLabel(page, ids);
    if (found.length === ids.length) return found;
    const present = new Set(found.map(row => row.id));
    return [...found, ...ids.filter(id => !present.has(id)).map(id => ({ id, label: id, source: "unavailable" as const }))];
  } catch {
    return ids.map(id => ({ id, label: id, source: "unavailable" as const }));
  }
}

function selectionErrorText(error: unknown, pm: Central): string {
  const code = error instanceof ItemScopeRequestError ? error.code : "";
  switch (code) {
    case "promotion.benefit_selection.offer_ineligible": return pm.spOfferIneligible;
    case "promotion.benefit_selection.matching_changed": return pm.spMatchingChanged;
    case "promotion.benefit_selection.selection_stale": return pm.spSelectionStale;
    case "promotion.benefit_selection.empty": return pm.spSelectionRequired;
    case "promotion.benefit_selection.session_missing":
    case "promotion.benefit_selection.set_missing": return pm.spSelectionSessionLost;
    case "promotion.authoring.revision_conflict": return pm.spRevisionConflict;
    default: return pm.spSelectionError;
  }
}

function usePreviewScope(sellerPreviewId: string | null | undefined, request: PromotionReferenceRequest | null | undefined, lane: PromotionPartnerLane) {
  type ScopeState = { status: "loading" } | { status: "ready"; scope: Awaited<ReturnType<typeof resolvePreviewSelectionScope>> };
  const [snapshot, setSnapshot] = useState<{ key: string; request: typeof request; state: ScopeState } | null>(null);
  const key = JSON.stringify([sellerPreviewId ?? null, lane]);
  useEffect(() => {
    let alive = true;
    const setState = (state: ScopeState) => setSnapshot({ key, request, state });
    if (request === null) { setState({ status: "ready", scope: null }); return; }
    setState({ status: "loading" });
    void resolvePreviewSelectionScope(sellerPreviewId ?? null, lane).then(scope => {
      if (alive) setState({ status: "ready", scope });
    });
    return () => { alive = false; };
  }, [key, lane, request]);
  return useMemo<ScopeState>(() => snapshot?.key === key && snapshot.request === request ? snapshot.state : { status: "loading" }, [snapshot, key, request]);
}

function DirectSelectionDialog({
  kind, scope, setRef, sellerPreviewId, currency, locale, onClose, onCommitted,
}: {
  kind: SelectionKind;
  scope: PreviewItemScope;
  setRef: PreviewItemScopeSelectionRef | null | undefined;
  sellerPreviewId?: string | null;
  currency: string;
  locale: PreviewLocale;
  onClose: () => void;
  onCommitted: (ref: PreviewItemScopeSelectionRef) => void;
}) {
  const registry = useRegistryLocale();
  const runtime = usePromotionPartnerRuntime();
  const lane = operationalLane(runtime);
  const catalog = useApprovedCatalog();
  const request = runtime.kind === "operational" ? runtime.request : catalog.operational ? null : undefined;
  const sellerId = runtime.kind === "operational" ? runtime.sellerId ?? undefined : undefined;
  const pm = promotionPreviewMessagesFor(registry.locale.culture);
  const refM = promotionReferenceMessagesFor(registry.locale.culture);
  const fmt = useMemo(() => new Intl.NumberFormat(registry.locale.culture), [registry.locale.culture]);
  const scopeState = usePreviewScope(sellerPreviewId, request, lane);
  const [binding, setBinding] = useState<null | {
    request: typeof request;
    scopeState: typeof scopeState;
    adapter: AppGridServerSelectionAdapter<OwnerRef>;
    queryAdapter: (query: GridServerQuery) => Promise<{ rows: OwnerRef[]; total: number }>;
    columns: GridColumnDef<OwnerRef>[];
    labels: AppGridServerSelectionLabels;
  }>(null);

  useEffect(() => {
    if (request === null || scopeState.status !== "ready" || !scopeState.scope) return;
    let alive = true;
    const api = createItemScopeSelectionApi(scopeState.scope, request);
    const created = createItemScopeSelectionAdapter(api, {
      selectionSetId: setRef?.selectionSetId ?? null,
      expectedSetRevision: setRef?.setRevision ?? null,
      kind,
      currency,
    }, ids => resolveSelectionRows(kind, ids, request, lane, sellerId));
    const columns: GridColumnDef<OwnerRef>[] = [
      { id: "label", header: refM.refColumn, accessor: row => row.label, width: 460, minWidth: 180,
        sortable: false, filterable: true, filterKind: "text", hideable: false, resizable: false, reorderable: false },
      ...(kind === "offer" ? [{
        id: "price", header: pm.spCurrent, width: 170, minWidth: 120, sortable: false, filterable: false,
        hideable: false, resizable: false, reorderable: false,
        accessor: (row: OwnerRef) => row.price && row.price.amount !== null ? fmt.format(row.price.amount) : pm.dash,
      }] : []),
    ];
    const labels: AppGridServerSelectionLabels = {
      selectAllMatchingLabel: pm.targetSelectAll,
      resultCountLabel: count => `${fmt.format(count)} ${refM.refRowNoun}`,
      description: () => pm.itemsPickerDescription,
      confirmationTitle: pm.targetSelectAll,
      confirmationDescription: count => promotionPreviewText(pm.spSelectAllConfirmDesc, { count: fmt.format(count) }),
      confirmLabel: refM.refConfirm, cancelLabel: refM.refCancel, processingLabel: pm.targetSelectAll,
      completedLabel: count => promotionPreviewText(pm.spSelectAllCompleted, { count: fmt.format(count) }),
      clearLabel: refM.refClear, errorLabel: pm.spSelectionError, sessionErrorLabel: pm.spSessionError,
      resolveError: error => selectionErrorText(error, pm), retryLabel: pm.spRetry,
    };
    setBinding({ request, scopeState, adapter: created.adapter, queryAdapter: created.queryAdapter, columns, labels });
    return () => { alive = false; void alive; };
  }, [scopeState, kind, currency, setRef?.selectionSetId, setRef?.setRevision, locale, pm, refM, fmt, request, lane, sellerId]);

  const title = kind === "offer" ? pm.itemsSelectOffers : kind === "product" ? pm.itemsSelectProducts : pm.itemsSelectVariants;
  if (scopeState.status === "ready" && !scopeState.scope) {
    return <MessageBox open title={title} text={pm.scopeUnavailable} testId={`item-scope-picker-${kind}-unavailable`} onClose={onClose}
      actions={<Button type="button" tone="secondary" onClick={onClose}>{refM.refCancel}</Button>} />;
  }
  if (!binding || binding.request !== request || binding.scopeState !== scopeState) {
    return <MessageBox open title={title} text={pm.itemsLoading} testId={`item-scope-picker-${kind}-loading`} onClose={onClose}
      actions={<Button type="button" tone="secondary" onClick={onClose}>{refM.refCancel}</Button>} />;
  }
  return (
    <AppGridSelectionDialog<OwnerRef>
      open
      onClose={onClose}
      onConfirm={() => undefined}
      title={title}
      description={pm.itemsPickerDescription}
      columns={binding.columns}
      queryAdapter={binding.queryAdapter}
      locale={legacyResourceLocaleForCulture(locale)}
      culture={registry.locale.culture}
      direction={registry.locale.direction}
      gridId={`item-scope-selection.${kind}`}
      testId={`item-scope-picker-${kind}`}
      allLabel={refM.refAll}
      selectedLabel={refM.refSelected}
      confirmLabel={refM.refConfirm}
      cancelLabel={refM.refCancel}
      emptyLabel={pm.itemsEmpty}
      clearLabel={refM.refClear}
      rowNoun={{ fa: refM.refRowNoun, en: refM.refRowNoun }}
      pickerOptions={{ pageSize: 20, searchDebounceMs: 300 }}
      serverSelection={{ adapter: binding.adapter, labels: binding.labels, stableCandidatePage: true }}
      onConfirmServerSelection={(commit: AppGridServerSelectionCommit) => {
        const typed = commit as ItemScopeSelectionCommit;
        const memberCount = typed.selectedCount;
        onCommitted({ selectionSetId: typed.selectionId, setRevision: typed.setRevision, memberCount });
        onClose();
      }}
    />
  );
}

/** Existing design catalog only: never passed off as a live reference/Offer membership set. */
function BundleSelectionDialog({ selected, currency, sellerId, locale, onClose, onConfirm }: {
  selected: readonly string[]; currency: string; sellerId?: string | null; locale: PreviewLocale;
  onClose: () => void; onConfirm: (ids: string[]) => void;
}) {
  const registry = useRegistryLocale();
  const pm = promotionPreviewMessagesFor(registry.locale.culture);
  const refM = promotionReferenceMessagesFor(registry.locale.culture);
  const rows = useMemo<BundlePickerRow[]>(() => PREVIEW_SET_PRICE_BUNDLES.filter(bundle => previewBundleSupported(bundle) && bundle.currency === currency && (!sellerId || bundle.sellerPartyId === sellerId)).map(bundle => ({
    id: bundle.id, label: resolveRegistryFixtureLabel(bundle.labels, registry, pm.itemsBundleName),
  })), [currency, sellerId, registry, pm]);
  const columns = useMemo<GridColumnDef<BundlePickerRow>[]>(() => [
    { id: "label", header: pm.itemsBundleName, accessor: row => row.label, width: 560, minWidth: 160, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
  ], [pm]);
  const queryAdapter = useMemo(() => async (query: GridServerQuery) => {
    const term = (query.search ?? "").trim().toLocaleLowerCase();
    const filtered = rows.filter(row => row.label.toLocaleLowerCase().includes(term));
    return { rows: filtered.slice((query.page - 1) * 20, query.page * 20), total: filtered.length };
  }, [rows]);
  return <AppGridSelectionDialog<BundlePickerRow> open onClose={onClose} title={pm.itemsSelectBundles} description={pm.spBundlePreviewOnly}
    columns={columns} queryAdapter={queryAdapter} initialSelected={rows.filter(row => selected.includes(row.id))}
    onConfirm={chosen => { onConfirm(chosen.map(row => row.id)); onClose(); }}
    locale={legacyResourceLocaleForCulture(locale)} culture={registry.locale.culture} direction={registry.locale.direction}
    gridId="promotion-item-scope-bundles-preview" testId="item-scope-picker-bundle"
    allLabel={refM.refAll} selectedLabel={refM.refSelected} confirmLabel={refM.refConfirm} cancelLabel={refM.refCancel}
    emptyLabel={pm.itemsEmpty} clearLabel={refM.refClear} pickerOptions={{ pageSize: 20, searchDebounceMs: 300 }}
    validateSelection={chosen => chosen.some(row => !rows.some(option => option.id === row.id)) ? pm.spBundleUnsupported : null} />;
}

type MatchedGridRow = ItemScopeMatchedResult["rows"][number] & { id: string };

function MatchedItemsDialog({
  open, scope, currency, locale, sellerPreviewId, onClose,
}: {
  open: boolean;
  scope: PreviewItemScope;
  currency: string;
  locale: PreviewLocale;
  sellerPreviewId?: string | null;
  onClose: () => void;
}) {
  const registry = useRegistryLocale();
  const runtime = usePromotionPartnerRuntime();
  const lane = operationalLane(runtime);
  const catalog = useApprovedCatalog();
  const request = runtime.kind === "operational" ? runtime.request : catalog.operational ? null : undefined;
  const pm = promotionPreviewMessagesFor(registry.locale.culture);
  const fmt = useMemo(() => new Intl.NumberFormat(registry.locale.culture), [registry.locale.culture]);
  const spec = useMemo(() => itemScopeSpecFor(scope), [scope]);
  const columns = useMemo<GridColumnDef<MatchedGridRow>[]>(() => [
    { id: "product", header: pm.itemsColProduct, accessor: row => row.productTitle || pm.dash, width: 260, minWidth: 160,
      sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "variant", header: pm.itemsColVariant, accessor: row => row.variantLabel || pm.dash, width: 180, minWidth: 120,
      sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "seller", header: pm.itemsColOfferSeller, accessor: row => [row.sellerName, row.sellerSku].filter(Boolean).join(" · "), width: 240, minWidth: 150,
      sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "price", header: pm.itemsColPrice, accessor: row => `${fmt.format(Math.round(row.amount))} ${row.currency}`, width: 150, minWidth: 110,
      sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
  ], [pm, fmt]);
  const queryAdapter = useMemo(() => async (query: GridServerQuery) => {
    if (request === null) throw new ItemScopeRequestError(0, "scope-unavailable");
    if (query.pageSize > 20) throw new RangeError("invalid-page-size");
    const scopeRef = await resolvePreviewSelectionScope(sellerPreviewId ?? null, lane);
    if (!scopeRef) throw new ItemScopeRequestError(0, "scope-unavailable");
    const result = await queryItemScopeMatched(scopeRef, {
      currency, locale, scope: spec,
      search: (query.search ?? "").trim() || undefined,
      page: Math.max(1, query.page),
    }, { request });
    return {
      rows: result.rows.map(row => ({ ...row, id: row.offerId })),
      total: result.totalCount,
    };
  }, [currency, locale, sellerPreviewId, spec, lane, request]);
  return (
    <AppGridSelectionDialog<MatchedGridRow>
      open={open}
      onClose={onClose}
      onConfirm={() => undefined}
      title={pm.itemsViewTitle}
      columns={columns}
      queryAdapter={queryAdapter}
      locale={legacyResourceLocaleForCulture(locale)}
      culture={registry.locale.culture}
      direction={registry.locale.direction}
      gridId="item-scope-matched-view"
      testId="item-scope-matched-view"
      allLabel={pm.itemsViewTitle}
      selectedLabel={pm.itemsViewTotal.replace("{count}", "")}
      confirmLabel={pm.itemsViewClose}
      cancelLabel={pm.itemsViewClose}
      emptyLabel={pm.itemsEmpty}
      rowNoun={{ fa: pm.itemsViewTotal, en: pm.itemsViewTotal }}
      pickerOptions={{ pageSize: 20, searchDebounceMs: 300 }}
      readOnly={{
        closeLabel: pm.itemsViewClose,
        countLabel: count => promotionPreviewText(pm.itemsViewTotal, { count: fmt.format(count) }),
      }}
    />
  );
}

function CountValue({ state, value, testId, culture }: {
  state: ItemScopeResolutionState | undefined;
  value: (state: Extract<ItemScopeResolutionState, { status: "ready" }>) => number;
  testId: string;
  culture: string;
}) {
  if (!state || state.status === "loading") return <span data-testid={testId} aria-busy="true">…</span>;
  if (state.status !== "ready" || state.result.status !== "valid") return <span data-testid={testId}>—</span>;
  return <span data-testid={testId}>{formatCount(value(state), culture)}</span>;
}

export function PreviewItemsTab({
  campaign, currency, currencyReady = true, sellerPreviewId, locale, scopeState, onChangeScope,
}: {
  campaign: PreviewCampaign;
  currency: string;
  currencyReady?: boolean;
  sellerPreviewId?: string | null;
  locale: PreviewLocale;
  scopeState: ItemScopeResolutionState | undefined;
  onChangeScope: (scope: PreviewItemScope) => void;
}) {
  const registry = useRegistryLocale();
  const pm = promotionPreviewMessagesFor(registry.locale.culture);
  const { operational } = useApprovedCatalog();
  const priceReady = currencyReady && Boolean(currency);
  const currencyReason = promotionPreviewOwnerText(registry.locale.culture, currency ? "currencyPrecisionUnavailable" : "selectAValidCurrency");
  const [picker, setPicker] = useState<SelectionKind | null>(null);
  const [bundlePicker, setBundlePicker] = useState(false);
  const [viewOpen, setViewOpen] = useState(false);
  useEffect(() => { if (operational || !priceReady) setBundlePicker(false); }, [operational, priceReady]);
  useEffect(() => { if (!priceReady) { setPicker(null); setViewOpen(false); } }, [priceReady]);
  if (previewIsLegacyRuleModel(campaign)) {
    return (
      <section className="min-w-0 space-y-2 text-start" data-testid="promotion-items-tab" data-legacy="true">
        <h2 className="text-lg font-bold text-foreground">{pm.itemsTitle}</h2>
        <p role="note" className="rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-warning" data-testid="items-legacy-note">{pm.itemsLegacyNote}</p>
      </section>
    );
  }
  const rule = previewActiveRule(campaign);
  if (!rule) {
    return (
      <section className="min-w-0 space-y-2 text-start" data-testid="promotion-items-tab">
        <h2 className="text-lg font-bold text-foreground">{pm.itemsTitle}</h2>
        <div className="rounded-xl border border-dashed border-border bg-surface p-6 text-center" data-testid="items-no-rule">
          <p className="text-sm font-bold text-foreground">{pm.itemsNoRuleTitle}</p>
          <p className="mt-1 text-xs text-muted">{pm.itemsNoRuleHint}</p>
        </div>
      </section>
    );
  }
  const scope = rule.itemScope ?? previewEmptyItemScope();
  const setMode = (mode: PreviewItemScope["mode"]) => onChangeScope({ ...scope, mode,
    ...(mode !== "direct" ? { bundleRevisions: undefined } : {}) });
  const directCount = (kind: SelectionKind) => {
    if (kind === "offer") return scope.direct.offerSet?.memberCount ?? scope.direct.offers.length;
    if (kind === "product") return scope.direct.productSet?.memberCount ?? scope.direct.products.length;
    return scope.direct.variantSet?.memberCount ?? scope.direct.variants.length;
  };
  const onCommitted = (kind: SelectionKind, ref: PreviewItemScopeSelectionRef) => {
    const nextDirect = kind === "offer"
      ? { ...scope.direct, offerSet: ref }
      : kind === "product"
        ? { ...scope.direct, productSet: ref }
        : { ...scope.direct, variantSet: ref };
    onChangeScope({ ...scope, mode: "direct", direct: nextDirect });
  };
  const modeButton = (mode: "all" | "direct" | "dynamic", label: string) => (
    <Button type="button" tone={scope.mode === mode ? "primary" : "secondary"} aria-pressed={scope.mode === mode}
      className={`min-h-10 border px-4 text-sm font-semibold ${scope.mode === mode ? "border-primary" : "border-border bg-surface text-foreground hover:border-primary"}`} data-testid={`items-mode-${mode}`} onClick={() => setMode(mode)}>{label}</Button>
  );
  const ordinaryEmpty = scope.mode === "direct" && !scopedHasOrdinarySelection(scope) && !(scope.bundleRevisions?.length);
  const readyValid = scopeState?.status === "ready" && scopeState.result.status === "valid";
  const unavailable = scopeState?.status === "unavailable" || (scopeState?.status === "ready" && scopeState.result.status !== "valid");
  const selectButton = (kind: SelectionKind, label: string) => (
    <Button type="button" tone="secondary" className="min-h-10 border border-primary/50 bg-surface px-4 text-sm font-semibold text-foreground hover:border-primary" data-testid={`items-select-${kind}`}
      disabled={!priceReady} onClick={() => { if (priceReady) setPicker(kind); }}>
      {label} ({formatCount(directCount(kind), registry.locale.culture)})
    </Button>
  );
  return (
    <section className="min-w-0 space-y-3 text-start" dir={registry.locale.direction} lang={registry.locale.culture} data-testid="promotion-items-tab">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className="text-lg font-black text-foreground">{pm.itemsTitle}</h2>
      </div>
      <fieldset className="min-w-0 space-y-2 rounded-lg border border-border p-2">
        <legend className="px-1 text-[11px] font-bold text-muted">{pm.itemsModeLabel}</legend>
        <div className="flex flex-wrap gap-1.5" role="group" aria-label={pm.itemsModeLabel}>
          {modeButton("all", pm.itemsModeAll)}
          {modeButton("direct", pm.itemsModeDirect)}
          {modeButton("dynamic", pm.itemsModeDynamic)}
        </div>
        {!priceReady ? <p role="status" className="rounded-lg border border-border bg-secondary/30 px-3 py-2 text-xs text-muted" data-testid="items-currency-gate">{currencyReason}</p> : null}
        {scope.mode === "direct" ? (
          <div className="flex flex-wrap gap-1.5 pt-1" data-testid="items-direct-actions">
            {selectButton("offer", pm.itemsSelectOffers)}
            {selectButton("product", pm.itemsSelectProducts)}
            {selectButton("variant", pm.itemsSelectVariants)}
            {operational ? <PreviewPaidBundlesSelection scope={scope} currency={currency} currencyReady={currencyReady} sellerId={sellerPreviewId} onChange={onChangeScope} /> :
              <Button type="button" tone="secondary" className="min-h-10 border border-primary/50 bg-surface px-4 text-sm font-semibold text-foreground hover:border-primary" data-testid="items-select-bundle" disabled={!priceReady} onClick={() => { if (priceReady) setBundlePicker(true); }}>{pm.itemsSelectBundles} ({formatCount(scope.bundleIds?.length ?? 0, registry.locale.culture)})</Button>}
          </div>
        ) : null}
        {scope.mode === "dynamic" ? (
          <div className="min-w-0 pt-1" data-testid="items-dynamic">
            {priceReady ? (
              <PreviewCampaignCurrencyContext.Provider value={currency}>
                <OwnerDynamicSelector value={scope.dynamic} type="offer" locale={locale} maxDepth={4} remaining={40}
                  onChange={(dynamic) => onChangeScope({ ...scope, mode: "dynamic", dynamic })} />
              </PreviewCampaignCurrencyContext.Provider>
            ) : null}
          </div>
        ) : null}
      </fieldset>
      {scope.mode !== "none" ? (
        <div className="space-y-2 rounded-lg border border-border p-2" data-testid="items-summary">
          <div className="grid grid-cols-3 gap-2 text-center" data-testid="items-distinct">
            <div className="rounded-lg bg-secondary/30 p-2">
              <div className="text-[11px] text-muted">{pm.itemsDistinctProducts}</div>
              <div className="text-sm font-bold tabular-nums">{ordinaryEmpty ? <span data-testid="items-count-products">{formatCount(0, registry.locale.culture)}</span> : <CountValue state={scopeState} value={s => s.result.productCount} testId="items-count-products" culture={registry.locale.culture} />}</div>
            </div>
            <div className="rounded-lg bg-secondary/30 p-2">
              <div className="text-[11px] text-muted">{pm.itemsDistinctOffers}</div>
              <div className="text-sm font-bold tabular-nums">{ordinaryEmpty ? <span data-testid="items-count-offers">{formatCount(0, registry.locale.culture)}</span> : <CountValue state={scopeState} value={s => s.result.offerCount} testId="items-count-offers" culture={registry.locale.culture} />}</div>
            </div>
            <div className="rounded-lg bg-secondary/30 p-2">
              <div className="text-[11px] text-muted">{pm.itemsDistinctSellers}</div>
              <div className="text-sm font-bold tabular-nums">{ordinaryEmpty ? <span data-testid="items-count-sellers">{formatCount(0, registry.locale.culture)}</span> : <CountValue state={scopeState} value={s => s.result.sellerCount} testId="items-count-sellers" culture={registry.locale.culture} />}</div>
            </div>
          </div>
          <div className="flex flex-wrap items-center justify-between gap-2">
            <span className="text-[11px] text-muted" data-testid="items-state">
              {ordinaryEmpty ? "" : scopeState?.status === "loading" || !scopeState ? pm.itemsLoading : unavailable ? pm.scopeUnavailable : ""}
            </span>
            <Button type="button" tone="secondary" className="min-h-10 border border-primary/50 bg-surface px-3 text-sm font-semibold text-foreground" data-testid="items-view"
              disabled={!priceReady || !readyValid || (scopeState?.status === "ready" && scopeState.result.offerCount === 0)} onClick={() => { if (priceReady) setViewOpen(true); }}>{pm.itemsViewAction}</Button>
          </div>
        </div>
      ) : null}
      {picker && priceReady ? (
        <DirectSelectionDialog
          kind={picker}
          scope={scope}
          setRef={picker === "offer" ? scope.direct.offerSet : picker === "product" ? scope.direct.productSet : scope.direct.variantSet}
          sellerPreviewId={sellerPreviewId}
          currency={currency}
          locale={locale}
          onClose={() => setPicker(null)}
          onCommitted={ref => onCommitted(picker, ref)}
        />
      ) : null}
      {!operational && bundlePicker && priceReady && scope.mode === "direct" ? <BundleSelectionDialog selected={scope.bundleIds ?? []} currency={currency} sellerId={sellerPreviewId} locale={locale} onClose={() => setBundlePicker(false)} onConfirm={bundleIds => onChangeScope({ ...scope, bundleIds })} /> : null}
      {viewOpen && priceReady ? (
        <MatchedItemsDialog
          open={viewOpen}
          scope={scope}
          currency={currency}
          locale={locale}
          sellerPreviewId={sellerPreviewId}
          onClose={() => setViewOpen(false)}
        />
      ) : null}
    </section>
  );
}

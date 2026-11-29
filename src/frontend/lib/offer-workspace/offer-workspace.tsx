"use client";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { AlertTriangle, Check, ImageOff, Lock } from "lucide-react";
import { toast } from "react-toastify";
import { MessageBox } from "../../design-system";
import { useLocale } from "../i18n/locale-context";
import {
  allowedStatuses,
  applySavedInventoryDraft,
  changedInventoryRows,
  commercialDirty,
  deriveBuyability,
  detailVersionChanged,
  draftFromDetail,
  inventoryDirty,
  offeredQuantityDirty,
  parseDecimal,
  priceDirty,
  priceRowFor,
  statusLabel,
  validateDraft,
  type OfferWorkspaceDraft,
} from "./model";
import { offerErrorText, offerWorkspaceMessages, type OfferWorkspaceMessages } from "./messages";
import { createOfferFormatters, offerLocaleFromAppLocale, type OfferFormatters, type OfferLocaleDefinition } from "./i18n";
import { draftStorageKey, readDraft, writeDraft, discardDraft, discardCreateDrafts, draftVersion } from "./draft-recovery.ts";
import { useOfferHistory } from "./use-offer-history.ts";
import { createOfferActions } from "./offer-actions.ts";
import { buildLocalDetail } from "./local-detail.ts";
import { ConditionsTab } from "./conditions-tab";
import { DiscountsTab, HistoryTab, NeedsCreateTab } from "./gated-tabs";
import { IdentityTab } from "./identity-tab";
import { OfferReadOnlyTab } from "./offer-readonly-tab";
import { InventoryTab } from "./inventory-tab";
import { PricingTab } from "./pricing-tab";
import { createPriceEntries, createPriceRows, removeCreateCurrency, switchCreateCurrency } from "./create-price-draft";
import { useOfferCurrencies } from "./use-offer-currencies";
import { useOfferReturnPolicy } from "./use-offer-return-policy";
import { useOfferCreationCapabilities } from "./use-offer-creation-capabilities";
import { ShippingTabConnected } from "./shipping-tab-connected";
import { useOfferShippingMethods } from "./use-offer-shipping-methods";
import { emptyDraft } from "./empty-draft";
import { DirtyDot, StatusPill } from "./tab-shared";
import styles from "./offer-workspace.module.css";
import type {
  OfferCommercialPatch,
  OfferFulfillmentResponsibility,
  OfferHistoryPage,
  OfferInventoryLocationOption,
  OfferLocalInventoryDraft,
  OfferProductOption,
  OfferSellerOption,
  OfferShippingSelectionMode,
  OfferShippingTypeOption,
  OfferTabId,
  OfferVariantOption,
  OfferWorkspaceAdapter,
  OfferWorkspaceDetail,
} from "./types";
const TAB_ORDER: OfferTabId[] = ["identity", "pricing", "discounts", "inventory", "shipping", "conditions", "history"];
export interface OfferWorkspaceProps {
  adapter: OfferWorkspaceAdapter;
  readOnly?: boolean;
  renderExtras?: (tab: OfferTabId, detail: OfferWorkspaceDetail) => ReactNode;
  localeDefinition?: OfferLocaleDefinition;
  messages?: Partial<OfferWorkspaceMessages>;
}
export function OfferWorkspace({ adapter, readOnly = false, renderExtras, localeDefinition, messages }: OfferWorkspaceProps) {
  const appLocale = useLocale();
  const offerLocale = localeDefinition ?? offerLocaleFromAppLocale(appLocale);
  const format: OfferFormatters = useMemo(() => createOfferFormatters(offerLocale), [offerLocale]);
  const baseMessages = useMemo(
    () => offerWorkspaceMessages[offerLocale.language as "fa" | "en"] ?? offerWorkspaceMessages.en,
    [offerLocale.language],
  );
  const t: OfferWorkspaceMessages = useMemo(
    () => (messages ? { ...baseMessages, ...messages, tabs: { ...baseMessages.tabs, ...(messages.tabs ?? {}) } } : baseMessages),
    [baseMessages, messages],
  );
  const isEdit = adapter.mode === "edit";
  const [detail, setDetail] = useState<OfferWorkspaceDetail | null>(null);
  const [loading, setLoading] = useState(isEdit);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [denied, setDenied] = useState(false);
  const [draft, setDraft] = useState<OfferWorkspaceDraft>(emptyDraft());
  const [activeTab, setActiveTab] = useState<OfferTabId>("identity");
  const [selectedSeller, setSelectedSeller] = useState<OfferSellerOption | null>(null);
  const [selectedProduct, setSelectedProduct] = useState<OfferProductOption | null>(null);
  const [selectedChannel, setSelectedChannel] = useState("");
  const [channels, setChannels] = useState<string[]>([]);
  const currencyReference = useOfferCurrencies(adapter), returnReference = useOfferReturnPolicy(adapter, isEdit);
  const currencies = currencyReference.rows;
  const [inventoryLocations, setInventoryLocations] = useState<OfferInventoryLocationOption[]>([]);
  const [localInventory, setLocalInventory] = useState<OfferLocalInventoryDraft[]>([]);
  const [selectedVariant, setSelectedVariant] = useState<OfferVariantOption | null>(null);
  const history = useOfferHistory(adapter, isEdit, activeTab, detail);
  const [activeConflict, setActiveConflict] = useState<{ offerId: string } | null>(null);
  const [conflictCheck, setConflictCheck] = useState<{ key: string; state: "checking" | "clear" | "existing" | "unavailable" } | null>(null);
  const [conflictRetry, setConflictRetry] = useState(0);
  const [saving, setSaving] = useState(false);
  const [messageBox, setMessageBox] = useState<{ kind: "duplicate" | "reload" | "error" | "confirm" | "retire"; title: string; text: string; offerId?: string } | null>(null);
  // Emit once at the action completion boundary, not from transient React state.
  // Keep the existing application-wide ToastContainer and registry messages.
  function setSaveNotice(message: string | null) {
    if (!message) return;
    const options = { autoClose: 3000, pauseOnHover: false, pauseOnFocusLoss: false, closeOnClick: true };
    if (message === t.partialSaved) toast.warning(message, options);
    else if (message === t.noChanges || message === t.reloaded || message === t.draftRestored) toast.info(message, options);
    else toast.success(message, options);
  }
  function showBlocking(kind: "duplicate" | "reload" | "error" | "confirm" | "retire", title: string, text: string, offerId?: string) {
    setMessageBox({ kind, title, text, offerId });
  }
  function setSaveError(value: string | null) { if (value) showBlocking("error", t.saveErrorTitle, value); }
  function handleCancel() {
    if (readOnly) { adapter.onCancel(); return; }
    if (anyDirty) {
      showBlocking("confirm", t.dirtyExitTitle, t.dirtyExitText);
      return;
    }
    clearPersistedDraft();
    adapter.onCancel();
  }
  const [saveNeedsReload, setSaveNeedsReload] = useState(false);
  const persistKey = draftStorageKey(adapter, detail, selectedSeller, selectedVariant, selectedChannel);
  const [restored, setRestored] = useState(false);
  const staleRestoredDraft = useRef(false);
  const createCommitted = useRef(false);
  const loadedIdentity = useRef<string | null>(null);
  const loadSequence = useRef(0);
  const [saveRetryable, setSaveRetryable] = useState(true);
  const [saveReloading, setSaveReloading] = useState(false);
  const [tabError, setTabError] = useState<{ tab: OfferTabId; code: string } | null>(null);
  const [showCreateErrors, setShowCreateErrors] = useState(false);
  const [shippingTypes, setShippingTypes] = useState<OfferShippingTypeOption[]>([]);
  const [typesError, setTypesError] = useState<string | null>(null);
  const [responsibility, setResponsibility] = useState<OfferFulfillmentResponsibility | null>(null);
  const [shippingTypeId, setShippingTypeId] = useState("");
  const [shippingMode, setShippingMode] = useState<OfferShippingSelectionMode>("Automatic");
  const [shippingMethodIds, setShippingMethodIds] = useState<string[]>([]);
  const [shippingNotice, setShippingNotice] = useState<string | null>(null);
  const [shippingError, setShippingError] = useState<string | null>(null);
  const [shippingSaving, setShippingSaving] = useState(false);
  const saveRef = useRef(false);
  const tabListRef = useRef<HTMLDivElement | null>(null);
  const tabLabel = useMemo<Record<OfferTabId, string>>(
    () => ({
      identity: t.tabs.identity,
      pricing: t.tabs.pricing,
      discounts: t.tabs.discounts,
      inventory: t.tabs.inventory,
      shipping: t.tabs.shipping,
      conditions: t.tabs.conditions,
      history: t.tabs.history,
    }),
    [t],
  );
  const applyLoadedDetail = useCallback((next: OfferWorkspaceDetail) => {
    setDetail(next);
    setDraft(draftFromDetail(next));
    setResponsibility(next.fulfillmentResponsibility);
    setShippingTypeId(next.fulfillmentShippingTypeId ?? "");
    setShippingMode(next.fulfillmentShippingMode ?? "Automatic");
    setShippingMethodIds([...(next.fulfillmentShippingMethodIds ?? [])].sort());
    setShippingNotice(null);
    setShippingError(null);
  }, []);
  const load = useCallback(async () => {
    if (!isEdit || !adapter.loadDetail) return;
    const sequence = ++loadSequence.current;
    if (!loadedIdentity.current) setLoading(true);
    setLoadError(null);
    setDenied(false);
    const result = await adapter.loadDetail();
    if (sequence !== loadSequence.current) return;
    setLoading(false);
    if (!result.ok) {
      if (result.denied) setDenied(true);
      setLoadError(result.errorCode);
      return;
    }
    const next = result.detail;
    const identity = JSON.stringify([next.offerId, next.sellerPartyId, next.catalogVariantId, next.channel]);
    if (!readOnly && loadedIdentity.current === identity) {
      // Locale changes refresh presentation only, not the user's draft or write revisions.
      setDetail(previous => previous ? { ...previous, productTitle: next.productTitle,
        sellerDisplayName: next.sellerDisplayName, brandName: next.brandName,
        variantLabel: next.variantLabel, productUnitName: next.productUnitName,
        productUnitShortName: next.productUnitShortName,
        inventoryLocations: previous.inventoryLocations.map(row => ({ ...row,
          locationName: next.inventoryLocations.find(item => item.stockItemId === row.stockItemId)?.locationName ?? row.locationName })) } : next);
    } else {
      loadedIdentity.current = identity;
      applyLoadedDetail(next);
    }
  }, [adapter, isEdit, applyLoadedDetail, readOnly]);
  const identityReady = adapter.role === "seller"
    ? Boolean(adapter.fixedSeller) && Boolean(selectedProduct) && Boolean(selectedVariant) && Boolean(selectedChannel)
    : Boolean(selectedSeller) && Boolean(selectedProduct) && Boolean(selectedVariant) && Boolean(selectedChannel);
  const localDetail = useMemo(
    () => detail ?? (
      identityReady && selectedProduct && selectedVariant
        ? buildLocalDetail(adapter, selectedSeller, selectedProduct, selectedVariant, draft.sellerSku, selectedChannel, returnReference.policy)
        : null
    ),
    [adapter, detail, draft.sellerSku, identityReady, selectedProduct, selectedSeller, selectedVariant, selectedChannel, returnReference.policy],
  );
  const dirtyDetail = detail ?? localDetail;
  const commercialChanged = dirtyDetail ? commercialDirty(dirtyDetail, draft) : false;
  const priceChanged = isEdit ? Boolean(dirtyDetail && priceDirty(dirtyDetail, draft)) : Boolean(draft.amount.trim() || Object.keys(createPriceEntries(draft)).length);
  const stockChanged = detail ? inventoryDirty(detail, draft) : false;
  const canStageOfferedQuantity = useOfferCreationCapabilities(adapter, isEdit) && responsibility === "Platform";
  const offeredChanged = detail ? offeredQuantityDirty(detail, draft) : Boolean(draft.offeredQuantity.trim());
  const sortedShippingMethodIds = [...shippingMethodIds].sort();
  const shippingChanged = Boolean(
    dirtyDetail &&
      adapter.saveFulfillment &&
      (responsibility !== dirtyDetail.fulfillmentResponsibility ||
        (shippingTypeId || null) !== (dirtyDetail.fulfillmentShippingTypeId ?? null) ||
        shippingMode !== (dirtyDetail.fulfillmentShippingMode ?? "Automatic") ||
        JSON.stringify(sortedShippingMethodIds) !== JSON.stringify([...(dirtyDetail.fulfillmentShippingMethodIds ?? [])].sort())),
  );
  const createReady = identityReady;
  const conflictKey = JSON.stringify([selectedSeller?.sellerPartyId ?? adapter.fixedSeller?.sellerPartyId, selectedVariant?.catalogVariantId, selectedChannel]);
  const conflictState = !adapter.findActiveOffer ? "clear" : conflictCheck?.key === conflictKey ? conflictCheck.state : "checking";
  const preCreateTabs = adapter.role === "admin"
    ? new Set<OfferTabId>(["pricing", "conditions", "shipping", ...(inventoryLocations.length || canStageOfferedQuantity || offeredChanged ? ["inventory" as OfferTabId] : [])])
    : new Set<OfferTabId>(["pricing", "conditions", ...(inventoryLocations.length ? ["inventory" as OfferTabId] : [])]);
  const createDirty = !isEdit && (
    Boolean(selectedSeller)
    || Boolean(selectedProduct)
    || Boolean(selectedVariant)
    || draft.sellerSku.trim().length > 0
    || offeredChanged || localInventory.some((row) => row.onHand.trim().length > 0)
    || (localDetail ? priceChanged || commercialDirty(localDetail, draft) || (adapter.role === "admin" && (responsibility !== localDetail.fulfillmentResponsibility || shippingTypeId !== "" || shippingMode !== "Automatic" || shippingMethodIds.length > 0)) : false)
  );
  const anyDirty = !readOnly && (isEdit
    ? commercialChanged || priceChanged || stockChanged || offeredChanged || shippingChanged
    : createDirty);
  useEffect(() => {
    if (!anyDirty) return;
    const handler = (event: BeforeUnloadEvent) => {
      event.preventDefault();
      event.returnValue = "";
    };
    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, [anyDirty]);
  useEffect(() => {
    const variantId = selectedVariant?.catalogVariantId;
    if (isEdit || !adapter.findActiveOffer || !variantId || !selectedChannel) {
      setActiveConflict(null);
      return;
    }
    const sellerId = adapter.role === "seller"
      ? adapter.fixedSeller?.sellerPartyId
      : selectedSeller?.sellerPartyId;
    if (!sellerId) {
      setActiveConflict(null);
      return;
    }
    let active = true;
    setActiveConflict(null);
    setConflictCheck({ key: conflictKey, state: "checking" });
    void adapter.findActiveOffer(sellerId, variantId, selectedChannel)
      .then((result) => {
        if (!active) return;
        setActiveConflict(result);
        setConflictCheck({ key: conflictKey, state: result ? "existing" : "clear" });
        })
      .catch(() => {
        if (!active) return;
        setActiveConflict(null);
        setConflictCheck({ key: conflictKey, state: "unavailable" });
        });
    return () => {
      active = false;
    };
  }, [adapter, isEdit, selectedChannel, selectedSeller?.sellerPartyId, selectedVariant?.catalogVariantId, conflictKey, conflictRetry]);
  useEffect(() => {
    if (!isEdit && activeConflict) {
      showBlocking("duplicate", t.duplicateActiveTitle, t.duplicateActive);
    }
  }, [activeConflict, isEdit, t.duplicateActive, t.duplicateActiveTitle]);
  useEffect(() => {
    void load();
  }, [load]);
  useEffect(() => {
    if (isEdit || !adapter.loadChannels) return;
    let active = true;
    void adapter.loadChannels().then((rows) => {
      if (!active) return;
      setChannels(rows);
      setSelectedChannel((current) => current || rows[0] || "");
    });
    return () => { active = false; };
  }, [adapter, isEdit]);
  useEffect(() => {
    setInventoryLocations([]);
    if (!adapter.loadInventoryLocations || (isEdit && (!detail || detail.capabilities?.canEditPhysicalInventory !== true || detail.status === "Archived"))) return;
    let active = true;
    const seller = isEdit ? detail?.sellerPartyId : selectedSeller?.sellerPartyId ?? adapter.fixedSeller?.sellerPartyId;
    const owner = isEdit ? detail?.fulfillmentResponsibility : responsibility;
    void adapter.loadInventoryLocations(seller, owner).then((rows) => {
      if (!active) return;
      setInventoryLocations(rows);
      if (!isEdit) setLocalInventory((current) => current.filter(item => rows.some(row => row.locationId === item.locationId)));
    }).catch(() => { if (active) setInventoryLocations([]); });
    return () => { active = false; };
  }, [adapter, isEdit, selectedSeller?.sellerPartyId, responsibility, detail?.sellerPartyId, detail?.fulfillmentResponsibility, detail?.capabilities?.canEditPhysicalInventory, detail?.status]);
  useEffect(() => {
    if (readOnly || restored || (isEdit && (!detail || loading))) return;
    const stored = readDraft(persistKey, adapter);
    if (stored) {
      setDraft({ ...(detail ? draftFromDetail(detail) : emptyDraft()), ...stored.draft });
      if (stored.selectedSeller) setSelectedSeller(stored.selectedSeller);
      if (stored.selectedProduct) setSelectedProduct(stored.selectedProduct);
      if (stored.selectedVariant) setSelectedVariant(stored.selectedVariant);
      if (stored.responsibility !== undefined) setResponsibility(stored.responsibility);
      if (stored.shippingTypeId !== undefined) setShippingTypeId(stored.shippingTypeId);
      if (stored.shippingMode !== undefined) setShippingMode(stored.shippingMode);
      if (stored.shippingMethodIds !== undefined) setShippingMethodIds(stored.shippingMethodIds);
      if (stored.selectedChannel !== undefined) setSelectedChannel(stored.selectedChannel);
      if (stored.localInventory !== undefined) setLocalInventory(stored.localInventory);
      if (isEdit && detail && stored.baseVersion !== draftVersion(detail)) {
        // Preserve the draft, but never silently overwrite an intervening owner change.
        staleRestoredDraft.current = true;
        setSaveNeedsReload(true);
        setSaveRetryable(false);
        showBlocking("error", t.saveErrorTitle, t.concurrentChange);
      }
      setSaveNotice(t.draftRestored);
    }
    setRestored(true);
  }, [detail, isEdit, loading, persistKey, restored, t, adapter, readOnly]);
  useEffect(() => {
    if (readOnly || !restored || saveNeedsReload || createCommitted.current) return;
    if (!anyDirty) { discardDraft(persistKey, adapter); return; }
    writeDraft(persistKey, adapter, {
      draft, selectedSeller, selectedProduct, selectedVariant, responsibility, shippingTypeId,
      shippingMode, shippingMethodIds, selectedChannel, localInventory, baseVersion: detail ? draftVersion(detail) : undefined,
    });
  }, [anyDirty, detail, draft, restored, saveNeedsReload, localInventory, persistKey, responsibility, selectedChannel, selectedProduct, selectedSeller, selectedVariant, shippingTypeId, shippingMode, shippingMethodIds, adapter, readOnly]);
  function clearPersistedDraft() { if (!isEdit) { createCommitted.current = true; discardCreateDrafts(adapter); } else discardDraft(persistKey, adapter); }
  useEffect(() => {
    if (!adapter.loadShippingTypes) return;
    let active = true;
    setShippingTypes([]);
    setTypesError(null);
    void adapter.loadShippingTypes().then(rows => {
      if (active) setShippingTypes(rows);
    }).catch(() => { if (active) setTypesError(t.pickerError); });
    return () => { active = false; };
  }, [adapter, t.pickerError]);
  const shippingMethods = useOfferShippingMethods({
    adapter,
    isEdit,
    sellerPartyId: isEdit ? detail?.sellerPartyId ?? null : selectedSeller?.sellerPartyId ?? adapter.fixedSeller?.sellerPartyId ?? null,
    responsibility,
    shippingTypeId, selectedIds: shippingMethodIds,
    errorMessage: t.shippingMethodsError,
  });
  const shippingMethodOptions = shippingMethods.options;
  const shippingMethodsLoading = shippingMethods.loading;
  const shippingMethodsError = shippingMethods.error;
  useEffect(() => {
    const tab = new URLSearchParams(window.location.search).get("tab");
    if (tab && (TAB_ORDER as string[]).includes(tab)) setActiveTab(tab as OfferTabId);
  }, []);
  useEffect(() => {
    const bar = tabListRef.current;
    const el = document.getElementById(`offer-tab-${activeTab}`);
    if (!bar || !el) return;
    const barRect = bar.getBoundingClientRect();
    const tabRect = el.getBoundingClientRect();
    if (tabRect.left < barRect.left + 8) bar.scrollLeft -= barRect.left + 8 - tabRect.left;
    else if (tabRect.right > barRect.right - 8) bar.scrollLeft += tabRect.right - (barRect.right - 8);
  }, [activeTab]);
  const tabDirty: Record<OfferTabId, boolean> = {
    identity: commercialChanged,
    pricing: priceChanged,
    discounts: false,
    inventory: stockChanged || offeredChanged,
    shipping: shippingChanged,
    conditions: commercialChanged,
    history: false,
  };
  function patchDraft(patch: Partial<OfferWorkspaceDraft>) {
    if (readOnly) return;
    setDraft((current) => ({ ...current, ...patch }));
    setSaveNotice(null);
    setTabError(null);
    setSaveError(null);
  }
  const actions = createOfferActions({
    adapter, t, isEdit, readOnly, detail, draft, selectedSeller, selectedProduct, selectedVariant, selectedChannel, localInventory, currencies, currencyReferenceUnavailable: currencyReference.status === "loading" || currencyReference.status === "unavailable",
    returnPolicy: returnReference.policy, canStageOfferedQuantity, createReady: createReady && !createCommitted.current, identityReady, activeConflict, saving, saveRef, saveNeedsReload, saveReloading,
    priceChanged, commercialChanged, stockChanged, offeredChanged, shippingChanged, responsibility, shippingTypeId, shippingMode, shippingMethodIds, shippingReferenceBlocked: shippingMode === "Specific" && (!responsibility || !shippingTypeId || shippingMethods.selectionLoading || !!shippingMethods.selectionError || shippingMethodIds.length === 0 || shippingMethodIds.some(id => !shippingMethods.selectedOptions.some(option => option.methodId === id))),
    setDraft, setDetail, setSaving, setSaveError, setSaveNotice, setSaveNeedsReload, setSaveRetryable,
    setSaveReloading, setTabError, setActiveTab, setActiveConflict, setShippingSaving, setShippingError,
    setShippingNotice, setShowCreateErrors, showBlocking, applyLoadedDetail,
    completeCreate: (offerId) => {
      createCommitted.current = true;
      clearPersistedDraft();
      adapter.onCreated(offerId);
    },
  });
  if (denied) {
    return (
      <div className={styles.root}>
        <div className={styles.page}>
          <div className={styles.card}>
            <div className={styles.empty}>
              <span className={styles.emptyIc}><AlertTriangle size={18} aria-hidden /></span>
              <span className={styles.emptyT}>{t.denied}</span>
              <span className={styles.emptyD}>{t.deniedDetail}</span>
              <button type="button" className={styles.btn} onClick={() => void load()}>{t.retry}</button>
            </div>
          </div>
        </div>
      </div>
    );
  }
  if (loading) {
    return (
      <div className={styles.root}>
        <div className={styles.page}>
          <div className={styles.card} aria-busy="true">
            <div className={styles.cardBd}>
              <div className={styles.row} style={{ gap: 12 }}>
                <span className={styles.thumb} />
                <div style={{ flex: 1 }}>
                  <div className={styles.emptyD}>{t.loading}</div>
                </div>
              </div>
            </div>
          </div>
        </div>
      </div>
    );
  }
  if (loadError) {
    return (
      <div className={styles.root}>
        <div className={styles.page}>
          <div className={styles.card}>
            <div className={styles.empty}>
              <span className={styles.emptyIc}><AlertTriangle size={18} aria-hidden /></span>
              <span className={styles.emptyT}>{t.loadFailed}</span>
              <span className={styles.emptyD}>{offerErrorText(t, loadError)}</span>
              <button type="button" className={styles.btn} onClick={() => void load()}>{t.retry}</button>
            </div>
          </div>
        </div>
      </div>
    );
  }
  const buyability = detail ? deriveBuyability(detail) : null;
  const title = detail?.productTitle || selectedProduct?.title || t.titleCreate;
  const sellerName = detail?.sellerDisplayName || selectedSeller?.displayName || adapter.fixedSeller?.displayName || (adapter.role === "seller" ? t.sellerSession : t.notSelected);
  const mediaId = detail?.primaryMediaAssetId ?? selectedProduct?.primaryMediaAssetId ?? selectedVariant?.primaryMediaAssetId ?? null;
  const currentStatus = readOnly && detail ? detail.status : draft.status;
  const existingOfferId = messageBox?.offerId ?? activeConflict?.offerId;
  const saveLabel = saveNeedsReload ? t.reloadState : isEdit ? t.save : activeConflict ? t.viewExistingOffer : draft.status === "Draft" ? t.saveDraft : t.save;
  function requestSave() {
    if (readOnly) return;
    if (saveNeedsReload) { showBlocking("reload", t.saveErrorTitle, t.concurrentChange); return; }
    if (!isEdit && !activeConflict && conflictState !== "clear") { if (conflictState === "unavailable") { setConflictRetry(n => n + 1); showBlocking("error", t.saveErrorTitle, t.conflictUnavailable); } return; }
    if (isEdit && priceChanged && draft.amount.trim() === "") { showBlocking("retire", t.pricingRemove, t.pricingRemoveConfirm); return; }
    void (isEdit ? actions.runSave() : actions.runCreate());
  }
  const saveTestId = isEdit
    ? adapter.role === "admin" ? "admin-offer-save" : "offer-save"
    : adapter.role === "admin" ? "admin-offer-submit" : "seller-create-submit";
  return (
    <div className={styles.root} data-testid="offer-workspace" data-offer-readonly={readOnly ? "true" : undefined} dir={offerLocale.direction} lang={offerLocale.code}>
      <header className={styles.stickyHead} data-testid="offer-workspace-header">
        <div className={styles.headInner}>
          <div className={styles.headGrid}>
            <div className={styles.headId}>
              <span className={styles.thumb}>
                {mediaId ? (
                  // eslint-disable-next-line @next/next/no-img-element
                  <img src={`/v1/media/${mediaId}`} alt={t.imageAlt} />
                ) : (
                  <ImageOff size={16} aria-hidden />
                )}
              </span>
              <div className={styles.headTxt}>
                <div className={styles.eyebrow}>
                  <span>{t.breadcrumb}</span>
                  <span className={styles.dotSep} />
                  <strong>{readOnly ? t.titleView : isEdit ? t.titleEdit : t.titleCreate}</strong>
                  {detail?.lastUpdatedAt ? <><span className={styles.dotSep} /><span>{t.lastSaved} {format.dateTime(detail.lastUpdatedAt)}</span></> : null}
                  {anyDirty ? <span className={`${styles.pill} ${styles.pillWarn}`} data-testid="offer-workspace-dirty">{t.unsaved}</span> : null}
                </div>
                <h1 className={styles.headName} data-testid="offer-workspace-title">{title}</h1>
                <div className={styles.headSub}>
                  {detail?.brandName ? <span>{detail.brandName}</span> : null}
                  {detail?.brandName && (detail?.variantLabel || detail?.productUnitName) ? <span className={styles.dotSep} /> : null}
                  {detail?.variantLabel ? <span>{detail.variantLabel}</span> : null}
                  {detail?.variantLabel && detail?.productUnitName ? <span className={styles.dotSep} /> : null}
                  {detail?.productUnitName ? <span>{detail.productUnitName}</span> : null}
                  {!detail ? (
                    <span>
                      {[selectedProduct?.brandName, selectedVariant?.displayLabel].filter(Boolean).join(" · ") || selectedProduct?.title || t.notSelected}
                    </span>
                  ) : null}
                </div>
              </div>
            </div>
            <div className={styles.meta} data-testid="offer-workspace-meta">
              <div className={styles.metaItem}>
                <span className={styles.metaK}>{t.seller}</span>
                <span className={styles.metaV} data-testid="offer-workspace-seller">{sellerName}</span>
              </div>
              <div className={styles.metaItem}>
                <span className={styles.metaK}>{t.status}</span>
                <span className={styles.metaV}>
                  <StatusPill status={currentStatus} label={statusLabel(t, currentStatus)} />
                </span>
              </div>
              <div className={styles.metaItem}>
                <span className={styles.metaK}>{t.buyDisplay}</span>
                <span className={styles.metaV}>
                  <button
                    type="button"
                    className={`${styles.pill} ${buyability?.buyable ? styles.pillOk : styles.pillWarn}`}
                    data-testid="offer-workspace-buyability"
                    title={buyability?.reason ? `${offerErrorText(t, buyability.reason)} — ${t.buyabilityHint}` : t.buyabilityHint}
                  >
                    {buyability?.buyable ? <Check size={11} aria-hidden /> : <AlertTriangle size={11} aria-hidden />}
                    {buyability?.buyable ? t.buyable : t.notBuyable}
                  </button>
                </span>
              </div>
            </div>
            <div className={styles.price} data-testid="offer-workspace-price">
              <span className={styles.priceCap}>{t.priceSummary}</span>
              {detail?.amount != null ? (
                <span className={styles.priceRow}>
                  <span className={styles.priceAmt}>{format.money(detail.amount, detail.currency)}</span>
                  {detail.currency ? <span className={styles.priceCur} dir="ltr">{detail.currency}</span> : null}
                </span>
              ) : (
                <span className={styles.priceEmpty}>{t.priceEmpty}</span>
              )}
            </div>
            <div className={styles.actions}>
              {!readOnly ? <button
                type="button"
                className={`${styles.btn} ${styles.btnPrimary} ${styles.btnLg}`}
                onClick={requestSave}
                disabled={saving || saveReloading || (!isEdit && (createCommitted.current || !createReady || (!activeConflict && conflictState === "checking")))}
                data-offer-save="true"
                data-testid={saveTestId}
              >
                <Check size={14} aria-hidden /> {saving ? t.saving : saveLabel}
              </button> : null}
              <button
                type="button"
                className={`${styles.btn} ${styles.btnGhost} ${styles.btnLg}`}
                onClick={handleCancel}
                data-offer-cancel="true"
                data-testid={isEdit ? "offer-cancel" : adapter.role === "admin" ? "admin-offer-cancel" : "seller-create-cancel"}
              >
                {readOnly ? t.close : t.cancel}
              </button>
            </div>
          </div>
        </div>
        <div className={styles.tabWrap}>
          <div className={styles.tabbar} role="tablist" aria-label={readOnly ? t.titleView : t.titleEdit} ref={tabListRef}>
            {TAB_ORDER.map((tab, index) => {
              const disabled = !isEdit && tab !== "identity" && !(identityReady && preCreateTabs.has(tab));
              const selected = activeTab === tab;
              return (
                <button
                  key={tab}
                  id={`offer-tab-${tab}`}
                  type="button"
                  role="tab"
                  aria-selected={selected}
                  aria-controls={`offer-pane-${tab}`}
                  aria-invalid={tabError?.tab === tab || undefined}
                  aria-disabled={disabled}
                  disabled={disabled}
                  title={disabled ? (identityReady ? t.tabNeedsCreate : t.tabLocked) : undefined}
                  onClick={() => setActiveTab(tab)}
                  className={`${styles.tab} ${selected ? styles.tabActive : ""}`}
                  data-testid={`offer-tab-button-${tab}`}
                >
                  <span className={styles.tabN}>{format.integer(index + 1)}</span>
                  <span>{tabLabel[tab]}</span>
                  {tabDirty[tab] && isEdit ? <DirtyDot show label={t.dirtyTab} /> : null}
                  {disabled ? <span className={styles.tabN}><Lock size={9} aria-hidden /></span> : null}
                </button>
              );
            })}
          </div>
        </div>
      </header>
      <main className={styles.page} data-testid={`offer-tab-panel-${activeTab}`} id={`offer-pane-${activeTab}`} role="tabpanel" aria-labelledby={`offer-tab-${activeTab}`}>
        {readOnly && activeTab !== "history" ? (
          detail ? <OfferReadOnlyTab tab={activeTab} detail={detail} t={t} format={format} shippingTypes={shippingTypes} shippingTypeLabel={shippingMethods.shippingTypeLabel} selectedMethods={shippingMethods.selectedOptions ?? shippingMethodOptions} shippingLoading={shippingMethodsLoading || shippingMethods.selectionLoading} extra={renderExtras?.(activeTab, detail)} /> : null
        ) : renderTab()}
      </main>

      <div className={styles.mobileActions}>
        {!readOnly ? <button
          type="button"
          className={`${styles.btn} ${styles.btnPrimary}`}
          onClick={requestSave}
          disabled={saving || saveReloading || (!isEdit && (createCommitted.current || !createReady || (!activeConflict && conflictState === "checking")))}
          data-offer-save="true"
        >
          <Check size={14} aria-hidden /> {saving ? t.saving : saveLabel}
        </button> : null}
        <button type="button" className={`${styles.btn} ${styles.btnGhost}`} onClick={handleCancel} data-offer-cancel="true">
          {readOnly ? t.close : t.cancel}
        </button>
      </div>
      <MessageBox
        open={Boolean(messageBox)}
        title={messageBox?.title ?? ""}
        text={messageBox?.text ?? ""}
        onClose={() => setMessageBox(null)}
        testId={messageBox ? `offer-message-${messageBox.kind}` : undefined}
        actions={
          messageBox ? (
            <>
              {(messageBox.kind === "duplicate" || messageBox.offerId) && existingOfferId ? (
                <button type="button" className={`${styles.btn} ${styles.btnPrimary}`} onClick={() => { if (!isEdit) { createCommitted.current = true; clearPersistedDraft(); } adapter.onCreated(existingOfferId); }} data-testid="offer-message-open-existing">{t.viewExistingOffer}</button>
              ) : null}
              {messageBox.kind === "reload" ? (
                <button type="button" className={`${styles.btn} ${styles.btnPrimary}`} onClick={() => { setMessageBox(null); void (staleRestoredDraft.current ? showBlocking("confirm", t.dirtyExitTitle, t.dirtyExitText) : actions.reloadAfterUnknown()); }} disabled={saveReloading} data-testid="offer-message-reload">
                  {saveReloading ? t.loading : t.reloadState}
                </button>
              ) : null}
              {messageBox.kind === "error" && saveRetryable && !messageBox.offerId && !saveNeedsReload ? (
                <button type="button" className={`${styles.btn} ${styles.btnQuiet}`} onClick={() => { setMessageBox(null); requestSave(); }} disabled={saving} data-testid="offer-save-retry">{t.retry}</button>
              ) : null}
              {messageBox.kind === "retire" ? <button type="button" className={`${styles.btn} ${styles.btnPrimary}`} onClick={() => { setMessageBox(null); void actions.runSave(); }} data-testid="offer-confirm-price-remove">{t.pricingRemove}</button> : null}
              {messageBox.kind === "confirm" ? (
                <>
                  <button type="button" className={`${styles.btn} ${styles.btnPrimary}`} onClick={() => { setMessageBox(null); clearPersistedDraft(); adapter.onCancel(); }} data-testid="offer-message-confirm">
                    {t.dirtyExitConfirm}
                  </button>
                  <button type="button" className={`${styles.btn} ${styles.btnGhost}`} onClick={() => setMessageBox(null)}>
                    {t.dirtyExitCancel}
                  </button>
                </>
              ) : (
                <button type="button" className={`${styles.btn} ${styles.btnGhost}`} onClick={() => setMessageBox(null)} data-testid="offer-message-dismiss">
                  {t.close}
                </button>
              )}
            </>
          ) : null
        }
      />    </div>
  );
  function renderTab(): ReactNode {
    if (activeTab === "identity") {
      return (
        <IdentityTab
          t={t}
          format={format}
          mode={adapter.mode}
          role={adapter.role}
          detail={localDetail}
          sellerSku={draft.sellerSku}
          onSellerSkuChange={(value) => patchDraft({ sellerSku: value })}
          fixedSeller={adapter.fixedSeller}
          selectedSeller={selectedSeller}
          onSelectSeller={(seller) => { setActiveConflict(null); setSelectedSeller(seller); }}
          channels={channels}
          selectedChannel={selectedChannel}
          onSelectChannel={(channel) => { setActiveConflict(null); setSelectedChannel(channel); }}
          inventoryLocations={inventoryLocations}
          localInventory={localInventory}
          onLocalInventoryChange={(locationId, patch) => setLocalInventory((current) => current.map((row) => row.locationId === locationId ? { ...row, ...patch } : row))}
          selectedProduct={selectedProduct}
          onSelectProduct={(product) => {
            setSelectedProduct(product);
            setSelectedVariant(null);
            setActiveConflict(null);
          }}
          searchProducts={adapter.searchProducts}
          selectedVariant={selectedVariant}
          onSelectVariant={(variant) => {
            setSelectedVariant(variant);
            setActiveConflict(null);
          }}
          loadProductVariants={adapter.loadProductVariants}
          searchSellers={adapter.searchSellers}
          showErrors={showCreateErrors}
          extra={detail && renderExtras ? renderExtras("identity", detail) : null}
        />
      );
    }
    if (!localDetail) return <NeedsCreateTab t={t} title={tabLabel[activeTab]} />;
    switch (activeTab) {
      case "pricing":
        return (
          <PricingTab
            t={t}
            format={format}
            detail={localDetail}
            prices={isEdit ? localDetail.prices ?? [] : createPriceRows(draft)}
            currencies={currencies}
            currencyStatus={currencyReference.status} onRetryCurrencies={currencyReference.retry}
            amount={draft.amount}
            currency={draft.currency}
            dirty={priceChanged}
            onAddCurrency={!isEdit && draft.currency && draft.amount.trim() && currencies.some(row => !Object.prototype.hasOwnProperty.call(createPriceEntries(draft), row.code)) ? () => patchDraft(switchCreateCurrency(draft, "")) : undefined}
            onAmountChange={(value) => patchDraft({ amount: value })}
            onRemove={readOnly ? undefined : (code) => { if (!isEdit) { patchDraft(removeCreateCurrency(draft, code)); return; } if (priceChanged && draft.currency !== code) { showBlocking("error", t.saveErrorTitle, t.pricingSaveBeforeSwitch); return; } patchDraft({ currency: code, amount: "" }); }}
            onCurrencyChange={(code) => {
              if (!isEdit) { patchDraft(switchCreateCurrency(draft, code)); return; }
              if (priceChanged && draft.currency) { showBlocking("error", t.saveErrorTitle, t.pricingSaveBeforeSwitch); return; }
              const row = priceRowFor(localDetail, code);
              patchDraft({ currency: code, amount: row && row.status !== "Retired" ? String(row.amount) : draft.currency ? "" : draft.amount });
            }}
          />
        );
      case "discounts":
        return <DiscountsTab t={t} />;
      case "inventory":
        return (
          <InventoryTab
            t={t}
            format={format}
            detail={localDetail}
            onHand={draft.inventoryOnHand}
            reason={draft.inventoryReason}
            dirty={stockChanged || offeredChanged}
            offeredQuantity={draft.offeredQuantity} canStageOfferedQuantity={canStageOfferedQuantity}
            onOfferedQuantityChange={(value) => patchDraft({ offeredQuantity: value })}
            onOnHandChange={(stockItemId, value) => patchDraft({ inventoryOnHand: { ...draft.inventoryOnHand, [stockItemId]: value } })}
            onReasonChange={(value) => patchDraft({ inventoryReason: value })}
            mode={adapter.mode}
            onProvision={!readOnly && isEdit && adapter.provisionPosition ? actions.runProvisionPosition : undefined}
            provisionDisabled={saving || saveNeedsReload}
            localLocations={inventoryLocations}
            localInventory={localInventory}
            onLocalInventoryAdd={(locationId) => setLocalInventory(current => current.some(row => row.locationId === locationId) || !inventoryLocations.some(row => row.locationId === locationId) ? current : [...current, { locationId, onHand: "", reason: "" }])}
            onLocalInventoryRemove={(locationId) => setLocalInventory(current => current.filter(row => row.locationId !== locationId))}
            onLocalInventoryChange={(locationId, patch) => setLocalInventory((current) => current.map((row) => row.locationId === locationId ? { ...row, ...patch } : row))}
          />
        );
      case "shipping":
        return (
          <ShippingTabConnected
            t={t}
            role={adapter.role}
            detail={localDetail}
            shippingTypes={shippingTypes}
            typesError={typesError}
            responsibility={responsibility}
            shippingTypeId={shippingTypeId}
            mode={shippingMode}
            selectedMethodIds={shippingMethodIds}
            methodOptions={shippingMethodOptions} pickerOptions={shippingMethods.pickerOptions} selectedOptions={shippingMethods.selectedOptions} selectionLoading={shippingMethods.selectionLoading} shippingTypeLabel={shippingMethods.shippingTypeLabel} onSearchMethods={shippingMethods.search} onMoreMethods={shippingMethods.loadMore} hasMoreMethods={shippingMethods.hasMore} onRetryMethods={shippingMethods.retry}
            methodsLoading={shippingMethodsLoading}
            methodsError={shippingMethodsError}
            saving={shippingSaving}
            notice={shippingNotice}
            error={shippingError}
            setResponsibility={readOnly ? () => undefined : setResponsibility}
            setShippingTypeId={readOnly ? () => undefined : setShippingTypeId}
            setMode={readOnly ? () => undefined : setShippingMode}
            setSelectedMethodIds={readOnly ? () => undefined : setShippingMethodIds}
            setNotice={setShippingNotice}
            setError={setShippingError}
          />
        );
      case "conditions":
        return (
          <ConditionsTab
            t={t}
            format={format}
            detail={localDetail}
            returnPolicyChoice={draft.returnPolicyChoice} returnPolicyUnavailable={!isEdit && returnReference.unavailable} returnPolicyLoading={returnReference.loading} retryReturnPolicy={returnReference.retry}
            customReturnWindowDays={draft.customReturnWindowDays}
            minimumOrderQuantity={draft.minimumOrderQuantity}
            maximumOrderQuantity={draft.maximumOrderQuantity}
            status={draft.status}
            dirty={commercialChanged}
            onReturnPolicyChange={(value) => patchDraft({ returnPolicyChoice: value })}
            onCustomReturnWindowChange={(value) => patchDraft({ customReturnWindowDays: value })}
            onMinQtyChange={(value) => patchDraft({ minimumOrderQuantity: value })}
            onMaxQtyChange={(value) => patchDraft({ maximumOrderQuantity: value })}
            onStatusChange={(value) => {
              if (allowedStatuses(localDetail.status).includes(value)) patchDraft({ status: value });
            }}
            extra={renderExtras ? renderExtras("conditions", localDetail) : null}
          />
        );
      case "history":
        return <HistoryTab t={t} format={format} data={history.data} loading={history.loading} error={history.error} onPrev={() => history.setPage((page) => Math.max(1, page - 1))} onNext={() => history.setPage((page) => page + 1)} />;
      default:
        return null;
    }
  }
}

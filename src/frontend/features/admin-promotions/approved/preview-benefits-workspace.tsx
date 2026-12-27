"use client";

/** TOOBA-S11-A BENEFITS-V2 — one unified Benefits workspace (list + catalog + transactional editor). */

import { useApprovedCatalog } from "./catalog-context.tsx";
import { useEffect, useMemo, useRef, useState } from "react";
import { Badge, Button, MessageBox, ToastRegion } from "../../../design-system";
import { CircleDollarSign, Gift, Layers, Percent, ShieldAlert, Star, Tag, Truck, Wallet } from "lucide-react";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { PREVIEW_SHARED_BUNDLE } from "./preview-model-final-preview.ts";
import { PREVIEW_GIFT_HARNESS_LABEL, previewGiftIsV2 } from "./preview-gift-candidates.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewConditionNode, PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";
import type { PreviewBenefitUiType } from "./preview-model-benefits-v2.ts";
import { previewItemScopeIssues, type PreviewItemScope, type PreviewItemScopeIssueCode } from "./preview-model-item-scope.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import { scopedBundlesSupported, scopedPriceAvailable, scopedPriceTargetCount, scopedPriceDraftMatches, scopedPriceDraft, scopedPriceRestored, scopedPriceMinor, scopedPriceMajorToken, scopedRewardPriceMap } from "./preview-scoped-price-model.ts";
import { formatMoneyInput } from "../../../lib/i18n/money-input.ts";
import { readScopedPriceRows, scopedPriceScopeKey } from "./preview-scoped-price-data.ts";
import {
  PREVIEW_BENEFIT_CATALOG, previewBenefitBlockingDesignIssues, previewBenefitBlockingIssues, previewBenefitUiType, previewNewBenefitDraft,
} from "./preview-model-benefits-v2.ts";
import { PreviewBenefitTypeEditor } from "./preview-benefit-type-editor.tsx";
import { operationalShippingSelectionValid } from "./preview-shipping-methods.ts";
import { previewRuleSelectsItems } from "./preview-model-final-preview.ts";
import { previewCombinationRowsValid, previewFixedCombinationAvailability, previewFixedLegacyAggregate } from "./preview-fixed-combination.ts";
import { previewTierQuantitySupport } from "./preview-tier-v2.ts";
import { BenefitOfferSelectionApiError, createBenefitOfferSelectionApi, type BenefitOfferSelectionRevalidation, type BenefitOfferSelectionScope } from "../index.ts";
import { resolvePreviewSelectionScope } from "../index.ts";
import { giftReferenceEditAccess, type GiftFundingCampaign } from "./preview-gift-reference-authority.ts";
import { previewFundingContextOf } from "./preview-funding-model.ts";
import { operationalLane, usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";

type PreviewSelectionStale = {
  draft: PreviewReward;
  selection: { selectionSetId: string; setRevision: number; memberCount: number; currency: string; specialPriceMinor: number };
  result: BenefitOfferSelectionRevalidation;
  scope: BenefitOfferSelectionScope;
  price: number;
  itemScope: PreviewItemScope | null;
};

const SCOPE_ISSUE_KEYS = {
  "scope-missing": "scopeMissing",
  "scope-empty": "scopeEmpty",
  "scope-invalid-reference": "scopeInvalidReference",
  "scope-explicit-limit": "scopeExplicitLimit",
  "scope-dynamic-invalid": "scopeDynamicInvalid",
  "scope-setprice-requires-offers": "scopeSetPriceRequiresOffers",
  "scope-setprice-price-mismatch": "scopeSetPricePriceMismatch",
  "scope-setprice-currency-mismatch": "scopeSetPriceCurrencyMismatch",
  "scope-setprice-ineligible-offer": "scopeSetPriceIneligibleOffer",
  "scope-setprice-selection-missing": "scopeSetPriceSelectionMissing",
} as const satisfies Record<PreviewItemScopeIssueCode, keyof Messages>;

type Messages = ReturnType<typeof promotionPreviewMessagesFor>;

const TYPE_KEYS = {
  percentage: "familyPercentage",
  fixed: "familyFixed",
  "set-price": "familySetPrice",
  tiered: "familyTiered",
  "gift-product": "familyGiftProduct",
  "gift-bundle": "familyGiftBundle",
  "gift-choice": "familyGiftChoice",
  shipping: "familyShipping",
  cashback: "familyCashback",
  loyalty: "familyLoyalty",
} as const satisfies Record<PreviewBenefitUiType, keyof Messages>;

const TYPE_DESC_KEYS = {
  percentage: "typePercentageDesc",
  fixed: "typeFixedDesc",
  "set-price": "typeSetPriceDesc",
  tiered: "typeTieredDesc",
  "gift-product": "typeGiftProductDesc",
  "gift-bundle": "typeGiftBundleDesc",
  "gift-choice": "typeGiftChoiceDesc",
  shipping: "typeShippingDesc",
  cashback: "typeCashbackDesc",
  loyalty: "typeLoyaltyDesc",
} as const satisfies Record<PreviewBenefitUiType, keyof Messages>;

const ICONS = { percentage: Percent, fixed: CircleDollarSign, "set-price": Tag, tiered: Layers, "gift-product": Gift, "gift-bundle": Gift, "gift-choice": Gift, shipping: Truck, cashback: Wallet, loyalty: Star } as const;

export function PreviewBenefitsWorkspace({
  rewards, fundingCampaign, condition, currency, currencyLabel, currencyDecimals = 0, currencyScaleReady = false, edition, locale, messages, onChange, onDelete, sellerId, itemScope, onItemScopeChange, scopeState, onEditorInvalidChange,
}: {
  rewards: readonly PreviewReward[];
  fundingCampaign?: GiftFundingCampaign;
  condition: PreviewConditionNode;
  currency: string;
  currencyLabel: string;
  currencyDecimals?: number;
  currencyScaleReady?: boolean;
  sellerId?: string;
  edition: "single-store" | "marketplace-platform" | "marketplace-seller";
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (rewards: PreviewReward[]) => void;
  onDelete: (rewardId: string) => void;
  itemScope?: PreviewItemScope;
  scopeState?: ItemScopeResolutionState;
  onItemScopeChange?: (scope: PreviewItemScope) => void;
  onEditorInvalidChange?: (invalid: boolean) => void;
}) {
  const catalog = useApprovedCatalog();
  const { PREVIEW_OFFERS, operational } = catalog;
  const giftContractAvailable = Boolean(operational && catalog.giftSelectionAdapter && !catalog.giftSelectionAdapter.labelledFixture);
  const registry = useRegistryLocale();
  const runtime = usePromotionPartnerRuntime();
  const lane = operationalLane(runtime);
  const request = runtime.kind === "operational" ? runtime.request : operational ? null : undefined;
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const culture = registry.locale.culture;
  const scopeManaged = itemScope !== undefined && onItemScopeChange !== undefined;
  const legacyReadonly = !scopeManaged;
  const scaleAvailable = currencyScaleReady && Boolean(currency) && scopedPriceMinor("0", currencyDecimals) !== null;
  const currencyBlockedText = promotionPreviewOwnerText(culture, "currencyPrecisionUnavailable");
  const monetaryType = (type: PreviewBenefitUiType | "legacy") => type === "fixed" || type === "set-price" || type === "tiered" || type === "shipping" || type === "cashback" || type === "loyalty";
  const monetaryReward = (reward: PreviewReward) => monetaryType(previewBenefitUiType(reward));
  const priceAvailable = scaleAvailable && scopeManaged && scopedPriceAvailable(itemScope, scopeState, !operational);
  const matchedAvailable = previewRuleSelectsItems(condition);
  const [dialog, setDialog] = useState<null | { step: "catalog" } | { step: "edit"; type: PreviewBenefitUiType | "legacy"; draft: PreviewReward; isNew: boolean }>(null);
  const [blocked, setBlocked] = useState<string | null>(null);
  const [moneyInvalid, setMoneyInvalid] = useState(false);
  const [pendingDelete, setPendingDelete] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [stale, setStale] = useState<PreviewSelectionStale | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const noticeTimer = useRef<number | null>(null);

  const fmt = useMemo(() => new Intl.NumberFormat(culture), [culture]);
  const money = (minor: number) => `${fmt.format(Math.round(minor))}${currencyLabel ? " " + currencyLabel : ""}`;
  const percent = (bps: number) => `${fmt.format(bps / 100)}%`;
  const bundleLabel = (label: Record<string, string>) => resolveRegistryFixtureLabel(label, registry, m.spBundle);
  const offerLabel = (id: string) => resolveRegistryFixtureLabel(PREVIEW_OFFERS.find((offer) => offer.id === id)?.labels, registry, m.spInvalidOffer);

  const toast = (message: string) => {
    setNotice(message);
    if (noticeTimer.current) window.clearTimeout(noticeTimer.current);
    noticeTimer.current = window.setTimeout(() => setNotice(null), 3500);
  };

  const summary = (reward: PreviewReward): string => {
    switch (reward.kind) {
      case "line-percentage":
      case "cart-percentage": return percent(reward.percentageBps);
      case "line-fixed":
      case "cart-fixed": return `${money(reward.amountMinor)} · ${m[reward.design?.amountBasis === "per-unit" ? "basisPerUnit" : "basisTotal"]}`;
      case "line-target-price": {
        if (scopeManaged) {
          if (reward.design?.scopedPriceScopeKey || reward.design?.scopedPriceMode === "items") {
            const prices = [...(reward.design.offerPrices ?? []), ...(reward.design.bundlePrices ?? [])].map(row => row.priceMinor);
            const priceLabel = (minor: number) => formatMoneyInput(scopedPriceMajorToken(minor, currencyDecimals), culture) + (currencyLabel ? " " + currencyLabel : "");
            return scaleAvailable && prices.length ? `${fmt.format(prices.length)} · ${priceLabel(Math.min(...prices))}${prices.length > 1 ? " – " + priceLabel(Math.max(...prices)) : ""}` : m.dash;
          }
          const selection = itemScope?.direct.serverSelection;
          const priceText = reward.priceMinor > 0 ? money(reward.priceMinor) : m.dash;
          const countText = selection && selection.memberCount > 0
            ? ` · ${promotionPreviewText(m.benefitsSetPriceScopeStatus, { count: fmt.format(selection.memberCount) })}`
            : "";
          return `${m.spUnit} · ${priceText}${countText}`;
        }
        const selected = reward.design?.offerSelection;
        if (selected) return `${m.spUnit} · ${money(reward.priceMinor)} · ${m.spSelectedOffers}: ${fmt.format(selected.memberCount)}`;
        const prices = (reward.design?.offerPrices ?? []).filter(row => row.priceMinor > 0);
        return prices.length ? `${m.spUnit} · ${fmt.format(prices.length)} · ${money(Math.min(...prices.map(row => row.priceMinor)))}${prices.length > 1 ? ` – ${money(Math.max(...prices.map(row => row.priceMinor)))}` : ""}` : `${m.spUnit} · ${m.dash}`;
      }
      case "bundle-price": return reward.priceMinor > 0 ? `${m.spBundle} · ${money(reward.priceMinor)}` : m.spBundle;
      case "quantity-tier":
      case "spend-tier": return `${m[reward.kind === "quantity-tier" ? "tierBasisQuantity" : "tierBasisAmount"]} · ${fmt.format(reward.tiers.length)}`;
      case "gift-line": {
        if (previewGiftIsV2(reward.design)) {
          const count = fmt.format(reward.design?.giftItems?.length ?? 0);
          return promotionPreviewText(reward.giftMode === "choice" ? m.giftSummaryChoice : m.giftSummaryAll, { count });
        }
        return reward.giftMode === "pack"
          ? `${operational ? m.spBundle : bundleLabel(PREVIEW_SHARED_BUNDLE.labels)} × ${fmt.format(reward.giftQty)}`
          : reward.giftMode === "choice"
            ? `${m.giftChoiceCount}: ${fmt.format(reward.chooseCount ?? 1)}`
            : `${offerLabel(reward.giftVariantId)} × ${fmt.format(reward.giftQty)}`;
      }
      case "shipping": return reward.mode === "free" ? messages.shippingFree : reward.mode === "percentage" ? percent(reward.percentageBps ?? 0) : money(reward.amountMinor ?? 0);
      case "deferred-credit": {
        const base = `${m.cbFuture} · ${reward.mode === "percentage" ? percent(reward.percentageBps ?? 0) : money(reward.amountMinor ?? 0)}`;
        if (reward.design?.creditVersion !== 2) return base;
        const parts = [base];
        const cap = reward.design.creditCapMinor;
        if (reward.mode === "percentage" && cap != null) parts.push(promotionPreviewText(m.cbSummaryCap, { amount: money(cap) }));
        const expiryDays = reward.design.creditExpiryDays;
        if (expiryDays === null) parts.push(m.cbUnlimited);
        else if (expiryDays === 30) parts.push(m.cbThirtyDays);
        else if (typeof expiryDays === "number" && Number.isSafeInteger(expiryDays) && expiryDays > 0) parts.push(promotionPreviewText(m.cbSummaryDays, { count: fmt.format(expiryDays) }));
        else parts.push(m.cbCustomDays);
        return parts.join(" · ");
      }
      case "loyalty-points": return reward.design?.loyaltyVersion === 2
        ? reward.mode === "fixed" ? promotionPreviewText(m.lpSummaryFixed, { points: fmt.format(reward.fixedPoints) }) : promotionPreviewText(m.lpSummarySpend, { points: fmt.format(reward.design.pointsPerIncrement ?? 0), amount: money(reward.design.incrementMinor ?? 0) })
        : reward.mode === "fixed" ? `${fmt.format(reward.fixedPoints)} ${m.lpFixed}` : `${fmt.format(reward.multiplier)} ×`;
      case "nth-item":
      case "referral": return "";
    }
  };

  const scope = (reward: PreviewReward): string => {
    if (scopeManaged) {
      if (reward.kind === "line-target-price" || reward.kind === "bundle-price") {
        const selection = itemScope?.direct.serverSelection;
        if (reward.kind === "line-target-price" && (reward.design?.offerPrices?.length ?? 0) === 0) {
          return selection && selection.memberCount > 0
            ? `${m.benefitsScopeFromItems} · ${promotionPreviewText(m.benefitsSetPriceScopeStatus, { count: fmt.format(selection.memberCount) })}`
            : m.benefitsScopeFromItems;
        }
        return m.benefitsScopeFromItems;
      }
      if (reward.kind === "shipping" || reward.kind === "loyalty-points" || reward.kind === "nth-item" || reward.kind === "referral" || reward.kind === "spend-tier") return "";
      return m.benefitsScopeFromItems;
    }
    const design = (reward as { design?: { targetMode?: string } }).design;
    const mode = design?.targetMode;
    if (reward.kind === "line-percentage" || reward.kind === "line-fixed" || reward.kind === "deferred-credit") {
      if (mode === "matched") return m.targetMatched;
      if (mode === "selected") { const count = reward.design?.targetSelectionPreview?.selectedCount ?? ("target" in reward && "ids" in reward.target ? reward.target.ids.length : 0); return `${m.targetSelected} · ${fmt.format(count)}${reward.design?.targetSelectionPreview ? ` · ${m.targetBulkPreviewOnly}` : ""}`; }
      return m.targetCartPlatform;
    }
    if (reward.kind === "line-target-price") {
      const selected = reward.design?.offerSelection;
      return selected ? `${m.spSelectedOffers}: ${fmt.format(selected.memberCount)}` : m.targetSelected;
    }
    if (reward.kind === "quantity-tier" || reward.kind === "spend-tier") return m.tierBasis;
    return "";
  };
  const openAdd = () => { setMoneyInvalid(false); setDialog({ step: "catalog" }); };
  const openEdit = (reward: PreviewReward) => {
    const type = previewBenefitUiType(reward);
    if (type === "set-price" && !priceAvailable) { setBlocked(!scaleAvailable ? currencyBlockedText : m.spScopeLimit60); return; }
    setMoneyInvalid(false);
    setDialog({ step: "edit", type, draft: structuredClone(reward), isNew: false });
  };
  const startEditor = (type: PreviewBenefitUiType) => {
    if (type === "set-price" && !priceAvailable) { setBlocked(!scaleAvailable ? currencyBlockedText : m.spScopeLimit60); return; }
    const id = `benefit-${crypto.randomUUID()}`;
    setMoneyInvalid(false);
    setDialog({ step: "edit", type, draft: previewNewBenefitDraft(type, id, matchedAvailable), isNew: true });
  };
  const cancelDialog = () => { setDialog(null); setBlocked(null); setMoneyInvalid(false); };
  const patchDraft = (next: PreviewReward) => {
    setDialog((current) => current && current.step === "edit" ? { ...current, draft: next } : current);
  };
  /** Precise central-MessageBox copy for SetPrice blocking reasons; other families keep the generic text. */
  const scopeIssueText = (codes: readonly string[]): string => {
    for (const code of codes) {
      const key = SCOPE_ISSUE_KEYS[code as PreviewItemScopeIssueCode];
      if (key) return m[key];
    }
    return m.benefitSaveBlocked;
  };
  const issueText = (codes: readonly string[]): string => {
    for (const code of codes) {
      switch (code) {
        case "price-row-mismatch": return m.spOfferIdentityInvalid;
        case "selection-missing": return m.spSelectionRequired;
        case "price-no-offers": return m.spSpecialPriceMissing;
        case "price-current-missing": return m.spOfferPriceUnavailable;
        case "price-currency": return m.spOfferCurrencyMismatch;
        case "price-campaign-currency": return m.spCampaignCurrencyMissing;
        case "price-seller-scope": return m.spOfferSellerScope;
        case "price-exceeds-current": return m.spPriceExceedsCurrent;
        case "price-cap-invalid": return m.spQtyCapInvalid;
        case "repeat-legacy-repair": return m.fixedLegacyRepair;
        case "repeat-invalid": return m.fixedCombinationQuantityRequired;
        case "tier-empty": return m.tierEmpty;
        case "tier-bounds": return m.tierV2BoundsError;
        case "tier-overlap": return m.tierV2BoundsError;
        case "tier-benefit-empty": return m.tierV2BenefitError;
        case "tier-benefit-invalid": return m.tierV2BenefitError;
        case "tier-quantity-pending": return m.tierV2QuantityPendingError;
        case "bundle-catalog-invalid": return m.spBundleUnsupported;
        case "bundle-currency": return m.spBundleCurrencyMismatch;
        case "bundle-campaign-currency": return m.spCampaignCurrencyMissing;
        case "bundle-seller-scope": return m.spBundleSellerScope;
        case "bundle-price-exceeds-normal": return m.spPriceAboveNormal;
        case "bundle-incomplete": return m.spSpecialPriceMissing;
        case "loyalty-zero": return m.lpInvalid;
        case "cashback-zero": return m.cbValueInvalid;
        case "cashback-policy-invalid": return m.cbPolicyInvalid;
        case "gift-items-empty": return m.giftItemsEmptyError;
        case "gift-items-limit": return m.giftItemsLimitError;
        case "gift-items-invalid": return m.giftItemsInvalidError;
        case "gift-quantity-invalid": return m.giftQuantityInvalidError;
        case "gift-authorization-invalid": return m.giftAuthorizationError;
        case "gift-repeat-invalid": return m.giftRepeatInvalidError;
        case "gift-choice-invalid": return m.giftChoiceInvalidError;
        default: break;
      }
    }
    return m.benefitSaveBlocked;
  };
  const validateDraft = (draft: PreviewReward): boolean => {
    if (!scaleAvailable && monetaryReward(draft)) { setBlocked(currencyBlockedText); return false; }
    if (moneyInvalid) { setBlocked(m.moneyInvalidInput); return false; }
    if (draft.kind === "shipping" && !operationalShippingSelectionValid(draft, catalog)) {
      setBlocked(m.scopeInvalidReference); return false;
    }
    const matchedInvalid = !scopeManaged && (draft as { design?: { targetMode?: string } }).design?.targetMode === "matched" && !matchedAvailable;
    const issues = previewBenefitBlockingIssues(draft, { currency, sellerId, scopeManaged, giftContractAvailable, quantitySupport: previewTierQuantitySupport(itemScope, scopeState) });
    if ((draft.kind === "line-fixed" || draft.kind === "cart-fixed") && draft.design?.fixedMode === "combination") {
      const availability = previewFixedCombinationAvailability(itemScope, scopeState);
      if (availability.status !== "available") {
        setBlocked(availability.reason === "ambiguous" ? m.fixedCombinationAmbiguous : m.fixedCombinationBlocked);
        return false;
      }
      if (!previewCombinationRowsValid(draft.design.combinationQuantities, availability.products)) {
        setBlocked(m.fixedCombinationQuantityRequired);
        return false;
      }
      if (draft.design.combinationScopeFingerprint !== availability.fingerprint) {
        setBlocked(m.fixedCombinationStale);
        return false;
      }
    }
    const designIssues = previewBenefitBlockingDesignIssues(draft).filter((issue) => !(scopeManaged && issue === "target-incomplete"));
    if (issues.length > 0 || designIssues.length > 0 || matchedInvalid) {
      setBlocked(matchedInvalid && issues.length === 0 && designIssues.length === 0 ? m.targetMatchedDisabled : issueText(issues));
      return false;
    }
    return true;
  };
  const persistDraft = (draft: PreviewReward) => {
    if (!dialog || dialog.step !== "edit") return;
    if (dialog.isNew) onChange([...rewards, draft]);
    else onChange(rewards.map((reward) => reward.id === draft.id ? draft : reward));
    setDialog(null);
    setStale(null);
    setMoneyInvalid(false);
    toast(m.benefitSaved);
  };
  const staleText = (result: BenefitOfferSelectionRevalidation): string => {
    const parts = [promotionPreviewText(m.spStaleCount, { count: fmt.format(result.invalidCount) })];
    const reasons = result.reasons;
    const rows: Array<[string, number]> = [
      [m.spReasonPrice, reasons.priceAboveOrEqual ?? 0], [m.spReasonPriceMissing, reasons.priceMissing ?? 0],
      [m.spReasonStatus, reasons.statusInactive ?? 0], [m.spReasonCurrency, reasons.currencyMismatch ?? 0],
      [m.spReasonSeller, reasons.sellerScope ?? 0], [m.spReasonMissing, reasons.missing ?? 0],
    ];
    for (const [label, count] of rows) if (count > 0) parts.push(`${label}: ${fmt.format(count)}`);
    return parts.join(" · ");
  };
  const selectionErrorText = (error: unknown): string => {
    const code = error instanceof BenefitOfferSelectionApiError ? error.code : "";
    if (code === "promotion.authoring.revision_conflict") return m.spRevisionConflict;
    if (code === "promotion.benefit_selection.session_missing" || code === "promotion.benefit_selection.set_missing") return m.spSelectionSessionLost;
    if (code === "promotion.benefit_selection.offer_ineligible") return m.spOfferIneligible;
    if (code === "promotion.benefit_selection.matching_changed") return m.spMatchingChanged;
    if (code === "promotion.benefit_selection.market_unavailable") return m.benefitSaveBlocked;
    return m.spSelectionError;
  };
  const draftRewardsWith = (draft: PreviewReward, isNew: boolean): PreviewReward[] =>
    isNew ? [...rewards, draft] : rewards.map((reward) => reward.id === draft.id ? draft : reward);
  const saveDraft = async () => {
    if (!dialog || dialog.step !== "edit" || saving) return;
    const draft = dialog.draft;
    if (!scaleAvailable && monetaryReward(draft)) { setBlocked(currencyBlockedText); return; }
    if (operational && dialog.type === "set-price" && (!scopedBundlesSupported(itemScope, false) || (!scopeManaged && draft.kind === "bundle-price"))) {
      setBlocked(m.spOperationalBundleUnavailable); return;
    }
    if (draft.kind === "gift-line" && draft.design?.giftItems?.some(item => item.fixtureLabel === PREVIEW_GIFT_HARNESS_LABEL)) { setBlocked(m.giftDesignSampleSaveBlocked); return; }
    if (!scopeManaged || !itemScope || !onItemScopeChange) {
      if (!validateDraft(draft)) return;
      persistDraft(draft);
      return;
    }
    if (dialog.type === "set-price") {
      if (!priceAvailable || (!draft.design?.scopedPriceScopeKey && !scopedPriceRestored(draft))) { setBlocked(!scaleAvailable ? currencyBlockedText : priceAvailable ? m.spSpecialPriceMissing : m.spScopeLimit60); return; }
      if (!validateDraft(draft)) return;
      setSaving(true);
      try {
        const rows = await readScopedPriceRows(itemScope, currency, culture, sellerId ?? null, { allowPreviewBundles: !operational, decimalPlaces: currencyDecimals, request, lane });
        if (!scopedPriceDraftMatches(draft, rows, scopedPriceScopeKey(itemScope, currency, sellerId))) {
          setBlocked(m.spScopeChanged);
          return;
        }
        if (scopedPriceRestored(draft)) {
          // Explicit dialog save hydrates display facts, but never replaces the persisted prices or binding.
          const hydrated = scopedPriceDraft(draft, rows, scopedRewardPriceMap(draft, currency), scopedPriceScopeKey(itemScope, currency, sellerId));
          persistDraft({ ...hydrated, design: { ...hydrated.design, scopedPriceBinding: draft.design?.scopedPriceBinding } });
          return;
        }
      } catch { setBlocked(m.spScopeChanged); return; }
      finally { setSaving(false); }
    } else if (!validateDraft(draft)) return;
    persistDraft(draft);
  };
  const resolveStale = async () => {
    if (!stale || saving) return;
    if (!scaleAvailable && monetaryReward(stale.draft)) { setBlocked(currencyBlockedText); return; }
    if (request === null) { setBlocked(m.spSelectionError); return; }
    setSaving(true);
    try {
      const api = createBenefitOfferSelectionApi(stale.scope, request);
      const updatedSet = await api.removeInvalid(stale.selection.selectionSetId, stale.selection.setRevision, stale.price, crypto.randomUUID());
      const baseScope = stale.itemScope ?? itemScope;
      if (!baseScope || !onItemScopeChange) { setStale(null); setBlocked(m.spSelectionError); return; }
      const nextSelection = {
        ...stale.selection, setRevision: updatedSet.revision, memberCount: updatedSet.memberCount,
        currency: updatedSet.currency, specialPriceMinor: stale.price,
      };
      const nextScope: PreviewItemScope = { ...baseScope, direct: { ...baseScope.direct, serverSelection: nextSelection } };
      const draftList = dialog?.step === "edit" ? draftRewardsWith(stale.draft, dialog.isNew) : rewards;
      void draftList;
      setStale(null);
      if (!validateDraft(stale.draft)) return;
      onItemScopeChange(nextScope);
      persistDraft(stale.draft);
    } catch (error) {
      setStale(null);
      setBlocked(selectionErrorText(error));
    } finally {
      setSaving(false);
    }
  };
  const removeReward = (rewardId: string) => {
    onDelete(rewardId);
    setPendingDelete(null);
    toast(m.benefitDeleted);
  };

  const empty = rewards.length === 0;
  const creditDraftInvalid = dialog?.step === "edit"
    && ((dialog.type === "cashback" || (dialog.type === "loyalty" && dialog.draft.kind === "loyalty-points" && dialog.draft.design?.loyaltyVersion === 2))
      && ((!scaleAvailable && monetaryReward(dialog.draft)) || moneyInvalid || previewBenefitBlockingIssues(dialog.draft, { currency, sellerId, scopeManaged, giftContractAvailable, quantitySupport: previewTierQuantitySupport(itemScope, scopeState) }).length > 0));
  useEffect(() => {
    onEditorInvalidChange?.(creditDraftInvalid);
    return () => { onEditorInvalidChange?.(false); };
  }, [creditDraftInvalid, onEditorInvalidChange]);

  return (
    <section className="min-w-0 space-y-3" dir={registry.locale.direction} lang={culture} data-testid="promotion-benefits-workspace">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-center gap-2">
          <h2 className="text-lg font-black text-foreground text-start">{m.benefitsTitle}</h2>
          <span data-testid="benefit-count"><Badge tone="neutral">{promotionPreviewText(m.benefitsCount, { count: fmt.format(rewards.length) })}</Badge></span>
        </div>
        {empty || dialog ? null : <Button type="button" onClick={openAdd} data-testid="benefit-add">{m.benefitAdd}</Button>}
      </div>

      {!dialog && (empty ? (
        <div className="rounded-xl border border-dashed border-border bg-surface p-6 text-center" data-testid="benefit-empty">
          <p className="text-sm font-bold text-foreground">{m.benefitEmptyTitle}</p>
          <p className="mt-1 text-xs text-muted">{m.benefitEmptyHint}</p>
          <Button type="button" className="mt-3" onClick={openAdd} data-testid="benefit-add">{m.benefitAdd}</Button>
        </div>
      ) : (
        <ul className="space-y-1.5" data-testid="benefit-list">
          {rewards.map((reward) => {
            const type = previewBenefitUiType(reward);
            const Icon = type === "legacy" ? ShieldAlert : ICONS[type];
            return (
              <li key={reward.id} className="flex min-w-0 flex-wrap items-center gap-2 rounded-lg border border-border bg-surface px-3 py-2" data-testid={`benefit-row-${reward.id}`}>
                <span className="flex size-8 shrink-0 items-center justify-center rounded-full bg-secondary text-foreground"><Icon size={16} aria-hidden /></span>
                <div className="min-w-0 flex-1">
                  <div className="flex min-w-0 flex-wrap items-center gap-1.5">
                    <span className="text-sm font-bold text-foreground">{type === "legacy" ? m.legacyBenefitType : m[TYPE_KEYS[type]]}</span>
                  </div>
                  <p className="mt-0.5 min-w-0 break-words text-[11px] text-muted">
                    {summary(reward)}{scope(reward) ? ` · ${scope(reward)}` : ""}
                  </p>
                </div>
                <div className="flex shrink-0 items-center gap-1">
                  <Button type="button" tone="ghost" className="px-2 text-xs" onClick={() => openEdit(reward)} data-testid={`benefit-edit-${reward.id}`}>{messages.edit}</Button>
                  <Button type="button" tone="ghost" className="px-2 text-xs text-danger" onClick={() => setPendingDelete(reward.id)} data-testid={`benefit-delete-${reward.id}`}>{messages.remove}</Button>
                </div>
              </li>
            );
          })}
        </ul>
      ))}

      {dialog ? (
        <div className="min-w-0 rounded-lg border border-border bg-surface p-3 sm:p-4 text-start" data-testid="benefit-inline-workspace">
          <div className="flex min-w-0 flex-col gap-3" data-testid="benefit-dialog">
            <h3 className="text-base font-bold text-start">{dialog.step === "catalog" ? m.benefitEditorAdd : dialog.type === "legacy" ? m.legacyBenefitType : m[TYPE_KEYS[dialog.type]]}</h3>
            {dialog.step === "catalog" ? (
              <div className="grid auto-rows-fr grid-cols-2 gap-2 sm:grid-cols-3 lg:grid-cols-5" data-testid="benefit-catalog">
                {PREVIEW_BENEFIT_CATALOG.filter(entry => entry.type !== "set-price" || priceAvailable).map((entry) => {
                  const Icon = ICONS[entry.type];
                  return (
                    <Button key={entry.type} type="button" tone="secondary" className="!h-full min-h-24 w-full !justify-start gap-2 !whitespace-normal p-2 text-start"
                      onClick={() => startEditor(entry.type)} data-testid={`benefit-catalog-${entry.type}`}>
                      <span className="flex size-8 shrink-0 items-center justify-center rounded-full bg-surface"><Icon size={16} aria-hidden /></span>
                      <span className="min-w-0 flex-1 text-start">
                        <span className="block text-sm font-bold text-foreground">{m[TYPE_KEYS[entry.type]]}</span>
                        <span className="block text-[11px] font-normal text-muted">{m[TYPE_DESC_KEYS[entry.type]]}</span>
                      </span>
                    </Button>
                  );
                })}
              </div>
            ) : (
              <>
                <div className="min-w-0 text-start" data-testid="benefit-editor-body">
                  {dialog.type === "legacy" ? (
                    <div data-testid="benefit-editor-legacy"><p role="note" className="rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-warning">{m.legacyBenefitNote}</p></div>
                  ) : (
                    <PreviewBenefitTypeEditor type={dialog.type} reward={dialog.draft} currency={currency} currencyLabel={currencyLabel} edition={edition}
                      matchedAvailable={matchedAvailable} locale={locale} messages={messages} currencyDecimals={currencyDecimals} currencyScaleReady={scaleAvailable} onChange={patchDraft} onMoneyInvalidChange={setMoneyInvalid} sellerId={sellerId}
                      scopeManaged={scopeManaged} legacyReadonly={legacyReadonly}
                      scopeStatusText={scopeManaged ? promotionPreviewText(m.benefitsSetPriceScopeStatus, { count: fmt.format(scopedPriceTargetCount(itemScope, scopeState) ?? 0) }) : ""}
                      giftEditAccess={!operational ? "all" : fundingCampaign && runtime.kind === "operational" && request
                        ? giftReferenceEditAccess(fundingCampaign, dialog.draft.id,
                          previewFundingContextOf(edition, fundingCampaign.ownerSellerId, false, true), lane, runtime.sellerId) : "none"}
                      itemScope={itemScope} sellerPreviewId={sellerId ?? null} scopeState={scopeState} />
                  )}
                </div>
              </>
            )}
            <div className="flex shrink-0 flex-wrap items-center justify-end gap-2 border-t border-border pt-2">
              <div className="flex flex-wrap gap-2">
                <Button type="button" tone="secondary" onClick={cancelDialog} data-testid="benefit-editor-cancel">{m.cancelBenefit}</Button>
                {dialog.step === "edit" && dialog.type !== "legacy" ? (
                  <Button type="button" disabled={saving} onClick={() => void saveDraft()} data-testid="benefit-editor-save">{m.saveBenefit}</Button>
                ) : null}
              </div>
            </div>
          </div>
        </div>
      ) : null}

      <MessageBox tone="danger" open={blocked !== null} title={m.benefitSaveBlockedTitle} text={blocked ?? ""} testId="benefit-save-blocked" onClose={() => setBlocked(null)} />

      <MessageBox tone="warning" open={stale !== null} title={m.spStaleTitle} text={stale ? staleText(stale.result) : ""} testId="benefit-selection-stale"
        onClose={() => setStale(null)}
        actions={<>
          <Button type="button" tone="secondary" onClick={() => setStale(null)}>{m.cancelBenefit}</Button>
          <Button type="button" disabled={saving} onClick={() => void resolveStale()} data-testid="benefit-selection-remove-invalid">{m.spRemoveInvalid}</Button>
        </>} />

      <MessageBox tone="warning" open={pendingDelete !== null} title={m.deleteBenefitTitle} text={m.deleteBenefitHint} testId="benefit-delete-confirmation"
        onClose={() => setPendingDelete(null)}
        actions={<>
          <Button type="button" tone="secondary" onClick={() => setPendingDelete(null)}>{m.cancelBenefit}</Button>
          <Button type="button" tone="danger" onClick={() => pendingDelete && removeReward(pendingDelete)} data-testid="benefit-delete-confirm">{m.deleteBenefitConfirm}</Button>
        </>} />

      <ToastRegion message={notice} />
    </section>
  );
}

"use client";
import { useApprovedCatalog } from "./catalog-context.tsx";
import { promotionCurrencyReferenceLabel } from "../../../lib/i18n/promotion-resource-resolver.ts";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { toast } from "react-toastify";
import { Badge, Button, Card, Field, Input, MessageBox } from "../../../design-system";
import type { SavedViewStore } from "../../../design-system/data-grid";
import {
  PREVIEW_PATTERNS,
  previewCampaignFromTemplate,
  previewCloneCampaign,
  previewDirection,
  previewEmptyLimits,
  previewLocaleLanguageId,
  previewNewGroup,
  previewNewReward,
  previewTextFor,
  previewRegistryCampaignName,
  previewRegistryNameValue,
  type PreviewCampaign,
  type PreviewCampaignStatus,
  type PreviewConditionNode,
  type PreviewFactField,
  type PreviewLocale,
  type PreviewReward,
} from "./preview-model.ts";
import { previewMessages, previewStatusLabel, previewStatusTone, type PreviewMessages } from "./preview-i18n.ts";
import { PreviewCampaignList } from "./preview-campaign-list.tsx";
import { previewCampaignCurrencyLocked, previewCampaignCurrencyMismatch } from "./preview-currency-model.ts";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { CampaignOwnerScopeField, PreviewBasic, type PreviewOwnerContext } from "./preview-basic.tsx";
import { type AdminOfferCurrencyOption } from "../../../app/admin/offers/admin-offer-api";
import { operationalLane, partnerReferenceRequest, previewOfferCurrencies, usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";
import { PreviewTargetCustomers } from "./preview-target-customers.tsx";
import { PreviewConditionBuilder, previewConditionValidationMessages } from "./preview-condition-builder.tsx";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { PreviewSimulator } from "./preview-simulator.tsx";
import { OperationalCampaignSimulator } from "./operational-campaign-simulator.tsx";
import { PreviewFunding } from "./preview-funding.tsx";
import { PreviewLimits } from "./preview-limits.tsx";
import { PreviewBenefitsWorkspace } from "./preview-benefits-workspace.tsx";
import { previewEditionOf } from "./preview-model-final-preview.ts";
import { previewBenefitBlockingIssues, previewCloneBenefitsForCampaign, previewRemapBenefitFunding, previewRemoveBenefit } from "./preview-model-benefits-v2.ts";
import { PreviewTemplates } from "./preview-templates.tsx";
import { PreviewOfferDiscountsTab } from "./preview-offer-discounts-tab.tsx";
import { PreviewReadOnly } from "./preview-readonly.tsx";
import { PreviewItemsTab } from "./preview-items-tab.tsx";
import {
  previewActiveRule, previewActiveRuleId, previewRuleList, previewSetActiveRule, previewUpdateActiveRule, previewHasRuleWithoutBenefits,
} from "./preview-model-rules.ts";
import { previewEmptyItemScope } from "./preview-model-item-scope.ts";
import { previewCampaignWithClonedRules } from "./preview-model-rules.ts";
import { useCampaignItemScopeResolutions, buildParticipationRosterQuery, itemScopeSpecForRule } from "./preview-item-scope-resolution.ts";
import { previewCombinationRowsValid, previewFixedCombinationAvailability, previewFixedLegacyAggregate, previewSyncCombinationRows } from "./preview-fixed-combination.ts";
import { previewTierIsV2, previewTierQuantitySupport, previewTierV2Issues } from "./preview-tier-v2.ts";
import { previewGiftIsV2, previewGiftV2Issues } from "./preview-gift-candidates.ts";
import { scopedPriceAvailable, scopedPriceTargetCount, scopedBundleIds, scopedBundleKeys, scopedBundleMatrixMatches, scopedPriceRestored } from "./preview-scoped-price-model.ts";
import { scopedPriceScopeKey } from "./preview-scoped-price-data.ts";
import {
  previewParticipationConsequence,
} from "./preview-model-participation.ts";
import { fundingReviewErrors } from "./preview-funding-review.ts";
import { previewPrepareParticipationRequest } from "./preview-participation-review.ts";
import { PREVIEW_NOW_ISO } from "./preview-model-base.ts";
import {
  previewPruneFundingV2,
} from "./preview-funding-model.ts";
import { previewDefaultLimitsV2, previewPruneLimitsV2, previewResolvedLimitIssues } from "./preview-limits-model.ts";
import { promotionLimitIssueText, promotionLimitsFormMessagesFor } from "../../../lib/i18n/promotion-limits-form-messages.ts";
import {
  previewQuantityConditionIssues, previewRepairQuantityCondition, previewSyncConditionQuantities,
} from "./preview-quantity-condition.ts";
import type { PromotionWorkspaceController, WorkspaceOpenResult } from "./workspace-controller.ts";
import { blankCampaign, usePreviewParticipationDerived } from "./preview-participation-derived.ts";
import {
  PROMOTION_PREVIEW_TABS, PROMOTION_PREVIEW_TAB_KEYS, previewActiveAuthoringBlockers, previewCurrencyReadiness,
  previewOperationalIssueText, previewOperationalIssueDetails, type PromotionPreviewScreen, type PromotionPreviewTab,
} from "./preview-operational-guards.ts";
export function PromotionDesignPreviewScreen({
  ownerContext = {kind:"marketplace-admin"},
  controller,
  onCampaignOpened, onCampaignClosed, ownerScopeControl, listScopeKey, catalogReady = true, catalogFailed = false, onRetryCatalog, savedViewStore,
}: {
  ownerContext?:PreviewOwnerContext;
  controller?: PromotionWorkspaceController;
  onCampaignOpened?: (campaignId: string, ownerSellerId?: string | null) => void; ownerScopeControl?: ReactNode;
  onCampaignClosed?: () => void; listScopeKey?: string; catalogReady?: boolean; catalogFailed?: boolean; onRetryCatalog?: () => void; savedViewStore?: SavedViewStore;
} = {}) {
  const catalog = useApprovedCatalog();
  const { PREVIEW_CAMPAIGNS, previewTemplateSeed } = catalog;
  const operational = controller !== undefined;
  const partnerRuntime = usePromotionPartnerRuntime();
  const lane = operationalLane(partnerRuntime), referenceRequest = partnerReferenceRequest(partnerRuntime);
  useEffect(()=>{const root=document.documentElement;const previous=root.style.scrollbarGutter;root.style.scrollbarGutter="stable";return()=>{root.style.scrollbarGutter=previous;};},[]);
  useEffect(()=>{ if (!controller?.readListQuery) controller?.reloadList(); }, [controller]);
  const [currencies,setCurrencies]=useState<AdminOfferCurrencyOption[]>([]);
  const [currencyStatus,setCurrencyStatus]=useState<"loading"|"ready"|"unavailable">("loading");
  const [currencyAttempt,setCurrencyAttempt]=useState(0);
  useEffect(()=>{let current=true;setCurrencyStatus("loading");void previewOfferCurrencies(lane,referenceRequest).then(rows=>{if(current){setCurrencies(rows);setCurrencyStatus(rows.length?"ready":"unavailable");}}).catch(()=>{if(current){setCurrencies([]);setCurrencyStatus("unavailable");}});return()=>{current=false;};},[currencyAttempt,lane,referenceRequest]);
  // The active registry is the interface-language authority; the legacy fa/en dictionaries are fallback text only.
  const registry = useRegistryLocale();
  const locale: PreviewLocale = registry.locale.culture;
  const [screen, setScreen] = useState<PromotionPreviewScreen>("campaigns");
  const [campaigns, setCampaigns] = useState<PreviewCampaign[]>(() => PREVIEW_CAMPAIGNS.map(previewCloneCampaign));
  const [draft, setDraft] = useState<PreviewCampaign | null>(null);
  const [mode, setMode] = useState<"edit" | "view">("edit");
  const [description, setDescription] = useState("");
  const [notice, setNotice] = useState("");
  const [busy, setBusy] = useState(false);
  const busyRef = useRef(false);
  const [modal, setModal] = useState<{ title: string; text: string; details?: string[]; tone?: "info" | "warning" | "danger" } | null>(null);
  const [discardOpen, setDiscardOpen] = useState(false);
  const [ownerChoiceOpen, setOwnerChoiceOpen] = useState(false);
  const [newOwnerId, setNewOwnerId] = useState<string | null>(null);
  const [limitsInvalid, setLimitsInvalid] = useState<Record<string, string>>({});
  const [creditEditorInvalid, setCreditEditorInvalid] = useState(false);
  // User-initiated retry for a failed authoritative scope/seller read; bumps the resolver request key.
  const [scopeRetryToken, setScopeRetryToken] = useState(0);
  const serial = useRef(1);
  const initial = useRef("");
  const openedEditToken = useRef<string | null>(null);
  const m = previewMessages(locale);
  const pm = promotionPreviewMessagesFor(registry.locale.culture);
  const lang = previewLocaleLanguageId(locale);
  const failure = useCallback((text: string, result?: WorkspaceOpenResult) => setModal({ tone: "danger", title: promotionPreviewOwnerText(locale, "operationFailedTitle"), text, details: result ? previewOperationalIssueDetails(locale, result.issues, pm) : undefined }), [locale, pm]);
  const edition = previewEditionOf(ownerContext.kind === "marketplace-admin" && draft?.ownerSellerId ? {kind:"marketplace-seller"} : ownerContext);
  const sellerPreviewId = ownerContext.kind === "marketplace-seller" ? ownerContext.sellerId : draft?.ownerSellerId ?? null;
  const readiness = previewCurrencyReadiness(draft?.currencyCode, currencies, currencyStatus);
  const currencyReady = Boolean(draft) && readiness.ready && catalogReady;
  const scopeCurrency = readiness.currency;
  const currencyDecimals = readiness.decimals;
  const currencyReference = readiness.reference;
  const currencyLabel = currencyReference ? promotionCurrencyReferenceLabel(registry.locale.culture, currencyReference) : scopeCurrency;
  const activeBlockers = previewActiveAuthoringBlockers(draft, { currencyReady: readiness.ready });
  const listCampaigns = controller ? controller.campaigns : campaigns;
  const emptyResolution = useMemo(() => blankCampaign("campaign-empty", "", "", "custom"), []);
  const resolutionCampaign = draft ?? (controller ? emptyResolution : campaigns[0] ?? PREVIEW_CAMPAIGNS[0] ?? emptyResolution);
  const scopeResolutions = useCampaignItemScopeResolutions(resolutionCampaign, scopeCurrency, registry.locale.culture, sellerPreviewId, scopeRetryToken, currencyReady);
  const activeRuleForResolution = draft && Array.isArray(draft.rules) ? previewActiveRule(draft) : null;
  const activeRuleScopeState = activeRuleForResolution ? scopeResolutions.byRuleId[activeRuleForResolution.id] : undefined;
  const { resolvedParticipation, simulatorParticipation, participationRosterQuery } = usePreviewParticipationDerived({
    draft, edition, byRuleId: scopeResolutions.byRuleId, scopeCurrency,
    culture: registry.locale.culture, sellerPreviewId, enabled: currencyReady,
  });
  const applyOpened = useCallback((row: PreviewCampaign, nextMode: "edit" | "view", issues?: readonly string[], editToken?: string) => {
    const copy = previewCloneCampaign(row);
    if (!operational && ownerContext.kind !== "marketplace-admin") copy.ownerSellerId = ownerContext.kind === "marketplace-seller" ? ownerContext.sellerId : null;
    initial.current = JSON.stringify(copy); openedEditToken.current = editToken ?? null;
    setLimitsInvalid({});
    setDraft(copy);
    const historicalMultiple = Array.isArray(copy.rules) && copy.rules.length !== 1;
    setMode(historicalMultiple || (issues?.length ?? 0) > 0 ? "view" : nextMode);
    setScreen("basic");
    setDescription(copy.description ?? "");
    const issueText = issues && issues.length > 0
      ? previewOperationalIssueText(locale, issues)
      : "";
    const legacy = historicalMultiple ? pm.legacyMultiRuleReadOnly : "";
    if (operational) { if (legacy || issueText) setModal({ tone: "warning", title: m.readOnlyBadge, text: [legacy, issueText].filter(Boolean).join(" • ") }); }
    else setNotice([legacy, issueText].filter(Boolean).join(" • "));
  }, [ownerContext, operational, pm.legacyMultiRuleReadOnly, locale, m.readOnlyBadge]);
  const open = useCallback((row: PreviewCampaign, nextMode: "edit" | "view") => {
    applyOpened(row, nextMode);
  }, [applyOpened]);

  const openOperational = useCallback(async (id: string, nextMode: "edit" | "view") => {
    if (!controller || busyRef.current) return;
    busyRef.current = true; setBusy(true);
    try {
      const result = await controller.openCampaign(id);
      if (!result.campaign) { failure(promotionPreviewOwnerText(locale, "operationalOpenError"), result); return; }
      applyOpened(result.campaign, nextMode === "edit" && result.campaign.status !== "draft" ? "view" : nextMode, result.issues, result.editToken);
      onCampaignOpened?.(result.campaign.id, result.campaign.ownerSellerId ?? null);
    } catch { failure(promotionPreviewOwnerText(locale, "operationalOpenError")); }
    finally { busyRef.current = false; setBusy(false); }
  }, [controller, applyOpened, locale, onCampaignOpened, failure]);

  const mutate = (fn: (current: PreviewCampaign) => PreviewCampaign) => {
    if (mode !== "edit" || busyRef.current) return;
    setDraft((current) => (current ? fn(current) : current));
  };
  const patch = (next: Partial<PreviewCampaign>) => mutate((current) => next.currencyCode !== undefined && next.currencyCode !== current.currencyCode && previewCampaignCurrencyLocked(current) ? current : ({ ...current, ...next }));

  // New rules model: active rule is mirrored into campaign.condition/rewards for existing consumers; legacy campaigns stay legacy.
  const setCondition = (condition: PreviewConditionNode) => {
    if (mode !== "edit" || screen !== "conditions") return;
    mutate((current) => Array.isArray(current.rules) ? previewUpdateActiveRule(current, { condition }) : ({ ...current, condition }));
  };
  const setRewards = (rewards: PreviewReward[]) => mutate((current) => previewUpdateActiveRule(current, { rewards }));
  const setItemScope = (itemScope: import("./preview-model-item-scope.ts").PreviewItemScope) => mutate((current) => Array.isArray(current.rules) ? previewUpdateActiveRule(current, { itemScope }) : current);
  const repairQuantityCondition = (predicateId: string) => mutate((current) => {
    if (!Array.isArray(current.rules)) return current;
    const active = previewActiveRule(current);
    if (!active) return current;
    const state = scopeResolutions.byRuleId[active.id];
    const repaired = previewRepairQuantityCondition(active.condition, predicateId, state);
    return repaired.changed ? previewUpdateActiveRule(current, { condition: repaired.condition }) : current;
  });
  const scopeSyncKey = JSON.stringify((draft?.rules ?? []).map((rule) => {
    const state = scopeResolutions.byRuleId[rule.id];
    return [rule.id, state?.status === "ready" ? state.result.fingerprint : state?.status ?? "missing"];
  }));
  useEffect(() => {
    if (!catalogReady || !draft || !Array.isArray(draft.rules)) return;
    const stateMap = scopeResolutions.byRuleId;
    const hasSync = draft.rules.some((rule) => {
      const state = stateMap[rule.id];
      return state?.status === "ready" && previewSyncConditionQuantities(rule.condition, state).changed;
    });
    if (!hasSync) return;
    mutate((current) => {
      if (!Array.isArray(current.rules)) return current;
      const rules = current.rules.map((rule) => {
        const state = stateMap[rule.id];
        if (!state || state.status !== "ready") return rule;
        const sync = previewSyncConditionQuantities(rule.condition, state);
        return sync.changed ? { ...rule, condition: sync.condition } : rule;
      });
      return previewSetActiveRule({ ...current, rules }, previewActiveRuleId(current));
    });
    // Scope fingerprint changes own synchronization; condition edits without scope changes are untouched.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [scopeSyncKey, catalogReady]);
  useEffect(() => {
    if (!catalogReady || !draft || !Array.isArray(draft.rules)) return;
    const stateMap = scopeResolutions.byRuleId;
    let hasSync = false;
    for (const rule of draft.rules) {
      const state = stateMap[rule.id];
      if (!state || state.status !== "ready") continue;
      const availability = previewFixedCombinationAvailability(rule.itemScope, state);
      if (availability.status !== "available") continue;
      for (const reward of rule.rewards) {
        if ((reward.kind !== "line-fixed" && reward.kind !== "cart-fixed") || reward.design?.fixedMode !== "combination") continue;
        const nextRows = previewSyncCombinationRows(reward.design.combinationQuantities, availability.products);
        if (JSON.stringify(nextRows) !== JSON.stringify(reward.design.combinationQuantities ?? []) || reward.design.combinationScopeFingerprint !== availability.fingerprint) { hasSync = true; break; }
      }
      if (hasSync) break;
    }
    if (!hasSync) return;
    mutate((current) => {
      if (!Array.isArray(current.rules)) return current;
      const rules = current.rules.map((rule) => {
        const state = stateMap[rule.id];
        if (!state || state.status !== "ready") return rule;
        const availability = previewFixedCombinationAvailability(rule.itemScope, state);
        if (availability.status !== "available") return rule;
        let changed = false;
        const rewards = rule.rewards.map((reward) => {
          if ((reward.kind !== "line-fixed" && reward.kind !== "cart-fixed") || reward.design?.fixedMode !== "combination") return reward;
          const nextRows = previewSyncCombinationRows(reward.design.combinationQuantities, availability.products);
          if (JSON.stringify(nextRows) === JSON.stringify(reward.design.combinationQuantities ?? []) && reward.design.combinationScopeFingerprint === availability.fingerprint) return reward;
          changed = true;
          return { ...reward, design: { ...reward.design, combinationQuantities: nextRows, combinationScopeFingerprint: availability.fingerprint } };
        });
        return changed ? { ...rule, rewards } : rule;
      });
      return previewSetActiveRule({ ...current, rules }, previewActiveRuleId(current));
    });
    // Scope fingerprint changes own synchronization; fixed combination rows preserve unchanged quantities.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [scopeSyncKey, catalogReady]);
  const patchReward = (rewardId: string, updater: (reward: PreviewReward) => PreviewReward) => mutate((current) => {
    if (Array.isArray(current.rules)) {
      const rules = (current.rules ?? []).map((rule) => rule.rewards.some((reward) => reward.id === rewardId)
        ? { ...rule, rewards: rule.rewards.map((reward) => reward.id === rewardId ? updater(reward) : reward) }
        : rule);
      const activeId = previewActiveRuleId(current);
      return previewSetActiveRule({ ...current, rules }, activeId);
    }
    return { ...current, rewards: current.rewards.map((reward) => reward.id === rewardId ? updater(reward) : reward) };
  });

  const edit = (id: string) => {
    if (operational) { void openOperational(id, "edit"); return; }
    const row = campaigns.find((item) => item.id === id);
    if (row?.status !== "draft") return;
    open(row, "edit");
  };
  const view = (id: string) => {
    if (operational) { void openOperational(id, "view"); return; }
    const row = campaigns.find((item) => item.id === id);
    if (row) open(row, "view");
  };
  const duplicate = (id: string) => {
    if (operational) return;
    const row = campaigns.find((item) => item.id === id);
    if (!row) return;
    const copy = previewCloneCampaign(row);
    const nextId = `campaign-copy-${serial.current++}`;
    let base: PreviewCampaign;
    let nextFunding: PreviewCampaign["benefitFunding"];
    let nextFundingV2: PreviewCampaign["benefitFundingV2"];
    let nextLimitsV2: PreviewCampaign["limitsV2"];
    if (Array.isArray(copy.rules)) {
      const cloned = previewCampaignWithClonedRules(copy, nextId);
      base = cloned;
      nextFunding = cloned.benefitFunding;
      nextFundingV2 = cloned.benefitFundingV2;
      nextLimitsV2 = cloned.limitsV2;
    } else {
      // Independent benefit identity: new IDs, funding overrides remapped; only usage/reservation resets.
      const { rewards: clonedRewards, idMap } = previewCloneBenefitsForCampaign(copy.rewards, nextId);
      base = { ...copy, condition: copy.condition, rewards: clonedRewards };
      nextFunding = previewRemapBenefitFunding(copy.benefitFunding, idMap);
      nextFundingV2 = previewPruneFundingV2(copy.benefitFundingV2, clonedRewards.map((reward) => reward.id), idMap);
      // Caps follow the cloned benefit IDs; the copy never inherits a cap of the source identity.
      nextLimitsV2 = previewPruneLimitsV2(copy.limitsV2, clonedRewards, idMap);
    }
    const next: PreviewCampaign = {
      ...base,
      id: nextId,
      version: 1,
      status: "draft",
      names: { ...copy.names, "lang-fa": `${previewTextFor(copy.names, "lang-fa")} (کپی)`, "lang-en": `${previewTextFor(copy.names, "lang-en")} (copy)` },
      benefitFunding: nextFunding,
      benefitFundingV2: nextFundingV2,
      limitsV2: nextLimitsV2,
      participation: undefined,
      limits: { ...copy.limits, usedTotal: 0, usedByCustomer: 0, consumedMinor: 0 },
      finalLimits: copy.finalLimits ? { ...copy.finalLimits, reservedMinor: 0, consumedMinor: 0, releasedMinor: 0 } : undefined,
    };
    open(next, "edit");
    setNotice(promotionPreviewOwnerText(locale, "independentCopyWithAFreshIdentityUsage"));
  };
  const createNew = (ownerSellerId?: string | null) => {
    if (controller) {
      if (busyRef.current) return;
      busyRef.current = true; setBusy(true);
      void controller.createCampaign(promotionPreviewOwnerText(locale, "operationalNewCampaignName"), ownerSellerId).then(result => {
        if (!result.campaign) { failure(promotionPreviewOwnerText(locale, result.writeCommitted ? "operationalWriteReadbackFailed" : "operationalOpenError"), result); return; }
        applyOpened(result.campaign, "edit", result.issues, result.editToken);
        onCampaignOpened?.(result.campaign.id, result.campaign.ownerSellerId ?? null);
      }).catch(() => failure(promotionPreviewOwnerText(locale, "operationalOpenError"))).finally(() => { busyRef.current = false; setBusy(false); });
      return;
    }
    open(blankCampaign(`campaign-new-${serial.current++}`, "", "", "custom"), "edit");
  };
  const makeNew = () => { if (controller && ownerContext.kind === "marketplace-admin") { setNewOwnerId(null); setOwnerChoiceOpen(true); } else createNew(); };
  const leave = () => { setDiscardOpen(false); setDraft(null); onCampaignClosed?.(); setScreen("campaigns"); setNotice(""); controller?.clearSaveError(); };
  const back = () => {
    if (busyRef.current) return;
    if (mode === "edit" && draft && (JSON.stringify(draft) !== initial.current || description !== (draft.description ?? ""))) { setDiscardOpen(true); return; }
    leave();
  };
  const validation = (): string[] => {
    if (!draft) return [m.basicValidationName];
    const errors: string[] = [];
    const add = (tab: PromotionPreviewTab, message: string) => errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS[tab]]}: ${message}`);
    if (previewHasRuleWithoutBenefits(draft)) add("rewards", pm.issueNoBenefits);
    if (creditEditorInvalid) add("rewards", pm.moneyInvalidInput);
    if (!registry.languages.filter(row=>row.active).some(row=>previewRegistryNameValue(draft.names,row).trim())) add("basic", m.basicValidationName);
    const from = Date.parse(draft.validFrom);
    const to = Date.parse(draft.validTo);
    if (!Number.isFinite(from) || !Number.isFinite(to) || from > to) add("basic", m.basicValidationDates);
    const currency = scopeCurrency;
    if (!readiness.ready && readiness.reason) add("basic", promotionPreviewOwnerText(locale, readiness.reason));
    errors.push(...previewOperationalIssueDetails(locale, activeBlockers.map(blocker => blocker.code), pm));
    if (previewCampaignCurrencyMismatch(draft)) add("basic", pm.basicCurrencyConflict);
    if (!currencyReady) return [...new Set(errors)];
    if (Array.isArray(draft.rules)) {
      for (const rule of draft.rules) {
        const name = pm[PROMOTION_PREVIEW_TAB_KEYS.items];
        previewConditionValidationMessages(rule.condition, edition === "single-store", m).forEach(message => add("conditions", message));
        const state = scopeResolutions.byRuleId[rule.id];
        if (scopedBundleIds(rule.itemScope).length > 0) errors.push(`${name}: ${pm.spBundlePreviewOnly}`);
        if (scopedBundleKeys(rule.itemScope).length && !rule.rewards.some(reward => scopedBundleMatrixMatches(rule.itemScope, reward))) errors.push(`${name}: ${pm.spScopeChanged}`);
        for (const reward of rule.rewards) {
          if (reward.kind === "line-target-price" && reward.design?.specialPriceQtyCap != null) {
            const support = previewTierQuantitySupport(rule.itemScope, state);
            if (support.status !== "authoritative" || reward.design.specialPriceQtyPrecision == null || reward.design.specialPriceQtyPrecision > support.precision) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.tierV2QuantityUnavailableError}`);
          }
          if (reward.kind === "quantity-tier" || reward.kind === "spend-tier") {
            if (previewTierIsV2(reward)) {
              const quantitySupport = previewTierQuantitySupport(rule.itemScope, state);
              const tierIssues = previewTierV2Issues(reward, Boolean(operational && catalog.giftSelectionAdapter && !catalog.giftSelectionAdapter.labelledFixture), quantitySupport);
              if (tierIssues.includes("tier-v2-quantity-pending")) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.tierV2QuantityPendingError}`);
              if (tierIssues.includes("tier-v2-quantity-unavailable")) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.tierV2QuantityUnavailableError}`);
              if (tierIssues.includes("tier-v2-quantity-precision")) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.tierV2QuantityBoundsError}`);
              if (tierIssues.some((issue) => issue === "tier-v2-bounds" || issue === "tier-v2-overlap" || issue === "tier-v2-empty")) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.tierV2BoundsError}`);
              if (tierIssues.some((issue) => issue === "tier-v2-gift-pending" || issue === "tier-v2-gift-invalid")) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.tierV2GiftPendingError}`);
              if (tierIssues.some((issue) => issue === "tier-v2-benefit-empty" || issue === "tier-v2-benefit-invalid" || issue === "tier-v2-legacy-component")) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.tierV2BenefitError}`);
              if (tierIssues.includes("tier-v2-repeat-unsupported")) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.tierV2RepeatError}`);
            } else {
              errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.tierLegacyNotice}`);
            }
          }
          if (reward.kind === "gift-line" && previewGiftIsV2(reward.design)) {
            const giftIssues = previewGiftV2Issues({
              giftMode: reward.giftMode ?? "different",
              items: reward.design?.giftItems,
              chooseCount: reward.chooseCount,
              repeatEnabled: reward.design?.repeatEnabled,
              repeatStep: reward.design?.repeatStep,
              repeatCap: reward.design?.repeatCap,
              fixtureAllowed: false,
            });
            const messageKeys = new Set<string>();
            for (const issue of giftIssues) {
              messageKeys.add(
                issue.code === "gift-items-empty" ? "giftItemsEmptyError"
                  : issue.code === "gift-items-limit" ? "giftItemsLimitError"
                    : issue.code === "gift-item-quantity-invalid" || issue.code === "gift-quantity-metadata-unsupported" || issue.code === "gift-choice-quantity-not-one" ? "giftQuantityInvalidError"
                      : issue.code === "gift-item-unauthorized" || issue.code === "gift-item-pending" || issue.code === "gift-fixture-not-allowed" ? "giftAuthorizationError"
                        : issue.code === "gift-repeat-step-invalid" || issue.code === "gift-repeat-cap-invalid" ? "giftRepeatInvalidError"
                          : issue.code === "gift-choice-repeat-not-allowed" || issue.code === "gift-choice-count-invalid" || issue.code === "gift-invalid-mode" ? "giftChoiceInvalidError"
                            : "giftItemsInvalidError",
              );
            }
            for (const key of messageKeys) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm[key as keyof typeof pm]}`);
          }
          if (reward.kind === "loyalty-points" && reward.design?.loyaltyVersion === 2 && previewBenefitBlockingIssues(reward, { currency, scopeManaged: true }).includes("loyalty-zero")) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.lpInvalid}`);
          if (reward.kind === "deferred-credit" && reward.design?.creditVersion === 2) {
            const creditIssues = previewBenefitBlockingIssues(reward, { currency, scopeManaged: true });
            if (creditIssues.includes("cashback-zero")) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.cbValueInvalid}`);
            if (creditIssues.includes("cashback-policy-invalid")) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.cbPolicyInvalid}`);
          }
          if (reward.kind === "line-fixed" || reward.kind === "cart-fixed") {
            if (previewFixedLegacyAggregate(reward.design)) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.fixedLegacyRepair}`);
            else if (reward.design?.fixedMode === "combination") {
              const availability = previewFixedCombinationAvailability(rule.itemScope, state);
              if (availability.status !== "available") errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${availability.reason === "ambiguous" ? pm.fixedCombinationAmbiguous : pm.fixedCombinationBlocked}`);
              else if (!previewCombinationRowsValid(reward.design.combinationQuantities, availability.products) || reward.design.combinationScopeFingerprint !== availability.fingerprint) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.fixedCombinationStale}`);
            }
          }
          if (reward.kind !== "line-target-price" && reward.kind !== "bundle-price") continue;
          if (!scopedPriceAvailable(rule.itemScope, state, !operational)) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.spScopeLimit60}`);
          else if (reward.kind !== "line-target-price" || !scopedBundleMatrixMatches(rule.itemScope, reward) || (!scopedPriceRestored(reward) && reward.design?.scopedPriceScopeKey !== scopedPriceScopeKey(rule.itemScope, draft.currencyCode ?? "", sellerPreviewId ?? null)) || (reward.design?.offerPrices?.length ?? 0) + (reward.design?.bundlePrices?.length ?? 0) !== scopedPriceTargetCount(rule.itemScope, state)) errors.push(`${pm[PROMOTION_PREVIEW_TAB_KEYS.rewards]}: ${pm.spScopeChanged}`);
        }
        if (!state || state.status === "loading") continue;
        if (state.status === "unconfigured") {
          errors.push(`${name}: ${pm.scopeMissing}`);
        } else if (state.status === "unavailable") {
          errors.push(`${name}: ${pm.scopeUnavailable}`);
        } else if (state.result.status !== "valid") {
          const codes = state.result.issueCodes;
          const key = codes.includes("scope-empty") ? "scopeEmpty"
            : codes.includes("scope-invalid-reference") ? "scopeInvalidReference"
            : codes.includes("scope-dynamic-invalid") ? "scopeDynamicInvalid"
            : codes.includes("scope-missing") ? "scopeMissing" : "scopeUnavailable";
          errors.push(`${name}: ${pm[key]}`);
        }
        for (const code of previewQuantityConditionIssues(rule.condition, state)) {
          const key = code === "quantity-scope-blocked" ? "quantityScopeBlocked"
            : code === "quantity-scope-pending" ? "quantityScopePending"
            : code === "quantity-legacy-repair" ? "quantityLegacyRepair"
            : code === "quantity-rows-invalid" ? "quantityRowsInvalid"
            : code === "quantity-rows-out-of-sync" ? "quantityRowsOutOfSync" : "quantityValuesMissing";
          errors.push(`${name}: ${pm[key]}`);
        }
      }
    }
    if (!Array.isArray(draft.rules)) previewConditionValidationMessages(draft.condition, edition === "single-store", m).forEach(message => add("conditions", message));
    const limitsMessages = promotionLimitsFormMessagesFor(registry.locale.culture);
    if (Object.keys(limitsInvalid).length > 0) add("limits", limitsMessages.invalidLimits);
    // The single resolver's own validation: v2 config or legacy projection decides, never a second rule set.
    // Messages are localized and actionable; the raw issue code is never shown to the owner.
    for (const issue of previewResolvedLimitIssues(draft)) add("limits", promotionLimitIssueText(limitsMessages, issue.code));
    fundingReviewErrors(draft, edition, pm, operational, catalog).forEach(message => add("funding", message));
    return [...new Set(errors)];
  };
  const errors = draft && mode === "edit" ? validation() : [];
  const currencyGateText = !currencyReady ? promotionPreviewOwnerText(locale, readiness.reason ?? "currencyPrecisionUnavailable") : "";
  const showValidation = () => setModal({ tone: "danger", title: promotionPreviewOwnerText(locale, "saveValidationTitle"), text: promotionPreviewOwnerText(locale, "saveValidationDetail"), details: errors });
  const save = () => {
    if (!draft || mode !== "edit" || busyRef.current || !catalogReady) return;
    if (errors.length) { showValidation(); return; }
    if (controller) {
      if (controller.saving || controller.confirming) return;
      busyRef.current = true; setBusy(true);
      void controller.saveCampaign({ ...draft, description }, description, openedEditToken.current).then((result) => {
        if (!result.campaign) {
          if (result.writeCommitted) { setDraft(null); onCampaignClosed?.(); setScreen("campaigns"); }
          failure(promotionPreviewOwnerText(locale, result.writeCommitted ? "operationalWriteReadbackFailed" : result.issues.includes("contract.stale") ? "operationalStale" : "operationalSaveFailed"), result);
          return;
        }
        if (result.issues.length > 0) { applyOpened(result.campaign, "view", result.issues); return; }
        setDraft(null);
        onCampaignClosed?.();
        setScreen("campaigns");
        toast.success(promotionPreviewOwnerText(locale, "operationalSaved"));
      }).catch(() => failure(promotionPreviewOwnerText(locale, "operationalSaveFailed"))).finally(() => { busyRef.current = false; setBusy(false); });
      return;
    }
    setCampaigns((rows) => (rows.some((row) => row.id === draft.id) ? rows.map((row) => (row.id === draft.id ? previewCloneCampaign({ ...draft, description }) : row)) : [...rows, previewCloneCampaign({ ...draft, description })]));
    setDraft(null);
    setScreen("campaigns");
    setNotice(m.savedPreview);
  };
  const confirm = () => {
    if (!controller || !draft || mode !== "edit" || busyRef.current || !catalogReady) return;
    if (controller.confirming || controller.saving) return;
    // Confirmation needs a persisted draft at the current revision; unsaved edits would be confirmed blind.
    if (errors.length) { showValidation(); return; }
    if (JSON.stringify(draft) !== initial.current || description !== (draft.description ?? "")) {
      failure(promotionPreviewOwnerText(locale, "operationalSaveFirst"));
      return;
    }
    busyRef.current = true; setBusy(true);
    void controller.confirmCampaign({ ...draft, description }).then((result) => {
      if (!result.campaign) {
        if (result.writeCommitted) { setDraft(null); onCampaignClosed?.(); setScreen("campaigns"); }
        failure(promotionPreviewOwnerText(locale, result.writeCommitted ? "operationalWriteReadbackFailed" : result.issues.includes("contract.stale") ? "operationalStale" : "operationalConfirmFailed"), result);
        return;
      }
      applyOpened(result.campaign, "view", result.issues);
      if (!result.issues.length) toast.success(promotionPreviewOwnerText(locale, "operationalConfirmed"));
    }).catch(() => failure(promotionPreviewOwnerText(locale, "operationalConfirmFailed"))).finally(() => { busyRef.current = false; setBusy(false); });
  };
  const review = () => {
    if (operational || !draft || mode !== "edit") return;
    if (errors.length) { setScreen("basic"); showValidation(); return; }
    const scope = resolvedParticipation?.consequence ?? previewParticipationConsequence(draft, edition, undefined, undefined, catalog);
    if (scope.mode !== "platform") { setModal({ tone: "warning", title: m.reviewPublish, text: m.reviewGate }); return; }
    const result = previewPrepareParticipationRequest(draft, scope, resolvedParticipation?.fingerprint ?? "", PREVIEW_NOW_ISO);
    setScreen("funding");
    if (!result.ok) {
      setModal({
        tone: "danger",
        title: m.reviewPublish,
        text: result.reason === "scope" ? pm.participationRosterIncomplete : result.reason === "future" ? pm.participationDeadlineFuture : pm.participationReviewDeadline,
      });
      return;
    }
    if (result.changed) patch({ participation: result.participation });
    setNotice(pm.participationPreviewRequestRegistered);
  };
  const template = (id: string) => {
    if (operational) return null;
    const row = previewTemplateSeed(id, `campaign-template-${serial.current++}`);
    if (!row) return null;
    open(row, "edit");
    return m.templateApplied.replace("{name}", previewTextFor(row.names, lang)).replace("{pattern}", id);
  };
  const newOffer = (offerId: string) => {
    if (operational) return;
    const condition: PreviewConditionNode = {
      kind: "group",
      id: `g-offer-${serial.current++}`,
      operator: "all",
      children: [{ kind: "predicate", id: `p-offer-${serial.current++}`, field: "offerId", operator: "in", value: { kind: "set", values: [offerId] } }],
    };
    const reward = { ...previewNewReward("line-percentage", `offer-${serial.current++}-r1`), target: { kind: "offer", ids: [offerId] } } as PreviewReward;
    const row = previewCampaignFromTemplate(
      `campaign-offer-${serial.current++}`,
      { "lang-fa": "تخفیف پیشنهاد", "lang-en": "Offer promotion" },
      "P01",
      { condition, rewards: [reward], stacking: "stackable", priority: 100, exclusiveGroup: null, limits: previewEmptyLimits(), claimPolicy: "auto", couponCode: null },
    );
    open(row, "edit");
  };
  const lifecycle = (id: string, status: PreviewCampaignStatus) => {
    if (operational) return;
    setCampaigns((rows) => rows.map((row) => (row.id === id ? { ...row, status } : row)));
    setNotice(m.lifecyclePreviewNote);
  };
  const removeCampaign = (id: string) => {
    if (operational) return;
    setCampaigns((rows) => rows.filter((row) => row.id !== id));
    setNotice(promotionPreviewOwnerText(locale, "draftRemovedFromPreviewMemory"));
  };

  const workspace = draft !== null;

  return (
    <div dir={registry.locale.direction} lang={registry.locale.culture} className="min-w-0 space-y-3" data-testid="promotion-design-preview">
      <header className="flex flex-wrap items-center justify-between gap-2">
        <h1 className="text-2xl font-bold">{operational ? m.navCampaigns : m.pageTitle}</h1>
      </header>
      {!operational ? <p role="note" className="rounded-ds border border-border bg-secondary/50 px-3 py-2 text-xs text-muted" data-testid="promotion-preview-banner">{promotionPreviewOwnerText(locale, "designPreviewWithSampleDataNoStore")}</p> : null}
      {!operational && notice ? (
        <p role="status" className="text-sm text-foreground" data-testid="promotion-preview-notice">
          {notice}
        </p>
      ) : null}
      {!operational && draft && activeBlockers.length ? (
        <p role="alert" className="rounded-ds border border-warning/40 bg-warning/5 px-3 py-2 text-xs text-warning" data-testid="promotion-authoring-blockers">
          {previewOperationalIssueText(locale, activeBlockers.map(blocker => blocker.code))}
        </p>
      ) : null}

      <MessageBox tone={modal?.tone ?? "danger"} open={Boolean(modal)} title={modal?.title ?? ""} text={modal?.text ?? ""} closeLabel={promotionPreviewOwnerText(locale, "operationClose")} onClose={() => setModal(null)} testId="promotion-operation-message">
        {modal?.details?.length ? <ul className="list-disc space-y-1 ps-5">{modal.details.map(detail => <li key={detail}>{detail}</li>)}</ul> : null}
      </MessageBox>
      <MessageBox tone="info" open={ownerChoiceOpen} title={promotionPreviewOwnerText(locale, "operationalNewCampaignName")} text={promotionPreviewOwnerText(locale, "chooseOwnerBeforeCreate")} onClose={() => setOwnerChoiceOpen(false)} actions={<><Button tone="secondary" onClick={() => setOwnerChoiceOpen(false)}>{promotionPreviewOwnerText(locale, "cancel")}</Button><Button onClick={() => { setOwnerChoiceOpen(false); createNew(newOwnerId); }}>{promotionPreviewOwnerText(locale, "createAction")}</Button></>}>
        <CampaignOwnerScopeField ownerId={newOwnerId} locale={locale} messages={m} previewMessages={pm} onOwnerChange={setNewOwnerId} />
      </MessageBox>
      <MessageBox tone="warning" open={discardOpen} title={promotionPreviewOwnerText(locale, "discardTitle")} text={operational ? promotionPreviewOwnerText(locale, "operationalDiscardConfirm") : m.discardConfirm} onClose={() => setDiscardOpen(false)} actions={<><Button tone="secondary" onClick={() => setDiscardOpen(false)}>{promotionPreviewOwnerText(locale, "cancel")}</Button><Button onClick={leave}>{promotionPreviewOwnerText(locale, "discardAction")}</Button></>} />
      {!workspace && screen === "campaigns" ? (
        <><fieldset disabled={busy} className="min-w-0">{ownerScopeControl}</fieldset>
              <PreviewCampaignList
                campaigns={listCampaigns}
                locale={locale}
                messages={m}
                onView={view}
                onEdit={edit}
                onDuplicate={duplicate}
                onNew={makeNew}
                onTemplates={() => setScreen("templates")}
                onLifecycle={lifecycle}
                onDelete={removeCampaign}
                operational={operational}
                readListPage={controller?.readListPage} readListQuery={controller?.readListQuery}
                listVersion={controller?.listVersion} canCreate={controller?.canCreate} scopeKey={listScopeKey} busy={busy} savedViewStore={savedViewStore}
              />
          {!controller?.readListQuery && controller?.listStatus === "error" ? <div role="alert" className="flex items-center gap-2 text-sm" data-testid="promotion-operational-list-error"><span>{promotionPreviewOwnerText(locale, "operationalListError")}</span><Button type="button" tone="secondary" onClick={() => controller.reloadList()}>{promotionPreviewOwnerText(locale, "operationalRetry")}</Button></div> : null}
          {!operational ? (
            <div className="flex flex-wrap gap-2">
              <Button type="button" tone="ghost" onClick={() => setScreen("offer-discounts")}>{m.navOfferDiscounts}</Button>
              <Button type="button" tone="ghost" onClick={() => { setCampaigns(PREVIEW_CAMPAIGNS.map(previewCloneCampaign)); setNotice(m.resetDone); }}>{m.resetPreview}</Button>
            </div>
          ) : null}
        </>
      ) : null}

      {!operational && !workspace && screen === "templates" ? (
        <>
          <Button type="button" tone="ghost" onClick={back}>{promotionPreviewOwnerText(locale, "back")}</Button>
          <PreviewTemplates patterns={PREVIEW_PATTERNS} locale={locale} messages={m} onApply={template} />
        </>
      ) : null}

      {!operational && !workspace && screen === "offer-discounts" ? (
        <>
          <Button type="button" tone="ghost" onClick={back}>{promotionPreviewOwnerText(locale, "back")}</Button>
          <PreviewOfferDiscountsTab campaigns={campaigns} locale={locale} messages={m} offerId="offer-1" onNewDiscount={newOffer} onView={view} />
        </>
      ) : null}

      {draft ? (
        <section className="min-w-0 space-y-3" data-testid="promotion-preview-workspace">
          <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border pb-2">
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-base font-semibold">{previewRegistryCampaignName(draft.names, registry.locale, registry.languages) || draft.contractName || (promotionPreviewOwnerText(locale, "newCampaign2"))}</h2>
              <Badge tone={previewStatusTone(draft.status)}>{previewStatusLabel(draft.status, locale)}</Badge>
              {mode === "view" ? <Badge tone="neutral">{m.readOnlyBadge}</Badge> : null}
            </div>
            <div className="flex flex-wrap gap-2">
              <Button type="button" tone="secondary" onClick={back} disabled={busy || Boolean(controller?.saving || controller?.confirming)}>{promotionPreviewOwnerText(locale, "back")}</Button>
              {mode === "edit" ? (
                <>
                  <Button type="button" onClick={save} disabled={!catalogReady || busy || (controller?.saving ?? false) || (controller?.confirming ?? false)} data-testid="promotion-preview-save-draft">
                    {promotionPreviewOwnerText(locale, operational ? (busy || controller?.saving ? "operationalSaving" : "operationalSaveButton") : "savePreviewDraft")}
                  </Button>
                  {operational
                    ? <Button type="button" tone="secondary" onClick={confirm} disabled={!catalogReady || busy || (controller?.confirming ?? false) || (controller?.saving ?? false)} data-testid="promotion-preview-confirm">
                        {promotionPreviewOwnerText(locale, (controller?.confirming ?? false) ? "operationalConfirming" : "operationalConfirmButton")}
                      </Button>
                    : <Button type="button" tone="secondary" onClick={review} data-testid="promotion-preview-review">{m.reviewPublish}</Button>}
                </>
              ) : null}
            </div>
          </div>

          {mode === "view" ? <>
            {operational && controller?.simulateCampaign && openedEditToken.current ? <Button type="button" tone="secondary" onClick={() => setScreen(screen === "simulator" ? "basic" : "simulator")}>{screen === "simulator" ? promotionPreviewOwnerText(locale, "back") : pm[PROMOTION_PREVIEW_TAB_KEYS.simulator]}</Button> : null}
            {screen === "simulator" && operational && controller
              ? <OperationalCampaignSimulator key={draft.id + ":" + openedEditToken.current} campaignId={draft.id} editToken={openedEditToken.current} controller={controller} currency={draft.currencyCode} disabled={false} />
              : <PreviewReadOnly campaign={draft} locale={locale} messages={m} />}
          </> : null}

          {mode === "edit" ? (
            <>
            {catalogFailed && onRetryCatalog ? <Button type="button" tone="secondary" onClick={onRetryCatalog}>{promotionPreviewOwnerText(locale, "operationalRetry")}</Button> : null}
            <fieldset disabled={busy || Boolean(controller?.saving || controller?.confirming) || !catalogReady} className="min-w-0 space-y-3">
              <div role="tablist" className="flex max-w-full flex-wrap gap-1" aria-label={m.screenNavLabel}>
                {PROMOTION_PREVIEW_TABS.map((id) => (
                  <Button key={id} type="button" role="tab" aria-selected={screen === id} tone={screen === id ? "primary" : "ghost"} className="px-2 text-xs" onClick={() => setScreen(id)} data-testid={"promotion-preview-nav-" + id}>
                    {pm[PROMOTION_PREVIEW_TAB_KEYS[id]]}
                  </Button>
                ))}
              </div>

              {!catalogReady ? <p role="status" className="text-sm text-muted">{promotionPreviewOwnerText(locale, catalogFailed ? "operationalOpenError" : "operationalOpenLoading")}</p> : !currencyReady && screen !== "basic" && screen !== "customers" ? (
                <p role="status" className="rounded-ds border border-dashed border-border px-3 py-3 text-sm text-muted" data-testid="promotion-currency-gate">
                  {currencyGateText}
                </p>
              ) : (<>
              {screen === "basic" ? (
                <PreviewBasic campaign={draft} description={description} locale={locale} messages={m} onPatch={patch} onDescriptionChange={setDescription}
                  ownerContext={ownerContext} ownerLocked={operational} currencies={currencies} currencyStatus={currencyStatus} onRetryCurrencies={()=>setCurrencyAttempt(value=>value+1)} />
              ) : null}

              {screen === "items" ? (
                <PreviewItemsTab
                  campaign={draft}
                  currency={scopeCurrency}
                  currencyReady={currencyReady}
                  sellerPreviewId={sellerPreviewId}
                  locale={locale}
                  scopeState={activeRuleScopeState}
                  onChangeScope={setItemScope}
                />
              ) : null}

              {screen === "conditions" ? (
                <>
                  {draft.claimPolicy==="code"?<Card className="!p-3"><Field id="preview-coupon" label={m.couponBinding} hint={m.couponNormalized}><Input value={draft.couponCode??""} dir="ltr" placeholder={m.couponBindingPlaceholder} onChange={event=>patch({couponCode:event.target.value.trim().toUpperCase()||null})}/></Field></Card>:null}
                  <PreviewConditionBuilder campaign={draft} locale={locale} messages={m} ownerContext={ownerContext} onChange={setCondition}
                    quantityState={activeRuleScopeState} onRepairQuantity={repairQuantityCondition} />
                </>
              ) : null}

              {screen === "customers" ? (
                <PreviewTargetCustomers
                  campaign={draft}
                  locale={locale}
                  messages={m}
                  onChange={(targetCustomers) => patch({ targetCustomers })}
                />
              ) : null}

              {screen === "rewards" ? (
                <PreviewBenefitsWorkspace
                  rewards={draft.rewards} fundingCampaign={draft}
                  condition={draft.condition}
                  currency={scopeCurrency}
                  currencyLabel={currencyLabel}
                  currencyDecimals={currencyDecimals} currencyScaleReady={currencyReady}
                  sellerId={ownerContext.kind === "marketplace-seller" ? ownerContext.sellerId : draft.ownerSellerId ?? undefined}
                  edition={edition}
                  locale={locale}
                  messages={m}
                  onChange={setRewards}
                  onDelete={(rewardId) => mutate((current) => {
                    const prune = (campaign: PreviewCampaign) => {
                      const remaining = previewRuleList(campaign).flatMap((rule) => rule.rewards);
                      return {
                        benefitFundingV2: previewPruneFundingV2(campaign.benefitFundingV2, remaining.map((reward) => reward.id)),
                        // A deleted benefit's caps/tier caps are removed, never inherited by another benefit.
                        limitsV2: previewPruneLimitsV2(campaign.limitsV2, remaining),
                      };
                    };
                    if (Array.isArray(current.rules)) {
                      const rule = previewActiveRule(current);
                      if (!rule) return current;
                      const { rewards, benefitFunding } = previewRemoveBenefit(rule.rewards, current.benefitFunding, rewardId);
                      const next = previewUpdateActiveRule({ ...current, benefitFunding }, { rewards });
                      return { ...next, ...prune(next) };
                    }
                    const { rewards, benefitFunding } = previewRemoveBenefit(current.rewards, current.benefitFunding, rewardId);
                    return { ...current, rewards, benefitFunding, ...prune({ ...current, rewards }) };
                  })}
                  itemScope={Array.isArray(draft.rules) ? previewActiveRule(draft)?.itemScope ?? previewEmptyItemScope() : undefined}
                  onItemScopeChange={Array.isArray(draft.rules) ? setItemScope : undefined}
                  scopeState={activeRuleScopeState}
                  onEditorInvalidChange={setCreditEditorInvalid}
                />
              ) : null}

              {screen === "funding" ? (
                <PreviewFunding campaign={draft} edition={edition} currency={scopeCurrency} onPatch={patch} onRewardChange={patchReward}
                  currencyLabel={currencyLabel} currencyDecimals={currencyDecimals}
                  participation={resolvedParticipation?.consequence} materialFingerprint={resolvedParticipation?.fingerprint}
                  rosterQuery={participationRosterQuery}
                  onRetryScope={() => setScopeRetryToken((token) => token + 1)}
                  onNavigateItems={() => setScreen("items")} />
              ) : null}

              {screen === "limits" ? (
                <PreviewLimits campaign={draft} edition={edition} currencyLabel={currencyLabel} currencyDecimals={currencyDecimals} scopeState={activeRuleScopeState}
                  eligibleCount={resolvedParticipation?.consequence.candidateTotal ?? resolvedParticipation?.consequence.candidates.length ?? 0}
                  rosterQuery={participationRosterQuery}
                  invalidCaps={limitsInvalid} onInvalidCapChange={(key, text) => setLimitsInvalid((previous) => { const next = { ...previous }; if (text === null) delete next[key]; else next[key] = text; return next; })}
                  onLimits={(limitsV2) => patch({ limitsV2 })}
                  onPatchReward={patchReward}
                  onClaim={(claimPolicy) => patch({ claimPolicy })}
                  onCoupon={(couponCode) => patch({ couponCode: couponCode || null })}
                  onConvertLegacy={(limitsV2) => { patch({ limitsV2 }); setLimitsInvalid({}); }} />
              ) : null}

              {screen === "simulator" ? (
                operational && controller ? (
                  <OperationalCampaignSimulator key={draft.id + ":" + openedEditToken.current} campaignId={draft.id}
                    editToken={openedEditToken.current} controller={controller} currency={draft.currencyCode}
                    disabled={draft.status === "draft" || JSON.stringify(draft) !== initial.current || description !== (draft.description ?? "")} />
                ) : (
                  <PreviewSimulator
                    currency={scopeCurrency}
                    edition={edition}
                    limitsInvalid={Object.keys(limitsInvalid).length > 0 || previewResolvedLimitIssues(draft).length > 0}
                    campaign={draft}
                    participation={simulatorParticipation?.consequence}
                    onNavigateLimits={() => setScreen("limits")}
                    materialFingerprint={simulatorParticipation?.fingerprint}
                    onSimulateResponse={(sellerId, state) => patch({ participation: { ...(draft.participation ?? {}), responses: { ...(draft.participation?.responses ?? {}), [sellerId]: state } } })}
                  />
                )
              ) : null}
              </>)}
            </fieldset>
            </>
          ) : null}
        </section>
      ) : null}
    </div>
  );
}


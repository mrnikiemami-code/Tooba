"use client";

/**
 * S11-A ITEM-SCOPE-REFACTOR — Items tab: the single source of truth for eligible purchased and discounted goods.
 * One explicit scope per stable RuleId (all / direct / dynamic); legacy campaigns stay read-only pending.
 * SetPrice unit candidate Offers are selected here through the existing server-owned bounded selection grid.
 */
import { useEffect, useMemo, useState } from "react";
import { Badge, Button, Input, type AppGridServerSelectionCommit, type AppGridServerSelectionLabels } from "../../../../design-system";
import type { GridColumnDef } from "../../../../design-system/data-grid/types";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { promotionReferenceMessagesFor } from "../../../../lib/i18n/messages.ts";
import type { PreviewCampaign, PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";
import {
  previewActiveRule, previewIsLegacyRuleModel, previewLegacyItemPredicates, previewRuleDisplayName, previewUnitSetPrice,
} from "./preview-model-rules.ts";
import {
  previewEmptyItemScope, previewItemScopeIssues, previewResolveItemScope,
  type PreviewItemScope, type PreviewItemScopeIssueCode, type PreviewItemScopeMode, type PreviewServerSelectionRef,
} from "./preview-model-item-scope.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import { OwnerDynamicSelector } from "./preview-owner-dynamic-selector.tsx";
import { PreviewCampaignCurrencyContext } from "./preview-currency-context.tsx";
import { ownerConditionLabel } from "./preview-owner-conditions.ts";
import { previewFactLabel, previewRewardKindLabel } from "./preview-i18n.ts";
import type { OwnerRef } from "./preview-owner-conditions.ts";
import { loadPromotionReferencePage } from "../../../../features/admin-promotions/index.ts";
import {
  BenefitOfferSelectionApiError, createBenefitOfferSelectionApi, type BenefitOfferSelectionScope,
} from "../../../../features/admin-promotions/api/benefit-offer-selection-api.ts";
import { createBenefitOfferSelectionAdapter, type BenefitOfferSelectionCommit } from "../../../../features/admin-promotions/api/benefit-offer-selection-adapter.ts";
import { resolvePreviewSelectionScope } from "../../../../features/admin-promotions/api/benefit-offer-selection-scope.ts";

const ISSUE_KEYS = {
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
} as const satisfies Record<PreviewItemScopeIssueCode, string>;

type Central = ReturnType<typeof promotionPreviewMessagesFor>;

type ScopeState = { status: "ready"; scope: BenefitOfferSelectionScope } | { status: "loading" } | { status: "unavailable" };

function useSelectionScope(sellerId?: string): ScopeState {
  const [state, setState] = useState<ScopeState>(() => !sellerId
    ? { status: "ready", scope: { kind: "platform" } }
    : { status: "loading" });
  useEffect(() => {
    let alive = true;
    if (!sellerId) { setState({ status: "ready", scope: { kind: "platform" } }); return () => { alive = false; }; }
    setState({ status: "loading" });
    void resolvePreviewSelectionScope(sellerId).then((scope) => {
      if (alive) setState(scope ? { status: "ready", scope } : { status: "unavailable" });
    });
    return () => { alive = false; };
  }, [sellerId]);
  return state;
}

function ItemsSetPriceSelection({
  reward, scope, currency, currencyLabel, sellerId, locale, pm, onChangeScope,
}: {
  reward: Extract<PreviewReward, { kind: "line-target-price" }>;
  scope: PreviewItemScope;
  currency: string;
  currencyLabel: string;
  sellerId?: string;
  locale: PreviewLocale;
  pm: Central;
  onChangeScope: (scope: PreviewItemScope) => void;
}) {
  const registry = useRegistryLocale();
  const active = registry.locale;
  const refM = promotionReferenceMessagesFor(active.culture);
  const fmt = useMemo(() => new Intl.NumberFormat(active.culture), [active.culture]);
  const price = reward.priceMinor;
  const selection = scope.direct.serverSelection ?? null;
  const scopeState = useSelectionScope(sellerId);
  const scopeKey = scopeState.status === "ready" ? (scopeState.scope.kind === "platform" ? "platform" : scopeState.scope.sellerPartyId) : "";

  useEffect(() => {
    if (!selection || scopeState.status !== "ready") return;
    let alive = true;
    const api = createBenefitOfferSelectionApi(scopeState.scope);
    void api.getSet(selection.selectionSetId).then((set) => {
      if (!alive) return;
      if (set.revision !== selection.setRevision || set.memberCount !== selection.memberCount || set.currency !== selection.currency) {
        onChangeScope({ ...scope, direct: { ...scope.direct, serverSelection: {
          ...selection, setRevision: set.revision, memberCount: set.memberCount, currency: set.currency,
        } } });
      }
    }).catch(() => undefined);
    return () => { alive = false; };
    // Only the server identity drives the metadata refresh; scope is read at effect time.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [selection?.selectionSetId, selection?.setRevision, scopeKey]);

  const canSelect = price > 0 && currency.length === 3 && scopeState.status === "ready";

  const buildBinding = () => {
    if (!canSelect || scopeState.status !== "ready") return null;
    const api = createBenefitOfferSelectionApi(scopeState.scope);
    const resolveRows = async (ids: readonly string[]): Promise<OwnerRef[]> => {
      if (ids.length === 0) return [];
      try {
        const page = await loadPromotionReferencePage("offer", "", 1, [...ids]);
        const byId = new Map(page.rows.map((row) => [row.id, row]));
        return ids.map((id): OwnerRef => {
          const row = byId.get(id);
          if (!row) return { id, label: refM.refUnavailablePrefix + id, source: "unavailable" };
          return { id, label: row.label || refM.refUnavailablePrefix + id, source: row.source, price: row.price, offer: row.offer };
        });
      } catch {
        return ids.map((id): OwnerRef => ({ id, label: refM.refUnavailablePrefix + id, source: "unavailable" }));
      }
    };
    const created = createBenefitOfferSelectionAdapter(api, {
      selectionSetId: selection?.selectionSetId ?? null,
      expectedSetRevision: selection?.setRevision ?? null,
      currency, specialPriceMinor: price,
    }, resolveRows);
    const columns: GridColumnDef<OwnerRef>[] = [
      { id: "label", header: refM.refColumn, accessor: (row) => row.label, width: 420, minWidth: 160,
        sortable: false, filterable: true, filterKind: "text", hideable: false, resizable: false, reorderable: false },
      { id: "price", header: pm.spCurrent, width: 160, minWidth: 120, sortable: false, filterable: false, hideable: false,
        resizable: false, reorderable: false,
        accessor: (row) => row.price && row.price.amount !== null ? `${fmt.format(row.price.amount)}${currencyLabel ? " " + currencyLabel : ""}` : pm.dash },
    ];
    const resolveError = (error: unknown): string => {
      const code = error instanceof BenefitOfferSelectionApiError ? error.code : "";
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
    };
    const labels: AppGridServerSelectionLabels = {
      selectAllMatchingLabel: pm.targetSelectAll,
      resultCountLabel: (n) => `${fmt.format(n)} ${pm.spRowNoun}`,
      description: () => pm.spSelectAllDescription,
      confirmationTitle: pm.spSelectAllConfirmTitle,
      confirmationDescription: (n) => promotionPreviewText(pm.spSelectAllConfirmDesc, { count: fmt.format(n) }),
      confirmLabel: refM.refConfirm, cancelLabel: refM.refCancel, processingLabel: pm.targetSelectAll,
      completedLabel: (n) => promotionPreviewText(pm.spSelectAllCompleted, { count: fmt.format(n) }),
      clearLabel: refM.refClear, errorLabel: pm.spSelectionError, sessionErrorLabel: pm.spSessionError,
      resolveError, retryLabel: pm.spRetry,
    };
    const onCommitted = (commit: AppGridServerSelectionCommit) => {
      const setRevision = (commit as BenefitOfferSelectionCommit).setRevision;
      const nextSelection: PreviewServerSelectionRef = {
        selectionSetId: commit.selectionId, setRevision, memberCount: commit.selectedCount, currency, specialPriceMinor: price,
      };
      onChangeScope({ ...scope, mode: "direct", direct: { ...scope.direct, serverSelection: nextSelection } });
    };
    return { adapter: created.adapter, queryAdapter: created.queryAdapter, columns, labels, onCommitted };
  };

  const priceField = (
    <div className="max-w-xs">
      <label className="block text-[11px] font-bold text-muted" htmlFor={`${reward.id}-items-price`}>{pm.spCommonPrice}</label>
      <div className="relative mt-1 min-w-0">
        <Input id={`${reward.id}-items-price`} type="text" dir={active.direction} className="!text-start pe-20" data-testid="items-sp-price-input" value={price === 0 ? "" : String(price)} readOnly />
        {currencyLabel ? <span aria-hidden className="pointer-events-none absolute inset-y-0 end-3 flex items-center text-[11px] text-muted">{currencyLabel}</span> : null}
      </div>
    </div>
  );

  return (
    <div className="space-y-2 rounded-lg border border-border p-2 text-start" data-testid="items-setprice-selection">
      <p className="text-xs font-bold text-foreground">{pm.itemsSetPriceTitle}</p>
      <p className="text-[11px] text-muted">{pm.itemsSetPriceHint}</p>
      {priceField}
      {price <= 0 ? <p className="text-[11px] text-warning" data-testid="items-sp-need-price">{pm.itemsSetPriceNeedPrice}</p> : null}
      <div className="flex flex-wrap items-center gap-2">
        <span className="text-xs font-bold" data-testid="items-sp-selected-count">{pm.spSelectedOffers}: {fmt.format(selection?.memberCount ?? 0)}</span>
        {canSelect && scopeState.status === "ready" ? (
          <OwnerReferencePicker kind="offer" label={pm.spEligibleTab} value={[]} locale={locale}
            triggerLabel={pm.targetManage} triggerTone="primary" triggerTestId="items-sp-manage-offers"
            onChange={() => undefined}
            createServer={() => buildBinding()!} />
        ) : null}
        {selection && selection.memberCount > 0 ? (
          <Button type="button" tone="ghost" className="px-2 text-xs text-danger" data-testid="items-sp-clear-offers"
            onClick={() => onChangeScope({ ...scope, direct: { ...scope.direct, serverSelection: null } })}>{pm.targetClear}</Button>
        ) : null}
      </div>
    </div>
  );
}

export function PreviewItemsTab({
  campaign, currency, currencyLabel, sellerId, locale, messages, onChangeScope,
}: {
  campaign: PreviewCampaign;
  currency: string;
  currencyLabel: string;
  sellerId?: string;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChangeScope: (scope: PreviewItemScope) => void;
}) {
  const registry = useRegistryLocale();
  const pm = promotionPreviewMessagesFor(registry.locale.culture);
  const fmt = useMemo(() => new Intl.NumberFormat(registry.locale.culture), [registry.locale.culture]);
  const legacy = previewIsLegacyRuleModel(campaign);

  if (legacy) {
    const predicates = previewLegacyItemPredicates(campaign.condition);
    const targetRewards = campaign.rewards.filter((reward) => "target" in reward && (reward.target.kind !== "all" || reward.kind === "line-target-price"));
    return (
      <section className="min-w-0 space-y-2 text-start" data-testid="promotion-items-tab" data-legacy="true">
        <h2 className="text-lg font-bold text-foreground">{pm.itemsTitle}</h2>
        <div className="rounded-lg border border-warning/40 bg-warning/5 p-3">
          <p className="text-sm font-bold text-foreground">{pm.itemsLegacyTitle}</p>
          <p className="mt-1 text-xs text-warning">{pm.itemsLegacyNote}</p>
        </div>
        <div className="rounded-lg border border-border p-2" data-testid="items-legacy-predicates">
          <p className="text-[11px] font-bold text-foreground">{pm.navConditions}</p>
          {predicates.length === 0 ? <p className="text-xs text-muted">{pm.dash}</p> : (
            <ul className="mt-1 space-y-0.5 text-xs text-muted">
              {predicates.map((predicate) => (
                <li key={predicate.id}>
                  {predicate.ownerCondition
                    ? ownerConditionLabel(predicate.ownerCondition.type, locale)
                    : previewFactLabel(predicate.field, locale)}
                </li>
              ))}
            </ul>
          )}
        </div>
        <div className="rounded-lg border border-border p-2" data-testid="items-legacy-targets">
          <p className="text-[11px] font-bold text-foreground">{pm.navBenefits}</p>
          {targetRewards.length === 0 ? <p className="text-xs text-muted">{pm.dash}</p> : (
            <ul className="mt-1 space-y-0.5 text-xs text-muted">
              {targetRewards.map((reward) => (
                <li key={reward.id}>{reward.id} · {previewRewardKindLabel(reward.kind, locale)}</li>
              ))}
            </ul>
          )}
        </div>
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
  const unitSetPrice = previewUnitSetPrice(rule);
  const ctx = { market: "IR", currency, authorizedSellerId: sellerId ?? campaign.ownerSellerId ?? null };
  const issues = previewItemScopeIssues(scope, { rewards: rule.rewards }, { currency, ownerSellerId: sellerId ?? campaign.ownerSellerId ?? null });
  const resolution = previewResolveItemScope(scope, { ctx, rule: { rewards: rule.rewards }, ownerSellerId: sellerId ?? campaign.ownerSellerId ?? null });
  const patch = (next: Partial<PreviewItemScope>) => onChangeScope({ ...scope, ...next });
  const setMode = (mode: PreviewItemScopeMode) => patch({ mode });
  const modeButton = (mode: PreviewItemScopeMode, label: string) => (
    <Button key={mode} type="button" tone={scope.mode === mode ? "primary" : "secondary"} aria-pressed={scope.mode === mode}
      className="px-2 text-xs" data-testid={`items-mode-${mode}`} onClick={() => setMode(mode)}>{label}</Button>
  );
  const count = (value: number | null) => value === null ? pm.dash : fmt.format(value);
  const statusLabel = resolution.serverOwned ? pm.itemsStatusServerOwned : resolution.status === "valid" ? pm.itemsStatusValid : pm.itemsStatusInvalid;
  const statusTone = resolution.serverOwned ? "info" : resolution.status === "valid" ? "success" : "danger";

  return (
    <section className="min-w-0 space-y-3 text-start" dir={registry.locale.direction} lang={registry.locale.culture} data-testid="promotion-items-tab">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="min-w-0">
          <h2 className="text-lg font-black text-foreground">{pm.itemsTitle}</h2>
          <p className="mt-1 max-w-3xl text-xs text-muted">{pm.itemsIntro}</p>
        </div>
        <div className="flex flex-wrap items-center gap-1.5">
          <span data-testid="items-active-rule"><Badge tone="neutral">{pm.itemsRuleLabel}: {previewRuleDisplayName(rule)}</Badge></span>
          <span className="text-[11px] text-muted" data-testid="items-active-rule-id">{rule.id}</span>
        </div>
      </div>

      <fieldset className="min-w-0 space-y-1.5 rounded-lg border border-border p-2">
        <legend className="px-1 text-[11px] font-bold text-muted">{pm.itemsModeLabel}</legend>
        <div className="flex flex-wrap gap-1" role="group" aria-label={pm.itemsModeLabel}>
          {modeButton("none", pm.itemsModeNone)}
          {modeButton("all", pm.itemsModeAll)}
          {modeButton("direct", pm.itemsModeDirect)}
          {modeButton("dynamic", pm.itemsModeDynamic)}
        </div>
        {scope.mode === "all" ? (
          <p className="text-[11px] text-muted" data-testid="items-all-note">{pm.itemsModeAll} · {pm.itemsSampleSource}</p>
        ) : null}
      </fieldset>

      {scope.mode === "direct" ? (
        unitSetPrice ? (
          <ItemsSetPriceSelection reward={unitSetPrice} scope={scope} currency={currency} currencyLabel={currencyLabel}
            sellerId={sellerId} locale={locale} pm={pm} onChangeScope={onChangeScope} />
        ) : (
          <div className="grid min-w-0 gap-2 lg:grid-cols-3" data-testid="items-direct">
            <div className="min-w-0 rounded-lg border border-border p-2">
              <OwnerReferencePicker kind="offer" label={pm.itemsDirectOffers} locale={locale} value={scope.direct.offers}
                onChange={(offers) => patch({ direct: { ...scope.direct, offers } })} triggerTestId="items-direct-offers" />
            </div>
            <div className="min-w-0 rounded-lg border border-border p-2">
              <OwnerReferencePicker kind="product" label={pm.itemsDirectProducts} locale={locale} value={scope.direct.products}
                onChange={(products) => patch({ direct: { ...scope.direct, products } })} triggerTestId="items-direct-products" />
            </div>
            <div className="min-w-0 rounded-lg border border-border p-2">
              <OwnerReferencePicker kind="variant" label={pm.itemsDirectVariants} locale={locale} value={scope.direct.variants}
                onChange={(variants) => patch({ direct: { ...scope.direct, variants } })} triggerTestId="items-direct-variants" />
            </div>
          </div>
        )
      ) : null}

      {scope.mode === "dynamic" ? (
        <div className="min-w-0 space-y-2 rounded-lg border border-border p-2" data-testid="items-dynamic">
          <p className="text-xs font-bold text-foreground">{pm.itemsDynamicTitle}</p>
          <PreviewCampaignCurrencyContext.Provider value={currency}>
            <OwnerDynamicSelector value={scope.dynamic} type="offer" locale={locale} maxDepth={4} remaining={40} sampleOnly
              onChange={(dynamic) => patch({ dynamic })} />
          </PreviewCampaignCurrencyContext.Provider>
        </div>
      ) : null}

      <div className="space-y-2 rounded-lg border border-border p-2" data-testid="items-resolution">
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-xs font-bold text-foreground">{pm.itemsStatusLabel}:</span>
          <span data-testid="items-status"><Badge tone={statusTone}>{statusLabel}</Badge></span>
          <span data-testid="items-source"><Badge tone="neutral">{resolution.serverOwned ? pm.itemsStatusServerOwned : pm.itemsSampleSource}</Badge></span>
        </div>
        {issues.length > 0 ? (
          <ul className="space-y-0.5 rounded-lg border border-danger/40 bg-danger/5 p-2" data-testid="items-issues">
            {issues.map((code) => <li key={code} className="text-xs text-danger">{pm[ISSUE_KEYS[code] as keyof Central]}</li>)}
          </ul>
        ) : null}
        <div className="grid gap-1.5 sm:grid-cols-3" data-testid="items-distinct">
          <div className="rounded-lg bg-secondary/30 p-2 text-xs">
            <span className="text-muted">{pm.itemsDistinctProducts}: </span>
            <span className="font-bold tabular-nums" data-testid="items-count-products">{count(resolution.distinct.products)}</span>
          </div>
          <div className="rounded-lg bg-secondary/30 p-2 text-xs">
            <span className="text-muted">{pm.itemsDistinctOffers}: </span>
            <span className="font-bold tabular-nums" data-testid="items-count-offers">{count(resolution.distinct.offers)}</span>
          </div>
          <div className="rounded-lg bg-secondary/30 p-2 text-xs">
            <span className="text-muted">{pm.itemsDistinctSellers}: </span>
            <span className="font-bold tabular-nums" data-testid="items-count-sellers">{count(resolution.distinct.sellers)}</span>
          </div>
        </div>
        {resolution.serverOwned ? <p className="text-[11px] text-warning" data-testid="items-server-owned">{pm.itemsServerOwned}</p> : null}
        {resolution.matchedOffers.length > 0 ? (
          <div data-testid="items-resolved">
            <p className="text-[11px] font-bold text-muted">{pm.itemsResolvedList}</p>
            <ul className="mt-1 space-y-0.5 text-[11px] text-muted">
              {resolution.matchedOffers.slice(0, 8).map((offer) => (
                <li key={offer.offerId} className="break-words">
                  {offer.offerId} · {offer.productId} · {offer.sellerLabel ?? offer.sellerPartyId} · {fmt.format(offer.unitPriceMinor)} {currencyLabel || currency}
                </li>
              ))}
            </ul>
            {resolution.matchedOffers.length > 8 ? <p className="text-[10px] text-muted">+{fmt.format(resolution.matchedOffers.length - 8)}</p> : null}
          </div>
        ) : null}
        {scope.mode === "none" ? <p className="text-[11px] text-muted">{pm.scopeMissing}</p> : null}
        <p className="text-[10px] text-muted">{pm.itemsSummary}</p>
      </div>
    </section>
  );
}

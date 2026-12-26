"use client";

/**
 * S11-A: SetPrice authoring on the canonical common-price model.
 * Unit mode: one special price + server-owned eligible-offer selection set (never embedded IDs).
 * Bundle mode: one catalog-owned bundle via the central grid with read-only structure.
 */
import { useApprovedCatalog } from "./catalog-context.tsx";
import { useEffect, useMemo, useState } from "react";
import {
  Button, Field, Input, type AppGridServerSelectionCommit, type AppGridServerSelectionLabels,
} from "../../../design-system";
import type { GridColumnDef } from "../../../design-system/data-grid/types";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import type { OwnerRef } from "./preview-owner-conditions.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewLocale } from "./preview-model.ts";
import { loadPromotionReferencePage } from "../index.ts";
import {
  BenefitOfferSelectionApiError, createBenefitOfferSelectionApi, type BenefitOfferSelectionScope,
} from "../index.ts";
import { createBenefitOfferSelectionAdapter, type BenefitOfferSelectionCommit } from "../index.ts";
import { resolvePreviewSelectionScope } from "../index.ts";
import type { PromotionReferenceRequest } from "../api/condition-reference-api.ts";
import { loadSellerReferencePage } from "../api/seller-promotion-reference-api.ts";
import { useSetPriceEligibility, type ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import { operationalLane, usePromotionPartnerRuntime, type PromotionPartnerLane } from "./partner-runtime-context.tsx";
import { PreviewScopedPriceEditor } from "./preview-scoped-price-editor.tsx";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import {
  PREVIEW_SET_PRICE_BUNDLES, previewBundleApplicableNormal, previewBundleChoiceRange, previewBundleDefinition,
  previewBundleFixedTotal, previewBundleSupported, type PreviewBundleDefinition,
} from "./preview-model-set-price.ts";

function PriceRadio<T extends string>({ name, label, value, options, onChange }: { name:string;label:string;value:T;options:readonly {value:T;label:string;disabled?:boolean}[];onChange:(value:T)=>void }) {
  return <fieldset className="min-w-0"><legend className="mb-1 text-[11px] font-bold text-muted">{label}</legend>
    <div className="grid gap-1.5 sm:grid-cols-2">{options.map(option=><label key={option.value} className={`flex min-h-10 min-w-0 cursor-pointer items-center gap-2 rounded-lg border p-2 text-xs ${value===option.value?"border-primary bg-primary/5 font-bold":"border-border bg-surface"}`}>
      <input type="radio" name={name} value={option.value} checked={value===option.value} disabled={option.disabled} onChange={()=>onChange(option.value)}/><span>{option.label}</span>
    </label>)}</div>
  </fieldset>;
}

function integer(raw:string):number|undefined {
  const normalized=raw.replace(/[۰-۹]/g,d=>String("۰۱۲۳۴۵۶۷۸۹".indexOf(d))).replace(/[٠-٩]/g,d=>String("٠١٢٣٤٥٦٧٨٩".indexOf(d)));
  if (!/^\d*$/.test(normalized)) return undefined;
  const n=Number(normalized);return Number.isSafeInteger(n)?n:undefined;
}

type ScopeState = { status: "ready"; scope: BenefitOfferSelectionScope } | { status: "loading" } | { status: "unavailable" };

function useSelectionScope(sellerId?: string, request?: PromotionReferenceRequest | null, lane: PromotionPartnerLane = "admin", enabled = true): ScopeState {
  const key = JSON.stringify([sellerId ?? null, lane, enabled]);
  const [snapshot, setSnapshot] = useState<{ key: string; request: typeof request; state: ScopeState } | null>(null);
  useEffect(() => {
    let alive = true;
    const setState = (state: ScopeState) => setSnapshot({ key, request, state });
    if (!enabled) { setState({ status: "loading" }); return () => { alive = false; }; }
    if (request === null) { setState({ status: "unavailable" }); return; }
    if (!sellerId && lane !== "seller") { setState({ status: "ready", scope: { kind: "platform" } }); return () => { alive = false; }; }
    setState({ status: "loading" });
    void resolvePreviewSelectionScope(sellerId ?? null, lane).then((scope) => {
      if (alive) setState(scope ? { status: "ready", scope } : { status: "unavailable" });
    });
    return () => { alive = false; };
  }, [sellerId, lane, request, enabled]);
  return useMemo<ScopeState>(() => !enabled ? { status: "loading" } : request === null ? { status: "unavailable" } : snapshot?.key === key && snapshot.request === request ? snapshot.state : { status: "loading" }, [snapshot, key, request, enabled]);
}

function UnitCommonPrice({ reward, currency, currencyLabel, sellerId, locale, currencyScaleReady, onChange, m, refM, fmt, money, registry }:
  { reward: PreviewReward; currency: string; currencyLabel: string; sellerId?: string; locale: PreviewLocale; currencyScaleReady: boolean;
    onChange: (reward: PreviewReward) => void; m: ReturnType<typeof promotionPreviewMessagesFor>;
    refM: ReturnType<typeof promotionReferenceMessagesFor>;
    fmt: Intl.NumberFormat; money: (n: number) => string; registry: ReturnType<typeof useRegistryLocale> }) {
  const runtime = usePromotionPartnerRuntime();
  const lane = operationalLane(runtime);
  const catalog = useApprovedCatalog();
  const request = runtime.kind === "operational" ? runtime.request : catalog.operational ? null : undefined;
  const sellerScopeId = runtime.kind === "operational" ? runtime.sellerId ?? undefined : undefined;
  const price = reward.kind === "line-target-price" ? reward.priceMinor : 0;
  const selection = reward.kind === "line-target-price" ? reward.design?.offerSelection ?? null : null;
  const legacy = reward.kind === "line-target-price" && !selection && (reward.design?.offerPrices?.length ?? 0) > 0;
  const scopeReady = currencyScaleReady && Boolean(currency);
  const scopeState = useSelectionScope(sellerId, request, lane, scopeReady);
  const scopeKey = scopeState.status === "ready"
    ? (scopeState.scope.kind === "platform" ? "platform" : scopeState.scope.kind === "seller-self" ? "seller-self" : scopeState.scope.sellerPartyId)
    : "";

  useEffect(() => {
    if (!scopeReady || request === null || legacy || !selection || scopeState.status !== "ready") return;
    let alive = true;
    const api = createBenefitOfferSelectionApi(scopeState.scope, request);
    void api.getSet(selection.selectionSetId).then((set) => {
      if (!alive) return;
      if (set.revision !== selection.setRevision || set.memberCount !== selection.memberCount || set.currency !== selection.currency) {
        onChange({ ...reward, design: { ...reward.design, offerSelection: {
          ...selection, setRevision: set.revision, memberCount: set.memberCount, currency: set.currency,
        } } } as PreviewReward);
      }
    }).catch(() => undefined);
    return () => { alive = false; };
    // Only the server identity drives the metadata refresh; the reward object is read at effect time.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [legacy, selection?.selectionSetId, scopeKey, request, scopeReady, currency]);

  const canSelect = scopeReady && request !== null && !legacy && price > 0 && currency.length === 3 && scopeState.status === "ready";

  const buildBinding = () => {
    if (request === null || !canSelect || scopeState.status !== "ready" || legacy || reward.kind !== "line-target-price") return null;
    const api = createBenefitOfferSelectionApi(scopeState.scope, request);
    const resolveRows = async (ids: readonly string[]): Promise<OwnerRef[]> => {
      if (ids.length === 0) return [];
      if (lane === "seller" && !request) return ids.map((id): OwnerRef => ({ id, label: refM.refUnavailablePrefix + id, source: "unavailable" }));
      try {
        const page = lane === "seller"
          ? await loadSellerReferencePage("offer", "", 1, [...ids], "gift", request as PromotionReferenceRequest, { sellerId: sellerScopeId ?? sellerId })
          : await loadPromotionReferencePage("offer", "", 1, [...ids], "gift", request);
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
      { id: "price", header: m.spCurrent, width: 160, minWidth: 120, sortable: false, filterable: false, hideable: false,
        resizable: false, reorderable: false,
        accessor: (row) => row.price && row.price.amount !== null ? `${fmt.format(row.price.amount)}${currencyLabel ? " " + currencyLabel : ""}` : m.dash },
    ];
    const resolveError = (error: unknown): string => {
      const code = error instanceof BenefitOfferSelectionApiError ? error.code : "";
      switch (code) {
        case "promotion.benefit_selection.offer_ineligible": return m.spOfferIneligible;
        case "promotion.benefit_selection.matching_changed": return m.spMatchingChanged;
        case "promotion.benefit_selection.selection_stale": return m.spSelectionStale;
        case "promotion.benefit_selection.empty": return m.spSelectionRequired;
        case "promotion.benefit_selection.session_missing":
        case "promotion.benefit_selection.set_missing": return m.spSelectionSessionLost;
        case "promotion.authoring.revision_conflict": return m.spRevisionConflict;
        default: return m.spSelectionError;
      }
    };
    const labels: AppGridServerSelectionLabels = {
      selectAllMatchingLabel: m.targetSelectAll,
      resultCountLabel: (n) => `${fmt.format(n)} ${m.spRowNoun}`,
      description: () => m.spSelectAllDescription,
      confirmationTitle: m.spSelectAllConfirmTitle,
      confirmationDescription: (n) => promotionPreviewText(m.spSelectAllConfirmDesc, { count: fmt.format(n) }),
      confirmLabel: refM.refConfirm, cancelLabel: refM.refCancel, processingLabel: m.targetSelectAll,
      completedLabel: (n) => promotionPreviewText(m.spSelectAllCompleted, { count: fmt.format(n) }),
      clearLabel: refM.refClear, errorLabel: m.spSelectionError, sessionErrorLabel: m.spSessionError,
      resolveError, retryLabel: m.spRetry,
    };
    const onCommitted = (commit: AppGridServerSelectionCommit) => {
      const setRevision = (commit as BenefitOfferSelectionCommit).setRevision;
      onChange({ ...reward, design: { ...reward.design, offerSelection: {
        selectionSetId: commit.selectionId, setRevision, memberCount: commit.selectedCount, currency, specialPriceMinor: price,
      } } } as PreviewReward);
    };
    return { adapter: created.adapter, queryAdapter: created.queryAdapter, columns, labels, onCommitted };
  };

  if (legacy) {
    return <div className="min-w-0 text-start" data-testid="benefit-editor-setprice-legacy">
      <p role="note" className="rounded-lg border border-border bg-secondary/30 p-3 text-xs text-muted">{m.spLegacyUnitNote}</p>
    </div>;
  }

  return <div className="space-y-3 text-start" data-testid="promotion-preview-setprice-unit">
    <div className="max-w-xs">
      <Field id={`${reward.id}-common-price`} label={m.spCommonPrice}>
        <div className="relative min-w-0">
          <Input type="text" inputMode="numeric" dir={registry.locale.direction} className="!text-start pe-20"
            data-testid="sp-common-price-input" value={price === 0 ? "" : String(price)} placeholder="0"
            onChange={(event) => {
              const parsed = integer(event.target.value);
              if (parsed !== undefined) onChange({ ...reward, priceMinor: parsed } as PreviewReward);
            }} />
          {currencyLabel ? <span aria-hidden className="pointer-events-none absolute inset-y-0 end-3 flex items-center text-[11px] text-muted">{currencyLabel}</span> : null}
        </div>
      </Field>
    </div>
    <div className="flex flex-wrap items-center gap-2 rounded-lg border border-border p-2">
      <span className="text-xs font-bold" data-testid="sp-selected-count">{m.spSelectedOffers}: {fmt.format(selection?.memberCount ?? 0)}</span>
      {canSelect && scopeState.status === "ready" ? (
        <OwnerReferencePicker kind="offer" label={m.spEligibleTab} value={[]} locale={locale}
          triggerLabel={m.targetManage} triggerTone="primary" triggerTestId="sp-manage-offers"
          onChange={() => undefined}
          createServer={() => buildBinding()!} />
      ) : null}
      {selection && selection.memberCount > 0 ? (
        <Button type="button" tone="ghost" className="px-2 text-xs text-danger" data-testid="sp-clear-offers"
          onClick={() => onChange({ ...reward, design: { ...reward.design, offerSelection: null } } as PreviewReward)}>{m.targetClear}</Button>
      ) : null}
    </div>
  </div>;
}

function UnitCommonPriceScoped({reward,currency,currencyLabel,currencyScaleReady,locale,onChange,itemScope,sellerPreviewId}:{reward:Extract<PreviewReward,{kind:"line-target-price"}>;currency:string;currencyLabel:string;currencyScaleReady:boolean;locale:PreviewLocale;onChange:(reward:PreviewReward)=>void;itemScope?:PreviewItemScope;sellerPreviewId?:string|null;scopeState?:ItemScopeResolutionState;onInvalidChange?:(invalid:boolean)=>void}) {
  const registry=useRegistryLocale();
  const active=registry.locale;
  const m=promotionPreviewMessagesFor(active.culture);
  const fmt=new Intl.NumberFormat(active.culture);
  const price=reward.priceMinor;
  const eligibility=useSetPriceEligibility(itemScope, currency, active.culture, sellerPreviewId ?? null, price, Boolean(currency) && currencyScaleReady);
  const statusText = eligibility.status==="loading" ? m.spCheckingEligibility
    : eligibility.status==="unavailable" ? m.spScopeUnavailable
    : eligibility.status==="ready" ? (eligibility.eligible>0 ? promotionPreviewText(m.spEligibleOffers,{count:fmt.format(eligibility.eligible)}) : m.spNoEligibleOffers)
    : "";
  const statusClass = eligibility.status==="ready" && eligibility.eligible>0 ? "text-muted" : "text-warning";
  return <div className="space-y-2 text-start" data-testid="promotion-preview-setprice-scoped">
    <div className="max-w-xs">
      <Field id={reward.id+"-common-price"} label={m.spCommonPrice}>
        <div className="relative min-w-0">
          <Input type="text" inputMode="numeric" dir={active.direction} className="!text-start pe-20"
            data-testid="sp-common-price-input" value={price===0?"":String(price)} placeholder="0"
            onChange={(event)=>{const parsed=integer(event.target.value);if(parsed!==undefined)onChange({...reward,priceMinor:parsed} as PreviewReward);}} />
          {currencyLabel?<span aria-hidden className="pointer-events-none absolute inset-y-0 end-3 flex items-center text-[11px] text-muted">{currencyLabel}</span>:null}
        </div>
      </Field>
    </div>
    {statusText ? <p role="status" className={"text-xs " + statusClass} data-testid="sp-price-eligibility">{statusText}</p> : null}
  </div>;
}

export function PreviewSetPriceFields({reward,currency,currencyLabel,currencyDecimals=0,currencyScaleReady=false,sellerId,locale,onChange,onInvalidChange,scopeManaged=false,scopeStatusText="",legacyReadonly=false,itemScope,sellerPreviewId,scopeState}:{reward:PreviewReward;currency:string;currencyLabel:string;sellerId?:string;locale:PreviewLocale;currencyDecimals?:number;currencyScaleReady?:boolean;onChange:(reward:PreviewReward)=>void;scopeManaged?:boolean;scopeStatusText?:string;legacyReadonly?:boolean;itemScope?:PreviewItemScope;sellerPreviewId?:string|null;scopeState?:ItemScopeResolutionState;onInvalidChange?:(invalid:boolean)=>void}) {
  const { PREVIEW_OFFERS, operational } = useApprovedCatalog();
  const registry=useRegistryLocale();
  const active=registry.locale;
  const m=promotionPreviewMessagesFor(active.culture);
  const refM=promotionReferenceMessagesFor(active.culture);
  const fmt=new Intl.NumberFormat(active.culture);
  const money=(n:number)=>`${fmt.format(n)}${currencyLabel?" "+currencyLabel:""}`;
  if(reward.kind!=="line-target-price"&&reward.kind!=="bundle-price")return null;
  if(scopeManaged)return <PreviewScopedPriceEditor reward={reward} scope={itemScope} scopeState={scopeState} currency={currency} currencyLabel={currencyLabel} decimalPlaces={currencyDecimals} currencyScaleReady={currencyScaleReady} sellerId={sellerPreviewId ?? sellerId ?? null} onInvalidChange={onInvalidChange} onChange={onChange}/>;
  if(operational&&reward.kind==="bundle-price")return <p role="note" className="text-sm text-muted">{m.spOperationalBundleUnavailable}</p>;
  const mode=reward.kind==="bundle-price"?"bundle":"unit";
  const labelOf=(id:string)=>resolveRegistryFixtureLabel(PREVIEW_OFFERS.find(o=>o.id===id)?.labels,registry,m.dash);
  const bundleLabel=(bundle:PreviewBundleDefinition)=>resolveRegistryFixtureLabel(bundle.labels,registry,m.spBundle);

  const switchMode=(next:"unit"|"bundle")=>{
    if(next===mode||(operational&&next==="bundle"))return;
    onChange((next==="unit"?{kind:"line-target-price",id:reward.id,funding:reward.funding,priceMinor:0,target:{kind:"offer",ids:[]},design:{targetMode:"selected",offerSelection:null,specialPriceQtyCap:null}}:
      {kind:"bundle-price",id:reward.id,funding:reward.funding,priceMinor:0,bundleOfferIds:[],completeness:"all-of",chooseCount:null,design:{specialPriceQtyCap:null}}) as PreviewReward);
  };

  const header=<PriceRadio<"unit"|"bundle"> name={reward.id+"-price-mode"} label={m.spMode} value={mode} options={[{value:"unit",label:m.spUnit},{value:"bundle",label:m.spBundle,disabled:operational}]} onChange={switchMode}/>;

  if(reward.kind==="line-target-price"){
    const legacyRows=(reward.design?.offerPrices?.length??0)>0;
    if(scopeManaged){
      return <div className="space-y-3 text-start" data-testid="promotion-preview-setprice">
        {header}
        <UnitCommonPriceScoped reward={reward} currency={currency} currencyLabel={currencyLabel} currencyScaleReady={currencyScaleReady} locale={locale} onChange={onChange} itemScope={itemScope} sellerPreviewId={sellerPreviewId ?? sellerId ?? null}/>
        {legacyRows?<p className="text-[11px] text-muted">{m.spLegacyUnitNote}</p>:null}
      </div>;
    }
    if(legacyReadonly){
      return <div className="space-y-2 text-start" data-testid="promotion-preview-setprice">
        {header}
        <p role="note" className="rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-warning">{legacyRows?m.spLegacyUnitNote:m.benefitsLegacyTargetNote}</p>
      </div>;
    }
    return <div className="space-y-3 text-start" data-testid="promotion-preview-setprice">
      {header}
      <UnitCommonPrice reward={reward} currency={currency} currencyLabel={currencyLabel} sellerId={sellerId} locale={locale} currencyScaleReady={currencyScaleReady}
        onChange={onChange} m={m} refM={refM} fmt={fmt} money={money} registry={registry}/>
    </div>;
  }

  const priceInput=(id:string,value:number,change:(n:number)=>void)=><div className="relative min-w-0">
    <Input type="text" inputMode="numeric" dir={active.direction} className="!text-start pe-20" data-testid={id} value={value===0?"":String(value)} placeholder="0"
      onChange={event=>{const n=integer(event.target.value);if(n!==undefined)change(n);}}/>
    {currencyLabel?<span aria-hidden className="pointer-events-none absolute inset-y-0 end-3 flex items-center text-[11px] text-muted">{currencyLabel}</span>:null}
  </div>;

  const bundle=previewBundleDefinition(reward.design?.bundleId);
  const supported=bundle!==null&&previewBundleSupported(bundle);
  const choiceRange=supported&&bundle.structure==="choice"?previewBundleChoiceRange(bundle):null;
  const fixedTotal=supported&&bundle.structure==="fixed"?previewBundleFixedTotal(bundle):null;
  const applicable=supported?previewBundleApplicableNormal(bundle):null;
  const options=PREVIEW_SET_PRICE_BUNDLES.filter(item=>item.available&&(!sellerId||item.sellerPartyId===sellerId))
    .map(item=>({id:item.id,label:bundleLabel(item),source:"reference" as const}));
  const pickerValue:OwnerRef[]=bundle?[{id:bundle.id,label:bundleLabel(bundle),source:"reference"}]:[];
  const bundleRejection=(items:readonly OwnerRef[]):string|null=>{
    if(items.length>1)return m.spOfferIdentityInvalid;
    const picked=items[0]?previewBundleDefinition(items[0].id):null;
    if(items[0]&&(!picked||!previewBundleSupported(picked)))return m.spBundleUnsupported;
    if(picked&&sellerId&&picked.sellerPartyId!==sellerId)return m.spBundleSellerScope;
    if(picked&&!currency)return m.spCampaignCurrencyMissing;
    if(picked&&!currencyScaleReady)return promotionPreviewOwnerText(active.culture,"currencyPrecisionUnavailable");
    if(picked&&picked.currency!==currency)return m.spBundleCurrencyMismatch;
    return null;
  };
  return <div className="space-y-3 text-start" data-testid="promotion-preview-setprice">
    {header}
    <div className="space-y-2" data-testid="promotion-preview-setprice-bundle">
      <div className="flex flex-wrap items-center gap-2 rounded-lg border border-border p-2">
        <span className="min-w-0 break-words text-sm font-medium" data-testid="sp-bundle-name">{bundle?bundleLabel(bundle):m.spBundleNone}</span>
        <OwnerReferencePicker kind="bundle" label={m.spBundle} value={pickerValue} locale={locale} single options={options}
          triggerLabel={m.targetManage} triggerTone="primary" triggerTestId="sp-manage-bundle"
          validateExplicitSelection={bundleRejection}
          onChange={items=>{
            const next=items[0]?previewBundleDefinition(items[0].id):null;
            const same=next?.id===bundle?.id;
            onChange({...reward,bundleOfferIds:next?next.components.map(item=>item.offerId):[],priceMinor:same?reward.priceMinor:0,completeness:"all-of",chooseCount:null,
              design:{...reward.design,bundleId:next?.id,specialPriceQtyCap:reward.design?.specialPriceQtyCap??null}});
          }}/>
        {bundle?<Button type="button" tone="ghost" className="px-2 text-xs text-danger" data-testid="sp-clear-bundle"
          onClick={()=>onChange({...reward,priceMinor:0,bundleOfferIds:[],design:{...reward.design,bundleId:undefined,specialPriceQtyCap:reward.design?.specialPriceQtyCap??null}})}>{m.targetClear}</Button>:null}
      </div>
      {supported?<div className="space-y-2 rounded-lg border border-border p-2" data-testid="sp-bundle-readonly">
        {bundle.structure==="choice"?<p className="text-xs text-muted">{m.spChoiceDefined}: <span className="font-bold text-foreground">{fmt.format(bundle.choiceCount??0)}</span></p>:null}
        <p className="text-[11px] font-bold text-muted">{m.spComponents}</p>
        <div className="space-y-1" data-testid="sp-bundle-components">
          {bundle.components.map(item=><div key={item.offerId} className="flex min-w-0 flex-wrap items-center justify-between gap-2 text-xs">
            <span className="min-w-0 break-words">{labelOf(item.offerId)} × {fmt.format(item.quantity)}</span>
            <span className="shrink-0 font-medium" dir="ltr">{money(item.quantity*item.unitPriceMinor)}</span>
          </div>)}
        </div>
        <div className="border-t border-border pt-2 text-xs font-medium">
          {bundleStructureLabel(bundle.structure,m)}: <span dir="ltr">{fixedTotal!==null?money(fixedTotal):choiceRange?`${money(choiceRange.cheapest)} – ${money(choiceRange.dearest)}`:m.dash}</span>
        </div>
      </div>:null}
      <div className="max-w-xs">
        <Field id={reward.id+"-bundle-price-input"} label={m.spTotalPrice} hint={applicable!==null?money(applicable):undefined}>
          {priceInput(reward.id+"-bundle-price-input",reward.priceMinor,n=>onChange({...reward,priceMinor:n}))}
        </Field>
      </div>
    </div>
  </div>;
}

function bundleStructureLabel(structure: "fixed" | "choice", m: ReturnType<typeof promotionPreviewMessagesFor>): string {
  return structure === "fixed" ? m.spBundleFixedStructure : m.spBundleChoiceStructure;
}

// Keep the shared scope resolver referenced for callers constructing save-time revalidation.
export { resolvePreviewSelectionScope };

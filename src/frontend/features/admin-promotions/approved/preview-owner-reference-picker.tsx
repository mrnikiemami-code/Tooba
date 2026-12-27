"use client";
import { useCallback, useMemo, useState } from "react";
import { useApprovedCatalog } from "./catalog-context.tsx";
import { AppGridSelectionDialog, Button, type AppGridSelectionSnapshot, type AppGridServerSelectionAdapter, type AppGridServerSelectionCommit, type AppGridServerSelectionLabels } from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid/types";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import { useLocale, useRegistryLocale } from "../../../lib/i18n/locale-context";
import { queryOwnerReferences, resolveOwnerReferencePage, REFERENCE_PAGE_SIZE } from "./preview-owner-reference-api.ts";
import { offerReferenceColumns } from "./preview-offer-reference-columns.ts";
import type { OwnerRef, ReferenceKind } from "./preview-owner-conditions.ts";
import { operationalLane, usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";

type Props = {
  kind: ReferenceKind; label: string; value: OwnerRef[]; single?: boolean;
  locale: string; onChange: (value: OwnerRef[]) => void; sellerId?: string;
  /** For bounded product-local axis values, reuse the same selection grid. */
  options?: readonly OwnerRef[];
  /** Opt-in design-only bulk filter intent. No membership IDs are materialized. */
  previewBulk?: { snapshot: AppGridSelectionSnapshot | null; onChange: (rows: OwnerRef[], snapshot: AppGridSelectionSnapshot | null) => void };
  triggerLabel?: string;
  triggerTone?: "primary" | "secondary";
  triggerTestId?: string;
  validateExplicitSelection?: (rows: readonly OwnerRef[]) => string | null;
  /** Server-owned selection mode (bounded ID pages + server counts; never local membership arrays). */
  createServer?: () => {
    columns: GridColumnDef<OwnerRef>[];
    queryAdapter: (query: GridServerQuery) => Promise<{ rows: OwnerRef[]; total: number }>;
    adapter: AppGridServerSelectionAdapter<OwnerRef>;
    labels: AppGridServerSelectionLabels;
    onCommitted: (commit: AppGridServerSelectionCommit) => void | Promise<void>;
  };
};
export function OwnerReferencePicker({kind,label,value,single=false,locale,onChange,sellerId,options,previewBulk,triggerLabel,triggerTone="secondary",triggerTestId,validateExplicitSelection,createServer}:Props) {
  const [server,setServer]=useState<ReturnType<NonNullable<Props["createServer"]>>|null>(null);
  const closeDialog=()=>{setOpen(false);setServer(null);};
  const registry=useRegistryLocale();
  const runtime=usePromotionPartnerRuntime();
  const catalog=useApprovedCatalog();
  const request=runtime.kind==="operational"?runtime.request:catalog.operational?null:undefined;
  const lane=operationalLane(runtime);
  const resourceLocale=useLocale();
  const {culture,direction}=registry.locale;
  const m=promotionReferenceMessagesFor(culture);
  const benefitCopy=promotionPreviewMessagesFor(culture);
  const languageId=registry.locale.languageId;
  const [open,setOpen]=useState(false);
  const columns=useMemo<GridColumnDef<OwnerRef>[]>(()=>kind === "offer" ? offerReferenceColumns(culture, benefitCopy.spCurrent, benefitCopy.dash) : [{
    id:"label",header:m.refColumn,accessor:row=>row.label,width:440,minWidth:160,
    sortable:false,filterable:true,filterKind:"text",hideable:false,resizable:false,reorderable:false,
  }],[kind, culture, benefitCopy.spCurrent, benefitCopy.dash, m]);
  const pickerOptions=useMemo(()=>({pageSize:REFERENCE_PAGE_SIZE,single,searchDebounceMs:300}),[single]);
  const termOf=useCallback((query:GridServerQuery):string=>{
    const direct=(query.search??"").trim();
    if(direct) return direct;
    const labelFilter=query.filters?.label;
    if(labelFilter?.kind==="text" && labelFilter.query?.trim()) return labelFilter.query.trim();
    const conditions=(query.advancedFilter?.conditions??[]).filter(condition=>{
      const value=condition.value as {kind?:string;query?:string}|undefined;
      return condition.field==="label" && value?.kind==="text" && Boolean(value.query?.trim());
    });
    if(conditions.length===1){
      const value=conditions[0]!.value as {query?:string};
      return value.query?.trim()??"";
    }
    return "";
  },[]);
  const queryAdapter=useCallback(async(query:GridServerQuery)=>{
    const term=termOf(query);
    if(query.pageSize!==REFERENCE_PAGE_SIZE) throw new Error(m.refInvalidPage);
    if(options){
      const rows=options.filter(row=>row.label.toLocaleLowerCase().includes(term.toLocaleLowerCase()));
      return {rows:rows.slice((query.page-1)*REFERENCE_PAGE_SIZE,query.page*REFERENCE_PAGE_SIZE),total:rows.length};
    }
    try {
      if(request===null)throw new Error("reference-unavailable");
      const result=await queryOwnerReferences(kind,term,query.page,culture,languageId,sellerId,request,lane);
      if(result.refineSearch) throw new Error("refine-search");
      if(result.source!=="reference"||result.rows.length>REFERENCE_PAGE_SIZE) throw new Error("reference-unavailable");
      return {rows:result.rows,total:result.total};
    }catch(error){
      const code=error instanceof Error?error.message:"";
      throw new Error(code==="refine-search"?(m.refRefineSearch):code==="market-reference-unavailable"?(m.refMarketUnavailable):(m.refLoadFailed));
    }
  },[kind,culture,languageId,sellerId,options,m,termOf,request,lane]);
  const resolveSelected=useCallback(async(rows:readonly OwnerRef[])=>{
    if(request===null)throw new Error("reference-unavailable");
    const fresh=await resolveOwnerReferencePage(kind,rows.map(row=>row.id),culture,languageId,options,request,lane,sellerId);
    const byId=new Map(fresh.map(row=>[row.id,row]));
    return rows.map(row=>{const resolved=byId.get(row.id);return resolved?{...row,...resolved,price:resolved.price??row.price}:{...row,source:"unavailable" as const,label:(m.refUnavailablePrefix)+row.label};});
  },[kind,culture,languageId,options,m,request,lane,sellerId]);
  const count=(previewBulk?.snapshot?.selectedCount ?? value.length).toLocaleString(culture);
  const bulkAction = previewBulk ? {
    label: benefitCopy.targetSelectAll, resultCountLabel: (n:number) => `${n.toLocaleString(culture)} ${m.refRowNoun}`,
    description: () => benefitCopy.targetBulkPreviewOnly, confirmationTitle: benefitCopy.targetSelectAll,
    confirmationDescription: (n:number) => `${n.toLocaleString(culture)} ${m.refRowNoun} · ${benefitCopy.targetBulkPreviewOnly}`,
    confirmLabel:m.refConfirm, cancelLabel:m.refCancel, processingLabel:benefitCopy.targetSelectAll,
    completedLabel:(n:number)=>`${n.toLocaleString(culture)}${m.refSelectedSuffix}`,
    previewOnlyLabel:benefitCopy.targetBulkPreviewOnly, errorLabel:m.refLoadFailed, clearLabel:m.refClear,
    onSelect:async (_filter:unknown,total:number)=>({selectionId:`preview-benefit-${crypto.randomUUID()}`,selectedCount:total}),
  } : undefined;
  return <div className="min-w-0 space-y-1" dir={direction} lang={culture}>
    {triggerLabel ? null : <span className="block text-sm font-medium">{label}</span>}
    <Button type="button" tone={triggerTone} className="min-h-10 px-3 text-start" onClick={()=>{setServer(createServer?createServer():null);setOpen(true);}} data-testid={triggerTestId}>
      <span className="min-w-0 break-words">{triggerLabel ?? (single&&value.length===1?value[0]!.label:(value.length||previewBulk?.snapshot)?count+(m.refSelectedSuffix):(m.refSelect))}</span>
    </Button>
    {previewBulk?.snapshot?<p className="text-xs text-muted">{benefitCopy.targetBulkPreviewOnly}</p>:null}
    {kind==="market"?<p className="text-xs text-muted">{m.refMarketScope}</p>:null}
    {open?<AppGridSelectionDialog open={open} onClose={closeDialog} title={label}
      description={server ? undefined : m.refDescription}
      columns={server ? server.columns : columns} queryAdapter={server ? server.queryAdapter : queryAdapter}
      initialSelected={server ? [] : value} locale={resourceLocale} direction={direction} culture={culture}
      gridId={"promotion-condition-reference."+kind} testId={"promotion-reference-"+kind}
      allLabel={server ? benefitCopy.spEligibleTab : m.refAll} selectedLabel={m.refSelected}
      confirmLabel={m.refConfirm} cancelLabel={m.refCancel}
      emptyLabel={server ? benefitCopy.spNoEligibleOffers : m.refEmpty} clearLabel={m.refClear}
      pickerOptions={pickerOptions} selectedPageResolver={server ? undefined : resolveSelected} rowNoun={{fa:m.refRowNoun,en:m.refRowNoun}}
      validateSelection={server ? undefined : rows=>previewBulk && rows.length>200 ? benefitCopy.targetExplicitLimit : (single&&rows.length>1)||rows.some(row=>row.source!=="reference"||!row.label.trim())?(m.refFix):(validateExplicitSelection?.(rows)??null)}
      allMatchingAction={server ? undefined : bulkAction} initialAllMatchingSelection={server ? null : (previewBulk?.snapshot ?? null)}
      serverSelection={server ? { adapter: server.adapter, labels: server.labels } : undefined}
      onConfirmServerSelection={server ? server.onCommitted : undefined}
      onConfirmSelection={!server && previewBulk ? selection=>{previewBulk.onChange(selection.allMatching ? [] : [...selection.rows], selection.allMatching ?? null);setOpen(false);} : undefined}
      onConfirm={server ? ()=>{} : rows=>{onChange([...rows]);setOpen(false);}}/>:null}
    {null}
  </div>;
}

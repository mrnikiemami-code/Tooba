"use client";
import { useCallback, useMemo, useState } from "react";
import { AppGridSelectionDialog, Button } from "../../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../../design-system/data-grid/types";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context";
import { queryOwnerReferences, resolveOwnerReferencePage, REFERENCE_PAGE_SIZE } from "./preview-owner-reference-api.ts";
import type { OwnerRef, ReferenceKind } from "./preview-owner-conditions.ts";

type Props = {
  kind: ReferenceKind; label: string; value: OwnerRef[]; single?: boolean;
  locale: "fa" | "en"; onChange: (value: OwnerRef[]) => void; sellerId?: string;
  /** For bounded product-local axis values, reuse the same selection grid. */
  options?: readonly OwnerRef[];
};
export function OwnerReferencePicker({kind,label,value,single=false,locale,onChange,sellerId,options}:Props) {
  const fa=locale==="fa";
  const registry=useRegistryLocale();
  const languageId=registry.locale.languageId;
  const [open,setOpen]=useState(false);
  const columns=useMemo<GridColumnDef<OwnerRef>[]>(()=>[{
    id:"label",header:fa?"نام / کد":"Name / code",accessor:row=>row.label,width:440,minWidth:160,
    sortable:false,filterable:false,hideable:false,resizable:false,reorderable:false,
  }],[fa]);
  const pickerOptions=useMemo(()=>({pageSize:REFERENCE_PAGE_SIZE,single,searchDebounceMs:300}),[single]);
  const queryAdapter=useCallback(async(query:GridServerQuery)=>{
    const term=(query.search??"").trim();
    if(query.pageSize!==REFERENCE_PAGE_SIZE) throw new Error(fa?"اندازه صفحه نامعتبر است.":"Invalid page size.");
    if(options){
      const rows=options.filter(row=>row.label.toLocaleLowerCase().includes(term.toLocaleLowerCase()));
      return {rows:rows.slice((query.page-1)*REFERENCE_PAGE_SIZE,query.page*REFERENCE_PAGE_SIZE),total:rows.length};
    }
    try {
      const result=await queryOwnerReferences(kind,term,query.page,locale,languageId,sellerId);
      if(result.refineSearch) throw new Error("refine-search");
      if(result.source!=="reference"||result.rows.length>REFERENCE_PAGE_SIZE) throw new Error("reference-unavailable");
      return {rows:result.rows,total:result.total};
    }catch(error){
      const code=error instanceof Error?error.message:"";
      throw new Error(code==="refine-search"?(fa?"نتایج زیاد است؛ جستجو را دقیق‌تر کنید.":"Too many matches; refine your search."):code==="market-reference-unavailable"?(fa?"مرجع بازارهای تعریف‌شده هنوز در دسترس نیست.":"Configured market reference is unavailable."):(fa?"دریافت مرجع ناموفق بود.":"Reference loading failed."));
    }
  },[kind,locale,languageId,sellerId,options,fa]);
  const resolveSelected=useCallback(async(rows:readonly OwnerRef[])=>{
    const fresh=await resolveOwnerReferencePage(kind,rows.map(row=>row.id),locale,languageId,options);
    const byId=new Map(fresh.map(row=>[row.id,row]));
    return rows.map(row=>byId.get(row.id)??{...row,source:"unavailable" as const,label:(fa?"مرجع دیگر در دسترس نیست: ":"Reference no longer available: ")+row.label});
  },[kind,locale,languageId,options,fa]);
  const count=value.length.toLocaleString(fa?"fa-IR":"en-US");
  return <div className="min-w-0 space-y-1">
    <span className="block text-sm font-medium">{label}</span>
    <Button type="button" tone="secondary" className="min-h-11 w-full justify-between text-start" onClick={()=>setOpen(true)}>
      <span className="min-w-0 truncate">{single&&value.length===1?value[0]!.label:value.length?count+(fa?" انتخاب‌شده":" selected"):(fa?"انتخاب…":"Select…")}</span><span aria-hidden>⌄</span>
    </Button>
    {kind==="market"?<p className="text-xs text-muted">{fa?"بازار معتبر محیط جاری؛ بازارهای سایر محیط‌ها در دسترس نیستند.":"Effective market of this environment; other environments are not selectable."}</p>:null}
    {value.some(row=>row.source!=="reference")?<p role="status" className="text-xs text-danger">{fa?"مرجع نامعتبر است؛ انتخاب را اصلاح کنید.":"Invalid reference; replace the selection."}</p>:null}
    {open?<AppGridSelectionDialog open={open} onClose={()=>setOpen(false)} title={label}
      description={fa?"جستجو بر اساس نام یا کد؛ انتخاب‌ها در صفحات مختلف حفظ می‌شوند.":"Search by name or code; selections are retained across pages."}
      columns={columns} queryAdapter={queryAdapter} initialSelected={value} locale={locale}
      gridId={"promotion-condition-reference."+kind} testId={"promotion-reference-"+kind}
      allLabel={fa?"همه موارد":"All items"} selectedLabel={fa?"انتخاب‌شده‌ها":"Selected"}
      confirmLabel={fa?"تأیید انتخاب":"Confirm selection"} cancelLabel={fa?"انصراف":"Cancel"}
      emptyLabel={fa?"موردی انتخاب نشده است.":"No selection."} clearLabel={fa?"پاک کردن انتخاب":"Clear selection"}
      pickerOptions={pickerOptions} selectedPageResolver={resolveSelected} rowNoun={{fa:"مورد",en:"items"}}
      validateSelection={rows=>(single&&rows.length>1)||rows.some(row=>row.source!=="reference"||!row.label.trim())?(fa?"انتخاب نامعتبر را حذف یا اصلاح کنید.":"Remove or replace invalid selections."):null}
      onConfirm={rows=>{onChange([...rows]);setOpen(false);}}/>:null}
  </div>;
}

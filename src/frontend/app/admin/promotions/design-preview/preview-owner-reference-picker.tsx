"use client";
import { useEffect, useMemo, useState } from "react";
import { Button, Checkbox, Dialog, Input } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context";
import { queryOwnerReferences, REFERENCE_PAGE_SIZE, type ReferencePage } from "./preview-owner-reference-api.ts";
import type { OwnerRef, ReferenceKind } from "./preview-owner-conditions.ts";

type Props = {
  kind: ReferenceKind; label: string; value: OwnerRef[]; single?: boolean;
  locale: "fa" | "en"; onChange: (value: OwnerRef[]) => void; sellerId?: string;
};
/** Bounded page UI. Stores explicit references, not catalog rows; no chip per selected item. */
export function OwnerReferencePicker({kind, label, value, single = false, locale, onChange, sellerId}: Props) {
  const fa = locale === "fa";
  const registry = useRegistryLocale();
  const languageId = registry.locale.languageId;
  const [open, setOpen] = useState(false);
  const [selectedTab, setSelectedTab] = useState(false);
  const [pending, setPending] = useState<OwnerRef[]>([]);
  const [query, setQuery] = useState("");
  const [page, setPage] = useState(1);
  const [retry, setRetry] = useState(0);
  const [result, setResult] = useState<{key: string; data?: ReferencePage; error?: boolean} | null>(null);
  const requestKey = JSON.stringify([kind, query, page, locale, languageId, retry, sellerId]);
  useEffect(() => {
    if (!open || selectedTab) return;
    let current = true;
    const timeout = window.setTimeout(() => {
      void queryOwnerReferences(kind, query.trim(), page, locale, languageId, sellerId).then(data => {
        if (current) setResult({key: requestKey, data});
      }).catch(() => { if (current) setResult({key: requestKey, error: true}); });
    }, query ? 300 : 0);
    return () => { current = false; window.clearTimeout(timeout); };
  }, [open, selectedTab, kind, query, page, locale, languageId, sellerId, requestKey]);
  const loaded = result?.key === requestKey ? result : null;
  const filtered = useMemo(()=>selectedTab ? pending.filter(row => row.label.toLocaleLowerCase().includes(query.trim().toLocaleLowerCase())) : [],[selectedTab,pending,query]);
  const rows = selectedTab ? filtered.slice((page - 1) * REFERENCE_PAGE_SIZE, page * REFERENCE_PAGE_SIZE) : loaded?.data?.rows ?? [];
  const total = selectedTab ? filtered.length : loaded?.data?.total ?? 0;
  const pendingIds = useMemo(()=>new Set(pending.map(row => row.id)),[pending]);
  const number = (n: number) => n.toLocaleString(fa ? "fa-IR" : "en-US");
  const toggle = (row: OwnerRef, checked: boolean) => {
    setPending(previous => checked ? single ? [row] : previous.some(x => x.id === row.id) ? previous : [...previous,row] : previous.filter(x => x.id !== row.id));
  };
  const show = () => { setPending(single ? value.slice(0,1) : [...value]); setSelectedTab(false); setQuery(""); setPage(1); setResult(null); setOpen(true); };
  const switchTab = (next: boolean) => { setSelectedTab(next); setQuery(""); setPage(1); };
  const count = fa ? "انتخاب‌شده" : "selected";
  return <div className="min-w-0 space-y-1">
    <span className="block text-sm font-medium">{label}</span>
    <Button type="button" tone="secondary" className="min-h-11 w-full justify-between text-start" onClick={show}>
      <span className="min-w-0 truncate">{single && value[0] ? value[0].label : value.length ? number(value.length) + " " + count : fa ? "انتخاب…" : "Select…"}</span>
      <span aria-hidden>⌄</span>
    </Button>
    {value.some(row => row.source === "sample") ? <p className="text-xs text-muted">{fa ? "مرجع نمونه؛ فقط برای طراحی" : "Sample reference; design only"}</p> : null}
    {open ? <Dialog open={open} onClose={() => setOpen(false)} title={label} size="2xl" showCloseButton={false}>
      <div className="min-w-0 space-y-3" dir={fa ? "rtl" : "ltr"}>
        <div role="tablist" aria-label={label} className="flex flex-wrap gap-2">
          <Button type="button" role="tab" aria-selected={!selectedTab} tone={!selectedTab ? "primary" : "secondary"} onClick={() => switchTab(false)}>{fa ? "همه موارد" : "All items"}</Button>
          <Button type="button" role="tab" aria-selected={selectedTab} tone={selectedTab ? "primary" : "secondary"} onClick={() => switchTab(true)}>{fa ? "انتخاب‌شده‌ها" : "Selected"} ({number(pending.length)})</Button>
        </div>
        <Input type="search" aria-label={fa ? "جستجوی نام یا کد" : "Search name or code"} placeholder={fa ? "جستجوی نام یا کد" : "Search name or code"} value={query} maxLength={200} onChange={event => {setQuery(event.target.value);setPage(1);}} />
        {!selectedTab && loaded?.data?.source === "sample" ? <p role="note" className="text-xs text-muted">{fa ? "داده نمونه است؛ قرارداد مرجع زنده هنوز تأیید نشده." : "Sample data; live reference contract is not verified."}</p> : null}
        {!selectedTab && !loaded ? <p role="status" className="py-4 text-sm text-muted">{fa ? "در حال دریافت…" : "Loading…"}</p> : null}
        {!selectedTab && loaded?.error ? <div className="flex items-center gap-2"><p role="alert" className="text-sm text-danger">{fa ? "مرجع در دسترس نیست." : "Reference unavailable."}</p><Button type="button" tone="secondary" onClick={() => setRetry(n=>n+1)}>{fa ? "تلاش مجدد" : "Retry"}</Button></div> : null}
        {!selectedTab && loaded?.data?.needsSearch ? <p role="status" className="text-sm text-muted">{fa?"نام یا کد را جستجو کنید.":"Search by name or code."}</p>:null}
        {!selectedTab && loaded?.data?.refineSearch ? <p role="status" className="text-sm text-muted">{fa?"نتایج زیاد است؛ جستجو را دقیق‌تر کنید.":"Too many matches; refine your search."}</p>:null}
        {(selectedTab || (loaded?.data && !loaded.data.needsSearch && !loaded.data.refineSearch)) ? <div className="max-h-[45vh] min-w-0 overflow-y-auto rounded-ds border border-border">
          {!single && rows.length ? <div className="border-b border-border p-2"><Checkbox label={fa ? "انتخاب این صفحه" : "Select this page"} checked={rows.every(row=>pendingIds.has(row.id))} onChange={event=>{const checked=event.target.checked;setPending(previous=>{const ids=new Set(rows.map(row=>row.id));const existing=new Set(previous.map(item=>item.id));return checked ? [...previous,...rows.filter(row=>!existing.has(row.id))] : previous.filter(row=>!ids.has(row.id));});}} /></div> : null}
          {rows.map(row => <div key={row.id} className="min-h-11 border-b border-border px-3 py-2 last:border-b-0">
            <Checkbox label={row.label} checked={pendingIds.has(row.id)} onChange={event=>toggle(row,event.target.checked)} />
          </div>)}
          {!rows.length ? <p className="p-4 text-sm text-muted">{fa ? "موردی یافت نشد." : "No results."}</p> : null}
        </div> : null}
        <div className="flex flex-wrap items-center justify-center gap-2">
          <Button type="button" tone="secondary" disabled={page <= 1} onClick={()=>setPage(n=>n-1)}>{fa ? "قبلی" : "Previous"}</Button>
          <span className="text-xs text-muted">{number(page)} / {number(Math.max(1, Math.ceil(total / REFERENCE_PAGE_SIZE)))}</span>
          <Button type="button" tone="secondary" disabled={page * REFERENCE_PAGE_SIZE >= total || Boolean(loaded?.data?.refineSearch) || Boolean(loaded?.data?.needsSearch)} onClick={()=>setPage(n=>n+1)}>{fa ? "بعدی" : "Next"}</Button>
        </div>
        <div className="flex flex-wrap items-center gap-2 border-t border-border pt-3">
          <span className="text-sm text-muted">{number(pending.length)} {count}</span>
          <Button type="button" tone="ghost" disabled={!pending.length} onClick={()=>{setPending([]);setPage(1);}}>{fa ? "پاک کردن انتخاب" : "Clear selection"}</Button>
          <div className="ms-auto flex gap-2">
            <Button type="button" tone="secondary" onClick={()=>setOpen(false)}>{fa ? "انصراف" : "Cancel"}</Button>
            <Button type="button" disabled={single && pending.length>1} onClick={()=>{onChange(pending);setOpen(false);}}>{fa ? "تأیید انتخاب" : "Confirm selection"}</Button>
          </div>
        </div>
      </div>
    </Dialog> : null}
  </div>;
}

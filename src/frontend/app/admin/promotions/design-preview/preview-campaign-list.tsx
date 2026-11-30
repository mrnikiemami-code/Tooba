"use client";

import { useMemo } from "react";
import { Eye, Pencil, Copy } from "lucide-react";
import { AppDataGrid, Badge, Button, createClientGridQueryAdapter, useLegacyAdminGridDirectProps } from "../../../../design-system";
import { AppGridRowActionsCell } from "../../../../design-system/app-data-grid";
import type { GridColumnDef } from "../../../../design-system/data-grid/types";
import { PREVIEW_CAMPAIGN_STATUSES, previewLocaleLanguageId, previewPattern, previewTextFor, type PreviewCampaign, type PreviewLocale } from "./preview-model.ts";
import { formatPreviewDateRange, formatPreviewMoney, previewStatusLabel, previewStatusTone, type PreviewMessages } from "./preview-i18n.ts";

export function PreviewCampaignList({ campaigns, locale, messages, onView, onEdit, onDuplicate, onNew, onTemplates }: {
  campaigns: readonly PreviewCampaign[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  onView: (id: string) => void;
  onEdit: (id: string) => void;
  onDuplicate: (id: string) => void;
  onNew: () => void;
  onTemplates: () => void;
}) {
  const fa = locale === "fa";
  const lang = previewLocaleLanguageId(locale);
  const columns = useMemo<GridColumnDef<PreviewCampaign>[]>(() => [
    { id: "name", header: fa ? "نام کمپین" : "Campaign", accessor: r => previewTextFor(r.names, lang), width: 210, minWidth: 150, filterKind: "text" },
    { id: "pattern", header: fa ? "نوع تخفیف" : "Promotion type", accessor: r => { const p = previewPattern(r.patternId); return p ? previewTextFor(p.titles, lang) : (fa ? "سفارشی" : "Custom"); }, width: 145, minWidth: 110, filterKind: "text" },
    { id: "status", header: messages.status, accessor: r => r.status, cell: r => <Badge tone={previewStatusTone(r.status)}>{previewStatusLabel(r.status, locale)}</Badge>, width: 120, minWidth: 100, filterKind: "status", enumOptions: PREVIEW_CAMPAIGN_STATUSES.map(value => ({value,label:previewStatusLabel(value,locale)})) },
    { id: "validity", header: messages.validity, accessor: r => r.validFrom, cell: r => r.validFrom && r.validTo ? formatPreviewDateRange(r.validFrom,r.validTo,locale) : "—", width: 210, minWidth: 140, filterable: false },
    { id: "rewards", header: fa ? "پاداش‌ها" : "Rewards", accessor: r => r.rewards.length, width: 100, minWidth: 80, filterKind: "number" },
    { id: "budget", header: messages.budget, accessor: r => r.limits.budgetMinor ?? "", cell: r => r.limits.budgetMinor === null ? messages.noBudget : formatPreviewMoney(r.limits.budgetMinor,locale), width: 150, minWidth: 110, filterKind: "number" },
    { id: "actions", header: fa ? "عملیات" : "Actions", accessor: () => "", cell: r => <AppGridRowActionsCell row={r} compact actions={[
      {id:"view",label:fa?"مشاهده":"View",icon:Eye,onClick: row=>onView(row.id),testId: row=>"promotion-preview-view-"+row.id},
      {id:"edit",label:r.status==="draft"?(fa?"ویرایش":"Edit"):(fa?"ویرایش فقط برای پیش‌نویس":"Only drafts are editable"),icon:Pencil,disabled:row=>row.status!=="draft",onClick:row=>onEdit(row.id),testId:row=>"promotion-preview-select-"+row.id},
      {id:"duplicate",label:fa?"تکثیر به پیش‌نویس":"Duplicate as draft",icon:Copy,onClick:row=>onDuplicate(row.id)}
    ]}/>, width: 150, minWidth: 140, sticky:"end", sortable:false, filterable:false, exportable:false },
  ], [fa,lang,locale,messages,onView,onEdit,onDuplicate]);
  const queryAdapter = useMemo(() => createClientGridQueryAdapter(campaigns,columns), [campaigns,columns]);
  const props = useLegacyAdminGridDirectProps({gridId:"grid.preview.promotion.campaigns",columns,queryAdapter,locale,direction:fa?"rtl":"ltr"});
  return <section className="min-w-0 space-y-3" data-testid="promotion-preview-campaigns">
    <div className="flex flex-wrap items-center justify-between gap-2">
      <h2 className="text-base font-semibold">{messages.navCampaigns}</h2>
      <div className="flex flex-wrap gap-2">
        <Button type="button" tone="secondary" onClick={onTemplates}>{fa?"از الگو":"From template"}</Button>
        <Button type="button" onClick={onNew} data-testid="promotion-preview-new">{fa?"+ کمپین جدید":"+ New campaign"}</Button>
      </div>
    </div>
    <p className="text-xs text-muted">{fa?"داده نمونه محدود؛ برای اعمال جستجو Enter را بزنید.":"Bounded sample data; press Enter to apply search."}</p>
    <AppDataGrid<PreviewCampaign> {...props} pageSelectionOnly rowCountNoun={{fa:"کمپین",en:"campaigns"}}/>
  </section>;
}

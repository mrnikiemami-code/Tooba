"use client";

/**
 * TOOBA-PROMOTION-P0 — فهرست فشردهٔ کمپین/قانون (پیش‌نمایش طراحی).
 *
 * از همان AppDataGrid موجود استفاده می‌کند: جستجو، فیلتر، مرتب‌سازی و صفحه‌بندی با آداپتور
 * fixture محدود. عملیات سطر استاندارد است؛ تغییر وضعیت فقط در حافظهٔ پیش‌نمایش است و
 * حذف واقعی وجود ندارد.
 */

import { useMemo } from "react";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { Copy, Eye, Pause, Pencil, Play, Trash2 } from "lucide-react";
import { AppDataGrid, Badge, Button, createClientGridQueryAdapter, useLegacyAdminGridDirectProps } from "../../../../design-system";
import { AppGridRowActionsCell } from "../../../../design-system/app-data-grid";
import type { GridColumnDef } from "../../../../design-system/data-grid/types";
import {
  PREVIEW_CAMPAIGN_STATUSES,
  previewCampaignRules,
  previewLocaleLanguageId,
  previewPattern,
  previewScopeModeOf,
  previewTextFor,
  previewRegistryCampaignName,
  type PreviewCampaign,
  type PreviewCampaignStatus,
  type PreviewLocale,
} from "./preview-model.ts";
import { PREVIEW_SELLERS } from "./preview-fixtures.ts";
import { formatPreviewDateRange, formatPreviewMoney, previewOptionLabel, previewStatusLabel, previewStatusTone, type PreviewMessages } from "./preview-i18n.ts";

function ownerLabel(campaign: PreviewCampaign, locale: PreviewLocale, messages: PreviewMessages): string {
  const sellerId = campaign.ownerSellerId;
  if (!sellerId) return messages.listOwnerAll;
  const seller = PREVIEW_SELLERS.find((row) => row.id === sellerId);
  return seller ? previewOptionLabel(seller.labels, locale) : messages.listOwnerAll;
}

function scopeLabel(campaign: PreviewCampaign, messages: PreviewMessages): string {
  if (!campaign.qualifyingScope) return messages.scopeSummaryNone;
  const mode = previewScopeModeOf(campaign.qualifyingScope.selector);
  return mode === "all" ? messages.scopeSummaryAll : mode === "filter" ? messages.scopeSummaryFilter : messages.scopeSummaryDirect;
}

export function PreviewCampaignList({
  campaigns,
  locale,
  messages,
  onView,
  onEdit,
  onDuplicate,
  onNew,
  onStandalone,
  onTemplates,
  onLifecycle,
  onDelete,
}: {
  campaigns: readonly PreviewCampaign[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  onView: (id: string) => void;
  onEdit: (id: string) => void;
  onDuplicate: (id: string) => void;
  onNew: () => void;
  onStandalone: () => void;
  onTemplates: () => void;
  onLifecycle: (id: string, status: PreviewCampaignStatus) => void;
  onDelete: (id: string) => void;
}) {
  const fa = locale === "fa";
  const lang = previewLocaleLanguageId(locale);
  const registry = useRegistryLocale();

  const columns = useMemo<GridColumnDef<PreviewCampaign>[]>(() => [
    { id: "name", header: fa ? "نام کمپین" : "Campaign", accessor: (row) => previewRegistryCampaignName(row.names, registry.locale, registry.languages), width: 210, minWidth: 150, filterKind: "text" },
    { id: "owner", header: messages.ownerLabel, accessor: (row) => ownerLabel(row, locale, messages), width: 160, minWidth: 120, filterKind: "text" },
    {
      id: "status",
      header: messages.status,
      accessor: (row) => row.status,
      cell: (row) => <Badge tone={previewStatusTone(row.status)}>{previewStatusLabel(row.status, locale)}</Badge>,
      width: 120,
      minWidth: 100,
      filterKind: "status",
      enumOptions: PREVIEW_CAMPAIGN_STATUSES.map((value) => ({ value, label: previewStatusLabel(value, locale) })),
    },
    { id: "validity", header: messages.validity, accessor: (row) => row.validFrom, cell: (row) => (row.validFrom && row.validTo ? formatPreviewDateRange(row.validFrom, row.validTo, locale) : "—"), width: 200, minWidth: 140, filterable: false },
    { id: "rules", header: messages.listRulesColumn, accessor: (row) => previewCampaignRules(row).length, width: 90, minWidth: 70, filterKind: "number" },
    { id: "scope", header: messages.listScopeColumn, accessor: (row) => scopeLabel(row, messages), cell: (row) => <span className="text-xs">{scopeLabel(row, messages)}</span>, width: 110, minWidth: 90, filterKind: "text" },
    {
      id: "pattern",
      header: fa ? "نوع" : "Type",
      accessor: (row) => {
        const pattern = previewPattern(row.patternId);
        return pattern ? previewTextFor(pattern.titles, lang) : fa ? "سفارشی" : "Custom";
      },
      width: 130,
      minWidth: 100,
      filterKind: "text",
    },
    { id: "budget", header: messages.budget, accessor: (row) => row.limits.budgetMinor ?? "", cell: (row) => (row.limits.budgetMinor === null ? messages.noBudget : formatPreviewMoney(row.limits.budgetMinor, locale)), width: 140, minWidth: 110, filterKind: "number" },
    {
      id: "actions",
      header: fa ? "عملیات" : "Actions",
      accessor: () => "",
      cell: (row) => (
        <AppGridRowActionsCell
          row={row}
          compact
          actions={[
            { id: "view", label: messages.actionView, icon: Eye, onClick: (target) => onView(target.id), testId: (target) => "promotion-preview-view-" + target.id },
            { id: "edit", label: row.status === "draft" ? messages.edit : fa ? "ویرایش فقط برای پیش‌نویس" : "Only drafts are editable", icon: Pencil, disabled: (target) => target.status !== "draft", onClick: (target) => onEdit(target.id), testId: (target) => "promotion-preview-select-" + target.id },
            { id: "duplicate", label: messages.duplicate, icon: Copy, onClick: (target) => onDuplicate(target.id) },
            { id: "pause", label: messages.actionPause, icon: Pause, visible: (target) => target.status === "active", onClick: (target) => onLifecycle(target.id, "paused") },
            { id: "resume", label: messages.actionResume, icon: Play, visible: (target) => target.status === "paused", onClick: (target) => onLifecycle(target.id, "active") },
            { id: "delete", label: messages.actionDelete, icon: Trash2, variant: "destructive", disabled: (target) => target.status !== "draft", confirm: (target) => (target.status === "draft" ? (fa ? "این پیش‌نویس از حافظهٔ پیش‌نمایش حذف شود؟" : "Remove this draft from preview memory?") : false), onClick: (target) => onDelete(target.id) },
          ]}
        />
      ),
      width: 190,
      minWidth: 170,
      sticky: "end",
      sortable: false,
      filterable: false,
      exportable: false,
    },
  ], [fa, lang, locale, messages, registry.locale, registry.languages, onView, onEdit, onDuplicate, onLifecycle, onDelete]);

  const queryAdapter = useMemo(() => createClientGridQueryAdapter(campaigns, columns), [campaigns, columns]);
  const props = useLegacyAdminGridDirectProps({ gridId: "grid.preview.promotion.campaigns", columns, queryAdapter, locale, direction: fa ? "rtl" : "ltr" });

  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-preview-campaigns">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className="text-base font-semibold">{messages.navCampaigns}</h2>
        <div className="flex flex-wrap gap-2">
          <Button type="button" tone="secondary" onClick={onTemplates}>{fa ? "از الگو" : "From template"}</Button>
          <Button type="button" tone="secondary" onClick={onStandalone} data-testid="promotion-preview-standalone">{messages.newStandalone}</Button>
          <Button type="button" onClick={onNew} data-testid="promotion-preview-new">{fa ? "+ کمپین جدید" : "+ New campaign"}</Button>
        </div>
      </div>
      <p className="text-xs text-muted">{fa ? "داده نمونه محدود؛ برای اعمال جستجو Enter را بزنید. تغییر وضعیت فقط در حافظهٔ پیش‌نمایش است." : "Bounded sample data; press Enter to apply search. Status changes are preview memory only."}</p>
      <AppDataGrid<PreviewCampaign> {...props} pageSelectionOnly rowCountNoun={{ fa: "کمپین", en: "campaigns" }} />
    </section>
  );
}
